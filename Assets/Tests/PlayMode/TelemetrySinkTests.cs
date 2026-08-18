using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using OneBack.Core;
using OneBack.Platform;
using OneBack.Telemetry;
using UnityEngine;
using UnityEngine.TestTools;

namespace OneBack.Tests
{
    /// <summary>
    /// The send policy IS spec 9.2 - four attempts at 1s/2s/4s, then the offline queue - and until
    /// now nothing had ever watched it fail. These tests drive it with a fake transport and a fake
    /// delay, so every branch runs with no network and no waiting: the retry count, the backoff
    /// sequence, that a failure queues exactly once, that a success queues nothing, and that the
    /// boot-time flush stops at the first failure and keeps the rest in order.
    ///
    /// <para>
    /// The delay is injected rather than tolerated. WaitForSecondsRealtime does not expose the
    /// interval it was constructed with, so a test that let the real delay object through could
    /// assert only that SOME wait happened - which is exactly the assertion that stays green when
    /// the backoff is wrong.
    /// </para>
    /// </summary>
    public class TelemetrySinkTests
    {
        private const string BaseUrl = "https://platform.example/";

        private sealed class MemoryStore : IPersistentStore
        {
            private readonly Dictionary<string, string> _data = new Dictionary<string, string>();
            public string GetString(string key, string fallback) =>
                _data.TryGetValue(key, out var v) ? v : fallback;
            public void SetString(string key, string value) => _data[key] = value;
            public void DeleteKey(string key) => _data.Remove(key);
            public void Save() { }
        }

        /// <summary>Records every POST body and answers from a script, then a default.</summary>
        private sealed class FakeTransport
        {
            public readonly List<string> Bodies = new List<string>();
            private readonly Queue<bool> _scripted = new Queue<bool>();
            public bool DefaultResult;

            public FakeTransport(params bool[] scripted)
            {
                foreach (var r in scripted) _scripted.Enqueue(r);
            }

            public int Attempts => Bodies.Count;

            public IEnumerator Post(string body, Action<bool> onResult)
            {
                Bodies.Add(body);
                yield return null;   // a real request never completes in the calling frame
                onResult?.Invoke(_scripted.Count > 0 ? _scripted.Dequeue() : DefaultResult);
            }
        }

        private sealed class DelayRecorder
        {
            public readonly List<float> Seconds = new List<float>();
            public object Wait(float seconds)
            {
                Seconds.Add(seconds);
                return null;   // resume next frame instead of actually waiting
            }
        }

        private GameObject _hostObject;
        private MonoBehaviour _host;
        private OfflineQueue _queue;
        private DelayRecorder _delays;

        [SetUp]
        public void SetUp()
        {
            _hostObject = new GameObject("TelemetrySinkTestHost");
            _host = _hostObject.AddComponent<CoroutineHost>();
            _queue = new OfflineQueue(new MemoryStore());
            _delays = new DelayRecorder();
            WebBridge.ClearAbandonPayload();
        }

        [TearDown]
        public void TearDown()
        {
            WebBridge.ClearAbandonPayload();
            if (_hostObject != null) UnityEngine.Object.DestroyImmediate(_hostObject);
        }

        private sealed class CoroutineHost : MonoBehaviour { }

        private UnityWebRequestSink Sink(FakeTransport transport) =>
            new UnityWebRequestSink(BaseUrl, _queue, transport.Post, _delays.Wait);

        private static SessionPayload Payload(string sessionId = "s-1")
        {
            var cfg = TierConfig.ForTier(2);
            var plan = new TrialPlan(1, false, true, false, 9, 9);
            var trial = new TrialResult(plan, Answer.Yes, 520, false, cfg.AnticipationMs)
            {
                PointsAwarded = 50,
                ComboStreakAfter = 1,
                OccurredAt = new DateTime(2026, 8, 18, 9, 0, 0, DateTimeKind.Utc)
            };

            return PayloadBuilder.Build(new SessionPayloadInput
            {
                SessionId = sessionId,
                PatientId = "HN-4471",
                Tier = 2,
                Config = cfg,
                Seed = 483920175,
                StartedAt = new DateTime(2026, 8, 18, 9, 0, 0, DateTimeKind.Utc),
                EndedAt = new DateTime(2026, 8, 18, 9, 3, 0, DateTimeKind.Utc),
                SessionStatus = "completed",
                AppVersion = "1.0.0",
                AllTrials = new List<TrialResult> { trial },
                TotalPoints = 50,
                BestStreak = 1
            });
        }

        // ---- attempt count and backoff ----------------------------------------------------------

        [UnityTest]
        public IEnumerator ASuccessfulSendPostsOnceAndQueuesNothing()
        {
            var transport = new FakeTransport { DefaultResult = true };
            bool? reported = null;

            yield return _host.StartCoroutine(Sink(transport).Send(Payload(), ok => reported = ok));

            Assert.AreEqual(1, transport.Attempts, "a success must not be retried");
            Assert.AreEqual(0, _delays.Seconds.Count, "nothing waits when the first POST works");
            Assert.IsTrue(reported);
            Assert.AreEqual(0, _queue.Count, "a delivered session must not also be queued");
        }

