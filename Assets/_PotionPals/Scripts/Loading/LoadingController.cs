using System;
using System.Collections;
using PotionPals.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionPals.Loading
{
    /// <summary>
    /// Real boot sequence for SCN_Loading: services → player progress → settings → startup route → async load of
    /// SCN_Main (activation held until ready) → transition → activate. Progress reflects these steps only (no timers).
    /// One load operation at a time; failures show the ErrorPanel with a safe Retry.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LoadingController : MonoBehaviour
    {
        public enum Phase { Idle, Services, Progress, Settings, Route, LoadingScene, Activating, Failed, Done }

        [SerializeField] private string targetScene = "SCN_Main";
        [SerializeField] private bool autoStart = true;
        [Tooltip("Log a warning when loading fails. Tests that provoke a failure on purpose turn this off.")]
        [SerializeField] private bool logFailures = true;
        [SerializeField] private LoadingScreenView view;
        [SerializeField] private LoadingAudio loadingAudio;
        [Tooltip("Displayed progress catch-up speed (fraction per second). Never decreases.")]
        [SerializeField] private float displaySpeed = 1.8f;
        [Tooltip("Seconds without any loading progress before the load is reported as failed.")]
        [SerializeField] private float stallTimeout = 20f;

        public Phase CurrentPhase { get; private set; } = Phase.Idle;
        public float RealProgress { get; private set; }
        public float DisplayedProgress { get; private set; }
        public string LastError { get; private set; }
        public StartupRoute Route { get; private set; } = StartupRoute.Home;
        public event Action<float> ProgressChanged;
        public event Action<string> Failed;

        private AsyncOperation _op;
        private Coroutine _run;

        private void Start()
        {
            if (view != null) view.RetryRequested += Retry;
            if (autoStart) Begin();
        }

        private void OnDestroy()
        {
            if (view != null) view.RetryRequested -= Retry;
        }

        /// <summary>Starts loading (ignored while a run is in progress or the scene operation is still alive).</summary>
        public void Begin(string sceneOverride = null)
        {
            if (_run != null || (_op != null && !_op.isDone)) return;
            if (!string.IsNullOrEmpty(sceneOverride)) targetScene = sceneOverride;
            LastError = null;
            _run = StartCoroutine(Run());
        }

        public void Retry()
        {
            if (CurrentPhase != Phase.Failed) return;
            view?.HideError();
            RealProgress = 0f; // displayed progress keeps its value (never goes backwards on screen)
            Begin();
        }

        private void Update()
        {
            float next = Mathf.MoveTowards(DisplayedProgress, RealProgress, displaySpeed * Time.unscaledDeltaTime);
            if (next > DisplayedProgress)
            {
                DisplayedProgress = next;
                view?.SetProgress(DisplayedProgress);
                ProgressChanged?.Invoke(DisplayedProgress);
            }
        }

        private void Report(Phase phase, float progress, string status)
        {
            CurrentPhase = phase;
            RealProgress = Mathf.Max(RealProgress, progress);
            if (status != null) view?.SetStatus(status);
        }

        private IEnumerator Run()
        {
            // 1. essential services (GameBootstrap on this object already set frame rate + DOTween in Awake)
            Report(Phase.Services, 0.05f, "Waking up the magic...");
            yield return null;

            // 2. local player progress (single save system)
            var progress = PlayerProgressService.Load();
            Report(Phase.Progress, 0.10f, "Gathering ingredients...");

            // 3. settings → audio respects Music / Sound immediately
            loadingAudio?.ApplySettings();
            Report(Phase.Settings, 0.14f, null);

            // 4. startup route (FTUE contract)
            Route = StartupRouter.Resolve(progress);
            Report(Phase.Route, 0.18f, "Brewing a little magic...");

            // 5. async scene load, activation held
            if (!Application.CanStreamedLevelBeLoaded(targetScene))
            {
                Fail("Scene '" + targetScene + "' is not in the build scene list.");
                yield break;
            }
            try { _op = SceneManager.LoadSceneAsync(targetScene, LoadSceneMode.Single); }
            catch (Exception e) { Fail("Could not start loading '" + targetScene + "': " + e.Message); yield break; }
            if (_op == null) { Fail("LoadSceneAsync returned null for '" + targetScene + "'."); yield break; }
            _op.allowSceneActivation = false;

            float lastProgress = -1f, lastChange = Time.unscaledTime;
            // with activation held, progress stops at 0.9 — that IS "ready": never wait for isDone here (no deadlock)
            while (_op.progress < 0.9f)
            {
                if (_op.progress > lastProgress) { lastProgress = _op.progress; lastChange = Time.unscaledTime; }
                else if (Time.unscaledTime - lastChange > stallTimeout) { Fail("Loading stalled at " + Mathf.RoundToInt(_op.progress * 100f) + "%."); yield break; }
                Report(Phase.LoadingScene, Mathf.Lerp(0.18f, 0.96f, _op.progress / 0.9f), null);
                yield return null;
            }

            // 6. complete: let the bar reach 100 % (bounded by displaySpeed, < 0.5 s)
            Report(Phase.Activating, 1f, "Ready!");
            while (DisplayedProgress < 0.999f) yield return null;

            // 7. transition, then 8. activate SCN_Main with the route handed over as plain data
            StartupContext.Set(Route);
            loadingAudio?.PlayTransition();
            if (view != null) yield return view.PlayExit();
            CurrentPhase = Phase.Done;
            _run = null;
            _op.allowSceneActivation = true;
        }

        private void Fail(string message)
        {
            LastError = message;
            CurrentPhase = Phase.Failed;
            _run = null;
            if (logFailures) Debug.LogWarning("[PotionPals] Loading failed: " + message);
            view?.ShowError("The magic fizzled out. Please try again.");
            Failed?.Invoke(message);
        }
    }
}
