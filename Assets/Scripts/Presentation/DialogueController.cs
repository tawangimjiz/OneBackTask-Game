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
        private RectTransform _boxRect;
        private Vector2 _boxRestPosition;

        /// <summary>How far below its resting position ShowAnimated's entrance starts from.</summary>
        private const float EntranceSlideDistance = 40f;

        private bool _advanceReady;
        private bool _advanceRequested;

        /// <summary>
        /// One-shot cut for whatever line is on screen right now - set by <see cref="SkipCurrentLine"/>,
        /// consumed by the first of <see cref="TypeBody"/>/<see cref="WaitForAdvance"/>/
        /// <see cref="ShowAnimated"/> that is actually running, then cleared so the NEXT line (e.g.
        /// SessionController's C-03 heads-up after a confirmed skip) still needs its own real tap.
        /// Exists so a patient who confirms "skip" mid-line does not also have to tap through
        /// whatever Dobby happened to be saying at that moment first.
        /// </summary>
        private bool _skipCurrentLine;

        public void SkipCurrentLine() => _skipCurrentLine = true;

        // Idle bob while waiting for a tap, and the tap's own "land" animation - both real-time
        // (Time.unscaledDeltaTime), not scaled by any caller's TimeScale: this is a fixed, small
        // amount of screen-space motion with no clinical timing meaning, unlike HideAnimated (which
        // fixes a real answer-buttons-covered defect) or ShowAndHoldMs (which stands in for a real
        // trial phase duration). PlayMode tests that simulate taps already tolerate real time
        // elsewhere in this class; this adds well under a second across a whole run.
        private const float BobAmplitude = 8f;
        private const float BobPeriodSeconds = 1.2f;
        private const float SettleDurationSeconds = 0.12f;

        /// <summary>
        /// Typewriter interval between each revealed character, scaled by a caller's timeScale like
        /// every other dialogue-box transition duration (ShowAnimated/HideAnimated/ShowAndHoldMs) -
        /// not real-time-fixed like the idle bob, since a whole line's typing time needs to be
        /// compressible the same way those already are.
        /// </summary>
        private const int TypewriterCharIntervalMs = 25;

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

            _boxRect = _box.GetComponent<RectTransform>();
            _boxRestPosition = _boxRect != null ? _boxRect.anchoredPosition : Vector2.zero;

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
        /// Show(), but eases in over <paramref name="milliseconds"/> (scaled by
        /// <paramref name="timeScale"/>, matching <see cref="ShowAndHoldMs"/>) instead of the box
        /// simply popping onto screen fully formed - a fade-in-and-rise entrance, the visual mirror
        /// of <see cref="HideAnimated"/>'s fade-and-drop exit. Meant for the box's very first
        /// appearance in a session (Dobby's greeting), not every line - most beats want the instant
        /// Show() so the tutorial's own pacing isn't slowed by a one-time flourish repeating.
        /// </summary>
        public IEnumerator ShowAnimated(DialogueLine line, int milliseconds, float timeScale)
        {
            Show(line);

            float duration = milliseconds / 1000f * timeScale;
            if (duration <= 0f) yield break;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                if (_skipCurrentLine) break;
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                _boxCanvasGroup.alpha = t;
                if (_boxRect != null)
                    _boxRect.anchoredPosition =
                        _boxRestPosition + new Vector2(0f, Mathf.Lerp(-EntranceSlideDistance, 0f, t));
                yield return null;
            }

            _boxCanvasGroup.alpha = 1f;
            if (_boxRect != null) _boxRect.anchoredPosition = _boxRestPosition;
        }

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
            if (!_advanceReady) return;
            _advanceRequested = true;
            Sfx.PlayTap();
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
                // Checked every frame, not just on entry: a patient reads for a while before
                // deciding to press Skip, so the flag typically arrives well after this loop is
                // already running, not before it starts.
                if (_skipCurrentLine)
                {
                    _skipCurrentLine = false;
                    _advanceRequested = true;
                    break;
                }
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

        /// <summary>
        /// Show(), but the body text is revealed one character at a time (see
        /// <see cref="TypeBody"/>, scaled by <paramref name="timeScale"/>) instead of appearing all
        /// at once, and <see cref="WaitForAdvance"/> - so the Advance button/tap - does not start
        /// accepting input until that reveal has fully finished. A tap during the reveal is silently
        /// ignored the same way a stale tap before WaitForAdvance starts always has been
        /// (RequestAdvance only honours one once _advanceReady is true), so no separate gating flag
        /// is needed here.
        /// </summary>
        public IEnumerator ShowAndWaitForAdvance(DialogueLine line, float timeScale)
        {
            Show(line);
            yield return TypeBody(line.Text, timeScale);
            yield return WaitForAdvance();
        }

        /// <summary>
        /// Reveals <paramref name="text"/> on <see cref="_bodyText"/> one character at a time rather
        /// than all at once. Breaks out the instant the full text is set rather than doing one more
        /// `yield return null` afterwards - a trailing yield here would open a one-frame gap between
        /// "text fully shown" and "WaitForAdvance actually armed" for every line, reintroducing the
        /// exact same tap-arrives-too-early race that ShowAnimated's entrance fade caused for the
        /// greeting alone (see SessionFlowTests' i==0 special case) - here it would hit every line.
        /// </summary>
        private IEnumerator TypeBody(string text, float timeScale)
        {
            _bodyText.text = string.Empty;
            if (string.IsNullOrEmpty(text)) yield break;

            float interval = TypewriterCharIntervalMs / 1000f * timeScale;
            if (interval <= 0f)
            {
                _bodyText.text = text;
                yield break;
            }

            float elapsed = 0f;
            int shown = 0;
            while (shown < text.Length)
            {
                // Deliberately does NOT clear _skipCurrentLine - ShowAndWaitForAdvance always calls
                // WaitForAdvance() right after this, and THAT is what clears it (so it also skips
                // straight past the tap-wait, not just the typing). ShowTypedAndHoldMs's non-tap
                // hold has no WaitForAdvance to clear it, but its caller (GuidedTutorialRunner) only
                // ever uses SkipCurrentLine before a run of lines that ends in a tap-gated one, so
                // the flag always finds a WaitForAdvance to land on before Run() returns.
                if (_skipCurrentLine)
                {
                    _bodyText.text = text;
                    yield break;
                }
                elapsed += Time.unscaledDeltaTime;
                int target = Mathf.Clamp(Mathf.FloorToInt(elapsed / interval), 0, text.Length);
                if (target > shown)
                {
                    shown = target;
                    _bodyText.text = text.Substring(0, shown);
                }
                if (shown >= text.Length) yield break;
                yield return null;
            }
        }

        public IEnumerator ShowAnimatedAndWaitForAdvance(DialogueLine line, int milliseconds, float timeScale)
        {
            yield return ShowAnimated(line, milliseconds, timeScale);
            yield return WaitForAdvance();
        }

        public IEnumerator ShowAndHoldMs(DialogueLine line, int milliseconds, float timeScale)
        {
            Show(line);
            yield return new WaitForSecondsRealtime(milliseconds / 1000f * timeScale);
        }

        /// <summary>
        /// ShowAndHoldMs, but the body text is typed out (see <see cref="TypeBody"/>) instead of
        /// appearing all at once, and the <paramref name="milliseconds"/> hold does not start
        /// counting until that reveal has fully finished - so the caller's auto-advance delay is
        /// always full reading time on top of typing time, never partly eaten by it. For dialogue
        /// that advances on its own (no tap), not <see cref="ShowAndWaitForAdvance"/>'s tap-gated
        /// lines, which already block on WaitForAdvance until typing finishes.
        ///
        /// Deliberately NOT used for every ShowAndHoldMs caller: PracticeNarrator's
        /// PracticeReference/PracticeBlank/PracticeProbe hold for cfg.ReferenceMs/BlankMs/ProbeMs -
        /// the exact same TierConfig values TrialRunner uses for the real trial's stimulus timing -
        /// and ShowFeedback holds for cfg.FeedbackMs, which SessionController's own comment on its
        /// parallel coaching-beat wait documents as relying on finishing at exactly that duration.
        /// Adding typing time on top of any of those would extend practice narration past the
        /// pacing it exists to mirror, or truncate the feedback line when the caller stops it early.
        /// </summary>
        public IEnumerator ShowTypedAndHoldMs(DialogueLine line, int milliseconds, float timeScale)
        {
            Show(line);
            yield return TypeBody(line.Text, timeScale);
            yield return new WaitForSecondsRealtime(milliseconds / 1000f * timeScale);
        }
    }
}
