using NUnit.Framework;
using OneBack.Telemetry;
using UnityEngine;

namespace OneBack.Tests
{
    /// <summary>
    /// The half of the offline queue that needs a player: PlayerPrefs itself. The policy is proven in
    /// EditMode against a dictionary (OfflineQueueTests); what is left to check here is that the real
    /// store honours the contract the policy was written against - that a written key reads back, that
    /// a deleted key is gone, and that an entry with control characters and Thai in it survives a
    /// round trip through the actual backing store rather than only through a Dictionary.
    ///
    /// <para>
    /// WHAT THESE TESTS CANNOT SHOW. They run in the Editor, where PlayerPrefs is a registry/plist
    /// write that completes synchronously. On WebGL it is IndexedDB: Save() schedules the write and
    /// returns, and the browser may clear the store whenever it likes (spec 5). So this fixture proves
    /// the API contract, NOT durability on the target platform - that one is a device-checklist item
    /// and no Editor test can stand in for it.
    /// </para>
    /// </summary>
    public class OfflineQueueStorageTests
    {
        private PlayerPrefsStore _store;

        [SetUp]
        public void SetUp()
        {
            _store = new PlayerPrefsStore();
            WipeQueueKeys();
        }

        [TearDown]
        public void TearDown() => WipeQueueKeys();

        private static void WipeQueueKeys()
        {
            PlayerPrefs.DeleteKey(OfflineQueue.EntriesKey);
            PlayerPrefs.DeleteKey(OfflineQueue.EvictionCountKey);
            PlayerPrefs.DeleteKey(OfflineQueue.QuarantineKey);
            PlayerPrefs.Save();
        }

        [Test]
        public void AMissingKeyReadsBackAsTheFallback()
        {
            Assert.AreEqual("fallback", _store.GetString(OfflineQueue.EntriesKey, "fallback"));
        }

        [Test]
        public void AWrittenKeyReadsBackExactly()
        {
            const string awkward = "[\"{\\\"th\\\":\\\"ผู้ป่วย\\\"}\",\"\u001F\"]";

            _store.SetString(OfflineQueue.EntriesKey, awkward);
            _store.Save();

            Assert.AreEqual(awkward, _store.GetString(OfflineQueue.EntriesKey, string.Empty));
        }

        [Test]
        public void ADeletedKeyIsGone()
        {
            _store.SetString(OfflineQueue.EntriesKey, "something");
            _store.DeleteKey(OfflineQueue.EntriesKey);

            Assert.AreEqual(string.Empty, _store.GetString(OfflineQueue.EntriesKey, string.Empty));
        }

        [Test]
        public void AQueuedSessionSurvivesAFreshQueueOverRealStorage()
        {
            var json = "{\"session_id\":\"real-store\",\"note\":\"a\u001Fb\",\"th\":\"ไพ่\"}";

            new OfflineQueue(_store).Enqueue(json);

            var afterReload = new OfflineQueue(new PlayerPrefsStore());
            Assert.AreEqual(1, afterReload.Count);
            Assert.AreEqual(json, afterReload.PeekAll()[0]);
        }

        [Test]
        public void TheEvictionLedgerSurvivesRealStorage()
        {
            var queue = new OfflineQueue(_store);
            for (int i = 0; i < OfflineQueue.MaxSessions + 2; i++)
                queue.Enqueue($"{{\"session_id\":\"s{i}\"}}");

            Assert.AreEqual(2, new OfflineQueue(new PlayerPrefsStore()).EvictionCount,
                "the count of destroyed sessions has to outlive the page that destroyed them");
        }

        [Test]
        public void TheDefaultRuntimeQueueUsesPlayerPrefs()
        {
            TelemetryQueue.SetInstanceForTests(null);
            try
            {
                TelemetryQueue.Instance.Enqueue("{\"session_id\":\"through-the-facade\"}");

                Assert.IsTrue(PlayerPrefs.HasKey(OfflineQueue.EntriesKey),
                    "the shipped queue must actually reach durable storage, not an in-memory list");
            }
            finally
            {
                TelemetryQueue.SetInstanceForTests(null);
            }
        }
    }
}
