using System.Collections.Generic;
using Newtonsoft.Json;
using NUnit.Framework;
using OneBack.Telemetry;

namespace OneBack.Core.Tests
{
    /// <summary>
    /// The offline queue is the last thing standing between a completed patient session and a bad
    /// network, so these tests are about what it does when things go wrong, not when they go right:
    /// what it destroys, whether it says so, and whether an entry survives the round trip byte for
    /// byte. They run in EditMode against a dictionary because the policy is pure - see
    /// OfflineQueue's type comment for why the storage is the only part that needs a player.
    /// </summary>
    public class OfflineQueueTests
    {
        /// <summary>PlayerPrefs without a player. Counts saves so write-through can be asserted.</summary>
        private sealed class FakeStore : IPersistentStore
        {
            public readonly Dictionary<string, string> Data = new Dictionary<string, string>();
            public int SaveCount;

            public string GetString(string key, string fallback) =>
                Data.TryGetValue(key, out var v) ? v : fallback;

            public void SetString(string key, string value) => Data[key] = value;
            public void DeleteKey(string key) => Data.Remove(key);
            public void Save() => SaveCount++;
        }

        private FakeStore _store;
        private List<string> _dataLoss;
        private OfflineQueue _queue;

        [SetUp]
        public void SetUp()
        {
            _store = new FakeStore();
            _dataLoss = new List<string>();
            _queue = new OfflineQueue(_store, m => _dataLoss.Add(m));
        }

        private OfflineQueue Reopen() => new OfflineQueue(_store, m => _dataLoss.Add(m));

        [Test]
        public void StartsEmpty()
        {
            Assert.AreEqual(0, _queue.Count);
            Assert.AreEqual(0, _queue.PeekAll().Count);
        }

        [Test]
        public void EnqueuePreservesOrder()
        {
            _queue.Enqueue("{\"a\":1}");
            _queue.Enqueue("{\"b\":2}");

            var all = _queue.PeekAll();
            Assert.AreEqual(2, all.Count);
            Assert.AreEqual("{\"a\":1}", all[0]);
            Assert.AreEqual("{\"b\":2}", all[1]);
        }

        [Test]
        public void RemoveFirstDropsTheOldestEntry()
        {
            _queue.Enqueue("first");
            _queue.Enqueue("second");
            _queue.RemoveFirst();

            Assert.AreEqual(1, _queue.Count);
            Assert.AreEqual("second", _queue.PeekAll()[0]);
        }

        [Test]
        public void RemoveFirstOnAnEmptyQueueIsSafe()
        {
            Assert.DoesNotThrow(() => _queue.RemoveFirst());
            Assert.AreEqual(0, _queue.Count);
        }

        [Test]
        public void EmptyAndNullEntriesAreNotQueued()
        {
            _queue.Enqueue(null);
            _queue.Enqueue(string.Empty);
            Assert.AreEqual(0, _queue.Count);
        }

        [Test]
        public void PeekAllHandsBackACopyThatCannotMutateTheQueue()
        {
            _queue.Enqueue("one");
            var all = (List<string>)_queue.PeekAll();
            all.Clear();

            Assert.AreEqual(1, _queue.Count, "a caller must not be able to empty the queue by " +
                                             "clearing what it was handed");
        }

        [Test]
        public void EnqueueWritesThroughImmediatelyInsteadOfBatching()
        {
            _queue.Enqueue("{\"session_id\":\"s1\"}");

            Assert.GreaterOrEqual(_store.SaveCount, 1,
                "the queue exists to survive a close or a crash, which is exactly when an " +
                "unflushed batch is lost - so the save must happen at enqueue");
            Assert.IsTrue(_store.Data.ContainsKey(OfflineQueue.EntriesKey));
        }

        [Test]
        public void EntriesSurviveANewQueueOverTheSameStore()
        {
            _queue.Enqueue("persisted");

            var reopened = Reopen();
            Assert.AreEqual(1, reopened.Count);
            Assert.AreEqual("persisted", reopened.PeekAll()[0]);
        }

        // ---- A4: the encoding is reversible, or it is corruption --------------------------------

        [Test]
        public void EntriesContainingTheOldSeparatorRoundTripExactly()
        {
            // The plan stored entries joined by U+001F and "escaped" the character by substituting
            // six literal characters that Load never reversed - so this entry would have come back a
            // different string than went in, silently. A JSON array has no delimiter that can appear
            // in the data.
            var tricky = "{\"note\":\"a\u001Fb\",\"x\":1}";

            _queue.Enqueue(tricky);

            Assert.AreEqual(tricky, Reopen().PeekAll()[0]);
        }

        [Test]
        public void EntriesContainingQuotesBackslashesNewlinesAndThaiRoundTripExactly()
        {
            var awkward = "{\"th\":\"ไพ่ใบนี้\",\"quote\":\"he said \\\"yes\\\"\"," +
                          "\"path\":\"C:\\\\temp\",\"nl\":\"line1\\nline2\"}";

            _queue.Enqueue(awkward);

            Assert.AreEqual(awkward, Reopen().PeekAll()[0]);
        }