        [UnityTest]
        public IEnumerator AFailingSendMakesFourAttemptsOneInitialPlusThreeRetries()
        {
            var transport = new FakeTransport { DefaultResult = false };
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(
                "Telemetry send failed"));

            yield return _host.StartCoroutine(Sink(transport).Send(Payload(), _ => { }));

            Assert.AreEqual(4, transport.Attempts,
                "spec 9.2 is one batched POST plus 3 retries; 3 total attempts would be one retry " +
                "short and 5 would be one more than the policy states");
            Assert.AreEqual(UnityWebRequestSink.BackoffSeconds.Length + 1, transport.Attempts);
        }

        [UnityTest]
        public IEnumerator TheBackoffSequenceIsOneThenTwoThenFourSeconds()
        {
            var transport = new FakeTransport { DefaultResult = false };
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(
                "Telemetry send failed"));

            yield return _host.StartCoroutine(Sink(transport).Send(Payload(), _ => { }));

            CollectionAssert.AreEqual(new[] { 1f, 2f, 4f }, _delays.Seconds,
                "spec 9.2 names the intervals AND their order; a constant or reversed ladder " +
                "would still 'retry three times'");
        }

        [UnityTest]
        public IEnumerator EachRetryWaitsBeforeItsPostNotAfter()
        {
            // fail, then succeed: exactly one wait, of one second, and it happened between the two
            // POSTs rather than after the last one.
            var transport = new FakeTransport(false, true);

            yield return _host.StartCoroutine(Sink(transport).Send(Payload(), _ => { }));

            Assert.AreEqual(2, transport.Attempts);
            CollectionAssert.AreEqual(new[] { 1f }, _delays.Seconds);
        }

        [UnityTest]
        public IEnumerator ASendThatRecoversOnTheFinalRetryIsNotQueued()
        {
            var transport = new FakeTransport(false, false, false, true);
            bool? reported = null;

            yield return _host.StartCoroutine(Sink(transport).Send(Payload(), ok => reported = ok));

            Assert.AreEqual(4, transport.Attempts);
            Assert.IsTrue(reported);
            Assert.AreEqual(0, _queue.Count, "the fourth attempt delivered it; queueing it too " +
                                             "would hand the platform a duplicate next boot");
        }

        // ---- the queue hand-off -----------------------------------------------------------------

        [UnityTest]
        public IEnumerator AFailedSendEnqueuesTheExactPayloadExactlyOnce()
        {
            var transport = new FakeTransport { DefaultResult = false };
            var payload = Payload("s-queued");
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(
                "Telemetry send failed"));
            bool? reported = null;

            yield return _host.StartCoroutine(Sink(transport).Send(payload, ok => reported = ok));

            Assert.IsFalse(reported);
            Assert.AreEqual(1, _queue.Count, "once per session, not once per failed attempt");
            Assert.AreEqual(JsonConvert.SerializeObject(payload), _queue.PeekAll()[0],
                "what is queued must be what would have been posted, byte for byte");
        }

        // ---- spec 9.3 staging -------------------------------------------------------------------

        [Test]
        public void StagingAnAbandonSnapshotTargetsTheEndpointAndLeavesThePayloadAlone()
        {
            var transport = new FakeTransport();
            var sink = Sink(transport);
            var payload = Payload();

            sink.StageAbandonSnapshot(payload);

            Assert.AreEqual(sink.Endpoint, WebBridge.EditorStagedAbandonUrl);
            Assert.AreEqual("abandoned",
                (string)JObject.Parse(WebBridge.EditorStagedAbandonJson)["session_status"]);
            Assert.AreEqual("completed", payload.SessionStatus,
                "the session is still running; staging must not relabel the live payload");
            Assert.AreEqual(0, transport.Attempts, "staging sends nothing now");
        }

        [UnityTest]
        public IEnumerator ADeliveredSessionClearsWhateverWasStaged()
        {
            var transport = new FakeTransport { DefaultResult = true };
            var sink = Sink(transport);
            var payload = Payload();

            sink.StageAbandonSnapshot(payload);
            Assert.IsNotEmpty(WebBridge.EditorStagedAbandonJson);

            yield return _host.StartCoroutine(sink.Send(payload, _ => { }));

            Assert.IsEmpty(WebBridge.EditorStagedAbandonJson,
                "a session that reached the platform must not also be beaconed as abandoned when " +
                "the tab closes");
        }

        [UnityTest]
        public IEnumerator AnUndeliveredSessionLeavesALastChanceSnapshotWithItsTrueStatus()
        {
            var transport = new FakeTransport { DefaultResult = false };
            var sink = Sink(transport);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(
                "Telemetry send failed"));

            yield return _host.StartCoroutine(sink.Send(Payload(), _ => { }));

            var staged = JObject.Parse(WebBridge.EditorStagedAbandonJson);
            Assert.AreEqual("completed", (string)staged["session_status"],
                "this session finished; the queue is best-effort storage, so the beacon is a " +
                "second shot at the same record - not a reason to relabel it as partial");
            Assert.AreEqual(sink.Endpoint, WebBridge.EditorStagedAbandonUrl);
        }

        [Test]
        public void ClearingTheStagedSnapshotDisarmsTheBeacon()
        {
            var sink = Sink(new FakeTransport());
            sink.StageAbandonSnapshot(Payload());

            sink.ClearStagedSnapshot();

            Assert.IsEmpty(WebBridge.EditorStagedAbandonJson);
            Assert.IsEmpty(WebBridge.EditorStagedAbandonUrl);
        }

        // ---- the boot flush (spec 9.2 vs "never blocked on the network") -------------------------

        [UnityTest]
        public IEnumerator FlushDeliversQueuedSessionsOldestFirstAndRemovesThem()
        {
            _queue.Enqueue("{\"session_id\":\"a\"}");
            _queue.Enqueue("{\"session_id\":\"b\"}");
            var transport = new FakeTransport { DefaultResult = true };

            yield return _host.StartCoroutine(Sink(transport).FlushQueue());

            CollectionAssert.AreEqual(
                new[] { "{\"session_id\":\"a\"}", "{\"session_id\":\"b\"}" }, transport.Bodies);
            Assert.AreEqual(0, _queue.Count);
        }

        [UnityTest]
        public IEnumerator FlushStopsAtTheFirstFailureAndKeepsTheRestInOrder()
        {
            _queue.Enqueue("{\"session_id\":\"a\"}");
            _queue.Enqueue("{\"session_id\":\"b\"}");
            _queue.Enqueue("{\"session_id\":\"c\"}");
            var transport = new FakeTransport(true, false);

            yield return _host.StartCoroutine(Sink(transport).FlushQueue());

            Assert.AreEqual(2, transport.Attempts, "it stops rather than working through a dead link");
            CollectionAssert.AreEqual(
                new[] { "{\"session_id\":\"b\"}", "{\"session_id\":\"c\"}" }, _queue.PeekAll(),
                "the delivered one is removed and nothing else is");
        }

        [UnityTest]
        public IEnumerator FlushMakesOneAttemptPerQueuedSessionNotFour()
        {
            _queue.Enqueue("{\"session_id\":\"a\"}");
            var transport = new FakeTransport { DefaultResult = false };

            yield return _host.StartCoroutine(Sink(transport).FlushQueue());

            Assert.AreEqual(1, transport.Attempts,
                "a queued session already failed four times; the meaningful retry interval for it " +
                "is the next boot, not four seconds of a patient's boot screen");
            Assert.AreEqual(0, _delays.Seconds.Count);
            Assert.AreEqual(1, _queue.Count, "and it stays queued");
        }

        [UnityTest]
        public IEnumerator FlushIsBoundedPerBootSoAFullQueueCannotHoldUpAPatient()
        {
            for (int i = 0; i < 10; i++) _queue.Enqueue($"{{\"session_id\":\"s{i}\"}}");
            var transport = new FakeTransport { DefaultResult = true };

            yield return _host.StartCoroutine(Sink(transport).FlushQueue());

            Assert.AreEqual(UnityWebRequestSink.MaxSessionsPerFlush, transport.Attempts,
                "unbounded, a full queue of dead sends is 20 x 10s of timeouts at boot");
            Assert.AreEqual(10 - UnityWebRequestSink.MaxSessionsPerFlush, _queue.Count,
                "the remainder is kept for later boots rather than dropped");
        }

        [UnityTest]
        public IEnumerator FlushingAnEmptyQueuePostsNothing()
        {
            var transport = new FakeTransport { DefaultResult = true };

            yield return _host.StartCoroutine(Sink(transport).FlushQueue());

            Assert.AreEqual(0, transport.Attempts);
        }

        [UnityTest]
        public IEnumerator FlushReportsSessionsThisDeviceHasAlreadyDestroyed()
        {
            for (int i = 0; i < OfflineQueue.MaxSessions + 1; i++)
                _queue.Enqueue($"{{\"session_id\":\"s{i}\"}}");
            _queue.Clear();

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(
                "1 completed session\\(s\\) have been DESTROYED"));

            yield return _host.StartCoroutine(Sink(new FakeTransport()).FlushQueue());
        }

        // ---- the stub ---------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator TheStubReportsSuccessAndClearsItsOwnStagedSnapshot()
        {
            var stub = new StubSink();
            var payload = Payload();
            bool? reported = null;

            stub.StageAbandonSnapshot(payload);
            Assert.IsNotNull(stub.LastStagedJson);
            LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex(
                "Telemetry \\(stub\\)"));

            yield return _host.StartCoroutine(stub.Send(payload, ok => reported = ok));

            Assert.IsTrue(reported);
            Assert.IsNull(stub.LastStagedJson);
            Assert.AreEqual("completed", payload.SessionStatus);
            Assert.IsNotNull(stub.LastJson);
        }
    }
}
