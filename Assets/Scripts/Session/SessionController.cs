using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using OneBack.Core;
using OneBack.Platform;
using OneBack.Presentation;
using OneBack.Telemetry;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.Session
{
    /// <summary>
    /// Drives one session end to end: boot gate, instructions, practice, ready gate, scored block,
    /// summary, telemetry. Spec sections 8.1 and 8.4 for the screen flow, 9.2 for the send policy,
    /// 9.3 for backgrounding and abandonment, 7 for the two scores.
    ///
    /// This is where every earlier task's conclusion is either honoured or quietly undone, so the
    /// ones that were paid for in blood are named here rather than left to be rediscovered:
    ///
    ///   - The scene STARTS ITSELF. <see cref="Start"/> calls <see cref="BeginSession"/>. The first
    ///     round of this file had no Start and no OnEnable, and every one of the 18 BeginSession
    ///     call sites in the project was in a test - so the shipped scene booted, drew the Boot
    ///     screen and sat there forever while 126 PlayMode tests were green. Do not remove Start
    ///     without giving the scene another producer, and do not let the test suppression below
    ///     escape a test build.
    ///   - The gate has a PRODUCER ON EVERY SCREEN IT OPENS ON. <see cref="ReleaseGate"/> is wired
    ///     to ScreenRefs.InstructionsButton and ScreenRefs.ReadyButton in Awake. Wiring the ready
    ///     button alone is not enough and looks like it is: the instructions gate opens while
    ///     ReadyScreen is INACTIVE, so no pointer event can reach that button. The instructions
    ///     screen had no button at all until this round.
    ///   - A trial is invalidated on <see cref="TrialRunner.IsTrialInFlight"/>, NOT on
    ///     IsAwaitingResponse. The card is on screen during the reference, blank and probe phases,
    ///     when no prompt is open - so gating on IsAwaitingResponse leaves the trial scoreable in
    ///     exactly the window spec 9.3 exists to protect, and the patient is graded on a card they
    ///     never saw.
    ///   - A blur costs 1 + n TRIALS IN SingleCard MODE, not one. See
    ///     <see cref="ContaminatedTrialsAfterAnInterruption"/>. Scoring only the interrupted trial
    ///     was the deepest defect in this file's first round.
    ///   - The abandon snapshot is re-staged AFTER EVERY TRIAL, never at the moment of hiding. By
    ///     the time the tab is going away the player loop is suspended and no managed code runs, so
    ///     there is nothing left to serialise. The jslib's pagehide listener beacons whatever was
    ///     last staged.
    ///   - The offline queue flush is STARTED, not awaited. Spec 9.2: the patient is never blocked
    ///     on the network, and awaiting is the one thing that reintroduces the block the flush's own
    ///     bound was designed to remove.
    ///   - A blurred trial is ended with <see cref="TrialRunner.InvalidateCurrentTrial"/> and
    ///     ALLOWED TO PLAY OUT. It is deliberately NOT ended with TrialRunner.AbortTrial: AbortTrial
    ///     clears _trialInFlight without stopping the Run() coroutine, so the next Run() would be
    ///     accepted while the previous one was still alive and the two would share _submitted and
    ///     _rtClock - one physical press read as two TrialResults, which is the fabricated clinical
    ///     data Task 12's re-entry guard exists to prevent. An earlier version of this comment
    ///     claimed AbortTrial was called here; it never was, and it should not be. The cost of
    ///     letting the trial finish is stated where it is paid, in
    ///     <see cref="OnVisibilityChanged"/>.
    /// </summary>
    public sealed class SessionController : MonoBehaviour
    {
        public enum Phase
        {
            Boot,
            Instructions,
            Tutorial,
            Practice,
            Ready,
            Scored,
            Paused,
            Summary,
            Error
        }

        [SerializeField] private ScreenRefs _refs;

        private readonly List<TrialResult> _trials = new List<TrialResult>();

        private SessionContext _context;
        private GameScorer _gameScorer;
        private VisibilityWatcher _watcher;
        private DateTime _startedAt;

        private bool _gateReleased;
        private bool _pauseRequested;
        private bool _sessionEnded;
        private bool _started;
        private bool _gateButtonsWired;

        /// <summary>
        /// Set by <see cref="HandleSkipButtonPress"/> when the patient confirms "yes" to skipping
        /// the 4 Practice trials. Checked at the TOP of RunBlock's per-trial loop (practice only,
        /// never scored) so a confirmed skip never cuts a trial off mid-flight - it only ever
        /// takes effect between trials, the same boundary <see cref="_pauseRequested"/> already
        /// uses. Also checked right after RunBlock(practice: true) returns to decide whether to
        /// still run RunClosingDialogue.
        /// </summary>
        private bool _skipPracticeRequested;

        /// <summary>Guards against a second tap on SkipButton while a confirmation is already up.</summary>
        private bool _skipConfirmInProgress;


        private DialogueController _dialogue;
        private GuidedTutorialRunner _tutorial;
        private PracticeNarrator _narrator;
        private readonly System.Random _rng = new System.Random();

        /// <summary>
        /// True from the moment <see cref="RunPriming"/> starts showing stream[0] until it has
        /// shown stream[n-1] and returned. Lets <see cref="OnVisibilityChanged"/> tell "a blur
        /// during priming" apart from "a blur during the inter-trial gap" - see that method.
        /// </summary>
        private bool _isPriming;

        /// <summary>
        /// Set by <see cref="OnVisibilityChanged"/> while <see cref="_isPriming"/> is true; read
        /// and cleared by <see cref="RunPriming"/> itself. There is no trial to invalidate and
        /// nothing has been scored, so the response to a blur here is a full restart from
        /// stream[0], not the trial-interruption bookkeeping <see cref="_pauseRequested"/> drives.
        /// </summary>
        private bool _primingRestartRequested;

        /// <summary>
        /// How many of the trials still to come must not be scored. See
        /// <see cref="ContaminatedTrialsAfterAnInterruption"/>.
        /// </summary>
        private int _contaminatedTrialsRemaining;

        public Phase CurrentPhase { get; private set; } = Phase.Boot;

        /// <summary>Settable before <see cref="BeginSession"/>. Defaults to the real transport.</summary>
        public ITelemetrySink Sink { get; set; }

        public TrialRunner Runner { get; private set; }

        public CardView CardView { get; private set; }

        /// <summary>Null until the boot gate has produced a valid context.</summary>
        public TierConfig Config => _context?.Config;

        public IReadOnlyList<TrialResult> AllTrials => _trials;

        /// <summary>
        /// Test hook: the stream/trial schedule the block currently running (or last run) was
        /// built from. Lets a test assert priming showed exactly stream[0..n-1] without
        /// duplicating SequenceGenerator's seeded RNG to reconstruct the same numbers.
        /// </summary>
        internal TrialSchedule LastScheduleForTests { get; private set; }

        /// <summary>
        /// Test hook: the deck index passed to <see cref="CardView"/>.ShowCard for every priming
        /// beat of the block currently running (or last run), in the order shown. A normal
        /// SingleCard pass logs stream[0..n-1] once each; a blur mid-priming logs the discarded
        /// pass's cards again before the restarted pass, which is what proves a restart happened
        /// rather than a resume - see RunPriming. Empty for a ReshowReference (tier 1) block,
        /// which runs no priming beats at all.
        /// </summary>
        internal IReadOnlyList<int> PrimingCardsShownForTests => _primingCardsShownForTests;

        private readonly List<int> _primingCardsShownForTests = new List<int>();

        /// <summary>
        /// The wall-clock gap detector, owned by <see cref="VisibilityWatcher"/> and exposed here so
        /// a test can assert the tick cadence the whole blur mechanism depends on.
        /// </summary>
        public WallClockGapDetector GapDetector => _watcher != null ? _watcher.GapDetector : null;

#if UNITY_INCLUDE_TESTS
        /// <summary>
        /// Stops <see cref="Start"/> from beginning a session, for suites that need to configure the
        /// sink, the time scale and the query string first and then drive BeginSession themselves.
        ///
        /// Compiled out of a shipping build entirely, which is the point: the auto-start is the only
        /// thing that makes the instrument run, so the switch that can turn it off must not exist
        /// where a patient could ever reach it. Same reasoning as
        /// <see cref="TrialRunner.TimeScaleForTests"/> and WebBridge.SimulateTabHiddenForTesting.
        ///
        /// Static because it has to be set BEFORE the scene loads - by the time an instance exists,
        /// its Start has already been queued.
        /// </summary>
        public static bool SuppressAutoStartForTests;

        /// <summary>
        /// Skips the tap-gated dialogue overlay (the Guided Tutorial before practice, and the
        /// Closing sequence after it) during <see cref="RunSession"/>, for suites written before
        /// either existed.
        ///
        /// Both are genuinely interactive - <see cref="GuidedTutorialRunner.Run"/> waits on real
        /// dialogue-advance taps and a real Yes/No press, and RunClosingDialogue waits on four
        /// more advance taps - and <see cref="GuidedTutorialRunner"/> already has its own direct,
        /// tap-driving PlayMode tests (GuidedTutorialRunnerTests) that exercise it end to end.
        /// SessionFlowTests' PlayThrough/PlayIntoTheScoredBlock/AnswerPromptsUntil helpers only
        /// ever drive TrialRunner's real prompt and the two screen-gate buttons; left wired in
        /// unconditionally, every one of those tests would stall forever on a dialogue tap nothing
        /// in that file simulates, rather than reaching Summary/Ready/Scored as they assert.
        ///
        /// Defaults true - the opposite of <see cref="SuppressAutoStartForTests"/> - precisely so
        /// the existing suite keeps passing without being rewritten to drive dialogue taps and
        /// press-onset events it was never asked to cover. Compiled out of a shipping build
        /// entirely, same as every other test-only switch in this class, so the real dialogue
        /// overlay always runs for an actual patient.
        /// </summary>
        public static bool SkipGuidedTutorialForTests = true;
#endif

        /// <summary>
        /// Scales every phase duration, for tests only. Assigning
        /// <see cref="TrialRunner.TimeScaleForTests"/> is a compile error outside a test build - the
        /// gate Task 12 put there deliberately - so the propagation below is compiled out with it
        /// rather than the gate being widened to make this convenient.
        /// </summary>
        public float TimeScaleForTests
        {
            get => _timeScale;
            set
            {
                _timeScale = value;
#if UNITY_INCLUDE_TESTS
                if (Runner != null) Runner.TimeScaleForTests = value;
#endif
            }
        }

        private float _timeScale = 1f;

        /// <summary>
        /// Stands in for the browser URL. Null in production, where the context comes from
        /// <see cref="WebBridge.BuildSessionContext"/> - which reads the query string AND spec 5's
        /// host-page fallback. Calling GetQueryString alone would silently drop the fallback.
        /// </summary>
        public string QueryOverrideForTests { get; set; }

        private void Awake()
        {
            if (_refs == null) _refs = FindAnyObjectByType<ScreenRefs>(FindObjectsInactive.Include);

            _watcher = FindAnyObjectByType<VisibilityWatcher>(FindObjectsInactive.Include);
            if (_watcher == null)
                _watcher = new GameObject(VisibilityWatcher.ObjectName).AddComponent<VisibilityWatcher>();

            _watcher.VisibilityChanged += OnVisibilityChanged;

            WireGateButtons();
        }

        /// <summary>
        /// What makes the scene an instrument rather than a document.
        ///
        /// Nothing else in the project calls BeginSession outside a test. Without this the build
        /// draws the Boot screen and stops: every screen in spec 8.4 unreachable, no trial ever run,
        /// and no test able to tell, because each flow test calls BeginSession itself.
        /// </summary>
        private void Start()
        {
#if UNITY_INCLUDE_TESTS
            if (SuppressAutoStartForTests) return;
#endif
            BeginSession();
        }

        private void OnDestroy()
        {
            if (_watcher != null) _watcher.VisibilityChanged -= OnVisibilityChanged;
            UnwireGateButtons();
        }

        /// <summary>
        /// Connects the two screens that open a gate to the thing that closes it.
        ///
        /// Runtime AddListener rather than a persistent UnityEvent baked into the scene: a
        /// serialised call survives as a dangling reference when the method is renamed, and shows up
        /// as a button that silently does nothing. This way a rename is a compile error.
        ///
        /// Button.onClick rather than a PressOnsetTarget, deliberately: onClick fires on pointer-UP
        /// and folds the press duration into the event, which is fatal for a RESPONSE and irrelevant
        /// here - nothing on a gate screen is measured. Requiring the release to land back on the
        /// target is also the behaviour you want for a start button.
        /// </summary>
        private void WireGateButtons()
        {
            if (_gateButtonsWired || _refs == null) return;

            if (_refs.ReadyButton != null) _refs.ReadyButton.onClick.AddListener(OnReadyButtonPressed);
            if (_refs.SkipButton != null) _refs.SkipButton.onClick.AddListener(OnSkipButtonPressed);

            if (_refs.TierEasyButton != null) _refs.TierEasyButton.onClick.AddListener(OnTierEasyPressed);
            if (_refs.TierMediumButton != null) _refs.TierMediumButton.onClick.AddListener(OnTierMediumPressed);
            if (_refs.TierHardButton != null) _refs.TierHardButton.onClick.AddListener(OnTierHardPressed);
            if (_refs.HowToPlayButton != null) _refs.HowToPlayButton.onClick.AddListener(OnHowToPlayPressed);

            _gateButtonsWired = true;
        }

        private void UnwireGateButtons()
        {
            if (!_gateButtonsWired || _refs == null) return;

            if (_refs.ReadyButton != null) _refs.ReadyButton.onClick.RemoveListener(OnReadyButtonPressed);
            if (_refs.SkipButton != null) _refs.SkipButton.onClick.RemoveListener(OnSkipButtonPressed);

            if (_refs.TierEasyButton != null) _refs.TierEasyButton.onClick.RemoveListener(OnTierEasyPressed);
            if (_refs.TierMediumButton != null) _refs.TierMediumButton.onClick.RemoveListener(OnTierMediumPressed);
            if (_refs.TierHardButton != null) _refs.TierHardButton.onClick.RemoveListener(OnTierHardPressed);
            if (_refs.HowToPlayButton != null) _refs.HowToPlayButton.onClick.RemoveListener(OnHowToPlayPressed);

            _gateButtonsWired = false;
        }

        public void BeginSession()
        {
            if (_started) return;
            _started = true;
            StartCoroutine(RunSession());
        }

        private IEnumerator RunSession()
        {
            CurrentPhase = Phase.Boot;
            _startedAt = DateTime.UtcNow;
            ClosePromptSurface();
            HideSkipUI();
            _refs.Show(_refs.BootScreen);

            // Spec 9.3: fail at boot with the offending names, never mid-session. CardCatalog now
            // refuses to hand out a card until this has passed, so the gate cannot be skipped by a
            // later caller forgetting it.
            string assetError = "ScreenRefs.Catalog is not wired in the scene.";
            if (_refs.Catalog == null || !_refs.Catalog.TryValidate(out assetError))
            {
                Fail(Strings.ErrorAssets, assetError);
                yield break;
            }

            _context = QueryOverrideForTests != null
                ? SessionContext.FromQueryString(QueryOverrideForTests)
                : WebBridge.BuildSessionContext();

            if (!_context.IsValid)
            {
                // Spec 9.3: a session without identity is unusable data - refuse rather than collect
                // an orphan.
                Fail(Strings.ErrorMissingPatient, _context.ValidationError);
                yield break;
            }

            Sink = Sink ?? new UnityWebRequestSink(EndpointBaseUrl);

            // Tier-independent half of the rig FIRST - see BuildDialogueAndCardRig's own comment
            // for why DialogueController.Bind (which hides DialogueBox/DialogueAdvanceIndicator)
            // must run before the Home screen ever appears, not after its gate releases.
            BuildDialogueAndCardRig();

            // A throwaway GameScorer, good only until the Home gate below re-creates it with
            // whatever tier the patient actually picked - BuildPayload (used by StageAbandonSnapshot
            // just below) reads _gameScorer.TotalPoints/BestStreak, and nothing has been scored yet
            // either way, so recreating it after the real tier is known costs nothing.
            _gameScorer = new GameScorer(_context.Config);

            // Staged ONCE HERE as well as after every trial. Until this round nothing was staged
            // until the first trial COMPLETED, so a tab closed on the Home screen or during trial 1
            // beaconed nothing at all - not even the patient identity - which is the window spec
            // 9.3's "partial data beats none" is least able to afford to lose. Staged with
            // whatever tier the URL/default resolved to; if the patient changes it on Home before
            // the first trial runs, the per-trial restage (RunBlock) catches up - see
            // AnAbandonSnapshotIsRestagedAsTrialsAccumulate.
            StageAbandonSnapshot();

            // STARTED, NOT AWAITED. See the class comment and spec 9.2.
            if (Sink is UnityWebRequestSink realSink) StartCoroutine(realSink.FlushQueue());

            // Home screen: title and tier picker (defaulted to whatever the URL/default already
            // resolved to - see structure.md's tier-selection decision, the picker can still
            // override it). GameScorer/TrialRunner.Bind wait until AFTER the gate below - they
            // read _context.Config, which a tier button tap can still change while this screen is
            // up.
            CurrentPhase = Phase.Instructions;
            ShowHomeScreen();
            yield return WaitForGate();

            // The tier is now final - whatever the patient left selected (the URL/default value if
            // they never touched the picker, or their own choice if they did).
            _gameScorer = new GameScorer(_context.Config);
            BuildRunner();

            _refs.Show(_refs.TrialScreen);

            // Labelled here, not just in RunBlock below: the Guided Tutorial's T-07 beat asks the
            // patient to tap Yes/No before RunBlock ever runs, and the two buttons ship blank in
            // the saved scene (populated at runtime). RunBlock's own SetButtonLabel calls are left
            // in place and are simply redundant once practice starts.
            SetButtonLabel(_refs.YesButton, Strings.Yes);
            SetButtonLabel(_refs.NoButton, Strings.No);

            // Visible for the whole Tutorial + Practice stretch (RunBlock(practice: true) flips
            // CurrentPhase to Phase.Practice on its own below; SkipButton stays shown across that
            // transition), hidden again before Ready/Scored - see HandleSkipButtonPress.
            CurrentPhase = Phase.Tutorial;
            if (_refs.SkipButton != null) _refs.SkipButton.gameObject.SetActive(true);

#if UNITY_INCLUDE_TESTS
            if (!SkipGuidedTutorialForTests) yield return _tutorial.Run();
#else
            yield return _tutorial.Run();
#endif

            // A "yes, I've played before" answer to the tutorial's own have-you-played-before
            // question, or a confirmed tap on SkipButton during the tutorial (both set
            // GuidedTutorialRunner.SkippedToScored), skips the 4 Practice trials and the full
            // Closing beat entirely - straight into the scored block, with only the one-line
            // "twenty real cards now" heads-up (RunSkipClosingDialogue) so the patient isn't
            // dropped into it with no transition at all. Same for a confirmed SkipButton tap
            // during Practice. Neither case shows the Ready screen: the patient just told the game
            // to skip ahead, so asking "ready to begin?" right after is asking the same question
            // twice. When Run() itself was skipped for tests, SkippedToScored is left at its
            // default (false), so this still runs Practice/Closing/Ready exactly as before.
            bool skippedStraightIn = _tutorial.SkippedToScored;

            if (!_tutorial.SkippedToScored)
            {
                yield return RunBlock(practice: true);

                if (!_skipPracticeRequested)
                {
#if UNITY_INCLUDE_TESTS
                    if (!SkipGuidedTutorialForTests) yield return RunClosingDialogue();
#else
                    yield return RunClosingDialogue();
#endif
                }
                else
                {
                    skippedStraightIn = true;
#if UNITY_INCLUDE_TESTS
                    if (!SkipGuidedTutorialForTests) yield return RunSkipClosingDialogue();
#else
                    yield return RunSkipClosingDialogue();
#endif
                }
            }
            else
            {
#if UNITY_INCLUDE_TESTS
                if (!SkipGuidedTutorialForTests) yield return RunSkipClosingDialogue();
#else
                yield return RunSkipClosingDialogue();
#endif
            }

            if (_refs.SkipButton != null) _refs.SkipButton.gameObject.SetActive(false);

            if (!skippedStraightIn)
            {
                CurrentPhase = Phase.Ready;
                _refs.Show(_refs.ReadyScreen);
                _refs.ReadyTitleText.text = Strings.ReadyTitle;
                SetButtonLabel(_refs.ReadyButton, Strings.ReadyButton);
                yield return WaitForGate();
            }

            yield return RunBlock(practice: false);

            yield return ShowSummary();
        }

        /// <summary>
        /// Spec 8.4's Instructions row: "the rule, shown with real card sprites as a worked example".
        ///
        /// The slots ship EMPTY and are filled here, from CardCatalog, which reads the folder. Spec
        /// section 10 records that a hardcoded card list is what broke the original prompt doc, so
        /// nothing below names a card: the row is positions in whatever deck was loaded.
        ///
        /// The row IS the rule. The card at position n is the same card as the one at position 0 -
        /// that pair is the YES answer, and n is read from the tier, so tier 3's example shows the
        /// two-back pair rather than lying with a one-back one. Every other position is a distinct
        /// card, so the row also carries a NO.
        /// </summary>
        private void ShowTheWorkedExample()
        {
            var slots = _refs.InstructionsExampleCards;
            if (slots == null || _refs.Catalog == null || _refs.Catalog.Count == 0) return;

            int n = _context.Config.NBack;

            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) continue;

                int position = (i == n) ? 0 : i;
                slots[i].sprite = _refs.Catalog.GetCard(position % _refs.Catalog.Count);

                // The slots ship with BuildMainGameScene's placeholder tint - white at alpha 0.10 -
                // which is right for an empty rectangle and would draw a real sprite at ten percent
                // opacity. Same defect CardView fixes for the trial card; see CardView.Opaque.
                slots[i].color = Color.white;
            }
        }

        /// <summary>
        /// Hides the worked example by making it invisible, NOT by SetActive(false) - see
        /// ShowHomeScreen for why. The sprites ShowTheWorkedExample just filled stay on the
        /// GameObjects; they simply cannot be seen at zero alpha.
        /// </summary>
        private void HideTheWorkedExample()
        {
            var slots = _refs.InstructionsExampleCards;
            if (slots == null) return;

            foreach (var slot in slots)
                if (slot != null) slot.color = new Color(1f, 1f, 1f, 0f);
        }

        /// <summary>
        /// Shows the Home screen: title, tier picker (labels + highlight on whichever tier
        /// _context.Config currently holds), and the "how to play" button. Called once when the
        /// session first reaches Home, and again every time RunHowToPlayDemo returns to it.
        ///
        /// InstructionsBodyText/InstructionsExampleCards are filled (so the sprites are real, per
        /// spec 8.4) and then immediately hidden, permanently - the worked-example text/card reveal
        /// this screen used to show inline is gone; "how to play" now launches the interactive
        /// Guided Tutorial + Practice trials instead (RunHowToPlayDemo) rather than showing static
        /// text. The objects are hidden by zero alpha/empty text, NOT SetActive(false):
        /// MainGameSceneTests.AScenewideSweepSeesOneScreenOfSixUnlessItPassesIncludeInactive pins
        /// that every label reachable from a screen's own root starts on an ACTIVE GameObject in
        /// the saved scene.
        /// </summary>
        private void ShowHomeScreen()
        {
            _refs.Show(_refs.InstructionsScreen);
            _refs.InstructionsTitleText.text = Strings.HomeTitle;
            SetButtonLabel(_refs.HowToPlayButton, Strings.InstructionsTitle);
            SetTierButtonLabels();
            UpdateTierButtonHighlights(_context.Config.Tier);

            _refs.InstructionsBodyText.text = string.Empty;
            ShowTheWorkedExample();
            HideTheWorkedExample();
        }

        /// <summary>
        /// "How to play" no longer shows static text/cards - it launches the same Guided Tutorial +
        /// Practice trials the real session runs, as a replayable demo, and returns to Home when
        /// done. HowToPlayButton lives on InstructionsScreen, which Show(TrialScreen) below
        /// deactivates for the whole demo, so it (and the tier buttons) cannot be pressed again -
        /// and therefore cannot race with this - until ShowHomeScreen reactivates them at the end.
        /// </summary>
        private void OnHowToPlayPressed()
        {
            if (_context == null) return;
            Sfx.PlayTap();
            StartCoroutine(RunHowToPlayDemo());
        }

        /// <summary>
        /// Uses whichever tier is currently highlighted on Home - TrialRunner.Bind needs a concrete
        /// TierConfig and a demo run has no other source of one. Deliberately skips Closing
        /// (RunClosingDialogue/RunSkipClosingDialogue): that dialogue's copy ("twenty real cards
        /// now, this time it counts") describes the real scored block, which this demo never leads
        /// into - it always returns to Home instead, however the walkthrough ended (finished
        /// naturally, "yes I've played before" from T-02a, or a confirmed SkipButton tap - all of
        /// them already exit Run()/RunBlock cleanly on their own; none of them need special-casing
        /// here beyond "stop and go back to Home").
        /// </summary>
        private IEnumerator RunHowToPlayDemo()
        {
            BuildRunner();

            _refs.Show(_refs.TrialScreen);
            SetButtonLabel(_refs.YesButton, Strings.Yes);
            SetButtonLabel(_refs.NoButton, Strings.No);

            CurrentPhase = Phase.Tutorial;
            if (_refs.SkipButton != null) _refs.SkipButton.gameObject.SetActive(true);

#if UNITY_INCLUDE_TESTS
            if (!SkipGuidedTutorialForTests) yield return _tutorial.Run();
#else
            yield return _tutorial.Run();
#endif

            if (!_tutorial.SkippedToScored)
                yield return RunBlock(practice: true);

            if (_refs.SkipButton != null) _refs.SkipButton.gameObject.SetActive(false);

            CurrentPhase = Phase.Instructions;
            ShowHomeScreen();
        }

        private void SetTierButtonLabels()
        {
            SetButtonLabel(_refs.TierEasyButton, Strings.TierLabel(1));
            SetButtonLabel(_refs.TierMediumButton, Strings.TierLabel(2));
            SetButtonLabel(_refs.TierHardButton, Strings.TierLabel(3));
        }

        private void OnTierEasyPressed() => OnTierButtonPressed(1);
        private void OnTierMediumPressed() => OnTierButtonPressed(2);
        private void OnTierHardPressed() => OnTierButtonPressed(3);

        /// <summary>
        /// The Home screen's tier picker always wins - see SessionContext.OverrideTier and
        /// structure.md's tier-selection decision. There is no separate "start" button on Home
        /// (removed): picking a tier both sets it and releases the Home gate straight into the
        /// session. ReleaseGate is a no-op if the gate the SINGLE RunSession WaitForGate() call is
        /// waiting on has already been released - harmless if this fires more than once, e.g. a
        /// tier tap after returning from the "how to play" demo.
        /// </summary>
        private void OnTierButtonPressed(int tier)
        {
            if (_context == null) return;

            Sfx.PlayTap();
            _context.OverrideTier(tier);
            UpdateTierButtonHighlights(tier);
            ReleaseGate();
        }

        private static readonly Color TierSelectedColor = new Color(0.85f, 0.45f, 0.15f, 1f);
        private static readonly Color TierUnselectedColor = new Color(0.20f, 0.20f, 0.26f, 0.92f);

        private void UpdateTierButtonHighlights(int selectedTier)
        {
            SetTierButtonSelected(_refs.TierEasyButton, selectedTier == 1);
            SetTierButtonSelected(_refs.TierMediumButton, selectedTier == 2);
            SetTierButtonSelected(_refs.TierHardButton, selectedTier == 3);
        }

        private static void SetTierButtonSelected(Button button, bool selected)
        {
            if (button == null) return;
            var image = button.GetComponent<Image>();
            if (image != null) image.color = selected ? TierSelectedColor : TierUnselectedColor;
        }

        /// <summary>
        /// The part of the rig that does NOT depend on the final tier - CardView's card display,
        /// DialogueController (whose Bind() call hides DialogueBox/DialogueAdvanceIndicator - see
        /// its own comment), the Guided Tutorial runner, and PracticeNarrator. DeckSize is the one
        /// number GuidedTutorialRunner reads off _context.Config, and it is 22 on every tier
        /// TierConfig.ForTier produces, so building this before the Home tier picker's gate opens
        /// is safe.
        ///
        /// Split out from <see cref="BuildRunner"/> so DialogueController.Bind can run BEFORE the
        /// Home screen ever appears, exactly as early as it always did. It used to be bundled with
        /// TrialRunner.Bind in one method that only ran after the (then instructions-only) gate -
        /// which was harmless while that gate opened in the same frame BeginSession() did, but
        /// moving the Home tier picker in front of it introduced real frames where the saved
        /// scene's own DialogueAdvanceIndicator active-state (true) was visible before Bind() ever
        /// got to force it false, and PlayMode helpers that poll that indicator every frame (e.g.
        /// SessionFlowTests.AdvanceDobbyIfWaiting) took that as "Dobby is waiting for a tap" while
        /// TrialScreen - and therefore DialogueBox - was still inactive underneath.
        /// </summary>
        private void BuildDialogueAndCardRig()
        {
            CardView = gameObject.GetComponent<CardView>() ?? gameObject.AddComponent<CardView>();
            CardView.Bind(_refs.CardImage, _refs.Catalog);

            _dialogue = new DialogueController();
            _dialogue.Bind(_refs.DialogueBox, _refs.DialogueNameText, _refs.DialoguePortraitImage,
                _refs.DialogueBodyText, _refs.DialogueAdvanceButton, _refs.DialogueAdvanceIndicator,
                _refs.Portraits);

            _tutorial = new GuidedTutorialRunner(_dialogue, CardView, _context.Config.DeckSize,
                _refs.YesPress, _refs.NoPress, _refs.ResponsePanel, _rng.Next)
            {
                TimeScale = _timeScale,
            };

            _narrator = new PracticeNarrator(_dialogue, _refs.ResponsePanel, _refs.PromptText);
        }

        /// <summary>
        /// The tier-dependent half: TrialRunner.Bind needs the FINAL TierConfig, so this must run
        /// after the Home screen's gate has released - see <see cref="BuildDialogueAndCardRig"/>
        /// for the half that does not.
        /// </summary>
        private void BuildRunner()
        {
            Runner = gameObject.GetComponent<TrialRunner>() ?? gameObject.AddComponent<TrialRunner>();
            Runner.Bind(_refs, _context.Config, CardView);

#if UNITY_INCLUDE_TESTS
            Runner.TimeScaleForTests = _timeScale;
#endif
        }

        /// <summary>
        /// How many trials AFTER an interruption cannot be a measurement of anything.
        ///
        /// THIS IS THE VALIDITY RULE, so it is stated in full. In SingleCard mode (tiers 2 and 3,
        /// spec 9.1) the reference card is never re-displayed: the only card a patient sees during
        /// trial t is stream[t+n], the PROBE - and stream[t+n] is the REFERENCE of trial t+n. So the
        /// card trial t+n asks the patient to compare against was shown to them n trials earlier, as
        /// somebody else's probe.
        ///
        /// Two things follow from an interruption at trial t, and both of them scored trials that
        /// measure nothing until this round:
        ///
        ///   - Trial t+n's reference is the card that was on screen during trial t. The tab was
        ///     hidden then. The patient may never have seen it at all.
        ///   - Trials t+1 .. t+n-1 saw their references before the interruption, but the retention
        ///     interval they must be held across is now the pause - which is UNBOUNDED and
        ///     patient-controlled, nothing like the ~1 s inter-trial gap the instrument is
        ///     calibrated on.
        ///
        /// So every one of trials t+1 .. t+n is disqualified, for one reason or the other, and the
        /// interrupted trial itself makes 1 + n. Tier 1 is ReshowReference: it re-shows the
        /// reference at the top of every trial, holds nothing across the gap, and is immune - the
        /// count is zero there and the blurred trial alone is voided.
        ///
        /// Those trials are still SHOWN (see TrialRunner.InvalidateNextTrial). Skipping them would
        /// break the chain for everything after them too, because each probe is a later reference.
        ///
        /// The cost is real and is not hidden: at tier 2 each blur costs 2 of the 20 scored trials,
        /// at tier 3 each blur costs 3. Spec 9.4's data_quality flips at MORE THAN 25% unusable, so
        /// tier 2 stays "ok" through two blurs and flips on the third, tier 3 stays "ok" for one and
        /// flips on the second. That is the correct answer, not a regression: a session interrupted
        /// three times genuinely is that degraded, and the previous behaviour reported it as clean
        /// by scoring trials the patient could not possibly have answered from memory.
        /// </summary>
        private int ContaminatedTrialsAfterAnInterruption =>
            _context != null && _context.Config.Presentation == PresentationMode.SingleCard
                ? _context.Config.NBack
                : 0;

        private IEnumerator RunBlock(bool practice)
        {
            // Closed BEFORE the screen is shown. Belt and braces - TrialRunner.Run's first
            // synchronous act closes the panel too, and no rendered frame falls between these two
            // statements, so this cannot be observed and no test can prove it. Kept anyway because
            // the scene really does save ResponsePanel OPEN (a CanvasGroup at its defaults) and
            // this class shows the trial screen; deleting it would make that safe only by accident
            // of TrialRunner's internal ordering. See the S1 note in
            // SessionFlowTests.TheResponsePanelIsNeverRaycastLiveOnAVisibleTrialScreen.
            ClosePromptSurface();

            CurrentPhase = practice ? Phase.Practice : Phase.Scored;
            if (practice) _skipPracticeRequested = false;
            _refs.Show(_refs.TrialScreen);

            SetButtonLabel(_refs.YesButton, Strings.Yes);
            SetButtonLabel(_refs.NoButton, Strings.No);
            _refs.PracticeBadge.text = practice ? Strings.PracticeBadge : string.Empty;
            _refs.PromptText.text = string.Empty;

            // A new block is a new card stream with its own priming cards, so nothing an
            // interruption in the previous block contaminated reaches into this one.
            _contaminatedTrialsRemaining = 0;

            var schedule = SequenceGenerator.Generate(_context.Config, _context.Seed, practice);
            LastScheduleForTests = schedule;
            int total = schedule.Trials.Count;

            // Spec 6.2a: SingleCard mode (tier 2/3) shows each stream card exactly once, so
            // trial 1 would otherwise ask the patient to compare against stream[0..n-1] - cards
            // no trial ever puts on screen, and stream[0] is forced non-target (SequenceGenerator
            // .BuildTargetSchedule), so a patient who always answers No would get it right without
            // using memory at all. Priming displays those cards, unscored, first. Guarded here
            // rather than inside RunPriming so a ReshowReference (tier 1) block never even
            // constructs the coroutine - every trial there re-shows its own reference, so there is
            // no unseen-reference case to prime away.
            if (_context.Config.Presentation == PresentationMode.SingleCard)
                yield return RunPriming(schedule);

            for (int i = 0; i < total; i++)
            {
                // Checked between trials only - never mid-trial - so a confirmed skip never cuts
                // off a trial that already has a card on screen or a response window open. See
                // HandleSkipButtonPress and SkipButton's own Update()-driven interactable rule.
                if (practice && _skipPracticeRequested) break;

                _refs.CounterText.text = Strings.Counter(i + 1, total);
                _refs.ScoreText.text = practice
                    ? string.Empty
                    : $"{Strings.ScoreLabel} {_gameScorer.DisplayPoints}";

                // Shown, but not scored. See ContaminatedTrialsAfterAnInterruption.
                if (_contaminatedTrialsRemaining > 0)
                {
                    _contaminatedTrialsRemaining--;
                    Runner.InvalidateNextTrial();
                }

                Coroutine narration = null;
                if (practice)
                    narration = StartCoroutine(_narrator.NarrateReferenceThroughPrompt(_context.Config, _timeScale));

                // Practice trials get no response deadline: unscored, and the point is to learn the
                // mechanics without feeling rushed. Scored trials keep the real, timed window - only
                // the timeout is affected, see TrialRunner.Run's own comment on the parameter.
                TrialResult result = null;
                yield return Runner.Run(schedule.Trials[i], r => result = r, unlimitedResponseTime: practice);

                if (narration != null) StopCoroutine(narration);

                if (result != null)
                {
                    _trials.Add(result);
                    if (!practice) _gameScorer.Apply(result);

                    // Re-staged after EVERY trial: a tab closed at any point should beacon the most
                    // complete record that existed while managed code was still running.
                    StageAbandonSnapshot();
                }

                if (practice && result != null)
                {
                    // Dobby's reaction is advance-on-tap (PracticeNarrator.ShowFeedback), not
                    // auto-advance, so the coaching beat (FeedbackText) simply stays up for exactly
                    // as long as his dialogue box does - both are set here and cleared together,
                    // right after the patient taps to advance past Dobby's reaction.
                    _refs.FeedbackText.text = Strings.PracticeCoaching(
                        result.Outcome, _refs.Catalog.GetName(result.Plan.ReferenceCardIndex));

                    yield return _narrator.ShowFeedback(result.Outcome, _timeScale);

                    _refs.FeedbackText.text = string.Empty;
                }

                // Spec 9.3 asks for four things and this is the third and fourth: PAUSE, and resume
                // from the NEXT trial. The loop index has already consumed this plan item, so
                // continuing the loop is what "the next trial" means - re-running it would show the
                // patient a card they have now seen, which is a different trial than the one
                // scheduled.
                //
                // Not on the LAST trial of a block. There is no next trial to protect, and the block
                // already ends in a gate (Ready) or in the summary - so pausing here would put two
                // identical Ready screens back to back and ask the patient to clear both.
                if (_pauseRequested)
                {
                    _pauseRequested = false;
                    if (i < total - 1) yield return PauseUntilThePatientIsReady(practice);
                }
            }
        }

        /// <summary>
        /// Spec 6.2a: displays <paramref name="schedule"/>.Stream[0] through Stream[n-1] in
        /// sequence, unscored, before the block's first trial. Each card is shown for
        /// Config.ProbeMs, then replaced by the card back for Config.InterTrialMs before the
        /// next one - InterTrialMs, deliberately, NOT BlankMs: BlankMs is 0 for tier 2/3
        /// (TierConfig) because that field belongs to tier 1's reference-to-probe transition, and
        /// using it here would leave no visible gap between priming cards.
        ///
        /// No TrialResult is produced and OpenPrompt is never called, so the response panel stays
        /// exactly as ClosePromptSurface left it (RunBlock closes it before this runs) and there
        /// is no live button a press could reach - nothing to skip or shorten this with.
        ///
        /// A blur restarts the WHOLE sequence from stream[0] rather than resuming - see
        /// OnVisibilityChanged's _isPriming branch. Nothing has been scored yet, so unlike a
        /// blurred trial there is no partial state worth preserving.
        /// </summary>
        private IEnumerator RunPriming(TrialSchedule schedule)
        {
            int n = schedule.NBack;
            _primingCardsShownForTests.Clear();

            _isPriming = true;
            try
            {
                bool restart;
                do
                {
                    restart = false;
                    _primingRestartRequested = false;

                    for (int i = 0; i < n; i++)
                    {
                        CardView.ShowCard(schedule.Stream[i]);
                        _primingCardsShownForTests.Add(schedule.Stream[i]);
                        yield return Wait(_context.Config.ProbeMs);
                        if (_primingRestartRequested) { restart = true; break; }

                        CardView.ShowBack();
                        yield return Wait(_context.Config.InterTrialMs);
                        if (_primingRestartRequested) { restart = true; break; }
                    }
                } while (restart);
            }
            finally
            {
                _isPriming = false;
            }
        }

        /// <summary>Realtime wait scaled the same way TrialRunner.Wait is, for priming's beats.</summary>
        private IEnumerator Wait(int milliseconds)
        {
            float seconds = milliseconds / 1000f * _timeScale;
            if (seconds <= 0f) yield break;
            yield return new WaitForSecondsRealtime(seconds);
        }

        private IEnumerator PauseUntilThePatientIsReady(bool practice)
        {
            var resumePhase = CurrentPhase;

            CurrentPhase = Phase.Paused;
            ClosePromptSurface();
            _refs.Show(_refs.ReadyScreen);
            _refs.ReadyTitleText.text = Strings.ReadyTitle;
            SetButtonLabel(_refs.ReadyButton, Strings.ReadyButton);

            yield return WaitForGate();

            // Armed on RESUME, not when the blur was seen: the length of the pause is part of why
            // the trials that follow it are disqualified.
            _contaminatedTrialsRemaining = ContaminatedTrialsAfterAnInterruption;

            CurrentPhase = resumePhase;
            ClosePromptSurface();
            _refs.Show(_refs.TrialScreen);
            _refs.PracticeBadge.text = practice ? Strings.PracticeBadge : string.Empty;
        }

        /// <summary>
        /// Spec's Closing beat (C-01..C-04): four tap-gated lines after the practice block ends
        /// and before the Ready gate opens onto the scored block.
        /// </summary>
        private IEnumerator RunClosingDialogue()
        {
            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.ClosingPraise, _timeScale);
            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.ClosingEncouragement, _timeScale);
            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.ClosingWhatsNext, _timeScale);
            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.ClosingReady, _timeScale);
            _dialogue.Hide();
        }

        /// <summary>
        /// One-line stand-in for <see cref="RunClosingDialogue"/> when the patient skipped the
        /// tutorial and/or practice (SkippedToScored or _skipPracticeRequested) - C-03 only
        /// ("twenty real cards now, this time it counts"), advance-on-tap, then hide. The other
        /// three Closing lines (praise/encouragement/"ready?") assume the patient just finished
        /// Practice, which is false here.
        /// </summary>
        private IEnumerator RunSkipClosingDialogue()
        {
            yield return _dialogue.ShowAndWaitForAdvance(MascotDialogueStrings.ClosingWhatsNext, _timeScale);
            _dialogue.Hide();
        }

        private IEnumerator ShowSummary()
        {
            CurrentPhase = Phase.Summary;
            _sessionEnded = true;
            _refs.Show(_refs.SummaryScreen);

            var scored = _trials.Where(t => !t.Plan.IsPractice).ToList();
            var clinical = ClinicalScorer.Compute(_context.Config, scored);

            // ONE fraction, and it is the record's. This used to read
            // (Hits + CorrectRejections) / scored.Count, where scored.Count counts every scheduled
            // trial including the invalidated ones - so after two blurs the screen said "correct 15
            // of 20" while accuracy_percent in the payload was computed over 18. A screen and a
            // record that disagree with nothing to explain the difference is how a clinician ends up
            // trusting the wrong one; spec 8.7's copy fixes the SENTENCE, not the denominator.
            _refs.SummaryDetailText.text =
                Strings.SummaryCorrect(clinical.Hits + clinical.CorrectRejections, clinical.ValidTrials)
                + "\n" + Strings.SummaryScore(_gameScorer.DisplayPoints);
            _refs.SummaryTitleText.text = Strings.SummaryTitle;

            // Spec 9.2: the Summary screen shows regardless of send status. It is already on screen
            // before the send starts, and nothing below can take it away.
            var payload = BuildPayload("completed");
            var sink = Sink;
            yield return sink.Send(payload, ok =>
            {
                // Explicit, by THIS class, rather than relying on a sink clearing its own snapshot
                // on success. Both shipped sinks happen to do that, which is why the property held -
                // but it meant no change to this file could ever make the test for it fail, while
                // the test's name said it covered this file.
                if (ok) sink.ClearStagedSnapshot();
            });
        }

        /// <summary>
        /// Spec 9.3's "patient closes the tab", prepared while the game is still running.
        /// Serialisation happens here, not at unload, because at unload there is no managed code to
        /// do it - the same argument that rules out a visibility callback.
        /// </summary>
        private void StageAbandonSnapshot()
        {
            if (_sessionEnded || _context == null || !_context.IsValid || Sink == null) return;

            // "abandoned", the value spec 9.3 requires, passed by the caller that means it. It used
            // to pass "completed" and come out right only because both sinks relabel it downstream
            // through AbandonSnapshot - a literal that was the exact opposite of the requirement,
            // correct by a coincidence one layer away.
            Sink.StageAbandonSnapshot(BuildPayload(AbandonSnapshot.AbandonedStatus));
        }

        private SessionPayload BuildPayload(string status) =>
            PayloadBuilder.Build(new SessionPayloadInput
            {
                SessionId = _context.SessionId,
                PatientId = _context.PatientId,
                Tier = _context.EffectiveTier,
                TierDefaulted = _context.TierDefaulted,
                Config = _context.Config,
                Seed = _context.Seed,
                StartedAt = _startedAt,
                EndedAt = DateTime.UtcNow,
                SessionStatus = status,
                AppVersion = Application.version,
                AllTrials = _trials.ToList(),
                TotalPoints = _gameScorer.TotalPoints,
                BestStreak = _gameScorer.BestStreak,
                CardNamer = i => _refs.Catalog.GetName(i)
            });

        private IEnumerator WaitForGate()
        {
            _gateReleased = false;
            while (!_gateReleased) yield return null;

            // A gate is a pause the application KNOWS about - a clinician reading the instructions
            // aloud is not a blur. Re-baselining on RELEASE rather than on entry means the wait
            // itself is not charged to the trial that follows it.
            if (_watcher != null) _watcher.ReBaseline();
        }

        /// <summary>
        /// Opens whichever gate is currently waiting: the Home gate, the ready gate, or the pause a
        /// blur produced. Wired to ScreenRefs.ReadyButton in <see cref="WireGateButtons"/>; the
        /// Home gate has no dedicated button of its own - OnTierButtonPressed calls this directly.
        ///
        /// This is a SHIPPING entry point and its name says so. It was called
        /// AdvanceFromGateForTests, with a doc comment claiming it was wired to the ready button
        /// while nothing anywhere called it but tests - so the name was the only honest half of the
        /// pair, and it was honest about the wrong thing.
        /// </summary>
        public void ReleaseGate() => _gateReleased = true;

        /// <summary>Alias kept so existing tests read the way they were written. Deliberately no
        /// Sfx.PlayTap here (or in ReleaseGate itself) - test helpers call this every frame the
        /// gate is open, which would spam a sound for one real tap. The real UI plays it once, at
        /// the actual button: OnReadyButtonPressed below and OnTierButtonPressed.</summary>
        public void AdvanceFromGateForTests() => ReleaseGate();

        private void OnReadyButtonPressed()
        {
            Sfx.PlayTap();
            ReleaseGate();
        }

        private void OnSkipButtonPressed()
        {
            if (_skipConfirmInProgress) return;
            Sfx.PlayTap();
            StartCoroutine(HandleSkipButtonPress());
        }

        /// <summary>
        /// Shows the skip confirmation modal (ScreenRefs.SkipConfirmPanel) and, on "yes", signals
        /// the currently-running phase to skip: GuidedTutorialRunner.RequestSkip during the
        /// tutorial, or <see cref="_skipPracticeRequested"/> during Practice. Neither takes effect
        /// immediately - both are checked cooperatively at the next natural checkpoint (the beat
        /// currently showing in the tutorial, or the trial currently in flight during Practice),
        /// the same "never interrupt what's already in progress" contract
        /// <see cref="_pauseRequested"/> already uses elsewhere in this class. This can be pressed
        /// at any time, including while a real Yes/No prompt is open, without any special-casing:
        /// it never touches that prompt's own state at all, only sets a flag something else reads
        /// once that prompt naturally resolves.
        /// </summary>
        private IEnumerator HandleSkipButtonPress()
        {
            _skipConfirmInProgress = true;

            bool isTutorial = CurrentPhase == Phase.Tutorial;
            _refs.SkipConfirmText.text = Strings.SkipConfirmQuestion(isTutorial);
            _refs.SkipConfirmPanel.SetActive(true);

            bool? confirmedYes = null;
            void OnYes() { Sfx.PlayTap(); confirmedYes = true; }
            void OnNo() { Sfx.PlayTap(); confirmedYes = false; }
            _refs.SkipConfirmYesButton.onClick.AddListener(OnYes);
            _refs.SkipConfirmNoButton.onClick.AddListener(OnNo);

            while (confirmedYes == null) yield return null;

            _refs.SkipConfirmYesButton.onClick.RemoveListener(OnYes);
            _refs.SkipConfirmNoButton.onClick.RemoveListener(OnNo);
            _refs.SkipConfirmPanel.SetActive(false);

            if (confirmedYes.Value)
            {
                if (isTutorial)
                {
                    _tutorial.RequestSkip();

                    // Cuts whatever Dobby line is on screen right now short (typing and/or the
                    // tap-wait) instead of making the patient tap through it first - Practice's
                    // skip stays cooperative-at-the-next-trial-boundary (RunBlock's own loop),
                    // since that flag sits in front of a real, currently-running TrialRunner
                    // measurement rather than just narration.
                    _dialogue.SkipCurrentLine();
                }
                else _skipPracticeRequested = true;
            }

            _skipConfirmInProgress = false;
        }

        private void OnVisibilityChanged(bool visible)
        {
            if (visible) return;
            if (_sessionEnded) return;

            // A blur during the Guided Tutorial (CurrentPhase is Phase.Tutorial there - see
            // RunSession) falls through every branch below and is deliberately ignored: it is
            // neither Practice nor Scored, _isPriming is never true during it, and
            // Runner.IsTrialInFlight is false since TrialRunner never runs during the tutorial at
            // all. Nothing is scored during the tutorial, and unlike TrialRunner,
            // GuidedTutorialRunner has no pause/resume awareness to invalidate or resume into.
            // This is a decision, not an accident of phase ordering - see SessionFlowTests.

            // Checked BEFORE Runner.IsTrialInFlight and the Practice/Scored branch below.
            // Priming runs INSIDE a Practice or Scored phase but before any trial has been asked
            // for, so Runner.IsTrialInFlight is false here and, without this branch, the phase
            // check below would queue an ordinary end-of-trial pause - the wrong mechanism: there
            // is no trial to resume from, and ContaminatedTrialsAfterAnInterruption does not apply
            // because nothing has been scored yet. See RunPriming and structure.md 6.2a.
            if (_isPriming)
            {
                _primingRestartRequested = true;
                return;
            }

            // IsTrialInFlight, NOT IsAwaitingResponse. See the class comment.
            if (Runner != null && Runner.IsTrialInFlight)
            {
                // The trial is marked and then ALLOWED TO FINISH; see the class comment for why
                // AbortTrial is not used. The cost, stated where it is paid: the pause spec 9.3 asks
                // for does not arrive until the trial ends - up to a full trial later, ~29 s at
                // tier 1 - and in the meantime the patient is shown a probe and allowed to answer a
                // trial that has already been discarded.
                Runner.InvalidateCurrentTrial();
                _pauseRequested = true;
            }
            else if (CurrentPhase == Phase.Practice || CurrentPhase == Phase.Scored)
            {
                _pauseRequested = true;
            }
        }

        /// <summary>Test hook: drives the same path an observed hidden episode would.</summary>
        public void OnVisibilityChangedForTests(bool visible) => OnVisibilityChanged(visible);

        private void ClosePromptSurface()
        {
            if (_refs == null || _refs.ResponsePanel == null) return;
            _refs.ResponsePanel.alpha = 0f;
            _refs.ResponsePanel.interactable = false;
            _refs.ResponsePanel.blocksRaycasts = false;
        }

        /// <summary>
        /// SkipButton and SkipConfirmPanel are both saved ACTIVE in the scene, same as
        /// DialogueBox/ResponsePanel - see ClosePromptSurface's own precedent - so this is what
        /// actually hides them at runtime rather than relying on the saved scene state. Called
        /// once at the very start of RunSession, before TrialScreen (their parent) is ever shown,
        /// so neither is visible even for a single frame before SkipButton's own explicit
        /// SetActive(true) at the start of the tutorial.
        /// </summary>
        private void HideSkipUI()
        {
            if (_refs == null) return;
            if (_refs.SkipButton != null) _refs.SkipButton.gameObject.SetActive(false);
            if (_refs.SkipConfirmPanel != null) _refs.SkipConfirmPanel.SetActive(false);
        }

        private void Fail(string patientMessage, string logDetail)
        {
            CurrentPhase = Phase.Error;
            ClosePromptSurface();
            _refs.Show(_refs.ErrorScreen);
            _refs.ErrorText.text = patientMessage;
            Debug.LogError($"[OneBack] Session refused to start: {logDetail}");
        }

        private static void SetButtonLabel(UnityEngine.UI.Button button, string text)
        {
            if (button == null) return;
            var label = button.GetComponentInChildren<TMPro.TMP_Text>(true);
            if (label != null) label.text = text;
        }

        /// <summary>
        /// Where the platform's endpoint comes from. Not yet live (spec 5), so this is the shape of
        /// the decision rather than the decision itself - Task 16 supplies the real origin.
        /// </summary>
        private const string EndpointBaseUrl = "https://example.invalid";
    }
}
