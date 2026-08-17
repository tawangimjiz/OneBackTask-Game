using System.Collections;
using NUnit.Framework;
using OneBack.Presentation;
using UnityEngine;
using UnityEngine.TestTools;

namespace OneBack.Tests
{
    /// <summary>
    /// Spec 8.2's card rule is only real if it is re-applied when the canvas changes size, and
    /// that half cannot be tested in EditMode: OnEnable and OnRectTransformDimensionsChange are
    /// not delivered to a plain MonoBehaviour outside play mode.
    ///
    /// These tests are also the record of a wrong assumption. The first version of
    /// ResponsiveCardLayout sat on the card, on the strength of UIBehaviour's comment that
    /// OnRectTransformDimensionsChange fires when "this RectTransform OR PARENT RectTransform has
    /// changed dimensions". It does not fire for a child anchored at a POINT: that child's rect
    /// does not depend on its parent's, so resizing the canvas left the card at 540 units on a
    /// 1095-unit-wide screen. The component moved onto the screen panel, which does stretch, and
    /// WhatTheCallbackDoesAndDoesNotReach below keeps the reason visible.
    /// </summary>
    public sealed class ResponsiveCardLayoutTests
    {
        private GameObject _canvasGo;

        [TearDown]
        public void Cleanup()
        {
            if (_canvasGo != null) Object.Destroy(_canvasGo);
        }

        /// <summary>
        /// Canvas -> full-stretch panel (carrying the rule) -> point-anchored card. The same
        /// shape BuildMainGameScene produces.
        ///
        /// A WORLD SPACE canvas, deliberately: a ScreenSpace-Overlay canvas drives its own
        /// RectTransform from the player window, so a test could not choose the sizes the spec
        /// table is stated at. ResponsiveCardLayout reads rootCanvas.rect either way.
        /// </summary>
        private ResponsiveCardLayout Build(Vector2 canvasSize, bool screenActive,
                                           out RectTransform card)
        {
            _canvasGo = new GameObject("Canvas", typeof(Canvas));
            var canvas = _canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            ((RectTransform)_canvasGo.transform).sizeDelta = canvasSize;

            var screenGo = new GameObject("Screen", typeof(RectTransform));
            screenGo.SetActive(screenActive);
            screenGo.transform.SetParent(_canvasGo.transform, false);
            var screenRt = (RectTransform)screenGo.transform;
            screenRt.anchorMin = Vector2.zero;
            screenRt.anchorMax = Vector2.one;
            screenRt.offsetMin = Vector2.zero;
            screenRt.offsetMax = Vector2.zero;

            var cardGo = new GameObject("CardImage", typeof(RectTransform));
            cardGo.transform.SetParent(screenGo.transform, false);
            card = (RectTransform)cardGo.transform;
            card.anchorMin = card.anchorMax = new Vector2(0.5f, LayoutMath.CardAnchorY);
            card.sizeDelta = new Vector2(1f, 1f);   // wrong on purpose: a pass means work happened

            var rule = screenGo.AddComponent<ResponsiveCardLayout>();
            rule.Cards = new[] { card };
            return rule;
        }

