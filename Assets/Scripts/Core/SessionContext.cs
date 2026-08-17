using System;

namespace OneBack.Core
{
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
        /// The tier number the URL ASKED for, kept even when it was rejected - 9 stays 9. Zero means
        /// the URL named no usable number at all (absent, blank, or unparseable).
        ///
        /// This is NOT the tier the session runs at. Telemetry's difficulty_tier is
        /// <see cref="EffectiveTier"/>; this exists so "the clinician typed 9 and got 1" is visible
        /// in the record instead of being overwritten by the fallback.
        /// </summary>
        public int RequestedTier { get; private set; }

        /// <summary>The tier actually used. Always a tier TierConfig recognises.</summary>
        public int EffectiveTier => Config.Tier;

        /// <summary>
        /// True when the requested tier was unusable and Tier 1 was substituted. Spec 9.3: this is
        /// the payload's tier_defaulted.
        /// </summary>
        public bool TierDefaulted { get; private set; }

        /// <summary>Never null, even on an invalid context - see AnInvalidContextStillCarriesANonNullConfig.</summary>
        public TierConfig Config { get; private set; }

        /// <summary>
        /// Logged in telemetry so any session can be replayed exactly (spec 6.2). Non-negative, so
        /// it survives being written to a store that treats the sign bit as a flag.
        /// </summary>
        public int Seed { get; private set; }

        public bool IsValid => string.IsNullOrEmpty(ValidationError);

        public string ValidationError { get; private set; }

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
            var tierText = QueryStringParser.GetOrNull(q, "tier");
            bool parsed = int.TryParse(tierText, out var tier);
            ctx.RequestedTier = parsed ? tier : 0;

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
            var patientId = QueryStringParser.GetOrNull(q, "patient_id");
            if (string.IsNullOrWhiteSpace(patientId))
            {
                ctx.ValidationError = ErrorMissingPatientId;
                return ctx;
            }

            ctx.PatientId = patientId.Trim();
            return ctx;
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
