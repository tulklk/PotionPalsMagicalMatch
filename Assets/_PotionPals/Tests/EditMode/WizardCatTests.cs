using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PotionPals.EditorTools;
using PotionPals.WizardCat;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace PotionPals.Tests
{
    /// <summary>
    /// Wizard Cat brewing character: extracted parts, prefab layering, animation data (seamless loop, every action returns to the
    /// brewing pose), the paw never leaving the stick, face swaps that never move the head, events / priorities, VFX budget and
    /// no per-frame allocation. Runs the real prefab under a temporary Canvas in edit mode (deterministic stepping).
    /// </summary>
    public class WizardCatTests
    {
        GameObject _canvas;
        WizardCatAnimator _anim;

        [SetUp]
        public void SetUp()
        {
            _canvas = new GameObject("WizardCatTestCanvas", typeof(RectTransform), typeof(Canvas));
            _canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsWizardCatBuilder.DioramaPrefab);
            Assert.NotNull(prefab, PotionPalsWizardCatBuilder.DioramaPrefab);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, _canvas.transform);
            _anim = go.GetComponent<WizardCatAnimator>();
            _anim.InitForPreview(11);
        }

        [TearDown]
        public void TearDown() { if (_canvas != null) Object.DestroyImmediate(_canvas); }

        void Run(float seconds) { for (float t = 0f; t < seconds; t += 1f / 60f) _anim.Step(1f / 60f); }

        // ------------------------------------------------------------------ assets
        [Test]
        public void Parts_Extracted_Validated_HeadsShareOneCanvas()
        {
            Assert.IsEmpty(PotionPalsWizardCatBuilder.Validate(), "every part the rig needs exists");
            Assert.IsTrue(File.Exists(PotionPalsWizardCatBuilder.ArtRoot + "/Source/WizardCat_ContactSheet.png"), "contact sheet");
            var csv = File.ReadAllLines(PotionPalsWizardCatBuilder.ArtRoot + "/WizardCat_SourceRects.csv");
            Assert.Greater(csv.Length, 120, "one source rectangle per sprite");
            var heads = PotionPalsWizardCatBuilder.Expressions.Select(e => AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsWizardCatBuilder.ArtRoot + "/Characters/Head/Cat_Head_" + e + ".png")).ToArray();
            Assert.AreEqual(12, heads.Length);
            foreach (var h in heads)
            {
                Assert.NotNull(h);
                Assert.AreEqual(new Vector2(140, 116), h.rect.size, h.name + ": every face on the same canvas (no jump on swap)");
            }
            var imp = (TextureImporter)AssetImporter.GetAtPath(PotionPalsWizardCatBuilder.ArtRoot + "/Characters/Head/Cat_Head_Joy.png");
            Assert.AreEqual(TextureImporterType.Sprite, imp.textureType);
            Assert.AreEqual(SpriteImportMode.Single, imp.spriteImportMode);
            Assert.IsFalse(imp.mipmapEnabled);
            Assert.IsTrue(File.Exists(PotionPalsWizardCatBuilder.AtlasPath), "SA_WizardCat");
        }

        [Test]
        public void Diorama_LayersTheCauldronCorrectly_RigIsWired()
        {
            var rig = _anim.Rig;
            Assert.NotNull(rig);
            foreach (var t in new Object[] { rig.stage, rig.body, rig.head, rig.hat, rig.tail, rig.capeBack, rig.capeFront, rig.armL, rig.pawL, rig.shoulderR, rig.armR, rig.pawR, rig.stick, rig.heldItem, rig.liquid, rig.liquidGlow })
                Assert.NotNull(t);
            Assert.AreEqual(12, rig.expressions.Count(s => s != null), "12 faces");
            Assert.AreEqual(3, rig.armLPoses.Count(s => s != null)); Assert.AreEqual(3, rig.armRPoses.Count(s => s != null));
            var stage = rig.stage;
            int I(string n) => stage.Find(n).GetSiblingIndex();
            Assert.Less(I("WizardCatBrewing"), I("CauldronBody"), "the cat sits behind the cauldron");
            Assert.Less(I("CauldronBody"), I("Stick"), "the stick is inside the cauldron (in front of its back)");
            Assert.Less(I("Stick"), I("PotionMouth"), "…and dips under the potion surface");
            Assert.Less(I("HeldItem"), I("PotionMouth"), "an ingredient sinks into the potion");
            Assert.AreSame(stage.Find("PotionMouth"), rig.liquid.transform.parent);
            // the left ear pokes out through the hat (drawn after it); there is no right ear on the hat
            var earL = rig.head.Find("EarL");
            Assert.NotNull(earL, "EarL");
            Assert.Greater(earL.GetSiblingIndex(), rig.hat.GetSiblingIndex(), "the ear is drawn over the hat");
            var earR = rig.head.Find("EarR");
            Assert.IsTrue(earR == null || !earR.gameObject.activeSelf, "no right ear on the hat");
            Assert.IsFalse(rig.liquid.preserveAspect, "a flat potion surface filling the inside of the rim");
            // the stirring arm comes out from under the front cape; the resting arm hangs on the cape, behind the head,
            // not mirrored: its paw curls toward the cauldron, the same way as the stirring paw
            Assert.AreSame(rig.body, rig.armR.parent, "the stirring arm belongs to the cat");
            Assert.AreSame(rig.body, rig.armL.parent);
            Assert.Less(rig.armR.GetSiblingIndex(), rig.capeFront.GetSiblingIndex(), "right shoulder under the cape");
            Assert.Greater(rig.armL.GetSiblingIndex(), rig.capeFront.GetSiblingIndex(), "resting arm on the cape");
            Assert.Less(rig.armL.GetSiblingIndex(), rig.head.GetSiblingIndex());
            Assert.Greater(rig.armL.localScale.x, 0f, "resting paw toward the cauldron (not mirrored)");
            Assert.Greater(rig.pawL.position.x, rig.armL.position.x, "the resting paw is on the cauldron side of its shoulder");
            // the head is inside the hat (the hat's opening is cut above the eyes) and the tail is attached at the hip
            Assert.AreEqual("Cat_Hat_Front", rig.hat.GetComponent<Image>().sprite.name, "the head sits inside the hat");
            Assert.Greater(rig.head.InverseTransformPoint(rig.hat.position).y, (0.5f - rig.head.pivot.y) * rig.head.rect.height + 8f, "the hat's edge stays above the eyes");
            Assert.LessOrEqual(rig.hatLagLimit, 6f, "the sway never slides the hat over the eyes");
            var tailBase = rig.body.parent.InverseTransformPoint(rig.tail.position);
            Assert.Less(Vector2.Distance(tailBase, rig.body.anchoredPosition), 70f, "the tail starts at the hips");
        }

        // ------------------------------------------------------------------ animation data
        static float[] Channels(in CatPose p) => new[]
        {
            p.bodyLean, p.bodyY, p.bodySquash, p.headTilt, p.headY, p.headX, p.armLAngle, p.armLReach, p.armRAngle, p.armRReach,
            p.stirAmount, p.stirSpeed, p.grip, p.liquidGlow, p.bubbleRate, p.steamRate, p.sparkleRate, p.tailSpeed,
        };

        [Test]
        public void IdleBrewing_LoopsSeamlessly()
        {
            float dur = WizardCatAnimator.Duration(CatAction.IdleBrewing);
            var a = Channels(WizardCatAnimator.Evaluate(CatAction.IdleBrewing, 0f));
            var b = Channels(WizardCatAnimator.Evaluate(CatAction.IdleBrewing, dur - 0.0001f));
            for (int i = 0; i < a.Length; i++) Assert.AreEqual(a[i], b[i], 0.01f, "channel " + i + " is continuous over the loop point");
            Assert.AreEqual(WizardCatAnimator.Evaluate(CatAction.IdleBrewing, 0f).expression, WizardCatAnimator.Evaluate(CatAction.IdleBrewing, dur - 0.01f).expression);
        }

        [Test]
        public void EveryAction_EndsInTheBrewingPose()
        {
            var idle = Channels(WizardCatAnimator.Evaluate(CatAction.IdleBrewing, 0f));
            foreach (CatAction a in Enum.GetValues(typeof(CatAction)))
            {
                if (a == CatAction.IdleBrewing) continue;
                var end = WizardCatAnimator.Evaluate(a, WizardCatAnimator.Duration(a));
                Assert.AreEqual(1f, end.grip, 0.01f, a + ": holds the stick again");
                Assert.AreEqual(1f, end.stirAmount, 0.01f, a + ": stirring again");
                Assert.AreEqual(ArmPose.Reach, end.armRPose, a + ": stirring arm pose");
                Assert.AreEqual(ArmPose.Elbow, end.armLPose, a + ": resting arm pose");
                var c = Channels(end);
                foreach (int i in new[] { 0, 1, 2, 4, 5, 6, 8 }) Assert.AreEqual(idle[i], c[i], 1.5f, a + " channel " + i);
            }
        }

        [Test]
        public void Stirring_ThePawNeverLeavesTheStick()
        {
            var rig = _anim.Rig;
            float worst = 0f;
            for (int i = 0; i < 360; i++)
            {
                _anim.Step(1f / 60f);
                var pose = WizardCatAnimator.Evaluate(CatAction.IdleBrewing, Mathf.Repeat(_anim.CurrentTime, 6f));
                if (pose.grip < 0.99f) continue;
                var d = Vector3.Distance(rig.stick.position, rig.pawR.position) / rig.stick.lossyScale.x;
                worst = Mathf.Max(worst, d);
            }
            Assert.Less(worst, 1f, "grip offset in UI units");
        }

        [Test]
        public void FaceSwaps_NeverMoveTheHead_AndTheCatBlinks()
        {
            var head = _anim.Rig.head;
            var size = head.sizeDelta; var pivot = head.pivot;
            bool blinked = false;
            var seen = new System.Collections.Generic.HashSet<CatExpression>();
            for (int i = 0; i < 60 * 12; i++)
            {
                _anim.Step(1f / 60f);
                seen.Add(_anim.Face);
                if (_anim.Face == CatExpression.EyesClosed || _anim.Face == CatExpression.EyesHalf) blinked = true;
                Assert.AreEqual(size, head.sizeDelta); Assert.AreEqual(pivot, head.pivot);
            }
            Assert.IsTrue(blinked, "blinks while idle");
            Assert.GreaterOrEqual(seen.Count, 3, "several expressions while brewing");
        }

        [Test]
        public void RaisedArms_ComeInFrontOfTheHead_ThenReturnToTheirLayers()
        {
            var rig = _anim.Rig;
            _anim.Play(CatAction.MagicCasting, 0.01f);
            Run(1.4f); // both arms up
            Assert.Greater(rig.armL.GetSiblingIndex(), rig.head.GetSiblingIndex(), "raised left paw in front of the face");
            Assert.Greater(rig.armR.GetSiblingIndex(), rig.head.GetSiblingIndex(), "raised right paw in front of the face");
            Run(WizardCatAnimator.Duration(CatAction.MagicCasting));
            Assert.Greater(rig.armL.GetSiblingIndex(), rig.capeFront.GetSiblingIndex(), "the resting arm back on the cape…");
            Assert.Less(rig.armL.GetSiblingIndex(), rig.head.GetSiblingIndex(), "…behind the head");
            Assert.Greater(rig.armL.localScale.x, 0f, "…paw toward the cauldron again");
            Assert.Less(rig.armR.GetSiblingIndex(), rig.capeFront.GetSiblingIndex(), "the stirring arm back under the cape");
        }

        // ------------------------------------------------------------------ state machine
        [Test]
        public void Events_PreemptRandomActions_LowerPriorityWaits()
        {
            _anim.Play(CatAction.WipeSweat);
            Run(0.3f);
            _anim.PlayStreakIncreased();
            Assert.AreEqual(CatAction.StreakIncreased, _anim.Current, "an event interrupts a random action");
            _anim.PlayLegendaryCelebration();
            Assert.AreEqual(CatAction.LegendaryCelebration, _anim.Current, "higher priority wins");
            _anim.PlayTreasureDiscovered();
            Assert.AreEqual(CatAction.LegendaryCelebration, _anim.Current, "lower priority never cuts it");
            Assert.AreEqual(CatAction.TreasureDiscovered, _anim.Queued);
            Run(WizardCatAnimator.Duration(CatAction.LegendaryCelebration) + 0.1f);
            Assert.AreEqual(CatAction.TreasureDiscovered, _anim.Current, "the queued event plays next");
            Run(WizardCatAnimator.Duration(CatAction.TreasureDiscovered) + 0.1f);
            Assert.AreEqual(CatAction.IdleBrewing, _anim.Current, "then back to brewing");
        }

        [Test]
        public void AddIngredients_PicksTossesAndSinksTheIngredient()
        {
            _anim.PlayIngredient(CatIngredient.Berries);
            bool held = false, gone = false;
            for (float t = 0f; t < WizardCatAnimator.Duration(CatAction.AddIngredients); t += 1f / 60f)
            {
                _anim.Step(1f / 60f);
                if (_anim.HoldingItem) held = true;
                if (held && !_anim.HoldingItem && !_anim.Rig.heldItemImage.enabled) gone = true;
            }
            Assert.IsTrue(held, "the paw takes the berries");
            Assert.IsTrue(gone, "they sink into the potion (no pop)");
            Assert.AreEqual(CatIngredient.Berries, _anim.Ingredient);
        }

        [Test]
        public void RandomIdle_PlaysVariedActions_NeverTwiceInARow()
        {
            CatAction previous = CatAction.IdleBrewing, lastRandom = CatAction.IdleBrewing; int changes = 0;
            for (int i = 0; i < 60 * 90; i++)
            {
                _anim.Step(1f / 60f);
                if (_anim.Current == previous) continue;
                if (_anim.Current != CatAction.IdleBrewing)
                {
                    Assert.AreNotEqual(lastRandom, _anim.Current, "never the same action twice in a row");
                    lastRandom = _anim.Current; changes++;
                }
                previous = _anim.Current;
            }
            Assert.GreaterOrEqual(changes, 4, "the cat does more than one thing in 90 s");
        }

        // ------------------------------------------------------------------ performance
        [Test]
        public void Vfx_StaysWithinItsPool_AndSteppingDoesNotAllocate()
        {
            var vfx = _anim.Vfx;
            int children = vfx.transform.childCount;
            _anim.PlayLegendaryCelebration();
            Run(6f);
            Assert.AreEqual(children, vfx.transform.childCount, "no GameObject created or destroyed after setup");
            Assert.LessOrEqual(vfx.Alive, vfx.PoolSize);
            Run(1f); // warm
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) _anim.Step(1f / 60f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Less(allocated, 2048, "≈ zero managed allocation per frame (" + allocated + " bytes over 300 frames)");
        }
    }
}