        [UnityTest]
        public IEnumerator TheCardTakesItsSizeFromTheCanvasWhenItsScreenIsShown()
        {
            var rule = Build(new Vector2(1200f, 1600f), screenActive: false, out var card);

            rule.gameObject.SetActive(true);   // this is what ScreenRefs.Show() does
            yield return null;

            var expected = LayoutMath.CardSize(new Vector2(1200f, 1600f));

            Assert.That(card.sizeDelta.x, Is.EqualTo(expected.x).Within(0.01f),
                "OnEnable did not size the card. Five of the six screens are saved inactive, so " +
                "this is the path every screen change takes.");
            Assert.That(card.sizeDelta.y, Is.EqualTo(expected.y).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator TheCardFollowsTheCanvasWhenTheScreenChangesSize()
        {
            var rule = Build(new Vector2(1200f, 1600f), screenActive: true, out var card);
            yield return null;

            // A 16:10 tablet in portrait, in canvas units. The rule says 492.75 x 739.125 here;
            // the plan's fixed 540 would have stayed 540, i.e. 49.3% of the shorter axis.
            var resized = new Vector2(1095f, 1753f);
            ((RectTransform)_canvasGo.transform).sizeDelta = resized;
            yield return null;

            var expected = LayoutMath.CardSize(resized);

            Assert.That(card.sizeDelta.x, Is.EqualTo(expected.x).Within(0.01f),
                $"card stayed at {card.sizeDelta.x} after the canvas became " +
                $"{resized.x}x{resized.y}; spec 8.2 says {expected.x}. A browser tab is resized " +
                "and rotated freely, so this is not a hypothetical path.");
            Assert.That(card.sizeDelta.y, Is.EqualTo(expected.y).Within(0.01f));

            Assert.That(card.sizeDelta.x / Mathf.Min(resized.x, resized.y),
                Is.EqualTo(0.45f).Within(0.0005f));
        }

        /// <summary>
        /// Where the resize callback does and does not reach, measured with nothing else in the
        /// hierarchy that could do the work.
        ///
        /// A card hanging DIRECTLY off the canvas root, anchored at a point, is never told the
        /// canvas resized - that is the arrangement that failed the first PlayMode run of this
        /// file. It is not a hypothetical: it is what "put the sizer on the card" degenerates to
        /// the moment a card is used outside a screen panel.
        /// </summary>
        [UnityTest]
        public IEnumerator ACardHangingOffTheCanvasRootIsNeverToldTheCanvasResized()
        {
            _canvasGo = new GameObject("Canvas", typeof(Canvas));
            _canvasGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            ((RectTransform)_canvasGo.transform).sizeDelta = new Vector2(1200f, 1600f);

            var cardGo = new GameObject("CardImage", typeof(RectTransform),
                                        typeof(ResponsiveCardLayout));
            cardGo.transform.SetParent(_canvasGo.transform, false);
            var card = (RectTransform)cardGo.transform;
            card.anchorMin = card.anchorMax = new Vector2(0.5f, LayoutMath.CardAnchorY);

            var rule = cardGo.GetComponent<ResponsiveCardLayout>();
            rule.Cards = new[] { card };
            yield return null;

            var before = card.sizeDelta;
            Assert.That(before.x, Is.EqualTo(540f).Within(0.01f), "OnEnable did not run.");

            ((RectTransform)_canvasGo.transform).sizeDelta = new Vector2(1095f, 1753f);
            yield return null;

            Assert.That(card.sizeDelta.x, Is.EqualTo(before.x).Within(0.01f),
                "A point-anchored child of the CANVAS ROOT now does receive the resize callback. " +
                "Unity's notification behaviour changed; re-read ResponsiveCardLayout's class " +
                "comment, because the reason it lives on the screen panel just moved.");
        }

        /// <summary>
        /// The same card one level deeper - under a panel that DOES stretch and DOES get the
        /// callback - and it still hears nothing. So the callback is not "parent changed, tell
        /// the children": it reaches a RectTransform only when that RectTransform's OWN rect
        /// changed, which for a point-anchored card is never.
        ///
        /// This is the test that settles where the component has to live.
        /// </summary>
        [UnityTest]
        public IEnumerator ACardUnderAStretchedPanelIsStillNotToldWhenTheScreenResizes()
        {
            Build(new Vector2(1200f, 1600f), screenActive: true, out var card);

            // Destroy the panel's rule - not merely disable it. A DISABLED ResponsiveCardLayout
            // still receives OnRectTransformDimensionsChange and still does the work, which is
            // what made an earlier version of this test report the opposite answer.
            Object.DestroyImmediate(card.parent.GetComponent<ResponsiveCardLayout>());

            var onTheCard = card.gameObject.AddComponent<ResponsiveCardLayout>();
            onTheCard.Cards = new[] { card };
            yield return null;

            var before = card.sizeDelta;
            Assert.That(before.x, Is.EqualTo(540f).Within(0.01f), "OnEnable did not run.");

            ((RectTransform)_canvasGo.transform).sizeDelta = new Vector2(1095f, 1753f);
            yield return null;

            Assert.That(card.sizeDelta.x, Is.EqualTo(before.x).Within(0.01f),
                "A point-anchored card under a stretched panel now DOES get the resize callback. " +
                "If that is real, the rule could live on the card again - but check " +
                "ACardHangingOffTheCanvasRootIsNeverToldTheCanvasResized before moving it.");
        }

        /// <summary>
        /// Recorded because it cost a confusing red run: setting enabled = false does NOT stop
        /// OnRectTransformDimensionsChange being delivered. Anyone who disables this component
        /// expecting the card to freeze - to pin a size for a screenshot, say - gets a card that
        /// keeps resizing.
        /// </summary>
        [UnityTest]
        public IEnumerator ADisabledRuleStillRespondsToAResize()
        {
            var rule = Build(new Vector2(1200f, 1600f), screenActive: true, out var card);
            yield return null;

            rule.enabled = false;
            ((RectTransform)_canvasGo.transform).sizeDelta = new Vector2(1095f, 1753f);
            yield return null;

            Assert.That(card.sizeDelta.x, Is.EqualTo(492.75f).Within(0.01f),
                "A disabled ResponsiveCardLayout no longer reacts. That is arguably the sane " +
                "behaviour, but it is not what this Unity version did when the note was written.");
        }

        [UnityTest]
        public IEnumerator TheInstructionsExampleFractionIsHonouredToo()
        {
            var rule = Build(new Vector2(1200f, 1600f), screenActive: true, out var card);
            rule.ShorterAxisFraction = LayoutMath.ExampleCardShorterAxisFraction;
            yield return null;

            var expected = LayoutMath.CardSize(new Vector2(1200f, 1600f),
                                               LayoutMath.ExampleCardShorterAxisFraction);

            Assert.That(card.sizeDelta.x, Is.EqualTo(expected.x).Within(0.01f));
            Assert.That(card.sizeDelta.y, Is.EqualTo(expected.y).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator ARuleWithNoCanvasAboveItDoesNotThrow()
        {
            // Task 12 may well instantiate a card outside a canvas in a test of its own. A layout
            // helper that throws in OnEnable takes the whole scene down with it.
            var orphan = new GameObject("Orphan", typeof(RectTransform),
                                        typeof(ResponsiveCardLayout));
            yield return null;

            Assert.DoesNotThrow(() => orphan.GetComponent<ResponsiveCardLayout>().Apply());
            Object.Destroy(orphan);
        }
    }
}
