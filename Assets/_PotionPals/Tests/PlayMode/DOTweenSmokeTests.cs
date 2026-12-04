using System.Collections;
using DG.Tweening;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.UI;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PotionPals.Tests
{
    /// <summary>
    /// Smoke tests for DOTween Free (no Pro API) on the UI types the game relies on,
    /// plus tween cleanup on destroy / disable, and the bootstrap + safe area components.
    /// </summary>
    public class DOTweenSmokeTests
    {
        private GameObject _canvasGo;

        [SetUp]
        public void SetUp()
        {
            DOTween.Init(false, true, LogBehaviour.ErrorsOnly);
            _canvasGo = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas));
            _canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        }

        [TearDown]
        public void TearDown()
        {
            DOTween.KillAll();
            if (_canvasGo != null) Object.Destroy(_canvasGo);
        }

        private GameObject UiChild(string name, params System.Type[] comps)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_canvasGo.transform, false);
            foreach (var c in comps) go.AddComponent(c);
            return go;
        }

        [UnityTest]
        public IEnumerator RectTransform_DOAnchorPos_ReachesTarget()
        {
            var rt = (RectTransform)UiChild("Rect").transform;
            rt.DOAnchorPos(new Vector2(100f, 50f), 0.1f).SetEase(Ease.OutBack);
            yield return new WaitForSeconds(0.25f);
            Assert.That(Vector2.Distance(rt.anchoredPosition, new Vector2(100f, 50f)), Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator CanvasGroup_DOFade_ReachesTarget()
        {
            var cg = UiChild("Group", typeof(CanvasGroup)).GetComponent<CanvasGroup>();
            cg.alpha = 1f;
            cg.DOFade(0f, 0.1f);
            yield return new WaitForSeconds(0.25f);
            Assert.That(cg.alpha, Is.EqualTo(0f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator Image_DOColor_And_DOFade_ReachTarget()
        {
            var img = UiChild("Image", typeof(Image)).GetComponent<Image>();
            img.color = Color.white;
            DOTween.Sequence()
                   .Append(img.DOColor(Color.red, 0.05f))
                   .Append(img.DOFade(0.5f, 0.05f));
            yield return new WaitForSeconds(0.25f);
            Assert.That(img.color.r, Is.EqualTo(1f).Within(0.001f));
            Assert.That(img.color.g, Is.EqualTo(0f).Within(0.001f));
            Assert.That(img.color.a, Is.EqualTo(0.5f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator SetLink_KillsTween_WhenTargetDestroyed()
        {
            var go = UiChild("Destroyed");
            var tween = go.transform.DOScale(2f, 5f).SetLink(go);
            yield return null;
            Object.Destroy(go);
            yield return null;
            yield return null;
            Assert.IsFalse(tween.IsActive(), "Linked tween should be killed when its GameObject is destroyed.");
        }

        [UnityTest]
        public IEnumerator SetLink_KillOnDisable_KillsTween()
        {
            var go = UiChild("Disabled");
            var tween = go.transform.DOScale(2f, 5f).SetLink(go, LinkBehaviour.KillOnDisable);
            yield return null;
            go.SetActive(false);
            yield return null;
            yield return null;
            Assert.IsFalse(tween.IsActive(), "Tween linked with KillOnDisable should die when the object is disabled.");
        }

        [UnityTest]
        public IEnumerator DOKill_OnTarget_KillsAllItsTweens()
        {
            var t = UiChild("Kill").transform;
            var a = t.DOScale(2f, 5f);
            var b = t.DOLocalMoveX(10f, 5f);
            yield return null;
            int killed = t.DOKill();
            Assert.AreEqual(2, killed);
            Assert.IsFalse(a.IsActive());
            Assert.IsFalse(b.IsActive());
        }

        [UnityTest]
        public IEnumerator GameBootstrap_SetsTargetFrameRate60()
        {
            var previous = Application.targetFrameRate;
            Application.targetFrameRate = -1;
            var go = new GameObject("Bootstrap", typeof(GameBootstrap));
            yield return null;
            Assert.AreEqual(GameBootstrap.TargetFrameRate, Application.targetFrameRate);
            Object.Destroy(go);
            Application.targetFrameRate = previous;
        }

        [UnityTest]
        public IEnumerator SafeAreaFitter_AnchorsWithinScreen()
        {
            var go = UiChild("SafeArea", typeof(SafeAreaFitter));
            yield return null;
            var rt = (RectTransform)go.transform;
            Assert.That(rt.anchorMin.x, Is.InRange(0f, 1f));
            Assert.That(rt.anchorMin.y, Is.InRange(0f, 1f));
            Assert.That(rt.anchorMax.x, Is.InRange(rt.anchorMin.x, 1f));
            Assert.That(rt.anchorMax.y, Is.InRange(rt.anchorMin.y, 1f));
            Assert.AreEqual(Vector2.zero, rt.offsetMin);
            Assert.AreEqual(Vector2.zero, rt.offsetMax);
        }
    }
}
