using System.Collections;
using System.Linq;
using DG.Tweening;
using NUnit.Framework;
using PotionPals.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PotionPals.Tests
{
    /// <summary>Phase 1 runtime UI: Home entrance in the real scene, popup open/close, progress bar, idle motion cleanup.</summary>
    public class Phase1UITests
    {
        [UnityTest]
        public IEnumerator HomeScreen_EntranceCompletes_WithoutErrors()
        {
            SceneManager.LoadScene("SCN_Main");
            yield return null;
            var ctrl = Object.FindFirstObjectByType<HomeScreenController>();
            Assert.NotNull(ctrl);
            yield return new WaitForSeconds(2.2f);
            Assert.AreEqual(1f, ctrl.GetComponent<CanvasGroup>().alpha, 0.01f, "screen faded in");
            var play = ctrl.transform.Find("PlayButton");
            Assert.That(play.localScale.x, Is.InRange(0.95f, 1.06f), "PLAY popped in and is breathing");
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator SettingsPopup_OpensAndCloses()
        {
            SceneManager.LoadScene("SCN_Main");
            yield return new WaitForSeconds(1.5f);
            var popup = Resources.FindObjectsOfTypeAll<UIPopup>().First(p => p.gameObject.scene.IsValid() && p.name == "Popup_Settings");
            Assert.IsFalse(popup.gameObject.activeSelf);
            var settings = Object.FindFirstObjectByType<HomeScreenController>().transform.Find("SettingsButton").GetComponent<Button>();
            settings.onClick.Invoke();
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(popup.IsOpen && popup.gameObject.activeSelf);
            popup.Hide();
            yield return new WaitForSeconds(0.4f);
            Assert.IsFalse(popup.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator ProgressBar_ClipsFill_AndHidesAtZero()
        {
            var root = new GameObject("Bar", typeof(RectTransform));
            var fill = new GameObject("Fill", typeof(RectTransform));
            fill.transform.SetParent(root.transform, false);
            root.SetActive(false);
            var bar = root.AddComponent<UIProgressBar>();
            var f = typeof(UIProgressBar).GetField("fill", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            f.SetValue(bar, fill.GetComponent<RectTransform>());
            root.SetActive(true);
            bar.SetValue(0.75f, 0.1f);
            yield return new WaitForSeconds(0.25f);
            Assert.AreEqual(0.75f, ((RectTransform)fill.transform).anchorMax.x, 0.001f);
            bar.SetValue(0f);
            Assert.IsFalse(fill.activeSelf);
            Object.Destroy(root);
        }

        [UnityTest]
        public IEnumerator IdleMotion_RestoresTransform_OnDisable()
        {
            var go = new GameObject("Idle", typeof(RectTransform));
            go.SetActive(false);
            go.AddComponent<UIIdleMotion>(); // default: Bob
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = new Vector2(5, 5);
            go.SetActive(true);
            yield return new WaitForSeconds(0.6f);
            go.SetActive(false);
            Assert.AreEqual(new Vector2(5, 5), rt.anchoredPosition);
            Assert.AreEqual(0, DOTween.TweensByTarget(rt)?.Count ?? 0, "no tween left on the target");
            Object.Destroy(go);
        }
    }
}
