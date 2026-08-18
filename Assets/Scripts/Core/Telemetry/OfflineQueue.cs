using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace OneBack.Telemetry
{
    /// <summary>
    /// FIFO of undelivered session payloads. Everything here is policy - order, the cap, what happens
    /// when the cap is hit, how entries are encoded - and none of it needs the engine, so it lives in
    /// OneBack.Core and is tested in EditMode. Only <see cref="IPersistentStore"/> touches the player.
    ///
    /// <para>
    /// BEST EFFORT, AND THAT IS A PROPERTY OF THE PLATFORM, NOT A SHORTCUT. On WebGL, PlayerPrefs maps
    /// to IndexedDB (spec 5), which the browser may clear whenever it likes and whose writes are
    /// scheduled rather than awaited. This queue improves the odds that a session survives a bad
    /// network; it cannot guarantee it, and nothing downstream should assume it did. What this class
    /// CAN promise is that it never destroys an entry quietly: every loss - eviction at the cap,
    /// an unreadable stored blob - is reported through <see cref="_onDataLoss"/> at error severity and
    /// counted in a durable ledger that outlives the session that lost it
    /// (<see cref="EvictionCount"/>).
    /// </para>
    ///
    /// <para>
    /// ENCODING. Entries are stored as a JSON array of strings, serialised by the same library that
    /// produced the payloads. The plan's original design joined entries with U+001F and "escaped" any
    /// occurrence inside a payload by replacing it with the six literal characters backslash-u-0-0-1-F,
    /// which <c>Load</c> never reversed, so an entry containing the separator would come back a DIFFERENT
    /// STRING than went in, silently. That is corruption, not escaping. A JSON array removes the
    /// question rather than answering it: there is no delimiter that can appear in the data, escaping
    /// and unescaping are the library's problem, and the round trip is exact for control characters,
    /// quotes, backslashes and Thai alike (see OfflineQueueTests).
    /// </para>
    /// </summary>
    public sealed class OfflineQueue
    {
        /// <summary>
        /// Oldest entries are evicted beyond this. Sized against measured payloads rather than
        /// guessed - see TelemetryStorageBudgetTests, which fails if a full queue would outgrow the
        /// storage budget. Raising it is a storage decision that must re-run that measurement.
        /// </summary>
        public const int MaxSessions = 20;

        public const string EntriesKey = "oneback_offline_queue";

        /// <summary>Durable ledger of how many completed sessions this device has destroyed.</summary>
        public const string EvictionCountKey = "oneback_offline_evictions";

        /// <summary>
        /// Where an unreadable queue blob is moved instead of being overwritten. It is almost
        /// certainly unrecoverable, but "almost certainly" is not "certainly" and the alternative is
        /// deleting a patient's only remaining copy to tidy up.
        /// </summary>
        public const string QuarantineKey = "oneback_offline_queue_corrupt";

        private readonly IPersistentStore _store;
        private readonly Action<string> _onDataLoss;

        private List<string> _entries;

        /// <param name="store">Where entries live. Required.</param>
        /// <param name="onDataLoss">
        /// Called with a human-readable description whenever data is destroyed or found unreadable.
        /// The caller is expected to route this to something at ERROR severity - in OneBack.Runtime
        /// that is Debug.LogError (see TelemetryQueue). Injected because Core cannot see UnityEngine.
        /// </param>
        public OfflineQueue(IPersistentStore store, Action<string> onDataLoss = null)
        {
            if (store == null) throw new ArgumentNullException(nameof(store));
            _store = store;
            _onDataLoss = onDataLoss ?? (_ => { });
        }

        private List<string> Entries
        {
            get
            {
                if (_entries == null) Load();
                return _entries;
            }
        }

        public int Count => Entries.Count;

        /// <summary>
        /// How many sessions this device has dropped at the cap, ever. Read straight from the store,
        /// so it reflects losses from earlier sessions and earlier page loads: a boot can say
        /// "N sessions were destroyed before this one". A number that survives is the difference
        /// between a known gap in a patient's record and an invisible one.
        /// </summary>
        public int EvictionCount
        {
            get
            {
                var raw = _store.GetString(EvictionCountKey, "0");
                return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
                    ? n
                    : 0;
            }
        }

        /// <summary>
        /// Appends one serialised session. Writes through to the store immediately: batching would
        /// mean the queue is at its least durable exactly when it matters most.
        /// Null or empty input is ignored - there is nothing to deliver.
        /// </summary>
        public void Enqueue(string json)
        {
            if (string.IsNullOrEmpty(json)) return;

            var entries = Entries;
            entries.Add(json);

            while (entries.Count > MaxSessions)
            {
                var evicted = entries[0];
                entries.RemoveAt(0);
                RecordEviction(evicted);
            }

            Save();
        }

        /// <summary>Every queued entry, oldest first. A copy: callers cannot mutate the queue.</summary>
        public IReadOnlyList<string> PeekAll() => new List<string>(Entries);

        public void RemoveFirst()
        {
            var entries = Entries;
            if (entries.Count == 0) return;
            entries.RemoveAt(0);
            Save();
        }

        /// <summary>
        /// Drops every queued entry. Does NOT reset <see cref="EvictionCount"/>: that ledger records
        /// data this device destroyed, and clearing the queue does not un-destroy it.
        /// </summary>
        public void Clear()
        {
            _entries = new List<string>();
            _store.DeleteKey(EntriesKey);
            _store.Save();
        }

        private void RecordEviction(string evicted)
        {
            var next = EvictionCount + 1;
            _store.SetString(EvictionCountKey, next.ToString(CultureInfo.InvariantCulture));
            _store.Save();

            _onDataLoss(
                $"Offline queue full at {MaxSessions} sessions: DESTROYED the oldest queued session, " +
                $"which will never reach the platform. {Describe(evicted)} " +
                $"Sessions destroyed on this device so far: {next}.");
        }

        /// <summary>
        /// Names what was lost. Identity first, because "session 3f2a for patient HN-4471" is
        /// actionable and "an entry" is not; falls back to size when the entry is not readable JSON.
        /// </summary>
        private static string Describe(string entry)
        {
            if (string.IsNullOrEmpty(entry)) return "The entry was empty.";

            try
            {
                var o = JObject.Parse(entry);
                var sessionId = (string)o["session_id"];
                var patientId = (string)o["patient_id"];
                if (!string.IsNullOrEmpty(sessionId) || !string.IsNullOrEmpty(patientId))
                {
                    return $"Lost session_id={sessionId ?? "(absent)"} " +
                           $"patient_id={patientId ?? "(absent)"} ({entry.Length} chars).";
                }
            }
            catch (JsonException)
            {
                // Falls through to the size-only description below.
            }

            return $"The lost entry carried no session_id or patient_id ({entry.Length} chars).";
        }

        private void Load()
        {
            var raw = _store.GetString(EntriesKey, string.Empty);
            if (string.IsNullOrEmpty(raw))
            {
                _entries = new List<string>();
                return;
            }

            try
            {
                _entries = JsonConvert.DeserializeObject<List<string>>(raw) ?? new List<string>();
            }
            catch (JsonException ex)
            {
                // Quarantine rather than overwrite: whatever this is, it is the only copy.
                _entries = new List<string>();
                _store.SetString(QuarantineKey, raw);
                _store.Save();
                _onDataLoss(
                    $"Offline queue was unreadable and has been quarantined under " +
                    $"'{QuarantineKey}' ({raw.Length} chars): {ex.Message}. Any sessions it held " +
                    $"are not recoverable by this build.");
            }
        }

        private void Save()
        {
            _store.SetString(EntriesKey, JsonConvert.SerializeObject(_entries));
            _store.Save();
        }
    }
}
