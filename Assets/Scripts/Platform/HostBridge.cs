using System;
using System.Collections;
using System.Runtime.InteropServices;
using OneBack.Telemetry;
using UnityEngine;

namespace OneBack.Platform
{
    /// <summary>
    /// The game's side of the CogniCare postMessage contract. The web app owns every API call and the
    /// JWT; the game only sends messages and waits for the host's replies. See
    /// <see cref="BridgeMessages"/> for the wire shapes and CogniCare docs/GAME_BRIDGE.md for the flow.
    ///
    /// Plain class, not a MonoBehaviour: <see cref="CogniCareBridge"/> is the thin GameObject the
    /// browser's SendMessage needs, and forwards into <see cref="OnHostMessage"/>. Keeping the logic
    /// here lets PlayMode tests drive it with a fake transport and no browser.
    /// </summary>
    public sealed class HostBridge
    {
        private readonly Action<string> _transport;
        private readonly Func<float> _clock;

        public HostMessage Init { get; private set; }
        public string StartedSessionId { get; private set; }
        public bool Saved { get; private set; }
        public string ErrorMessage { get; private set; }

        /// <summary>Raised every time an init message arrives (it may arrive after the boot wait).</summary>
        public event Action<HostMessage> InitReceived;

        public HostBridge(Action<string> transport, Func<float> clock = null)
        {
            _transport = transport ?? (_ => { });
            _clock = clock ?? (() => Time.realtimeSinceStartup);
        }

        public void Send(string json)
        {
            Log("game -> host", json);
            _transport(json);
        }

        public void SendReady() => Send(BridgeMessages.Ready());

        public void SendExit() => Send(BridgeMessages.Exit());

        /// <summary>Called by CogniCareBridge.OnHostMessage with whatever the browser forwarded.</summary>
        public void OnHostMessage(string json)
        {
            var msg = BridgeMessages.ParseHost(json);
            if (msg == null)
            {
                Log("host -> game (ignored, malformed)", json);
                return;
            }
            Log("host -> game", json);

            switch (msg.Type)
            {
                case BridgeMessages.HostInit:
                    Init = msg;
                    InitReceived?.Invoke(msg);
                    break;
                case BridgeMessages.HostSessionStarted:
                    StartedSessionId = msg.SessionId;
                    break;
                case BridgeMessages.HostSessionSaved:
                    Saved = true;
                    break;
                case BridgeMessages.HostError:
                    ErrorMessage = msg.Message;
                    break;
            }
        }

        /// <summary>Waits up to <paramref name="timeoutSeconds"/> for init. Returns whether it arrived.</summary>
        public IEnumerator AwaitInit(float timeoutSeconds)
        {
            float deadline = _clock() + timeoutSeconds;
            while (Init == null && _clock() < deadline) yield return null;
        }

        /// <summary>
        /// Sends session:start and waits for session:started. <paramref name="done"/> gets true on
        /// started, false on an error message or when <paramref name="timeoutSeconds"/> passes.
        /// </summary>
        public IEnumerator StartSession(int tier, float timeoutSeconds, Action<bool> done)
        {
            StartedSessionId = null;
            ErrorMessage = null;
            Send(BridgeMessages.SessionStart(tier));

            float deadline = _clock() + timeoutSeconds;
            while (StartedSessionId == null && ErrorMessage == null && _clock() < deadline)
                yield return null;

            done?.Invoke(StartedSessionId != null);
        }

        /// <summary>
        /// Sends an already-built session:end and waits for session:saved or error. Returns true only
        /// on saved. There is no offline queue: a failure is reported to the player, not retried.
        /// </summary>
        public IEnumerator EndSession(string endJson, float timeoutSeconds, Action<bool> done)
        {
            Saved = false;
            ErrorMessage = null;
            Send(endJson);

            float deadline = _clock() + timeoutSeconds;
            while (!Saved && ErrorMessage == null && _clock() < deadline) yield return null;

            done?.Invoke(Saved);
        }

        private static void Log(string direction, string json)
        {
            // The host drops a malformed message with no error anywhere, so every message is logged
            // in the Editor and in Development builds, where it can actually be read.
            if (Debug.isDebugBuild) Debug.Log($"[OneBack bridge] {direction}: {json}");
        }
    }

    /// <summary>
    /// The GameObject the host page reaches. The name is fixed by CogniCareBridge.jslib, which calls
    /// SendMessage('CogniCareBridge', 'OnHostMessage', json).
    /// </summary>
    public sealed class CogniCareBridge : MonoBehaviour
    {
        public const string ObjectName = "CogniCareBridge";

        public HostBridge Bridge { get; private set; }

        /// <summary>Creates the GameObject, starts the browser listener once, and returns the bridge.</summary>
        public static HostBridge Install()
        {
            var go = new GameObject(ObjectName);
            var component = go.AddComponent<CogniCareBridge>();
            component.Bridge = new HostBridge(CogniCareNative.Send);
            CogniCareNative.Listen();
            return component.Bridge;
        }

        // Called by the browser through SendMessage, so the name and signature are the contract.
        public void OnHostMessage(string json) => Bridge?.OnHostMessage(json);
    }

    internal static class CogniCareNative
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void CogniCareSend(string json);
        [DllImport("__Internal")] private static extern void CogniCareListen();

        public static void Send(string json) => CogniCareSend(json);
        public static void Listen() => CogniCareListen();
#else
        public static void Send(string json) { }
        public static void Listen() { }
#endif
    }
}
