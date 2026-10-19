using System;
using NUnit.Framework;
using OneBack.Core;

namespace OneBack.Core.Tests
{
    /// <summary>
    /// SessionContext lives in OneBack.Core (see the class comment there), so these run in the
    /// EditMode suite in milliseconds instead of costing a PlayMode domain reload for logic that
    /// touches nothing in UnityEngine.
    /// </summary>
    public class SessionContextTests
    {
        [Test]
        public void ValidQueryProducesAUsableContext()
        {
            var ctx = SessionContext.FromQueryString("?patient_id=b2d4f6a8&tier=2");

            Assert.IsTrue(ctx.IsValid, ctx.ValidationError);
            Assert.AreEqual("b2d4f6a8", ctx.PatientId);
            Assert.AreEqual(2, ctx.RequestedTier);
            Assert.AreEqual(2, ctx.EffectiveTier);
            Assert.AreEqual(2, ctx.Config.Tier);
            Assert.IsFalse(ctx.TierDefaulted);
        }

        [Test]
        public void LegacyTierFiveIsAKnownTier()
        {
            var ctx = SessionContext.FromQueryString("?patient_id=abc&tier=5");
            Assert.AreEqual(5, ctx.Config.Tier);
            Assert.IsFalse(ctx.TierDefaulted);
        }

        [Test]
        public void MissingPatientIdIsInvalid()
        {
            var ctx = SessionContext.FromQueryString("?tier=2");
            Assert.IsFalse(ctx.IsValid);
            Assert.IsNotEmpty(ctx.ValidationError);
        }

        [Test]
        public void BlankPatientIdIsInvalid()
        {
            Assert.IsFalse(SessionContext.FromQueryString("?patient_id=&tier=2").IsValid);
            Assert.IsFalse(SessionContext.FromQueryString("?patient_id=%20%20").IsValid);
        }

        [Test]
        public void EmptyQueryIsInvalid()
        {
            Assert.IsFalse(SessionContext.FromQueryString("").IsValid);
            Assert.IsFalse(SessionContext.FromQueryString(null).IsValid);
        }

        [Test]
        public void MissingTierDefaultsToTierOneAndFlagsIt()
        {
            var ctx = SessionContext.FromQueryString("?patient_id=abc");
            Assert.IsTrue(ctx.IsValid, "a missing tier must not block the session");
            Assert.AreEqual(1, ctx.Config.Tier);
            Assert.AreEqual(1, ctx.EffectiveTier);
            Assert.IsTrue(ctx.TierDefaulted);
        }

        [Test]
        public void UnparseableOrOutOfRangeTierDefaultsAndFlags()
        {
            foreach (var q in new[] { "?patient_id=a&tier=abc", "?patient_id=a&tier=0",
                                      "?patient_id=a&tier=9", "?patient_id=a&tier=-2" })
            {
                var ctx = SessionContext.FromQueryString(q);
                Assert.IsTrue(ctx.IsValid, q);
                Assert.AreEqual(1, ctx.Config.Tier, q);
                Assert.IsTrue(ctx.TierDefaulted, q);
            }
        }

        /// <summary>
        /// Spec 9.3 says the fallback is Tier ONE, not Tier 2. Tier 1 is the only tier that
        /// re-shows the reference card (TierConfig.ForTier), so defaulting to 2 or 3 would silently
        /// hand an MCI patient a harder memory load than the clinician selected and then report the
        /// result as if it were the requested difficulty. Pinned in its own test because the number
        /// is the whole point.
        /// </summary>
        [Test]
        public void TheTierFallbackIsSpecificallyTierOne()
        {
            var ctx = SessionContext.FromQueryString("?patient_id=a&tier=99");
            Assert.AreEqual(1, ctx.Config.Tier);
            Assert.AreEqual(PresentationMode.ReshowReference, ctx.Config.Presentation);
        }

