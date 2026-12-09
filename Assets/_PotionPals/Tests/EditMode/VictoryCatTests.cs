using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.EditorTools;
using PotionPals.VictoryCat;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace PotionPals.Tests
{
    /// <summary>
    /// Victory (win panel) Wizard Cat: extracted parts, prefab rig / layering, animation data (seamless idle loop, every action
    /// returns to the rest pose, raised paws stay beside the head), the victory sequences (normal / reward milestone / phase
    /// completed), random idles, face swaps that never move the head, VFX budget, no per-frame allocation and no data written.
    /// Runs the real diorama prefab under a temporary Canvas in edit mode (deterministic stepping).
    /// </summary>
    public class VictoryCatTests
    {
        GameObject _canvas;
        VictoryCatAnimator _anim;

        [SetUp]
        public void SetUp()
        {
            _canvas = new GameObject("VictoryCatTestCanvas", typeof(RectTransform), typeof(Canvas));
            _canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsVictoryCatBuilder.DioramaPrefab);
            Assert.NotNull(prefab, PotionPalsVictoryCatBuilder.DioramaPrefab);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, _canvas.transform);
            ((RectTransform)go.transform).sizeDelta = new Vector2(900, 700);
            _anim = go.GetComponent<VictoryCatAnimator>();
            _anim.InitForPreview(7);
        }

        [TearDown]
        public void TearDown() { if (_canvas != null) Object.DestroyImmediate(_canvas); }

        void Run(float seconds) { for (float t = 0f; t < seconds; t += 1f / 60f) _anim.Step(1f / 60f); }

        // ------------------------------------------------------------------ assets
        [Test]
        public void Parts_Extracted_Validated_FacesShareOneCanvas()
        {
            Assert.IsEmpty(PotionPalsVictoryCatBuilder.Validate(), "every part the rig needs exists");
            Assert.IsTrue(File.Exists(PotionPalsVictoryCatBuilder.ArtRoot + "/Source/VictoryCat_ContactSheet.png"), "contact sheet");
            var csv = File.ReadAllLines(PotionPalsVictoryCatBuilder.ArtRoot + "/VictoryCat_SourceRects.csv");
            Assert.Greater(csv.Length, 90, "one source rectangle per sprite");
            foreach (var f in PotionPalsVictoryCatBuilder.Faces)
            {
                var s = AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsVictoryCatBuilder.ArtRoot + "/Character/Head/VictoryCat_Head_" + f + ".png");
                Assert.NotNull(s, f);
                Assert.AreEqual(new Vector2(128, 112), s.rect.size, f + ": every face on the same canvas (no jump on swap)");
            }
            Assert.IsTrue(File.Exists(PotionPalsVictoryCatBuilder.AtlasPath), "SA_VictoryCat");
        }

        [Test]
        public void Diorama_NeverUsesReferenceImages()
        {
            foreach (var img in _anim.GetComponentsInChildren<Image>(true))
            {
                if (img.sprite == null) continue;
                string path = AssetDatabase.GetAssetPath(img.sprite);
                StringAssert.DoesNotContain("/References/", path, img.name + ": the painted reference art (banner with baked text, assembled cat) is never shown");
                StringAssert.DoesNotContain("CatAnimation_WinPanel", path, img.name + ": the source sheet itself is never shown");
            }
        }

        [Test]
        public void Diorama_RigIsWired_LayersInOrder()
        {
            var rig = _anim.Rig;
            foreach (var t in new Object[] { rig.stage, rig.catRoot, rig.body, rig.head, rig.hat, rig.tail, rig.cape, rig.armL, rig.armR, rig.pawL, rig.pawR, rig.laurelL, rig.laurelR, rig.faceImage, rig.halo })
                Assert.NotNull(t);
            Assert.AreEqual(12, rig.faces.Count(s => s != null), "12 faces");
            Assert.AreEqual(Enum.GetValues(typeof(VictoryFace)).Length, rig.faces.Length);
            Assert.NotNull(_anim.Vfx);
            // laurels and halo behind the cat; tail behind the body; the shoulders under the cape; the hat on the head
            var stage = rig.stage;
            Assert.Less(stage.Find("GoldenHalo").GetSiblingIndex(), rig.catRoot.GetSiblingIndex());
            Assert.Less(rig.laurelL.GetSiblingIndex(), rig.catRoot.GetSiblingIndex());
            Assert.Less(rig.laurelR.GetSiblingIndex(), rig.catRoot.GetSiblingIndex());
            Assert.Less(rig.tail.GetSiblingIndex(), rig.body.GetSiblingIndex());
            Assert.Less(rig.armL.GetSiblingIndex(), rig.cape.GetSiblingIndex(), "left shoulder under the cape");
            Assert.Less(rig.armR.GetSiblingIndex(), rig.cape.GetSiblingIndex(), "right shoulder under the cape");
            Assert.AreSame(rig.head, rig.hat.parent);
            Assert.Greater(rig.hat.GetSiblingIndex(), rig.faceImage.transform.GetSiblingIndex(), "the hat is worn over the face");
            Assert.AreSame(rig.armL, rig.pawL.parent); Assert.AreSame(rig.armR, rig.pawR.parent);
        }

        // ------------------------------------------------------------------ animation data
        static float[] Channels(in VictoryPose p) => new[]
        {
            p.hop, p.squash, p.lean, p.headTilt, p.headX, p.headY, p.armLOut, p.armROut, p.armLLift, p.armRLift, p.pawL, p.pawR, p.laurelOpen, p.rays,
        };

        [Test]
        public void Idle_LoopsSeamlessly()
        {
            float dur = VictoryCatAnimator.Duration(VictoryAction.Idle);
            var a = Channels(VictoryCatAnimator.Evaluate(VictoryAction.Idle, 0f));
            var b = Channels(VictoryCatAnimator.Evaluate(VictoryAction.Idle, dur - 0.0001f));
            for (int i = 0; i < a.Length; i++) Assert.AreEqual(a[i], b[i], 0.01f, "channel " + i + " is continuous over the loop point");
            Assert.AreEqual(VictoryCatAnimator.Evaluate(VictoryAction.Idle, 0f).face, VictoryCatAnimator.Evaluate(VictoryAction.Idle, dur - 0.01f).face);
        }

        [Test]
        public void EveryAction_EndsInTheRestPose_RaisedPawsStayBesideTheHead()
        {
            var rest = Channels(VictoryCatAnimator.Evaluate(VictoryAction.Idle, 0f));
            foreach (VictoryAction a in Enum.GetValues(typeof(VictoryAction)))
            {
                if (a == VictoryAction.Idle || a == VictoryAction.Anticipation || a == VictoryAction.Exit) continue;
                var end = Channels(VictoryCatAnimator.Evaluate(a, VictoryCatAnimator.Duration(a)));
                for (int i = 0; i < end.Length; i++) Assert.AreEqual(rest[i], end[i], 0.05f, a + " channel " + i);
                for (float t = 0f; t <= VictoryCatAnimator.Duration(a); t += 0.05f)
                {
                    var p = VictoryCatAnimator.Evaluate(a, t);
                    Assert.GreaterOrEqual(p.armLOut, -12f, a + ": the left paw never swings in behind the head");
                    Assert.GreaterOrEqual(p.armROut, -12f, a + ": the right paw never swings in behind the head");
                }
            }
        }

        [Test]
        public void FaceSwaps_NeverMoveTheHead_AndTheCatBlinks()
        {
            var head = _anim.Rig.head; var size = head.sizeDelta; var pivot = head.pivot;
            bool blinked = false; var seen = new System.Collections.Generic.HashSet<VictoryFace>();
            for (int i = 0; i < 60 * 14; i++)
            {
                _anim.Step(1f / 60f);
                seen.Add(_anim.Face);
                if (_anim.Face == VictoryFace.Laugh || _anim.Face == VictoryFace.ClosedEyes || _anim.Face == VictoryFace.ClosedSmile) blinked = true;
                Assert.AreEqual(size, head.sizeDelta); Assert.AreEqual(pivot, head.pivot);
            }
            Assert.IsTrue(blinked, "blinks while idle");
            Assert.GreaterOrEqual(seen.Count, 2, "more than one expression");
        }

        // ------------------------------------------------------------------ sequences / state machine
        VictoryAction[] Record(float seconds)
        {
            var list = new System.Collections.Generic.List<VictoryAction>();
            for (float t = 0f; t < seconds; t += 1f / 60f)
            {
                _anim.Step(1f / 60f);
                if (list.Count == 0 || list[list.Count - 1] != _anim.Current) list.Add(_anim.Current);
            }
            return list.ToArray();
        }

        [Test]
        public void Begin_Normal_Entrance_Celebration_Burst_ThenIdle()
        {
            _anim.Begin(false, false);
            Assert.AreEqual(VictoryAction.Anticipation, _anim.Current);
            var seq = Record(4.5f);
            CollectionAssert.AreEqual(new[] { VictoryAction.Anticipation, VictoryAction.Entrance, VictoryAction.HappyCelebration, VictoryAction.MagicalBurst, VictoryAction.Idle }, seq);
        }

        [Test]
        public void Begin_RewardMilestone_AddsTheSpecialReward_PhaseEnd_PlaysPhaseCompleted()
        {
            _anim.Begin(true, false);
            CollectionAssert.AreEqual(new[] { VictoryAction.Anticipation, VictoryAction.Entrance, VictoryAction.HappyCelebration, VictoryAction.MagicalBurst, VictoryAction.SpecialReward, VictoryAction.Idle }, Record(7f));
            _anim.Begin(false, true);
            CollectionAssert.AreEqual(new[] { VictoryAction.Anticipation, VictoryAction.Entrance, VictoryAction.PhaseCompleted, VictoryAction.Idle }, Record(5.5f));
        }

        [Test]
        public void RandomIdle_Varied_NeverTwiceInARow_NeverDuringTheVictorySequence()
        {
            _anim.Begin(false, false);
            Run(4.5f);
            Assert.AreEqual(0, _anim.RandomIdlesPlayed, "no random idle while the victory sequence plays");
            VictoryAction previous = _anim.Current, last = VictoryAction.Idle; int picks = 0;
            var kinds = new System.Collections.Generic.HashSet<VictoryAction>();
            for (int i = 0; i < 60 * 120; i++)
            {
                _anim.Step(1f / 60f);
                if (_anim.Current == previous) continue;
                if (_anim.Current != VictoryAction.Idle)
                {
                    Assert.AreNotEqual(last, _anim.Current, "never the same idle action twice in a row");
                    last = _anim.Current; picks++; kinds.Add(_anim.Current);
                }
                previous = _anim.Current;
            }
            Assert.GreaterOrEqual(picks, 6, "random idles every 5-12 s");
            Assert.GreaterOrEqual(kinds.Count, 3, "several different idle actions");
        }

        [Test]
        public void Exit_StopsEverything()
        {
            _anim.Begin(false, false);
            Run(1f);
            _anim.Exit();
            Assert.AreEqual(VictoryAction.Exit, _anim.Current);
            Run(0.4f);
            Assert.IsFalse(_anim.Running, "stopped after the 0.3 s exit");
            Assert.AreEqual(0, _anim.Vfx.Alive, "VFX cleared");
            _anim.Step(1f / 60f); // no-op once stopped
            Assert.IsFalse(_anim.Running);
        }

        // ------------------------------------------------------------------ performance / safety
        [Test]
        public void Vfx_StaysWithinItsPool_SteppingDoesNotAllocate_NoDataWritten()
        {
            string before = UnityEngine.JsonUtility.ToJson(PlayerProgressService.Load());
            var vfx = _anim.Vfx;
            int children = vfx.transform.childCount;
            _anim.Begin(true, true);
            Run(8f);
            Assert.AreEqual(children, vfx.transform.childCount, "no GameObject created or destroyed after setup");
            Assert.LessOrEqual(vfx.Alive, vfx.PoolSize);
            Run(1f);
            long a = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) _anim.Step(1f / 60f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - a;
            Assert.Less(allocated, 2048, "≈ zero managed allocation per frame (" + allocated + " bytes over 300 frames)");
            Assert.AreEqual(before, UnityEngine.JsonUtility.ToJson(PlayerProgressService.Load()), "presentation only: the save is never touched");
        }
    }
}
