using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using OneBack.Core;
using OneBack.Platform;
using OneBack.Presentation;
using OneBack.Telemetry;
using UnityEngine;

namespace OneBack.Session
{
    /// <summary>
    /// Drives one session end to end: boot gate, instructions, practice, ready gate, scored block,
    /// summary, telemetry. Spec sections 8.1 and 8.4 for the screen flow, 9.2 for the send policy,
    /// 9.3 for backgrounding and abandonment, 7 for the two scores.
    ///
    /// This is where every earlier task's conclusion is either honoured or quietly undone, so the
    /// four that were paid for in blood are named here rather than left to be rediscovered:
    ///
    ///   - A trial is invalidated on <see cref="TrialRunner.IsTrialInFlight"/>, NOT on
    ///     IsAwaitingResponse. The card is on screen during the reference, blank and probe phases,
    ///     when no prompt is open - so gating on IsAwaitingResponse leaves the trial scoreable in
    ///     exactly the window spec 9.3 exists to protect, and the patient is graded on a card they
    ///     never saw.
    ///   - The abandon snapshot is re-staged AFTER EVERY TRIAL, never at the moment of hiding. By
    ///     the time the tab is going away the player loop is suspended and no managed code runs, so
    ///     there is nothing left to serialise. The jslib's pagehide listener beacons whatever was
    ///     last staged.
    ///   - The offline queue flush is STARTED, not awaited. Spec 9.2: the patient is never blocked
    ///     on the network, and awaiting is the one thing that reintroduces the block the flush's own
    ///     bound was designed to remove.
    ///   - A trial is ended with <see cref="TrialRunner.AbortTrial"/>, never StopCoroutine, which
    ///     does not dispose the iterator so the runner's finally never runs and the response panel
    ///     stays raycast-live.
    /// </summary>
    public sealed class SessionController : MonoBehaviour
    {
        public enum Phase
        {
            Boot,
            Instructions,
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

        public Phase CurrentPhase { get; private set; } = Phase.Boot;

        /// <summary>Settable before <see cref="BeginSession"/>. Defaults to the real transport.</summary>
        public ITelemetrySink Sink { get; set; }

        public TrialRunner Runner { get; private set; }

        public CardView CardView { get; private set; }

        /// <summary>Null until the boot gate has produced a valid context.</summary>
        public TierConfig Config => _context?.Config;

        public IReadOnlyList<TrialResult> AllTrials => _trials;

        /// <summary>
        /// The wall-clock gap detector, owned by <see cref="VisibilityWatcher"/> and exposed here so
        /// a test can assert the tick cadence the whole blur mechanism depends on.
        /// </summary>
        public WallClockGapDetector GapDetector => _watcher != null ? _watcher.GapDetector : null;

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
        }

        private void OnDestroy()
        {
            if (_watcher != null) _watcher.VisibilityChanged -= OnVisibilityChanged;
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
            _gameScorer = new GameScorer(_context.Config);

            BuildRunner();

            // STARTED, NOT AWAITED. See the class comment and spec 9.2.
            if (Sink is UnityWebRequestSink realSink) StartCoroutine(realSink.FlushQueue());

            CurrentPhase = Phase.Instructions;
            _refs.Show(_refs.InstructionsScreen);
            _refs.InstructionsTitleText.text = Strings.InstructionsTitle;
            _refs.InstructionsBodyText.text = Strings.InstructionsBody(_context.Config.NBack);
            yield return WaitForGate();

            yield return RunBlock(practice: true);

            CurrentPhase = Phase.Ready;
            _refs.Show(_refs.ReadyScreen);
            _refs.ReadyTitleText.text = Strings.ReadyTitle;
            SetButtonLabel(_refs.ReadyButton, Strings.ReadyButton);
            yield return WaitForGate();

            yield return RunBlock(practice: false);

            yield return ShowSummary();
        }

        private void BuildRunner()
        {
            CardView = gameObject.GetComponent<CardView>() ?? gameObject.AddComponent<CardView>();
            CardView.Bind(_refs.CardImage, _refs.Catalog);

            Runner = gameObject.GetComponent<TrialRunner>() ?? gameObject.AddComponent<TrialRunner>();
            Runner.Bind(_refs, _context.Config, CardView);

#if UNITY_INCLUDE_TESTS
            Runner.TimeScaleForTests = _timeScale;
#endif
        }

