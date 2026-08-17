using NUnit.Framework;
using OneBack.Core;
using OneBack.Platform;

namespace OneBack.Tests
{
    /// <summary>
    /// WebBridge has two halves and only one of them can be compiled in this project: the WebGL
    /// build module is not installed, so UNITY_WEBGL is never defined and the #if branch that talks
    /// to the browser does not exist as far as the compiler is concerned. This fixture covers the
    /// half that DOES compile - the Editor stand-ins - because that is the code every headless test
    /// run and every in-Editor play session actually executes.
    ///
    /// The shape of the uncompiled half is covered instead by WebBridgeContractTests in the EditMode
    /// suite, which reads both files as text.
    /// </summary>
    public class WebBridgeEditorPathTests
    {
        private string _savedOverride;

        [SetUp]
        public void SetUp()
        {
            _savedOverride = WebBridge.EditorQueryOverride;
            WebBridge.ConsumeHiddenLatch();
        }

        [TearDown]
        public void TearDown()
        {
            WebBridge.EditorQueryOverride = _savedOverride;
            WebBridge.ConsumeHiddenLatch();
        }

        [Test]
        public void OutsideAWebGlPlayerTheQueryStringComesFromTheEditorOverride()
        {
            WebBridge.EditorQueryOverride = "?patient_id=unit-test&tier=3";
            Assert.AreEqual("?patient_id=unit-test&tier=3", WebBridge.GetQueryString());
        }

        /// <summary>
        /// The default has to boot a usable session on its own, or every Editor play session starts
        /// on the clinician-facing hard-fail screen and developers learn to ignore it.
        /// </summary>
        [Test]
        public void TheDefaultEditorOverrideBootsAValidSession()
        {
            var ctx = SessionContext.FromQueryString(_savedOverride);
            Assert.IsTrue(ctx.IsValid, "default EditorQueryOverride was: " + _savedOverride +
                                       " / error: " + ctx.ValidationError);
            Assert.IsFalse(ctx.TierDefaulted, "the default override should name a real tier");
        }

        [Test]
        public void SendBeaconOutsideAWebGlPlayerDoesNotThrowOnAnyInput()
        {
            Assert.DoesNotThrow(() => WebBridge.SendBeacon("https://example.invalid/x", "{}"));
            Assert.DoesNotThrow(() => WebBridge.SendBeacon(null, null));
            Assert.DoesNotThrow(() => WebBridge.SendBeacon("", ""));
        }

        [Test]
        public void InstallHiddenLatchOutsideAWebGlPlayerIsASafeNoOp()
        {
            Assert.DoesNotThrow(WebBridge.InstallHiddenLatch);
            Assert.IsFalse(WebBridge.ConsumeHiddenLatch(),
                "installing the latch must not itself report a hidden tab");
        }

        [Test]
        public void TheLatchStartsClear()
        {
            Assert.IsFalse(WebBridge.ConsumeHiddenLatch());
        }

        /// <summary>
        /// The latch is consume-once: Task 15 polls it every frame and must not invalidate every
        /// remaining trial off a single blur.
        /// </summary>
        [Test]
        public void TheSimulatedLatchIsReadableExactlyOnce()
        {
            WebBridge.SimulateTabHiddenForTesting();

            Assert.IsTrue(WebBridge.ConsumeHiddenLatch());
            Assert.IsFalse(WebBridge.ConsumeHiddenLatch());
        }

        [Test]
        public void TwoHidesBeforeASingleReadStillReportOnlyOnce()
        {
            WebBridge.SimulateTabHiddenForTesting();
            WebBridge.SimulateTabHiddenForTesting();

            Assert.IsTrue(WebBridge.ConsumeHiddenLatch());
            Assert.IsFalse(WebBridge.ConsumeHiddenLatch());
        }
    }
}
