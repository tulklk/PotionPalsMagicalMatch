using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.EditorTools;
using PotionPals.Gameplay;
using PotionPals.LastChance;
using UnityEditor;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.U2D.Animation;

namespace PotionPals.Tests
{
    /// <summary>Last Chance rules: countdown clock, revive plan / commit, providers, localization, rig assets.</summary>
    public class LastChanceLogicTests
    {
        private static LevelLayout Flat(int types, int perType = 3)
        {
            int n = types * perType;
            return new LevelLayout(Enumerable.Range(0, n).Select(i => i / perType).ToArray(),
                                   Enumerable.Range(0, n).Select(i => (float)i * 2).ToArray(), new float[n], new int[n], types);
        }

        private static int Id(int type, int k) => type * 3 + k;

        private static GameSession Lost()
        {
            var s = new GameSession(Flat(8));
            foreach (var id in new[] { Id(0, 0), Id(0, 1), Id(1, 0), Id(2, 0), Id(3, 0), Id(4, 0), Id(5, 0) }) s.Select(id);
            Assert.AreEqual(SessionStatus.Lost, s.State);
            return s;
        }

        // ------------------------------------------------------------ countdown
        [Test]
        public void Countdown_FiveSeconds_ShowsFiveToZero_AndExpiresOnTheDeadline()
        {
            var c = new LastChanceCountdown(5f);
            c.Start(100.0);
            Assert.AreEqual(5, c.DisplaySeconds(100.0));
            Assert.AreEqual(5, c.DisplaySeconds(100.5));
            Assert.AreEqual(4, c.DisplaySeconds(101.2));
            Assert.AreEqual(1, c.DisplaySeconds(104.5));
            Assert.AreEqual(0.5f, c.Fraction(102.5), 1e-4f, "radial progress = remaining / duration, continuous");
            Assert.IsFalse(c.Expired(104.999));
            Assert.IsTrue(c.Expired(105.0));
            Assert.AreEqual(0, c.DisplaySeconds(105.0));
        }

        [Test]
        public void Countdown_Pause_KeepsTheExactTimeLeft()
        {
            var c = new LastChanceCountdown(5f);
            c.Start(0.0);
            c.Pause(1.5);
            Assert.AreEqual(3.5f, c.Remaining(30.0), 1e-4f, "background time never counts");
            Assert.IsFalse(c.Expired(30.0), "no restart while paused");
            c.Resume(30.0);
            Assert.AreEqual(3.5f, c.Remaining(30.0), 1e-4f);
            Assert.IsTrue(c.Expired(33.5));
            c.Stop();
            Assert.IsFalse(c.Expired(99.0), "a stopped countdown never fires");
        }

        // ------------------------------------------------------------ revive rules
        [Test]
        public void PlanRevive_OnlyAfterDefeat_MostRecentPicksFirst()
        {
            var s = new GameSession(Flat(8));
            s.Select(Id(0, 0));
            Assert.IsNull(s.PlanRevive(3), "no revive while playing");
            var lost = Lost();
            CollectionAssert.AreEqual(new[] { Id(5, 0), Id(4, 0), Id(3, 0) }, lost.PlanRevive(3));
            Assert.AreEqual(7, lost.Tray.Count, "planning changes nothing");
            Assert.AreEqual(SessionStatus.Lost, lost.State);
        }

        [Test]
        public void Revive_ReturnsTilesToTheBoard_KeepsMatchesAndCounts_AndPlayGoesOn()
        {
            var s = Lost();
            int before = s.RemainingOnBoard, matches = s.MatchesCompleted;
            var plan = s.PlanRevive(3);
            var r = s.Revive(plan);
            Assert.NotNull(r);
            Assert.AreEqual(SessionStatus.Playing, s.State);
            Assert.AreEqual(4, s.Tray.Count);
            Assert.AreEqual(before + 3, s.RemainingOnBoard);
            Assert.AreEqual(matches, s.MatchesCompleted);
            CollectionAssert.AreEqual(plan, r.Returned.Select(u => u.TileId).ToArray());
            foreach (var id in plan) Assert.IsTrue(s.IsOnBoard(id) && !s.Tray.Contains(id), "tile " + id + " is back on the board, not duplicated");
            // every tile exists exactly once (board + tray)
            int total = Enumerable.Range(0, s.Layout.TileCount).Count(s.IsOnBoard) + s.Tray.Count + s.MatchesCompleted * 3;
            Assert.AreEqual(s.Layout.TileCount, total);
            Assert.AreEqual(MoveOutcome.Continue, s.Select(Id(6, 0)).Outcome, "the level is playable again");
        }

        [Test]
        public void Revive_RejectsAStalePlan_AndASecondCommit()
        {
            var s = Lost();
            Assert.IsNull(s.Revive(new[] { Id(0, 0), Id(1, 0), Id(2, 0) }), "not the planned tiles");
            Assert.AreEqual(7, s.Tray.Count);
            var plan = s.PlanRevive(3);
            Assert.NotNull(s.Revive(plan));
            Assert.IsNull(s.Revive(plan), "a revive cannot be committed twice");
            Assert.AreEqual(4, s.Tray.Count);
        }