        private IEnumerator RunBlock(bool practice)
        {
            // Closed BEFORE the screen is shown. ResponsePanel is saved OPEN (a CanvasGroup at its
            // defaults), so between the trial screen appearing and the first Run()'s ClosePrompt a
            // tap would land on a live button nothing is listening to - and the patient would get
            // the pressed-colour tint for a press that is not recorded.
            ClosePromptSurface();

            CurrentPhase = practice ? Phase.Practice : Phase.Scored;
            _refs.Show(_refs.TrialScreen);

            SetButtonLabel(_refs.YesButton, Strings.Yes);
            SetButtonLabel(_refs.NoButton, Strings.No);
            _refs.PracticeBadge.text = practice ? Strings.PracticeBadge : string.Empty;
            _refs.PromptText.text = string.Empty;

            var schedule = SequenceGenerator.Generate(_context.Config, _context.Seed, practice);
            int total = schedule.Trials.Count;

            for (int i = 0; i < total; i++)
            {
                _refs.CounterText.text = Strings.Counter(i + 1, total);
                _refs.ScoreText.text = practice
                    ? string.Empty
                    : $"{Strings.ScoreLabel} {_gameScorer.DisplayPoints}";

                TrialResult result = null;
                yield return Runner.Run(schedule.Trials[i], r => result = r);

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
                    _refs.FeedbackText.text = Strings.PracticeCoaching(
                        result.Outcome, _refs.Catalog.GetName(result.Plan.ReferenceCardIndex));
                    yield return new WaitForSecondsRealtime(
                        _context.Config.FeedbackMs / 1000f * _timeScale);
                    _refs.FeedbackText.text = string.Empty;
                }

                // Spec 9.3 asks for four things and this is the third and fourth: PAUSE, and resume
                // from the NEXT trial. The loop index has already consumed this plan item, so
                // continuing the loop is what "the next trial" means - re-running it would show the
                // patient a card they have now seen, which is a different trial than the one
                // scheduled.
                if (_pauseRequested)
                {
                    _pauseRequested = false;
                    yield return PauseUntilThePatientIsReady(practice);
                }
            }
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

            CurrentPhase = resumePhase;
            ClosePromptSurface();
            _refs.Show(_refs.TrialScreen);
            _refs.PracticeBadge.text = practice ? Strings.PracticeBadge : string.Empty;
        }

        private IEnumerator ShowSummary()
        {
            CurrentPhase = Phase.Summary;
            _sessionEnded = true;
            _refs.Show(_refs.SummaryScreen);

            var scored = _trials.Where(t => !t.Plan.IsPractice).ToList();
            var clinical = ClinicalScorer.Compute(_context.Config, scored);

            _refs.SummaryTitleText.text = Strings.SummaryTitle;
            _refs.SummaryDetailText.text =
                Strings.SummaryCorrect(clinical.Hits + clinical.CorrectRejections, scored.Count)
                + "\n" + Strings.SummaryScore(_gameScorer.DisplayPoints);

            // Spec 9.2: the Summary screen shows regardless of send status. It is already on screen
            // before the send starts, and nothing below can take it away.
            var payload = BuildPayload("completed");
            yield return Sink.Send(payload, _ => { });
        }

        /// <summary>
        /// Spec 9.3's "patient closes the tab", prepared while the game is still running.
        /// Serialisation happens here, not at unload, because at unload there is no managed code to
        /// do it - the same argument that rules out a visibility callback.
        /// </summary>
        private void StageAbandonSnapshot()
        {
            if (_sessionEnded || _context == null || !_context.IsValid || Sink == null) return;
            Sink.StageAbandonSnapshot(BuildPayload("completed"));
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

        /// <summary>Wired to the Ready button, and called directly by tests.</summary>
        public void AdvanceFromGateForTests() => _gateReleased = true;

        private void OnVisibilityChanged(bool visible)
        {
            if (visible) return;
            if (_sessionEnded) return;

            // IsTrialInFlight, NOT IsAwaitingResponse. See the class comment.
            if (Runner != null && Runner.IsTrialInFlight)
            {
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
