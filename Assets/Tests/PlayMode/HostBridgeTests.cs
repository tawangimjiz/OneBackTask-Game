using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using OneBack.Core;
using OneBack.Platform;
using OneBack.Presentation;
using OneBack.Session;
using OneBack.Telemetry;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace OneBack.Tests
{
    /// <summary>A host stand-in: records what the game sends and answers like the CogniCare page would.</summary>
    internal sealed class FakeHost
    {
        public const string Init =
            "{\"v\":1,\"source\":\"cognicare-host\",\"type\":\"init\",\"settings\":{\"largeText\":false,\"sound\":true},\"locale\":\"th\"}";
        public const string Started =
            "{\"v\":1,\"source\":\"cognicare-host\",\"type\":\"session:started\",\"sessionId\":\"srv-1\"}";
        public const string Saved =
            "{\"v\":1,\"source\":\"cognicare-host\",\"type\":\"session:saved\",\"session\":{}}";
        public const string Error =
            "{\"v\":1,\"source\":\"cognicare-host\",\"type\":\"error\",\"message\":\"boom\"}";

        public readonly List<JObject> Sent = new List<JObject>();
        public readonly HostBridge Bridge;

        /// <summary>Maps a game message type to the host's synchronous reply, or null for silence.</summary>
        public Func<string, string> Reply = type =>
            type == "ready" ? Init : type == "session:start" ? Started : type == "session:end" ? Saved : null;

        public FakeHost(Func<float> clock = null)
        {
            Bridge = new HostBridge(json =>
            {
                var o = JObject.Parse(json);
                Sent.Add(o);
                var reply = Reply?.Invoke((string)o["type"]);
                if (reply != null) Bridge.OnHostMessage(reply);
            }, clock);
        }

        public IEnumerable<JObject> OfType(string type) => Sent.Where(m => (string)m["type"] == type);
    }

    public sealed class HostBridgeTests
    {
        private static IEnumerator Drive(IEnumerator routine)
        {
            while (routine.MoveNext()) yield return routine.Current;
        }

        private static FakeHost HostWithTickingClock(Func<string, string> reply)
        {
            float t = 0f;
            return new FakeHost(() => t += 1f) { Reply = reply };
        }

        [UnityTest]
        public IEnumerator StartSessionSucceedsWhenTheHostReplies()
        {
            var host = new FakeHost();
            bool? ok = null;

            yield return Drive(host.Bridge.StartSession(3, 5f, r => ok = r));

            Assert.IsTrue(ok);
            Assert.AreEqual("srv-1", host.Bridge.StartedSessionId);
            Assert.AreEqual(3, (int)host.OfType("session:start").Single()["tier"]);
        }

        [UnityTest]
        public IEnumerator StartSessionFailsOnATimeoutWithoutBlockingForever()
        {
            var host = HostWithTickingClock(_ => null);
            bool? ok = null;

            yield return Drive(host.Bridge.StartSession(1, 5f, r => ok = r));

            Assert.IsFalse(ok);
        }

        [UnityTest]
        public IEnumerator StartSessionFailsImmediatelyOnAHostError()
        {
            var host = new FakeHost { Reply = t => t == "session:start" ? FakeHost.Error : null };
            bool? ok = null;

            yield return Drive(host.Bridge.StartSession(1, 5f, r => ok = r));

            Assert.IsFalse(ok);
            Assert.AreEqual("boom", host.Bridge.ErrorMessage);
        }

        [UnityTest]
        public IEnumerator AStaleStartedFromAnEarlierAttemptDoesNotSatisfyARetry()
        {
            float t = 0f;
            var host = new FakeHost(() => t += 1f);
            yield return Drive(host.Bridge.StartSession(1, 5f, _ => { }));
            Assert.AreEqual("srv-1", host.Bridge.StartedSessionId);

            host.Reply = _ => null;
            bool? ok = null;
            yield return Drive(host.Bridge.StartSession(1, 5f, r => ok = r));

            Assert.IsFalse(ok, "the earlier started must not count for the retry");
        }

        [UnityTest]
        public IEnumerator EndSessionSucceedsOnSavedAndFailsOnErrorOrTimeout()
        {
            var saved = new FakeHost();
            bool? okSaved = null;
            yield return Drive(saved.Bridge.EndSession("{\"type\":\"session:end\"}", 5f, r => okSaved = r));
            Assert.IsTrue(okSaved);

            var failed = new FakeHost { Reply = _ => FakeHost.Error };
            bool? okFailed = null;
            yield return Drive(failed.Bridge.EndSession("{\"type\":\"session:end\"}", 5f, r => okFailed = r));
            Assert.IsFalse(okFailed);

            var silent = HostWithTickingClock(_ => null);
            bool? okSilent = null;
            yield return Drive(silent.Bridge.EndSession("{\"type\":\"session:end\"}", 5f, r => okSilent = r));
            Assert.IsFalse(okSilent);
        }

        [Test]
        public void MalformedHostMessagesAreIgnoredAndNeverThrow()
        {
            var host = new FakeHost();

            Assert.DoesNotThrow(() => host.Bridge.OnHostMessage("garbage"));
            Assert.DoesNotThrow(() => host.Bridge.OnHostMessage(null));
            host.Bridge.OnHostMessage("{\"v\":1,\"source\":\"someone-else\",\"type\":\"session:saved\"}");

            Assert.IsNull(host.Bridge.Init);
            Assert.IsFalse(host.Bridge.Saved);
        }

        [Test]
        public void InitRaisesTheEventAndKeepsTheSettings()
        {
            var host = new FakeHost();
            HostMessage seen = null;
            host.Bridge.InitReceived += m => seen = m;

            host.Bridge.OnHostMessage(FakeHost.Init);

            Assert.IsNotNull(seen);
            Assert.AreEqual(true, host.Bridge.Init.Sound);
        }

        [UnityTest]
        public IEnumerator AwaitInitGivesUpAfterTheTimeout()
        {
            float t = 0f;
            var bridge = new HostBridge(_ => { }, () => t += 1f);

            yield return Drive(bridge.AwaitInit(3f));

            Assert.IsNull(bridge.Init);
        }
    }

    public sealed class PostMessageSinkTests
    {
        private static SessionPayload Payload() => new SessionPayload
        {
            SessionId = "s", GameCode = "ONE_BACK_TASK", DifficultyTier = 1, NBack = 1,
            Presentation = "reshow_reference", StartedAt = DateTime.UtcNow.AddMinutes(-5), EndedAt = DateTime.UtcNow,
            SessionStatus = "completed", Client = new ClientDto { Platform = "webgl" },
            Trials = new List<TrialDto>(), GameScore = new GameScoreDto(), Clinical = new ClinicalDto(),
        };

        private static IEnumerator Drive(IEnumerator routine)
        {
            while (routine.MoveNext()) yield return routine.Current;
        }

        [SetUp]
        public void Clean() => WebBridge.ClearHostAbandon();

        [TearDown]
        public void CleanAfter() => WebBridge.ClearHostAbandon();

        [UnityTest]
        public IEnumerator SendPostsOneSessionEndAndReportsSavedAsSuccess()
        {
            var host = new FakeHost();
            var sink = new PostMessageSink(host.Bridge, 5f);
            bool? ok = null;

            yield return Drive(sink.Send(Payload(), r => ok = r));

            Assert.IsTrue(ok);
            var end = host.OfType("session:end").Single();
            Assert.AreEqual("completed", (string)end["result"]["status"]);
            Assert.AreEqual("oneback", (string)end["gameId"]);
        }

        [UnityTest]
        public IEnumerator AnErrorFromTheHostIsAFailureAndNothingIsQueued()
        {
            var host = new FakeHost { Reply = t => t == "session:end" ? FakeHost.Error : null };
            var sink = new PostMessageSink(host.Bridge, 5f);
            bool? ok = null;

            yield return Drive(sink.Send(Payload(), r => ok = r));

            Assert.IsFalse(ok);
            Assert.AreEqual(1, host.OfType("session:end").Count(), "no retry");
        }

        [UnityTest]
        public IEnumerator ASilentHostIsAFailureAfterTheTimeout()
        {
            float t = 0f;
            var host = new FakeHost(() => t += 1f) { Reply = _ => null };
            var sink = new PostMessageSink(host.Bridge, 5f);
            bool? ok = null;

            yield return Drive(sink.Send(Payload(), r => ok = r));

            Assert.IsFalse(ok);
        }

        [UnityTest]
        public IEnumerator ASecondSendIsIgnoredSoTheHostSeesOneSessionEnd()
        {
            var host = new FakeHost();
            var sink = new PostMessageSink(host.Bridge, 5f);

            yield return Drive(sink.Send(Payload(), _ => { }));
            bool? second = null;
            yield return Drive(sink.Send(Payload(), r => second = r));

            Assert.AreEqual(1, host.OfType("session:end").Count());
            Assert.IsTrue(second, "reports the first send's outcome");
        }

        [Test]
        public void StagingProducesAnAbandonedSessionEndWithoutTouchingThePayload()
        {
            var sink = new PostMessageSink(new FakeHost().Bridge, 5f);
            var payload = Payload();

            sink.StageAbandonSnapshot(payload);

            var staged = JObject.Parse(WebBridge.EditorStagedHostAbandonJson);
            Assert.AreEqual("session:end", (string)staged["type"]);
            Assert.AreEqual("abandoned", (string)staged["result"]["status"]);
            Assert.AreEqual("completed", payload.SessionStatus);
        }

        [UnityTest]
        public IEnumerator SendDisarmsTheStagedAbandonSoACompletedSessionCannotAlsoBeAbandoned()
        {
            var host = new FakeHost();
            var sink = new PostMessageSink(host.Bridge, 5f);
            sink.StageAbandonSnapshot(Payload());
            Assert.IsNotEmpty(WebBridge.EditorStagedHostAbandonJson);

            yield return Drive(sink.Send(Payload(), _ => { }));
            sink.StageAbandonSnapshot(Payload());   // a late per-trial restage must not re-arm it

            Assert.IsEmpty(WebBridge.EditorStagedHostAbandonJson);
        }
    }

    /// <summary>The shipped scene, driven through the CogniCare handshake end to end.</summary>
    public sealed class HostBridgeFlowTests
    {
        private const float Scale = 0.05f;

        private SessionController _controller;
        private ScreenRefs _refs;
        private FakeHost _host;
        private bool _soundBefore;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            SessionController.SuppressAutoStartForTests = true;
            yield return SceneManager.LoadSceneAsync("MainGame", LoadSceneMode.Single);

            _controller = UnityEngine.Object.FindFirstObjectByType<SessionController>();
            _refs = UnityEngine.Object.FindAnyObjectByType<ScreenRefs>(FindObjectsInactive.Include);
            _soundBefore = AppSettings.SoundEnabled;
            WebBridge.ClearHostAbandon();

            _host = new FakeHost();
            _controller.Host = _host.Bridge;
            _controller.TimeScaleForTests = Scale;
        }

        [TearDown]
        public void TearDown()
        {
            SessionController.SuppressAutoStartForTests = false;
            SessionController.SkipGuidedTutorialForTests = true;
            AppSettings.SoundEnabled = _soundBefore;
            WebBridge.ClearHostAbandon();
        }

        private static void Click(Button button)
        {
            Assert.IsTrue(button != null, "there is no button to click");
            Assert.IsTrue(button.isActiveAndEnabled, button.name + " is not active");
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current),
                ExecuteEvents.pointerClickHandler);
        }

        private IEnumerator WaitUntil(Func<bool> condition, string what, float timeoutSeconds = 60f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"timed out waiting for {what}; phase={_controller.CurrentPhase}");
                yield return null;
            }
        }

        private IEnumerator ReachHome()
        {
            _controller.BeginSession();
            yield return WaitUntil(() => _controller.CurrentPhase == SessionController.Phase.Instructions &&
                                         _refs.InstructionsScreen.activeSelf, "the Home screen");
        }

        private IEnumerator AnswerNoUntilSummary()
        {
            float deadline = Time.realtimeSinceStartup + 120f;
            while (_controller.CurrentPhase != SessionController.Phase.Summary)
            {
                if (Time.realtimeSinceStartup > deadline) Assert.Fail("never reached Summary");
                if (_controller.CurrentPhase == SessionController.Phase.Paused) _controller.ReleaseGate();

                if (_controller.Runner != null && _controller.Runner.IsAwaitingResponse)
                {
                    yield return new WaitForSecondsRealtime(0.05f);
                    if (_controller.Runner.IsAwaitingResponse) _controller.Runner.SubmitAnswer(Answer.No);
                }
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator ReadyIsSentFirstAndNoSessionIsStartedUntilATierIsTapped()
        {
            yield return ReachHome();

            Assert.AreEqual("ready", (string)_host.Sent[0]["type"]);
            Assert.AreEqual(0, _host.OfType("session:start").Count());
            Assert.IsEmpty(WebBridge.EditorStagedHostAbandonJson, "nothing to abandon before the host has a session");
        }

        [UnityTest]
        public IEnumerator EveryMessageCarriesTheEnvelopeAndNoneCarriesAnIdentity()
        {
            yield return ReachHome();
            Click(_refs.TierMediumButton);
            yield return WaitUntil(() => _controller.CurrentPhase == SessionController.Phase.Scored, "Scored");
            yield return AnswerNoUntilSummary();
            yield return WaitUntil(() => _host.OfType("session:end").Any(), "session:end");

            foreach (var m in _host.Sent)
            {
                Assert.AreEqual(1, (int)m["v"]);
                Assert.AreEqual("cognicare-game", (string)m["source"]);
                Assert.AreEqual("oneback", (string)m["gameId"]);
                var text = m.ToString().ToLowerInvariant();
                Assert.That(text, Does.Not.Contain("patient"));
                Assert.That(text, Does.Not.Contain("token"));
            }
        }

        [UnityTest]
        public IEnumerator TappingATierSendsThatTierAndTheBlockStartsOnlyAfterStarted()
        {
            _host.Reply = t => t == "ready" ? FakeHost.Init : null;   // host stays quiet about session:start
            yield return ReachHome();

            Click(_refs.TierHardButton);
            yield return WaitUntil(() => _host.OfType("session:start").Any(), "session:start");

            Assert.AreEqual(3, (int)_host.OfType("session:start").Single()["tier"]);
            Assert.AreEqual(SessionController.Phase.Instructions, _controller.CurrentPhase,
                "no trial may begin before session:started");

            _host.Bridge.OnHostMessage(FakeHost.Started);
            yield return WaitUntil(() => _controller.CurrentPhase == SessionController.Phase.Scored, "Scored");
            Assert.AreEqual(3, _controller.Config.Tier);
        }

        [UnityTest]
        public IEnumerator ASilentHostShowsAThaiErrorOnHomeAndTheNextTapRetries()
        {
            _host.Reply = t => t == "ready" ? FakeHost.Init : null;
            yield return ReachHome();

            Click(_refs.TierEasyButton);
            yield return WaitUntil(() => _refs.InstructionsBodyText.text == Strings.ErrorHostStart,
                "the start-failed message", timeoutSeconds: SessionController.StartTimeoutSeconds + 10f);

            Assert.AreEqual(SessionController.Phase.Instructions, _controller.CurrentPhase);
            Assert.AreEqual(1, _host.OfType("session:start").Count());

            _host.Reply = t => t == "session:start" ? FakeHost.Started : t == "session:end" ? FakeHost.Saved : null;
            Click(_refs.TierEasyButton);

            yield return WaitUntil(() => _controller.CurrentPhase == SessionController.Phase.Scored, "Scored after retry");
            Assert.AreEqual(2, _host.OfType("session:start").Count());
            Assert.AreEqual(string.Empty, _refs.InstructionsBodyText.text, "the error is cleared once the session starts");
        }

        [UnityTest]
        public IEnumerator AHostErrorOnStartFailsAtOnceWithoutWaitingTheFullTimeout()
        {
            _host.Reply = t => t == "ready" ? FakeHost.Init : t == "session:start" ? FakeHost.Error : null;
            yield return ReachHome();

            Click(_refs.TierEasyButton);
            yield return WaitUntil(() => _refs.InstructionsBodyText.text == Strings.ErrorHostStart,
                "the start-failed message", timeoutSeconds: SessionController.StartTimeoutSeconds - 1f);
        }

        [UnityTest]
        public IEnumerator AFinishedSessionSendsOneCompletedEndWithTwentyEventsAndNothingStaysStaged()
        {
            yield return ReachHome();
            Click(_refs.TierEasyButton);
            yield return WaitUntil(() => _controller.CurrentPhase == SessionController.Phase.Scored, "Scored");

            StringAssert.Contains("abandoned", WebBridge.EditorStagedHostAbandonJson,
                "an abandon message is armed as soon as the host has a session");

            yield return AnswerNoUntilSummary();
            yield return WaitUntil(() => _host.OfType("session:end").Any(), "session:end");

            var end = _host.OfType("session:end").Single();
            Assert.AreEqual("completed", (string)end["result"]["status"]);
            Assert.AreEqual(20, ((JArray)end["result"]["events"]).Count);
            Assert.AreEqual("focus", (string)end["result"]["scores"][0]["domain"]);
            Assert.IsNotNull(end["result"]["metrics"]["clinical"]);
            Assert.IsEmpty(WebBridge.EditorStagedHostAbandonJson, "a completed session must not also be abandoned");
            Assert.AreEqual(1, _host.OfType("session:end").Count());
        }

        [UnityTest]
        public IEnumerator ASaveFailureIsSaidPlainlyOnTheSummary()
        {
            _host.Reply = t => t == "ready" ? FakeHost.Init
                : t == "session:start" ? FakeHost.Started
                : t == "session:end" ? FakeHost.Error : null;
            yield return ReachHome();
            Click(_refs.TierEasyButton);
            yield return AnswerNoUntilSummary();

            yield return WaitUntil(() => _refs.SummaryDetailText.text.Contains(Strings.SummarySaveFailed),
                "the save-failed line");
        }

        [UnityTest]
        public IEnumerator ASuccessfulSaveShowsNoFailureLine()
        {
            yield return ReachHome();
            Click(_refs.TierEasyButton);
            yield return AnswerNoUntilSummary();
            yield return WaitUntil(() => _host.OfType("session:end").Any(), "session:end");
            yield return null;
            yield return null;

            StringAssert.DoesNotContain(Strings.SummarySaveFailed, _refs.SummaryDetailText.text);
        }

        [UnityTest]
        public IEnumerator BothExitButtonsSendExit()
        {
            yield return ReachHome();
            Click(_refs.HomeExitButton);
            Assert.AreEqual(1, _host.OfType("exit").Count());

            Click(_refs.TierEasyButton);
            yield return AnswerNoUntilSummary();
            yield return WaitUntil(() => _host.OfType("session:end").Any(), "session:end");
            Click(_refs.SummaryExitButton);

            Assert.AreEqual(2, _host.OfType("exit").Count());
        }

        [UnityTest]
        public IEnumerator InitSettingsAreApplied()
        {
            _host.Reply = t => t == "ready"
                ? "{\"v\":1,\"source\":\"cognicare-host\",\"type\":\"init\",\"settings\":{\"largeText\":false,\"sound\":false},\"locale\":\"th\"}"
                : null;
            AppSettings.SoundEnabled = true;

            yield return ReachHome();

            Assert.IsFalse(AppSettings.SoundEnabled);
        }

        [UnityTest]
        public IEnumerator ABootWithNoInitFromTheHostStillReachesHome()
        {
            _host.Reply = _ => null;   // a page that never answers ready

            _controller.BeginSession();
            yield return WaitUntil(() => _controller.CurrentPhase == SessionController.Phase.Instructions,
                "Home despite no init", timeoutSeconds: SessionController.InitWaitSeconds + 10f);
        }
    }
}