        /// <summary>
        /// RequestedTier is what the URL ASKED for, not what was used. A clinician who mistypes
        /// tier=9 should be visible in telemetry as "asked for 9, got 1", which is impossible if the
        /// requested value is overwritten with the fallback.
        /// </summary>
        [Test]
        public void RequestedTierKeepsTheNumberFromTheUrlEvenWhenItIsRejected()
        {
            Assert.AreEqual(9, SessionContext.FromQueryString("?patient_id=a&tier=9").RequestedTier);
            Assert.AreEqual(-2, SessionContext.FromQueryString("?patient_id=a&tier=-2").RequestedTier);
            // null, not 0. 0 used to be the "nothing usable" sentinel, which collided with a
            // clinician actually typing tier=0: telemetry could not tell "they asked for 0" from
            // "the URL named no tier at all", and both behaviours were pinned by tests that never
            // noticed they contradicted each other. int? makes the two cases distinct by type.
            Assert.IsNull(SessionContext.FromQueryString("?patient_id=a&tier=abc").RequestedTier,
                "an unparseable tier has no number to report, so RequestedTier must be null");
            Assert.IsNull(SessionContext.FromQueryString("?patient_id=a").RequestedTier,
                "no tier param at all means there is no requested tier to record");
            Assert.AreEqual(0, SessionContext.FromQueryString("?patient_id=a&tier=0").RequestedTier,
                "tier=0 is a number the clinician actually typed - it must survive as 0, not be " +
                "flattened into the same value as 'no tier given'");
        }

        [Test]
        public void EachContextGetsAFreshSessionId()
        {
            var a = SessionContext.FromQueryString("?patient_id=abc&tier=1");
            var b = SessionContext.FromQueryString("?patient_id=abc&tier=1");
            Assert.IsNotEmpty(a.SessionId);
            Assert.AreNotEqual(a.SessionId, b.SessionId);
        }

        [Test]
        public void SeedIsRecordedSoTheSessionCanBeReplayed()
        {
            var ctx = SessionContext.FromQueryString("?patient_id=abc&tier=3", () => 12345);
            Assert.AreEqual(12345, ctx.Seed);
        }

        /// <summary>
        /// Spec 6.2: "the plan is seeded, and the seed is logged - any session is reproducible for
        /// audit". A seed of 0 every time would also satisfy "is logged", so assert the default
        /// source actually varies.
        /// </summary>
        [Test]
        public void TheDefaultSeedSourceIsNotAConstant()
        {
            var seen = new System.Collections.Generic.HashSet<int>();
            for (int i = 0; i < 8; i++)
                seen.Add(SessionContext.FromQueryString("?patient_id=abc").Seed);

            Assert.Greater(seen.Count, 1,
                "the default seed source produced the same value every time, so no session could " +
                "be distinguished from another in an audit");
        }

        [Test]
        public void TheDefaultSeedIsNeverNegativeSoItCanBeLoggedAndReplayed()
        {
            for (int i = 0; i < 200; i++)
                Assert.GreaterOrEqual(SessionContext.FromQueryString("?patient_id=abc").Seed, 0);
        }

        [Test]
        public void LangIsCarriedButDefaultsToThai()
        {
            Assert.AreEqual("th", SessionContext.FromQueryString("?patient_id=a").Lang);
            Assert.AreEqual("en", SessionContext.FromQueryString("?patient_id=a&lang=en").Lang);
        }

        /// <summary>
        /// An invalid context still has to hand back a usable Config: the boot path reads ctx.Config
        /// to build the clinician-facing failure screen, and a null there turns a clean "no
        /// patient_id" message into a NullReferenceException in front of a clinician.
        ///
        /// The tier is resolved BEFORE the patient_id check, so the invalid context reports the tier
        /// the URL asked for rather than a fallback. That matters: the plan resolved it afterwards,
        /// which meant "?tier=2" with no patient reported Config.Tier 1 and TierDefaulted false at
        /// the same time - a context that contradicted itself.
        /// </summary>
        [Test]
        public void AnInvalidContextStillCarriesAConfigThatAgreesWithItself()
        {
            var ctx = SessionContext.FromQueryString("?tier=2");
            Assert.IsFalse(ctx.IsValid);
            Assert.IsNotNull(ctx.Config);
            Assert.AreEqual(2, ctx.RequestedTier);
            Assert.AreEqual(2, ctx.Config.Tier);
            Assert.IsFalse(ctx.TierDefaulted);
        }

