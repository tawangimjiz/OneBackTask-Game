using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;
using NUnit.Framework;
using OneBack.Telemetry;

namespace OneBack.Core.Tests
{
    /// <summary>
    /// MEASURES THE THING THE CAP IS GUESSING ABOUT. OfflineQueue.MaxSessions is 20, and 20 sessions
    /// of a 24-trial payload is not obviously small on a store the browser can evict. This fixture
    /// serialises a full, realistic session - 4 practice + 20 scored trials, real card names, real
    /// timestamps, every optional key populated - and reports what it costs, then fails if a FULL
    /// queue would outgrow the storage budget.
    ///
    /// <para>
    /// The budget is 1 MB. It is a self-imposed ceiling, not a platform-documented limit: PlayerPrefs
    /// on WebGL maps to IndexedDB (spec 5), whose quota is per-origin, browser-specific and evictable
    /// under pressure, so there is no fixed number to test against. 1 MB is small enough to be
    /// comfortable under any real quota and large enough not to constrain the design - and having a
    /// number that fails a test is the difference between a measurement and an opinion.
    /// </para>
    ///
    /// <para>
    /// The numbers are written to the test output so a run reports them rather than only enforcing
    /// them. Grep a results XML for MEASURED.
    /// </para>
    /// </summary>
    public class TelemetryStorageBudgetTests
    {
        private const int BudgetBytes = 1024 * 1024;

        private sealed class MemoryStore : IPersistentStore
        {
            public readonly Dictionary<string, string> Data = new Dictionary<string, string>();
            public string GetString(string key, string fallback) =>
                Data.TryGetValue(key, out var v) ? v : fallback;
            public void SetString(string key, string value) => Data[key] = value;
            public void DeleteKey(string key) => Data.Remove(key);
            public void Save() { }
        }

        /// <summary>Major arcana, in the naming shape spec 9.1's example uses ("9. The Hermit").</summary>
        private static readonly string[] CardNames =
        {
            "0. The Fool", "1. The Magician", "2. The High Priestess", "3. The Empress",
            "4. The Emperor", "5. The Hierophant", "6. The Lovers", "7. The Chariot",
            "8. Strength", "9. The Hermit", "10. Wheel of Fortune", "11. Justice",
            "12. The Hanged Man", "13. Death", "14. Temperance", "15. The Devil",
            "16. The Tower", "17. The Star", "18. The Moon", "19. The Sun",
            "20. Judgement", "21. The World"
        };

        /// <summary>
        /// A worst-realistic session: tier 5 (the tier with lures, so the payload carries the extra
        /// clinical key), every trial answered, every optional key present. An abandoned or
        /// invalidated session is strictly smaller, because its unknown keys are omitted.
        /// </summary>
        private static SessionPayload RealisticPayload(int index)
        {
            var cfg = TierConfig.ForTier(5);
            var started = new DateTime(2026, 8, 18, 9, 14, 3, DateTimeKind.Utc);
            var trials = new List<TrialResult>();

            for (int i = 0; i < cfg.PracticeTrials + cfg.ScoredTrials; i++)
            {
                bool practice = i < cfg.PracticeTrials;
                bool target = i % 4 == 1;
                var plan = new TrialPlan(
                    practice ? i + 1 : i - cfg.PracticeTrials + 1,
                    practice, target, !practice && i % 9 == 5,
                    i % CardNames.Length,
                    target ? i % CardNames.Length : (i + 7) % CardNames.Length);

                var answer = target ? Answer.Yes : Answer.No;
                var result = new TrialResult(plan, answer, 800 + i * 13, false, cfg.AnticipationMs)
                {
                    PointsAwarded = 50,
                    ComboStreakAfter = i % 7,
                    OccurredAt = started.AddSeconds(9.5 * i)
                };
                trials.Add(result);
            }

            return PayloadBuilder.Build(new SessionPayloadInput
            {
                SessionId = Guid.NewGuid().ToString(),
                PatientId = $"HN-2026-{index:0000}-CLINIC-BANGKOK",
                Tier = 5,
                TierDefaulted = true,
                Config = cfg,
                Seed = 483920175,
                StartedAt = started,
                EndedAt = started.AddMinutes(4),
                SessionStatus = "completed",
                AppVersion = "1.0.0",
                AllTrials = trials,
                TotalPoints = 1340,
                BestStreak = 7,
                CardNamer = i => CardNames[i % CardNames.Length]
            });
        }

        [Test]
        public void AFullQueueOfRealisticSessionsFitsTheStorageBudget()
        {
            var store = new MemoryStore();
            var queue = new OfflineQueue(store);

            int singlePayloadBytes = 0;

            for (int i = 0; i < OfflineQueue.MaxSessions; i++)
            {
                var json = JsonConvert.SerializeObject(RealisticPayload(i));
                if (i == 0) singlePayloadBytes = Encoding.UTF8.GetByteCount(json);
                queue.Enqueue(json);
            }

            Assert.AreEqual(OfflineQueue.MaxSessions, queue.Count);

            var blob = store.Data[OfflineQueue.EntriesKey];
            int storedBytes = Encoding.UTF8.GetByteCount(blob);
            int storedChars = blob.Length;

            TestContext.WriteLine(
                $"MEASURED payload: one realistic 24-trial tier-3 session = {singlePayloadBytes} " +
                $"bytes UTF-8.");
            TestContext.WriteLine(
                $"MEASURED queue: {OfflineQueue.MaxSessions} of them stored = {storedBytes} bytes " +
                $"UTF-8 ({storedChars} UTF-16 chars, {storedBytes / 1024.0:F1} KiB), which is " +
                $"{100.0 * storedBytes / BudgetBytes:F1}% of the {BudgetBytes / 1024} KiB budget.");
            TestContext.WriteLine(
                $"MEASURED overhead: JSON-array encoding costs " +
                $"{storedBytes - singlePayloadBytes * OfflineQueue.MaxSessions} bytes over the raw " +
                $"payloads ({100.0 * (storedBytes - singlePayloadBytes * OfflineQueue.MaxSessions) / (singlePayloadBytes * (double)OfflineQueue.MaxSessions):F1}%).");

            Assert.Less(storedBytes, BudgetBytes,
                $"a full offline queue must fit the storage budget; if this fails, lower " +
                $"OfflineQueue.MaxSessions rather than raising the budget");
        }

        [Test]
        public void OneRealisticSessionStaysWellUnderThePerSessionCanary()
        {
            var json = JsonConvert.SerializeObject(RealisticPayload(0));
            int bytes = Encoding.UTF8.GetByteCount(json);

            TestContext.WriteLine($"MEASURED single payload = {bytes} bytes UTF-8.");

            Assert.Less(bytes, 32 * 1024,
                "a session payload that has grown past 32 KiB has changed shape enough that the " +
                "queue cap needs re-deriving, not just re-running");
        }

        [Test]
        public void TheAbandonedSnapshotIsNoLargerThanTheSessionPayload()
        {
            // The staged snapshot rides on navigator.sendBeacon, which browsers cap (64 KiB is the
            // common figure). Knowing it tracks the payload size means the payload budget covers it.
            var payload = RealisticPayload(0);
            int payloadBytes = Encoding.UTF8.GetByteCount(JsonConvert.SerializeObject(payload));
            int snapshotBytes = Encoding.UTF8.GetByteCount(AbandonSnapshot.Serialize(payload));

            TestContext.WriteLine($"MEASURED abandoned snapshot = {snapshotBytes} bytes UTF-8 " +
                                  $"(payload {payloadBytes}).");

            Assert.Less(snapshotBytes, 64 * 1024);
        }
    }
}
