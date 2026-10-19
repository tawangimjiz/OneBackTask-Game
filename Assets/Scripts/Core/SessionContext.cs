using System;
using System.Globalization;

namespace OneBack.Core
{
    /// <summary>
    /// Which of spec 5's two context channels actually supplied the patient. Recorded because a
    /// record that cannot say where its patient_id came from cannot be audited, and because the two
    /// channels have different privacy properties: the URL is visible in browser history, proxy logs
    /// and server logs, while a host-page global is not.
    /// </summary>
    public enum PatientContextSource
    {
        /// <summary>Neither channel named a usable patient_id, so the session refused at boot.</summary>
        None = 0,

        /// <summary>The page URL's query string. The default and preferred channel.</summary>
        Url = 1,

        /// <summary>The embedding page's JS global, consulted only when the URL had nothing.</summary>
        HostPage = 2,

        /// <summary>The embedding web app owns identity and talks over postMessage; the game has no patient id.</summary>
        Host = 3,
    }

    /// <summary>
    /// Who is playing, at what difficulty, with which seed. Injected at startup from the URL -
    /// never compiled into the build, which would mean one build per patient (spec 5).
    ///
    /// WHY THIS IS IN Core/ AND NOT Session/. Spec 3's tree lists SessionContext.cs under Session/
    /// ("Unity, but presentation-agnostic"), but nothing in this class touches UnityEngine: it needs
    /// QueryStringParser, TierConfig, System.Guid and a Func&lt;int&gt;. Left in Session/ it compiles
    /// into OneBack.Runtime and every assertion about patient identity and tier fallback has to be
    /// made from PlayMode, at the cost of a domain reload per run. Here its tests join the EditMode
    /// suite that finishes in under two seconds. Spec 3's boundary RULE - "Core/ must never reference
    /// UnityEngine" - is what actually matters, and it is respected.
    ///
    /// TIER FAILS SOFT, PATIENT FAILS HARD. A bad tier must not stop a patient playing, so it falls
    /// back to Tier 1 and flags itself (spec 9.3). A missing patient_id is the opposite: the session
    /// would produce a record nobody can attach to a person, so it refuses at boot. That asymmetry
    /// is the whole design of this class.
    /// </summary>
    public sealed class SessionContext
    {
        /// <summary>
        /// Reason code for an unusable context, in English, for developers and logs. The
        /// clinician-facing Thai message that spec 9.3 requires is Presentation's job - Core cannot
        /// reference the string table without pulling UnityEngine in behind it - so a boot screen
        /// should switch on <see cref="IsValid"/> and render its own copy, not print this.
        /// </summary>
        public const string ErrorMissingPatientId = "patient_id is missing from the URL";

        public string PatientId { get; private set; }
        public string SessionId { get; private set; }

        /// <summary>
        /// Parsed and carried, currently ignored: decision 8 is Thai-only. Reserved so a second
        /// language is a string table rather than a plumbing change (spec 5).
        /// </summary>
        public string Lang { get; private set; }

        /// <summary>
        /// The tier number the URL ASKED for, kept even when it was rejected - 9 stays 9. NULL means
        /// the URL named no usable number at all (absent, blank, or unparseable).
        ///
        /// WHY NULL AND NOT A SENTINEL NUMBER. This used to be 0 for "nothing usable", which collides
        /// with "?tier=0" - a value that parses perfectly well and is exactly the sort of thing a
        /// clinician typing into a URL produces. Telemetry then could not tell the two apart, so
        /// "somebody sent tier=0" and "there was no tier param" arrived as the same record. -1 has the
        /// same problem one step along (?tier=-1 parses too, and the sibling test already pins
        /// ?tier=-2 as a value that must be preserved), so every in-band sentinel is a collision
        /// waiting for a URL. Absence is not a number; null is the only value the URL cannot contain.
        ///
        /// This is NOT the tier the session runs at. Telemetry's difficulty_tier is
        /// <see cref="EffectiveTier"/>; this exists so "the clinician typed 9 and got 1" is visible
        /// in the record instead of being overwritten by the fallback. Task 14 owns how a null is
        /// serialised - JSON null is the obvious shape, and it is what the payload should carry.
        /// </summary>
        public int? RequestedTier { get; private set; }

        /// <summary>The tier actually used. Always a tier TierConfig recognises.</summary>
        public int EffectiveTier => Config.Tier;

        /// <summary>
        /// True when the requested tier was unusable and Tier 1 was substituted. Spec 9.3: this is
        /// the payload's tier_defaulted.
        /// </summary>
        public bool TierDefaulted { get; private set; }

