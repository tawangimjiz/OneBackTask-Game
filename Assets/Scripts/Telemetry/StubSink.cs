using System;
using System.Collections;
using Newtonsoft.Json;
using OneBack.Core;
using UnityEngine;

namespace OneBack.Telemetry
{
    /// <summary>
    /// Logs the payload and reports success. Used until the backend endpoint exists - see
    /// structure.md open item 3.
    ///
    /// <para>
    /// It reports SUCCESS, which means a session run against this sink never reaches the offline
    /// queue and never stages a beacon anywhere real. That is correct for a stub - there is nothing
    /// to retry towards - but it also means NOTHING RUN AGAINST STUBSINK IS EVIDENCE THAT DELIVERY
    /// WORKS. The staged snapshot is recorded on this object only, deliberately: staging a beacon at
    /// a nonexistent endpoint would fire real network requests at page close for no reason.
    /// </para>
    /// </summary>
    public sealed class StubSink : ITelemetrySink
    {
        public string LastJson { get; private set; }

        /// <summary>The most recent snapshot handed to <see cref="StageAbandonSnapshot"/>.</summary>
        public string LastStagedJson { get; private set; }

        /// <summary>How many times <see cref="ClearStagedSnapshot"/> has been called.</summary>
        public int ClearCount { get; private set; }

        public IEnumerator Send(SessionPayload payload, Action<bool> onComplete)
        {
            LastJson = JsonConvert.SerializeObject(payload, Formatting.Indented);
            Debug.Log($"[OneBack] Telemetry (stub):\n{LastJson}");
            yield return null;
            ClearStagedSnapshot();
            onComplete?.Invoke(true);
        }

        public void StageAbandonSnapshot(SessionPayload payload)
        {
            // Serialised through the shared helper so the stub's snapshot has the same shape - and
            // the same "does not mutate the caller's payload" property - as the real sink's.
            LastStagedJson = AbandonSnapshot.Serialize(payload);
        }

        public void ClearStagedSnapshot()
        {
            LastStagedJson = null;
            ClearCount++;
        }
    }
}