        [Test]
        public void AnInvalidContextWithNoTierAtAllStillFallsBackToTierOne()
        {
            foreach (var q in new[] { "", null, "?tier=nonsense" })
            {
                var ctx = SessionContext.FromQueryString(q);
                Assert.IsFalse(ctx.IsValid, q ?? "(null)");
                Assert.IsNotNull(ctx.Config, q ?? "(null)");
                Assert.AreEqual(1, ctx.Config.Tier, q ?? "(null)");
                Assert.IsTrue(ctx.TierDefaulted, q ?? "(null)");
            }
        }

        [Test]
        public void PatientIdIsTrimmed()
        {
            var ctx = SessionContext.FromQueryString("?patient_id=%20abc%20&tier=1");
            Assert.AreEqual("abc", ctx.PatientId);
        }

        /// <summary>
        /// The seed source is supplied by the caller, so a throwing or missing one must not take the
        /// session down before the clinician sees anything.
        /// </summary>
        [Test]
        public void AThrowingSeedSourceIsNotSwallowedSilently()
        {
            Assert.Throws<InvalidOperationException>(
                () => SessionContext.FromQueryString("?patient_id=a", () => throw new InvalidOperationException("boom")));
        }

        /// <summary>
        /// Percent-encoded, non-Latin identifiers survive the whole path. This is the case that
        /// distinguishes a UTF-8 unmarshal from a UTF-16 one at the browser boundary
        /// (see BridgeStringMarshallingTests), so it is worth pinning on this side too.
        /// </summary>
        [Test]
        public void AThaiPatientIdSurvivesPercentDecoding()
        {
            var ctx = SessionContext.FromQueryString(
                "?patient_id=%E0%B8%AA%E0%B8%A1%E0%B8%8A%E0%B8%B2%E0%B8%A2&tier=1");

            Assert.IsTrue(ctx.IsValid, ctx.ValidationError);
            Assert.AreEqual("สมชาย", ctx.PatientId);
        }

        // ---- host (CogniCare postMessage) context ---------------------------------------------

        [Test]
        public void AHostContextIsValidWithNoPatientBecauseTheWebAppOwnsIdentity()
        {
            var ctx = SessionContext.ForHost(() => 7);

            Assert.IsTrue(ctx.IsValid, ctx.ValidationError);
            Assert.IsNull(ctx.PatientId);
            Assert.AreEqual(PatientContextSource.Host, ctx.ContextSource);
            Assert.AreEqual(7, ctx.Seed);
            Assert.IsFalse(string.IsNullOrEmpty(ctx.SessionId));
            Assert.AreEqual("th", ctx.Lang);
        }

        [Test]
        public void AHostContextStartsOnTierOneAndTheHomePickerSetsTheTier()
        {
            var ctx = SessionContext.ForHost();
            Assert.AreEqual(1, ctx.EffectiveTier);
            Assert.IsFalse(ctx.TierDefaulted, "the tier is chosen, not read from a URL, so it is never 'defaulted'");

            ctx.OverrideTier(3);

            Assert.AreEqual(3, ctx.EffectiveTier);
            Assert.IsTrue(ctx.TierChosenOnHomeScreen);
        }

        [Test]
        public void TheHostLocaleIsCarriedAndABlankOneIsIgnored()
        {
            var ctx = SessionContext.ForHost();

            ctx.UseLocale("en");
            Assert.AreEqual("en", ctx.Lang);

            ctx.UseLocale("  ");
            ctx.UseLocale(null);
            Assert.AreEqual("en", ctx.Lang);
        }
    }
}
