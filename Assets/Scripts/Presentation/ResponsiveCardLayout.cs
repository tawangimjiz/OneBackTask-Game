using UnityEngine;
using UnityEngine.EventSystems;

namespace OneBack.Presentation
{
    /// <summary>
    /// Applies spec 8.2's card rule - "45% of the shorter screen axis" - to a set of card
    /// RectTransforms, and re-applies it whenever the canvas changes size.
    ///
    /// WHY NOT AspectRatioFitter, which the plan reached for: FitInParent DRIVES anchorMin,
    /// anchorMax, anchoredPosition and both sizeDelta axes (ugui AspectRatioFitter.cs, the
    /// AspectMode.FitInParent branch), overwriting whatever the builder set and stretching the
    /// card to fill its parent - on a full-screen TrialScreen that is the entire screen height,
    /// on top of the prompt, the feedback and both buttons. The other modes derive one axis from
    /// the other axis of the CARD's own rect, which cannot express a rule about the SCREEN.
    ///
    /// WHY THIS COMPONENT DOES NOT SIT ON THE CARD. It has to sit on a RectTransform that
    /// stretches with the canvas - a screen panel. The first version of this class lived on the
    /// card itself and was wrong. UIBehaviour's comment says OnRectTransformDimensionsChange
    /// fires when "this RectTransform OR PARENT RectTransform has changed dimensions"; measured,
    /// it reaches a RectTransform only when THAT rect's own dimensions changed. A card is
    /// anchored at a POINT (anchorMin == anchorMax), so its rect never depends on its parent's
    /// and it is never told - neither hanging off the canvas root nor nested under a panel that
    /// was itself told. Two tests in ResponsiveCardLayoutTests hold that down; the first version
    /// of this class failed with "card stayed at 540 after the canvas became 1095x1753". ugui's
    /// own AspectRatioFitter dodges the same trap by giving ITSELF stretch anchors before it
    /// relies on the callback.
    ///
    /// OnEnable covers the other half: five of the six screens are saved INACTIVE and receive no
    /// callbacks at all while hidden, so a screen shown after a rotation would otherwise open at
    /// a stale size.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class ResponsiveCardLayout : UIBehaviour
    {
        [Tooltip("Cards to size. They may be anchored anywhere; only their sizeDelta is touched.")]
        [SerializeField] private RectTransform[] _cards = new RectTransform[0];

        [Tooltip("Fraction of the shorter canvas axis each card's WIDTH takes. Spec 8.2 = 0.45.")]
        [SerializeField] private float _shorterAxisFraction = LayoutMath.CardShorterAxisFraction;

        public RectTransform[] Cards
        {
            get => _cards;
            set { _cards = value ?? new RectTransform[0]; Apply(); }
        }

        public float ShorterAxisFraction
        {
            get => _shorterAxisFraction;
            set { _shorterAxisFraction = value; Apply(); }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            Apply();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            Apply();
        }

        /// <summary>
        /// Public so the scene builder can size cards once at build time: an edit-mode
        /// MonoBehaviour gets neither OnEnable nor a running frame.
        /// </summary>
        public void Apply()
        {
            var canvasSize = CanvasSize();
            if (canvasSize.x <= 0f || canvasSize.y <= 0f) return;

            var size = LayoutMath.CardSize(canvasSize, _shorterAxisFraction);

            foreach (var card in _cards)
                if (card != null) card.sizeDelta = size;
        }

        /// <summary>
        /// The size of the ROOT canvas in canvas units. Spec 8.2 says "shorter SCREEN axis", and
        /// after CanvasScaler that is the root canvas rect - not this object's parent, which may
        /// be any panel.
        /// </summary>
        public Vector2 CanvasSize()
        {
            var canvas = GetComponentInParent<Canvas>(true);
            if (canvas == null) return Vector2.zero;

            var root = canvas.rootCanvas != null ? canvas.rootCanvas : canvas;
            var rt = root.transform as RectTransform;
            return rt == null ? Vector2.zero : rt.rect.size;
        }
    }
}