        [Test]
        public void Undo_StillWorks_SameRulesAsBefore()
        {
            var s = new GameSession(Flat(4));
            s.Select(Id(0, 0)); s.Select(Id(1, 0));
            var u = s.Undo();
            Assert.AreEqual(Id(1, 0), u.TileId);
            Assert.AreEqual(1, s.Tray.Count);
        }

        // ------------------------------------------------------------ providers
        [Test]
        public void Providers_Free_Unavailable_And_RewardedAdNeedsARealReward()
        {
            bool? got = null;
            new FreeReviveProvider().Request(ok => got = ok);
            Assert.AreEqual(true, got);
            got = null;
            var none = new UnavailableReviveProvider(ReviveMode.RewardedAd);
            Assert.IsFalse(none.IsAvailable);
            none.Request(ok => got = ok);
            Assert.AreEqual(false, got);

            var ads = new FakeAds { Result = RewardedAdResult.Skipped };
            var p = new RewardedAdReviveProvider(ads);
            int calls = 0; got = null;
            p.Request(ok => { calls++; got = ok; });
            Assert.AreEqual(false, got, "a skipped ad never revives");
            ads.Result = RewardedAdResult.Rewarded; ads.Twice = true; calls = 0;
            p.Request(ok => { calls++; got = ok; });
            Assert.AreEqual(true, got);
            Assert.AreEqual(1, calls, "a duplicate SDK callback is ignored");
        }

        private sealed class FakeAds : IRewardedAdService
        {
            public RewardedAdResult Result; public bool Twice;
            public bool IsReady => true;
            public void Show(string placement, System.Action<RewardedAdResult> done) { done(Result); if (Twice) done(Result); }
        }

        // ------------------------------------------------------------ copy + assets
        [Test]
        public void Localization_EnglishAndVietnamese()
        {
            foreach (var k in new[] { "lc_title", "lc_tagline", "lc_revive", "lc_watch_ad", "lc_free_revive", "lc_tiles_cleared", "lc_restarting", "lc_restored", "lc_try_again", "lc_unavailable", "lc_retry_now" })
            {
                Assert.IsTrue(Loc.HasKey(k), k);
                Assert.IsTrue(Loc.HasVietnamese(k), k + " (vi)");
            }
            var lang = Loc.Language;
            try
            {
                Loc.SetLanguage(Loc.Vietnamese);
                Assert.AreEqual("CƠ HỘI CUỐI!", Loc.T("lc_title"));
                Assert.AreEqual("Chơi lại sau 3 giây", Loc.T("lc_restarting", 3));
                Assert.AreEqual("MÀN 5", Loc.T("level_n", 5));
                Loc.SetLanguage(Loc.English);
                Assert.AreEqual("Restarting in 3s", Loc.T("lc_restarting", 3));
            }
            finally { Loc.SetLanguage(lang); }
        }

        [Test]
        public void CryingCat_Rig_IsSkinned_Resolved_AndAnimated()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsCryingCatBuilder.CatPrefab);
            Assert.NotNull(go, "PF_CryingWizardCat");
            var skins = go.GetComponentsInChildren<SpriteSkin>(true);
            CollectionAssert.IsSubsetOf(new[] { "Head", "Hat", "Body", "CapeFront", "CapeBack", "Tail" }, skins.Select(s => s.name).ToArray());
            foreach (var s in skins)
            {
                Assert.NotNull(s.rootBone, s.name + " root bone");
                Assert.AreEqual(s.GetComponent<SpriteRenderer>().sprite.GetBones().Length, s.boneTransforms.Length, s.name + " bones");
                Assert.IsTrue(s.boneTransforms.All(b => b != null), s.name + " has no missing bone");
            }
            Assert.GreaterOrEqual(go.GetComponentsInChildren<SpriteResolver>(true).Length, 6, "eyes, brows, muzzle, mouth, two arms");
            var anim = go.GetComponent<Animator>();
            Assert.NotNull(anim.runtimeAnimatorController);
            Assert.AreEqual(AnimatorUpdateMode.UnscaledTime, anim.updateMode);
            var names = anim.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
            foreach (var n in new[] { "Anim_Cat_DefeatEntrance", "Anim_Cat_SadReaction", "Anim_Cat_CryingLoop", "Anim_Cat_HeavySobbing", "Anim_Cat_LookAtPlayer", "Anim_Cat_HopefulIdle", "Anim_Cat_WipeTears", "Anim_Cat_HappyReaction", "Anim_Cat_MagicRevival", "Anim_Cat_TimeoutDisappointed" })
                CollectionAssert.Contains(names, n);
            var loop = anim.runtimeAnimatorController.animationClips.First(c => c.name == "Anim_Cat_CryingLoop");
            Assert.IsTrue(loop.isLooping);
            Assert.That(loop.length, Is.InRange(1.6f, 2f));
            var expr = go.GetComponent<CryingCatExpressionController>();
            foreach (var p in new[] { "Neutral", "Surprised", "Sad", "WateryEyes", "Crying", "HeavyCrying", "Trembling", "Hopeful", "Relieved", "Happy" })
                Assert.IsTrue(expr.HasPreset(p), p);
        }
    }
}