        /// <summary>
        /// Never null, even on an invalid context - see
        /// AnInvalidContextStillCarriesAConfigThatAgreesWithItself.
        /// </summary>
        public TierConfig Config { get; private set; }

        /// <summary>
        /// True once <see cref="OverrideTier"/> has been called - i.e. the effective tier came from
        /// the Home screen's own tier picker rather than purely from the URL/default. Telemetry
        /// honesty: <see cref="TierDefaulted"/> keeps meaning exactly what it always meant ("the URL
        /// tier param was missing or invalid"), which stays true or false independently of whether
        /// a patient later chose a different tier on Home - this is the separate fact of WHETHER
        /// that choice happened at all.
        /// </summary>
        public bool TierChosenOnHomeScreen { get; private set; }

        /// <summary>
        /// Lets the Home screen's tier picker set the tier the session actually runs at, regardless
        /// of what the URL requested - see structure.md's tier-selection decision. <paramref
        /// name="tier"/> is resolved the same way every other tier number in this codebase is:
        /// <see cref="TierConfig.ForTier"/> silently falls back to Tier 1 for anything it does not
        /// recognise, so this can never leave <see cref="Config"/> null or pointing at a
        /// nonsensical tier. Must be called before <see cref="EffectiveTier"/> is read for anything
        /// that depends on it (GameScorer, TrialRunner, telemetry) - SessionController does this
        /// while the Home gate is still open, before any of those are built.
        /// </summary>
        public void OverrideTier(int tier)
        {
            Config = TierConfig.ForTier(tier);
            TierChosenOnHomeScreen = true;
        }

        /// <summary>
        /// Logged in telemetry so any session can be replayed exactly (spec 6.2). Non-negative, so
        /// it survives being written to a store that treats the sign bit as a flag.
        /// </summary>
        public int Seed { get; private set; }

        public bool IsValid => string.IsNullOrEmpty(ValidationError);

        public string ValidationError { get; private set; }

        /// <summary>
        /// Where the patient context actually came from, so telemetry can say so. Spec 5 promises
        /// "URL query params, with a JS bridge as fallback" and both are now real, which means a
        /// record that does not name its source cannot be audited.
        /// </summary>
        public PatientContextSource ContextSource { get; private set; }

        private SessionContext() { }

        /// <summary>
        /// Builds a context from a raw query string, with or without its leading '?'.
        ///
        /// <paramref name="seedSource"/> is injectable so a test can pin the seed; a null one uses
        /// the wall clock. It is called BEFORE validation on purpose: a session that fails at boot
        /// still gets a session id and a seed, so the refusal itself can be reported as a record
        /// rather than vanishing.
        /// </summary>
        public static SessionContext FromQueryString(string query, Func<int> seedSource = null)
        {
            var q = QueryStringParser.Parse(query);

            var ctx = new SessionContext
            {
                SessionId = Guid.NewGuid().ToString(),
                Lang = QueryStringParser.GetOrNull(q, "lang") ?? "th",
                Seed = (seedSource ?? DefaultSeed)(),
                Config = TierConfig.ForTier(1)
            };

            // A bad tier must NOT stop the patient playing - fall back to Tier 1 and flag it
            // (spec 9.3). Resolved before the patient_id check so that an invalid context still
            // reports the tier the URL asked for.
            // InvariantCulture explicitly: this is a URL parser, and a URL is not written in the
            // operator's locale. No reachable harm was found - ASCII digits parse the same way in
            // th-TH and every unparseable value lands on Tier 1 anyway - but a culture-sensitive
            // number parse in a wire-format reader is a latent bug for the price of one argument.
            var tierText = QueryStringParser.GetOrNull(q, "tier");
            bool parsed = int.TryParse(tierText, NumberStyles.Integer, CultureInfo.InvariantCulture,
                                      out var tier);
            ctx.RequestedTier = parsed ? tier : (int?)null;

            if (!parsed || !TierConfig.IsKnownTier(tier))
            {
                ctx.TierDefaulted = true;
                ctx.Config = TierConfig.ForTier(1);
            }
            else
            {
                ctx.TierDefaulted = false;
                ctx.Config = TierConfig.ForTier(tier);
            }

            // A session without a patient is unusable data. Refuse rather than collect an orphan
            // record the platform can never attach to anyone (spec 9.3).
            //
            // NOT BOUNDED, and deliberately not: Trim() plus IsNullOrWhiteSpace is the only filter, so
            // whatever the URL carries - any length, any character - reaches the payload. Inventing a
            // length or character policy here would be guessing at the platform team's identifier
            // format and would reject real patients at boot on a rule nobody agreed to. Recorded on
            // the open-items list instead.
            var patientId = QueryStringParser.GetOrNull(q, "patient_id");
            if (string.IsNullOrWhiteSpace(patientId))
            {
                ctx.ValidationError = ErrorMissingPatientId;
                ctx.ContextSource = PatientContextSource.None;
                return ctx;
            }

            ctx.PatientId = patientId.Trim();
            ctx.ContextSource = PatientContextSource.Url;
            return ctx;
        }

