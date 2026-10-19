using System;
using System.Collections;
using OneBack.Core;
using OneBack.Platform;
using UnityEngine;

namespace OneBack.Telemetry
{
    /// <summary>
    /// Delivers a session to the CogniCare web app as a postMessage session:end, then waits for the
    /// host's session:saved or error. The web app owns the API call and the JWT, so there is no URL,
    /// no retry ladder and no offline queue here: a failed save is reported to the player and dropped.
    ///
    /// ONE session:end PER SESSION. <see cref="Send"/> and the pagehide-staged abandon message are
    /// mutually exclusive - Send disarms the staged one before it posts - so a session that finished
    /// cannot also be reported as abandoned, and a second Send is ignored.
    /// </summary>
    public sealed class PostMessageSink : ITelemetrySink
    {
        public const float SaveTimeoutSeconds = 15f;

        private readonly HostBridge _host;
        private readonly float _saveTimeoutSeconds;
        private bool _endSent;
        private bool _lastOk;

        public PostMessageSink(HostBridge host, float saveTimeoutSeconds = SaveTimeoutSeconds)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _saveTimeoutSeconds = saveTimeoutSeconds;
        }

        public IEnumerator Send(SessionPayload payload, Action<bool> onComplete)
        {
            if (_endSent)
            {
                Debug.LogWarning("[OneBack] session:end already sent for this session; ignoring a second send.");
                onComplete?.Invoke(_lastOk);
                yield break;
            }
            _endSent = true;

            // Disarm first: a pagehide during the wait below must not post a second, "abandoned" end.
            ClearStagedSnapshot();

            string json = BridgeMessages.SessionEnd(payload);
            if (json == null)
            {
                _lastOk = false;
                onComplete?.Invoke(false);
                yield break;
            }

            yield return _host.EndSession(json, _saveTimeoutSeconds, ok => _lastOk = ok);
            onComplete?.Invoke(_lastOk);
        }

        public void StageAbandonSnapshot(SessionPayload payload)
        {
            if (_endSent) return;
            var json = BridgeMessages.SessionEnd(payload, AbandonSnapshot.AbandonedStatus);
            if (json != null) WebBridge.StageHostAbandon(json);
        }

        public void ClearStagedSnapshot() => WebBridge.ClearHostAbandon();
    }
}
