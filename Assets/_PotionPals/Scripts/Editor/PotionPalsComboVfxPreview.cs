using System.Collections.Generic;
using System.Linq;
using PotionPals.Core;
using PotionPals.Presentation;
using PotionPals.VFX;
using UnityEditor;
using UnityEngine;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Editor-only preview of the match / combo VFX through the real feedback path (GameFeedbackController.PlayMatchFeedback):
    /// three board tiles are placed on tray slots 3–5 and "matched" at a given combo; time is stepped by hand (particles, shards,
    /// DOTween) so it works while the editor is paused or unfocused, and frames are captured at chosen times. Play mode only.
    /// </summary>
    public static class PotionPalsComboVfxPreview
    {
        public static string Begin()
        {
            if (!EditorApplication.isPlaying) return "Enter play mode first";
            EditorApplication.isPaused = true;
            PotionPalsPhaseRewardPreview.Advance(2f);
            var flow = Object.FindFirstObjectByType<GameFlowController>(FindObjectsInactive.Include);
            flow.StartLevel();
            PotionPalsPhaseRewardPreview.Advance(2.5f);
            return "Level " + (flow.Level != null ? flow.Level.levelNumber : 0) + " started";
        }

        /// <summary>Matches three tiles in the tray at <paramref name="combo"/> and captures the screen at <paramref name="times"/> (seconds).</summary>
        public static string PlayTier(int combo, string capturePrefix, float[] times, ComboProfile.PhaseTheme theme = null, RectInt crop = default)
        {
            var flow = Object.FindFirstObjectByType<GameFlowController>(FindObjectsInactive.Include);
            var fb = Object.FindFirstObjectByType<GameFeedbackController>(FindObjectsInactive.Include);
            var tray = (RectTransform)flow.Tray.transform;
            var views = Object.FindObjectsByType<TileView>(FindObjectsSortMode.None)
                .Where(v => v.gameObject.activeInHierarchy && !v.transform.IsChildOf(tray))
                .OrderByDescending(v => v.transform.position.y).Take(3).ToList();
            if (views.Count < 3) return "not enough tiles";
            var w = new Vector3[4]; tray.GetWorldCorners(w);
            float slot = (w[2].x - w[0].x) / 7f; var mid = (w[0] + w[2]) * 0.5f;
            for (int i = 0; i < 3; i++) views[i].transform.position = new Vector3(mid.x + (i - 1) * slot, mid.y, views[i].transform.position.z);
            fb.PlayMatchFeedback(views, combo, theme);
            foreach (var v in views) v.gameObject.SetActive(false);
            float t = 0f; const float dt = 1f / 60f;
            int shot = 0; var order = (times ?? new float[0]).OrderBy(x => x).ToArray();
            float end = Mathf.Max(1.6f, order.Length > 0 ? order[order.Length - 1] + 0.05f : 0f);
            var log = new List<string>();
            while (t < end)
            {
                Step(dt);
                t += dt;
                while (shot < order.Length && t >= order[shot] - 1e-4f)
                {
                    var path = capturePrefix + "_" + Mathf.RoundToInt(order[shot] * 100f).ToString("000") + ".png";
                    PotionPalsPhaseRewardPreview.Capture(path, crop);
                    log.Add(path + " particles=" + LiveParticles());
                    shot++;
                }
            }
            return string.Join("\n", log);
        }

        /// <summary>Advances every running pooled VFX, tile shatter and tween by <paramref name="dt"/>.</summary>
        public static void Step(float dt)
        {
            foreach (var fx in Object.FindObjectsByType<VfxEffect>(FindObjectsSortMode.None))
            {
                var ps = fx.GetComponent<ParticleSystem>();
                if (ps != null && ps.IsAlive(true)) ps.Simulate(dt, true, false, false); // only running effects (never start an idle one)
            }
            foreach (var s in Object.FindObjectsByType<TileShatterEffect>(FindObjectsSortMode.None)) s.Step(dt);
            // code-built booster effects (Magic Wand, Shuffle wind): their own particle systems
            foreach (var w in Object.FindObjectsByType<MagicWandPresenter>(FindObjectsSortMode.None))
                foreach (var ps in w.GetComponentsInChildren<ParticleSystem>()) ps.Simulate(dt, false, false, false);
            foreach (var w in Object.FindObjectsByType<ShuffleWindPresenter>(FindObjectsSortMode.None))
            {
                w.Step(dt);
                foreach (var ps in w.GetComponentsInChildren<ParticleSystem>()) ps.Simulate(dt, false, false, false);
            }
            PotionPalsPhaseRewardPreview.Advance(dt, dt);
        }

        /// <summary>
        /// Plays the running level to its win with the board solver (taps one tile at a time, stepping tweens by hand so it also
        /// works in a paused / unfocused editor). Returns the final state.
        /// </summary>
        public static string AutoWin(int maxTaps = 200)
        {
            var flow = Object.FindFirstObjectByType<GameFlowController>(FindObjectsInactive.Include);
            int taps = 0;
            while (flow.State != FlowState.Victory && flow.State != FlowState.Defeat && taps < maxTaps)
            {
                if (flow.State == FlowState.Playing && flow.PendingMoves == 0)
                {
                    var s = flow.Session;
                    var res = PotionPals.Gameplay.BoardSolver.Solve(s.Layout.WithTypes(s.Layout.Types), s.OnBoardSnapshot(), 300000);
                    if (!res.IsSolved || res.Sequence.Length == 0) return "no solution from here: " + res;
                    flow.Board.Views[res.Sequence[0]].OnPointerClick(null);
                    taps++;
                }
                for (int i = 0; i < 6; i++) Step(1f / 30f);
            }
            return "state=" + flow.State + " after " + taps + " taps";
        }

        /// <summary>Uses the Magic booster on the running level (rules only, no charge taken) and captures it at <paramref name="times"/>.</summary>
        public static string PlayMagic(string capturePrefix, float[] times, RectInt crop = default)
        {
            var flow = Object.FindFirstObjectByType<GameFlowController>(FindObjectsInactive.Include);
            if (!flow.TryMagicMatch()) return "Magic Match not possible right now (state " + flow.State + ")";
            return StepAndCapture(capturePrefix, times, crop, 2.6f);
        }

        /// <summary>Uses Shuffle on the running level (rules only) and captures it at <paramref name="times"/>.</summary>
        public static string PlayShuffle(string capturePrefix, float[] times, RectInt crop = default)
        {
            var flow = Object.FindFirstObjectByType<GameFlowController>(FindObjectsInactive.Include);
            bool done = false;
            if (!flow.TryShuffle(ok => done = true)) return "Shuffle not possible right now (state " + flow.State + ")";
            // the re-deal is searched on a worker thread: give it a moment, stepping the charge-up meanwhile
            var log = StepAndCapture(capturePrefix, times, crop, 2.2f);
            return log + "\ndone=" + done;
        }

        private static string StepAndCapture(string capturePrefix, float[] times, RectInt crop, float minEnd)
        {
            float t = 0f; const float dt = 1f / 60f;
            int shot = 0; var order = (times ?? new float[0]).OrderBy(x => x).ToArray();
            float end = Mathf.Max(minEnd, order.Length > 0 ? order[order.Length - 1] + 0.05f : 0f);
            var log = new List<string>();
            while (t < end)
            {
                Step(dt);
                System.Threading.Thread.Sleep(2); // lets a background planner (shuffle) finish when the search is instant
                t += dt;
                while (shot < order.Length && t >= order[shot] - 1e-4f)
                {
                    var path = capturePrefix + "_" + Mathf.RoundToInt(order[shot] * 100f).ToString("000") + ".png";
                    PotionPalsPhaseRewardPreview.Capture(path, crop);
                    log.Add(path);
                    shot++;
                }
            }
            return string.Join("\n", log);
        }

        public static int LiveParticles()
        {
            int n = 0;
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None)) n += ps.particleCount;
            return n;
        }
    }
}