        /// <summary>
        /// The context when the embedding web app owns identity (CogniCare postMessage bridge): there
        /// is NO patient_id here by design - the game never knows who is playing, the host attaches
        /// the session to the signed-in patient. Always valid. The tier is whatever the Home picker
        /// sets through <see cref="OverrideTier"/>; nothing is read from the URL.
        /// </summary>
        public static SessionContext ForHost(Func<int> seedSource = null) => new SessionContext
        {
            SessionId = Guid.NewGuid().ToString(),
            Lang = "th",
            Seed = (seedSource ?? DefaultSeed)(),
            Config = TierConfig.ForTier(1),
            ContextSource = PatientContextSource.Host,
        };

        /// <summary>Host-supplied locale (init message). Carried like <see cref="Lang"/>, still Thai-only.</summary>
        public void UseLocale(string locale)
        {
            if (!string.IsNullOrWhiteSpace(locale)) Lang = locale;
        }

        /// <summary>
        /// Spec 5's actual promise: patient context "arrives as URL query params, WITH A JS BRIDGE AS
        /// FALLBACK". Only the URL path existed, which meant a host page had no way at all to hand the
        /// build a patient_id without putting it in the URL - and the URL is precisely the place the
        /// open-items list flags for privacy, since browsers keep query strings in history and proxies
        /// and servers log them.
        ///
        /// PRECEDENCE, and it is one-directional on purpose: the URL wins whenever it names a usable
        /// patient_id. A clinician who typed a URL has made an explicit choice for this session, and a
        /// stale host-page global left over from a previous patient must never be able to override it -
        /// that failure mode attaches one patient's data to another's record, which is worse than any
        /// boot failure. The host page is consulted only when the URL has nothing usable.
        ///
        /// The two sources are two strings in the same format, so there is exactly ONE implementation
        /// of the rule and it is this one - pure Core, provable in EditMode. WebBridge only fetches the
        /// raw strings; it does not decide between them. Whether the platform team uses the fallback is
        /// their call, but it is now offered.
        /// </summary>
        /// <param name="urlQuery">Whatever the page URL's query string is, with or without '?'.</param>
        /// <param name="hostPageContext">
        /// Whatever the embedding page supplied, in the same query-string format. See
        /// OneBack.Platform.WebBridge.GetHostPageContext for how a host page sets it.
        /// </param>
        public static SessionContext FromPatientContext(string urlQuery,
                                                       string hostPageContext,
                                                       Func<int> seedSource = null)
        {
            if (NamesAPatientId(urlQuery))
                return FromQueryString(urlQuery, seedSource);

            if (NamesAPatientId(hostPageContext))
            {
                var fromHost = FromQueryString(hostPageContext, seedSource);
                fromHost.ContextSource = PatientContextSource.HostPage;
                return fromHost;
            }

            // Neither source is usable. Report against the URL so the hard-fail record keeps the
            // provenance a clinician would recognise (spec 9.3's clinician-facing message).
            return FromQueryString(urlQuery, seedSource);
        }

        /// <summary>
        /// True when this query string carries a patient_id that is not blank. The same emptiness rule
        /// <see cref="FromQueryString"/> applies, so the choice of source and the validation of the
        /// chosen source can never disagree.
        /// </summary>
        public static bool NamesAPatientId(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return false;

            var patientId = QueryStringParser.GetOrNull(QueryStringParser.Parse(query), "patient_id");
            return !string.IsNullOrWhiteSpace(patientId);
        }

        /// <summary>
        /// NOT DateTime.UtcNow.Ticks. On Windows the system clock UtcNow reads from advances in
        /// steps of up to ~15.6 ms, so every context built inside one of those steps would be handed
        /// the SAME seed - which in a boot path that builds a context, retries, and builds another is
        /// exactly how two different sessions end up with an identical card sequence while telemetry
        /// insists they were independent. A Guid is generated per call by construction, which is the
        /// property actually wanted here.
        ///
        /// The sign bit is masked off rather than Math.Abs'd: Math.Abs(int.MinValue) throws, and a
        /// seed source that throws once in 2^32 sessions is a bug nobody would ever reproduce.
        /// </summary>
        private static int DefaultSeed() =>
            unchecked(Guid.NewGuid().GetHashCode() & 0x7FFFFFFF);
    }
}
