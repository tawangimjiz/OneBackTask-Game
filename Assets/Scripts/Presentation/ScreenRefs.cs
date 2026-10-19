using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.Presentation
{
    /// <summary>
    /// The one place scene objects are wired to code. Every other component takes what it
    /// needs from here rather than searching the hierarchy by name.
    ///
    /// Every field here is a hard dependency of a later task: a null left in the saved scene
    /// surfaces as a NullReferenceException mid-trial, in front of a patient, with nothing in
    /// between to catch it. MainGameSceneTests walks these fields by REFLECTION rather than by a
    /// hand-written list, so adding a field below automatically adds it to the guard - see
    /// MainGameSceneTests.EveryScreenRefsFieldIsWiredInTheSavedScene.
    /// </summary>
    public sealed class ScreenRefs : MonoBehaviour
    {
        [Header("Screens")]
        public GameObject BootScreen;
        public GameObject InstructionsScreen;
        public GameObject ReadyScreen;
        public GameObject TrialScreen;
        public GameObject SummaryScreen;
        public GameObject ErrorScreen;

        [Header("Boot")]
        /// <summary>
        /// The boot screen's status line. Exposed so Task 15 can put a real message here; it
        /// ships showing "..." because that literal carries no language, and every other
        /// patient-visible character in this scene comes from Strings.
        /// </summary>
        public TMP_Text BootStatusText;

        [Header("Trial screen")]
        public Image CardImage;
        public TMP_Text CounterText;
        public TMP_Text ScoreText;
        public TMP_Text PromptText;
        public TMP_Text FeedbackText;

        /// <summary>
        /// Glyph shown inside FeedbackIconBadge (Strings.IconFor). Child of the badge, stretched
        /// to fill it - see PositionFeedbackIcon for where the pair sits.
        /// </summary>
        public TMP_Text FeedbackIcon;

        /// <summary>
        /// Colour-coded circular background behind the feedback marks - green/red/neutral per
        /// FeedbackPalette.For, so colour is a THIRD cue alongside the mark and FeedbackText,
        /// never the only one (spec 8.8). TrialRunner.SetFeedback enables/recolours it each
        /// trial; PositionFeedbackIcon below only knows where it sits on screen.
        /// </summary>
        public Image FeedbackIconBadge;

        /// <summary>
        /// The real tick/cross marks (spec 8.8's "easier to see" icon), shown instead of
        /// FeedbackIcon's text glyph for a Correct/Wrong outcome - see TrialRunner.SetFeedback.
        /// FeedbackIcon's glyph (…, !, -) still covers Omission/Anticipation/Invalidated, which
        /// spec 8.8's own "never call it wrong" reasoning keeps out of both of these.
        /// </summary>
        public GameObject FeedbackCheckMark;
        public GameObject FeedbackCrossMark;
        public TMP_Text PracticeBadge;
        public CanvasGroup ResponsePanel;
        public Button YesButton;
        public Button NoButton;

        /// <summary>
        /// Press-ONSET seams for the two response targets. Task 12 subscribes to these, not to
        /// YesButton.onClick: onClick fires on pointer-UP, so it would fold the patient's press
        /// duration into every reaction time and would record a finger that slid off the target
        /// as an omission. See PressOnsetTarget for the full reasoning.
        /// </summary>
        public PressOnsetTarget YesPress;
        public PressOnsetTarget NoPress;

        [Header("Instructions / Ready")]
        public TMP_Text InstructionsTitleText;
        public TMP_Text InstructionsBodyText;

        /// <summary>
        /// The worked example spec 8.4 asks for: "the rule, shown with real card sprites".
        ///
        /// Deliberately an array of empty Images, not named cards. Spec section 10 records that
        /// hardcoding card names is what broke the original prompt doc; the sprites are assigned
        /// at runtime from CardCatalog, which reads the folder. Three slots is the smallest row
        /// that can show both halves of the rule - a repeat and a non-repeat.
        /// </summary>
        public Image[] InstructionsExampleCards;

        /// <summary>
        /// The Home screen's tier picker - three buttons, one per TierConfig.ForTier tier.
        /// SessionController highlights whichever one matches the currently-selected tier (starting
        /// from whatever the URL/default already resolved to) and, on a tap, both calls
        /// SessionContext.OverrideTier (structure.md's tier-selection decision: the Home picker
        /// always wins, even when the URL named a tier) AND releases the Home gate straight into
        /// the session - there is no separate "start" button on this screen.
        /// </summary>
        public Button TierEasyButton;
        public Button TierMediumButton;
        public Button TierHardButton;

        /// <summary>
        /// Launches the Guided Tutorial + Practice trials as a replayable demo, returning to Home
        /// when it ends - see SessionController.RunHowToPlayDemo. Never reveals
        /// InstructionsBodyText/InstructionsExampleCards inline; those stay permanently hidden
        /// (zero alpha / empty text, not SetActive(false) - MainGameSceneTests.
        /// AScenewideSweepSeesOneScreenOfSixUnlessItPassesIncludeInactive pins that every label
        /// reachable from a screen's root starts on an ACTIVE GameObject).
        /// </summary>
        public Button HowToPlayButton;

        /// <summary>
        /// Home screen settings row - shown as their CURRENT state (Strings.ThemeToggleLabel/
        /// SoundToggleLabel), tapping flips it (SessionController.OnThemeTogglePressed/
        /// OnSoundTogglePressed). AppSettings persists both across sessions; neither has clinical
        /// meaning, so neither touches SessionContext/TierConfig.
        /// </summary>
        public Button ThemeToggleButton;
        public Button SoundToggleButton;

        public TMP_Text ReadyTitleText;
        public Button ReadyButton;

        [Header("Summary / Error")]
        public TMP_Text SummaryTitleText;
        public TMP_Text SummaryDetailText;
        public TMP_Text ErrorText;

        [Header("Assets")]
        public CardCatalog Catalog;

        [Header("Dialogue")]
        public GameObject DialogueBox;
        public TMP_Text DialogueNameText;
        public Image DialoguePortraitImage;
        public TMP_Text DialogueBodyText;
        public Button DialogueAdvanceButton;
        public GameObject DialogueAdvanceIndicator;
        public MascotPortraits Portraits;

        /// <summary>
        /// Shown during the Guided Tutorial and the 4 Practice trials only (SessionController
        /// toggles gameObject.activeSelf at the relevant phase transitions), never during Scored.
        /// Always interactable while visible - pressing it, even mid-question, is always safe: see
        /// SessionController.HandleSkipButtonPress's own comment on why it never needs to touch
        /// whatever real Yes/No prompt might currently be open.
        /// </summary>
        [Header("Skip")]
        public Button SkipButton;

        /// <summary>
        /// Modal confirm shown when SkipButton is pressed. Deliberately separate from DialogueBox
        /// and ResponsePanel - not Dobby speaking, and not the measured Yes/No response - so it
        /// never contends with either for state. Starts inactive in the saved scene.
        /// </summary>
        public GameObject SkipConfirmPanel;
        public TMP_Text SkipConfirmText;
        public Button SkipConfirmYesButton;
        public Button SkipConfirmNoButton;

        /// <summary>
        /// Leaves the game and returns to the CogniCare hub: sends the bridge's exit message. One on
        /// the Home screen, one on the Summary screen - never on the trial screen, so a patient cannot
        /// leave a measured block by a stray tap. See SessionController.OnExitPressed.
        /// </summary>
        [Header("Exit")]
        public Button HomeExitButton;
        public Button SummaryExitButton;

        /// <summary>
        /// Shows exactly one screen and hides the rest.
        ///
        /// The array is rebuilt on every call. That was measured against the real call sites
        /// before being accepted: SessionController calls this once per PHASE (boot,
        /// instructions, ready, trial-practice, trial-scored, summary, error) and never inside
        /// the per-trial loop, so it runs about seven times in a session and never while a
        /// reaction time is being measured. Caching the array would mean caching it before the
        /// fields are assigned, which is how a screen silently stops being hidden.
        /// </summary>
        public void Show(GameObject screen)
        {
            foreach (var s in new[] { BootScreen, InstructionsScreen, ReadyScreen,
                                      TrialScreen, SummaryScreen, ErrorScreen })
            {
                if (s != null) s.SetActive(s == screen);
            }
        }

        /// <summary>
        /// Moves FeedbackIconBadge between its two pin points: beside Score on the ordinary
        /// trial screen, or beside SkipButton for the span SessionController.RunHowToPlayDemo has
        /// it on screen (Guided Tutorial + the practice trials). Both pin the badge's own RIGHT
        /// edge to its neighbour's LEFT edge, so neither a long Score string nor a resized
        /// SkipButton can ever grow into it.
        /// </summary>
        /// <summary>Gap kept between the badge and whatever it is hugging - SkipButton, or the
        /// actual rendered Score digits (not just Score's fixed-width band).</summary>
        private const float FeedbackIconGutter = 14f;

        /// <summary>
        /// Shows (or, with null, hides) the badge + mark for an outcome. Correct/Wrong get the real
        /// tick/cross; the neutral outcomes keep FeedbackIcon's text glyph (…, !, -) - see
        /// Strings.FeedbackFor's comment on why none of those may read as a wrong answer. Shared by
        /// TrialRunner (scored + practice trials) and GuidedTutorialRunner.
        /// </summary>
        public void SetFeedbackMark(OneBack.Core.TrialOutcome? outcome)
        {
            FeedbackKind kind = outcome.HasValue ? FeedbackPalette.KindFor(outcome.Value) : FeedbackKind.Neutral;
            bool showGlyph = outcome.HasValue && kind == FeedbackKind.Neutral;

            if (FeedbackIcon != null)
                FeedbackIcon.text = showGlyph ? Strings.IconFor(outcome.Value) : string.Empty;
            if (FeedbackCheckMark != null) FeedbackCheckMark.SetActive(outcome.HasValue && kind == FeedbackKind.Correct);
            if (FeedbackCrossMark != null) FeedbackCrossMark.SetActive(outcome.HasValue && kind == FeedbackKind.Wrong);

            if (FeedbackIconBadge != null)
            {
                FeedbackIconBadge.enabled = outcome.HasValue;
                if (outcome.HasValue) FeedbackIconBadge.color = FeedbackPalette.For(outcome.Value);
            }
        }

        public void PositionFeedbackIcon(bool nearSkip)
        {
            if (FeedbackIconBadge == null) return;
            var rt = FeedbackIconBadge.rectTransform;
            rt.sizeDelta = new Vector2(72f, 72f);

            if (nearSkip)
            {
                // AddSkipUI's SkipButton anchors: (0.82,0.90)-(0.98,0.97).
                rt.pivot = new Vector2(1f, 0.5f);
                rt.anchorMin = rt.anchorMax = new Vector2(0.82f, (0.90f + 0.97f) * 0.5f);
                rt.anchoredPosition = new Vector2(-FeedbackIconGutter, 0f);
            }
            else
            {
                // Hugs the RIGHT-ALIGNED text ScoreText is actually showing, not Score's whole
                // fixed-width band - a bare "0" and "คะแนน 12" must not leave the same visible
                // gap. Anchored at the same top-right corner (1,1) ScoreText's own right edge is
                // offset from (its anchorMax.x=1, offsetMax.x=-SideLabelInset - see
                // BuildMainGameScene's TopRowLabel call for Score), so this sits exactly
                // FeedbackIconGutter units left of wherever the score digits actually start.
                float textWidth = (ScoreText != null && !string.IsNullOrEmpty(ScoreText.text))
                    ? ScoreText.preferredWidth
                    : 0f;
                rt.pivot = Vector2.one;
                rt.anchorMin = rt.anchorMax = Vector2.one;
                rt.anchoredPosition = new Vector2(
                    -(LayoutMath.SideLabelInset + textWidth + FeedbackIconGutter),
                    -LayoutMath.TopRowInset);
            }
        }
    }
}