        [Test]
        public void EveryEntryRoundTripsWhenSeveralAwkwardOnesAreQueuedTogether()
        {
            var entries = new[]
            {
                "{\"i\":0,\"sep\":\"\u001F\"}",
                "{\"i\":1,\"th\":\"ผู้ป่วย\"}",
                "{\"i\":2,\"brackets\":\"],[\"}"
            };

            foreach (var e in entries) _queue.Enqueue(e);

            CollectionAssert.AreEqual(entries, Reopen().PeekAll());
        }

        // ---- A3: the cap destroys a completed session, and must say so --------------------------

        [Test]
        public void QueueIsCappedAndEvictsTheOldest()
        {
            for (int i = 0; i < OfflineQueue.MaxSessions + 5; i++)
                _queue.Enqueue($"{{\"session_id\":\"session-{i}\"}}");

            Assert.AreEqual(OfflineQueue.MaxSessions, _queue.Count);
            Assert.AreEqual("{\"session_id\":\"session-5\"}", _queue.PeekAll()[0],
                "the five oldest were evicted, so the first survivor is session-5");
        }

        [Test]
        public void EvictionIsReportedAsDataLossNamingTheSessionAndPatient()
        {
            for (int i = 0; i < OfflineQueue.MaxSessions; i++)
                _queue.Enqueue($"{{\"session_id\":\"s{i}\",\"patient_id\":\"HN-{i}\"}}");

            Assert.AreEqual(0, _dataLoss.Count, "nothing is lost until the cap is exceeded");

            _queue.Enqueue("{\"session_id\":\"s20\",\"patient_id\":\"HN-20\"}");

            Assert.AreEqual(1, _dataLoss.Count, "a destroyed session must be reported exactly once");
            StringAssert.Contains("s0", _dataLoss[0]);
            StringAssert.Contains("HN-0", _dataLoss[0]);
            StringAssert.Contains("DESTROYED", _dataLoss[0]);
        }

        [Test]
        public void EvictionOfAnUnidentifiableEntryStillReportsItsSize()
        {
            for (int i = 0; i < OfflineQueue.MaxSessions + 1; i++)
                _queue.Enqueue("not json at all");

            Assert.AreEqual(1, _dataLoss.Count);
            StringAssert.Contains("15 chars", _dataLoss[0],
                "with no identity to name, the report must at least state what size of record died");
        }

        [Test]
        public void EvictionsAreCountedDurablyAcrossQueueInstances()
        {
            for (int i = 0; i < OfflineQueue.MaxSessions + 3; i++)
                _queue.Enqueue($"{{\"session_id\":\"s{i}\"}}");

            Assert.AreEqual(3, _queue.EvictionCount);
            Assert.AreEqual(3, Reopen().EvictionCount,
                "a later boot must be able to say how many sessions this device destroyed - a log " +
                "line is gone the moment the tab closes");
            Assert.AreEqual("3", _store.Data[OfflineQueue.EvictionCountKey]);
        }

        [Test]
        public void ClearingTheQueueDoesNotEraseTheDataLossLedger()
        {
            for (int i = 0; i < OfflineQueue.MaxSessions + 1; i++)
                _queue.Enqueue($"{{\"session_id\":\"s{i}\"}}");

            _queue.Clear();

            Assert.AreEqual(0, _queue.Count);
            Assert.AreEqual(1, _queue.EvictionCount,
                "clearing the queue does not un-destroy what was already destroyed");
        }

        [Test]
        public void AnAbsentOrUnparseableLedgerReadsAsZeroRatherThanThrowing()
        {
            _store.Data[OfflineQueue.EvictionCountKey] = "not a number";
            Assert.AreEqual(0, Reopen().EvictionCount);
        }

        // ---- unreadable storage -----------------------------------------------------------------

        [Test]
        public void AnUnreadableStoredBlobIsQuarantinedAndReportedRatherThanOverwritten()
        {
            _store.Data[OfflineQueue.EntriesKey] = "{ this is not a JSON array";

            var reopened = Reopen();

            Assert.AreEqual(0, reopened.Count, "an unreadable queue starts empty rather than throwing");
            Assert.AreEqual(1, _dataLoss.Count, "and it must not do that quietly");
            Assert.AreEqual("{ this is not a JSON array", _store.Data[OfflineQueue.QuarantineKey],
                "the unreadable blob is kept, not deleted to tidy up - it is the only copy");
        }

        [Test]
        public void AQueueWrittenByThisBuildIsReadBackByThisBuild()
        {
            // Guards the storage format against a silent change of encoding: whatever Save writes,
            // Load must accept, without needing to know which format it is.
            _queue.Enqueue("{\"session_id\":\"a\"}");
            _queue.Enqueue("{\"session_id\":\"b\"}");

            var raw = _store.Data[OfflineQueue.EntriesKey];
            var decoded = JsonConvert.DeserializeObject<List<string>>(raw);

            Assert.AreEqual(2, decoded.Count);
            CollectionAssert.AreEqual(decoded, _queue.PeekAll());
        }
    }
}
