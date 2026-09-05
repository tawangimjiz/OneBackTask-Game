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
        public TMP_Text FeedbackIcon;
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
        /// The instructions screen's continue button.
        ///
        /// Fix round 1: this screen had no button at all. SessionController opens a gate here and
        /// waits for the patient to clear it, and there was nothing on screen that could - the
        /// session reached Instructions and stopped there forever. Wiring the Ready button alone
        /// would not have helped: the Ready button lives on the ReadyScreen, which is INACTIVE
        /// while the instructions are up, so no pointer event can reach it.
        /// </summary>
        public Button InstructionsButton;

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
        /// Opaque, raycast-blocking cover shown only during the 4 practice trials, from the moment
        /// Dobby's narration begins until it finishes hiding. PromptText's rect pokes slightly
        /// above DialogueBox's own footprint (roughly y 420-540 vs. DialogueBox's y 0-448 in this
        /// scene's 1600-tall reference resolution), so DialogueBox alone does not fully occlude it -
        /// this sits between ResponsePanel and DialogueBox in sibling order, sized to cover both
        /// DialogueBox's and PromptText's combined footprint, so neither the prompt text nor a tap
        /// on the (already-live, per TrialRunner.OpenPrompt) response buttons can reach the patient
        /// while Dobby is still talking. See PracticeNarrator.
        /// </summary>
        public GameObject PracticeCurtain;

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
    }
}
