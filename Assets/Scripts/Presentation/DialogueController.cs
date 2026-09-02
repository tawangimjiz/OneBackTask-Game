using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.Presentation
{
    /// <summary>
    /// Drives the VN-style dialogue box: shows a line, gates advancement on a tap. Bound to raw
    /// scene references the same way CardView is bound, rather than being a MonoBehaviour itself.
    /// </summary>
    public sealed class DialogueController
    {
        private GameObject _box;
        private TMP_Text _nameText;
        private Image _portraitImage;
        private TMP_Text _bodyText;
        private Button _advanceButton;
        private Image _advanceButtonImage;
        private GameObject _advanceIndicator;
        private RectTransform _advanceIndicatorRect;
        private Vector2 _advanceIndicatorRestPosition;
        private MascotPortraits _portraits;
        private CanvasGroup _boxCanvasGroup;

        private bool _advanceReady;
        private bool _advanceRequested;

        // Idle bob while waiting for a tap, and the tap's own "land" animation - both real-time
        // (Time.unscaledDeltaTime), not scaled by any caller's TimeScale: this is a fixed, small
        // amount of screen-space motion with no clinical timing meaning, unlike HideAnimated (which
        // fixes a real answer-buttons-covered defect) or ShowAndHoldMs (which stands in for a real
        // trial phase duration). PlayMode tests that simulate taps already tolerate real time
        // elsewhere in this class; this adds well under a second across a whole run.
        private const float BobAmplitude = 8f;
        private const float BobPeriodSeconds = 1.2f;
        private const float SettleDurationSeconds = 0.12f;

        public void Bind(GameObject box, TMP_Text nameText, Image portraitImage, TMP_Text bodyText,
                          Button advanceButton, GameObject advanceIndicator, MascotPortraits portraits)
        {
            _box = box ?? throw new ArgumentNullException(nameof(box));
            _nameText = nameText ?? throw new ArgumentNullException(nameof(nameText));
            _portraitImage = portraitImage ?? throw new ArgumentNullException(nameof(portraitImage));
            _bodyText = bodyText ?? throw new ArgumentNullException(nameof(bodyText));
            _advanceButton = advanceButton ?? throw new ArgumentNullException(nameof(advanceButton));
            _advanceIndicator = advanceIndicator ?? throw new ArgumentNullException(nameof(advanceIndicator));
            _portraits = portraits ?? throw new ArgumentNullException(nameof(portraits));

            _advanceButton.onClick.AddListener(RequestAdvance);
            _advanceButtonImage = _advanceButton.GetComponent<Image>();
            _advanceIndicatorRect = _advanceIndicator.GetComponent<RectTransform>();
            _advanceIndicatorRestPosition = _advanceIndicatorRect != null
                ? _advanceIndicatorRect.anchoredPosition
                : Vector2.zero;
            _advanceIndicator.SetActive(false);
            _box.SetActive(false);

            // Added at runtime rather than required in the scene: HideAnimated() needs somewhere
            // to fade, and a CanvasGroup is the standard way to fade a whole hierarchy (background,
            // name-plate, portrait, body text) as one unit without touching each Graphic's color.
            _boxCanvasGroup = _box.GetComponent<CanvasGroup>();
            if (_boxCanvasGroup == null) _boxCanvasGroup = _box.AddComponent<CanvasGroup>();

            // The advance button covers the whole dialogue box, which sits over the same screen
            // region as the real Yes/No response panel during a trial's prompt phase. Its raycast
            // must stay off outside WaitForAdvance() so it never intercepts taps meant for the real
            // answer buttons underneath it.
            SetAdvanceButtonRaycasting(false);
        }

        public void Show(DialogueLine line)
        {
            _box.SetActive(true);

            // Not just HideAnimated's own concern: SessionController force-StopCoroutines the
            // Practice narration the instant the real trial finishes (Task 8/15), which can land
            // mid-fade and abandon the CanvasGroup at a partial alpha with no cleanup. Every Show()
            // is "the box is presenting new information now," so it always resets to fully opaque
            // rather than trusting whatever alpha a previous, possibly-interrupted fade left behind.
            _boxCanvasGroup.alpha = 1f;

            _nameText.text = line.Speaker;
            _bodyText.text = line.Text;
            _portraitImage.sprite = _portraits.Get(line.PortraitKey);
        }

        public void Hide() => _box.SetActive(false);

        /// <summary>
        /// Fades the box out over <paramref name="milliseconds"/> (scaled by
        /// <paramref name="timeScale"/>, matching <see cref="ShowAndHoldMs"/>) before deactivating
        /// it - used where something else (the real Yes/No buttons) is about to occupy the same
        /// screen region and should read as a deliberate handoff, not an instant swap. Restores
        /// alpha to 1 before returning so the next <see cref="Show"/> is fully opaque immediately;
        /// callers never see the box mid-fade on its next appearance.
        /// </summary>
        public IEnumerator HideAnimated(int milliseconds, float timeScale)
        {
            float duration = milliseconds / 1000f * timeScale;
            if (duration > 0f)
            {
                float elapsed = 0f;
                while (elapsed < duration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    _boxCanvasGroup.alpha = 1f - Mathf.Clamp01(elapsed / duration);
                    yield return null;
                }
            }

            _box.SetActive(false);
            _boxCanvasGroup.alpha = 1f;
        }

        private void RequestAdvance()
        {
            if (_advanceReady) _advanceRequested = true;
        }

        public IEnumerator WaitForAdvance()
        {
            _advanceRequested = false;
            _advanceReady = true;
            _advanceIndicator.SetActive(true);
            SetAdvanceButtonRaycasting(true);

            float elapsed = 0f;
            while (!_advanceRequested)
            {
                elapsed += Time.unscaledDeltaTime;
                SetIndicatorOffset(Mathf.Sin(elapsed * (2f * Mathf.PI / BobPeriodSeconds)) * BobAmplitude);
                yield return null;
            }

            // The tap lands the indicator at the BOTTOM of its bob range rather than cutting it off
            // wherever it happened to be mid-bob - a confirmed tap should read as a deliberate
            // "pressed down," not an arbitrary freeze-frame.
            yield return SettleIndicatorDown();

            _advanceReady = false;
            _advanceIndicator.SetActive(false);
            SetAdvanceButtonRaycasting(false);
            SetIndicatorOffset(0f);
        }

        private IEnumerator SettleIndicatorDown()
        {
            if (_advanceIndicatorRect == null) yield break;

            float start = _advanceIndicatorRect.anchoredPosition.y - _advanceIndicatorRestPosition.y;
            float elapsed = 0f;
            while (elapsed < SettleDurationSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / SettleDurationSeconds);
                SetIndicatorOffset(Mathf.Lerp(start, -BobAmplitude, t));
                yield return null;
            }

            SetIndicatorOffset(-BobAmplitude);
        }

        private void SetIndicatorOffset(float yOffset)
        {
            if (_advanceIndicatorRect == null) return;
            _advanceIndicatorRect.anchoredPosition =
                _advanceIndicatorRestPosition + new Vector2(0f, yOffset);
        }

        private void SetAdvanceButtonRaycasting(bool enabled)
        {
            if (_advanceButtonImage != null) _advanceButtonImage.raycastTarget = enabled;
        }

        public IEnumerator ShowAndWaitForAdvance(DialogueLine line)
        {
            Show(line);
            yield return WaitForAdvance();
        }

        public IEnumerator ShowAndHoldMs(DialogueLine line, int milliseconds, float timeScale)
        {
            Show(line);
            yield return new WaitForSecondsRealtime(milliseconds / 1000f * timeScale);
        }
    }
}
