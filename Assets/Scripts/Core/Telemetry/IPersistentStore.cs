namespace OneBack.Telemetry
{
    /// <summary>
    /// The one engine-shaped thing the offline queue needs: somewhere to put a string that is still
    /// there after the tab is closed. Deliberately the smallest surface that maps 1:1 onto
    /// <c>PlayerPrefs</c>, so the real implementation (OneBack.Runtime.PlayerPrefsStore) is four
    /// one-line methods with nothing to get wrong, and the queue's policy - FIFO, the cap, eviction,
    /// the encoding - is pure C# that an EditMode test can drive in microseconds against a dictionary.
    ///
    /// <para>
    /// DURABILITY IS BEST EFFORT AND THE INTERFACE CANNOT PROMISE OTHERWISE. On WebGL, PlayerPrefs
    /// maps to IndexedDB (spec 5): <see cref="Save"/> SCHEDULES a write, it does not block until the
    /// bytes have landed, and the browser may clear the store at any time. So <see cref="Save"/> means
    /// "ask for this to be persisted as soon as possible", never "it is persisted". The queue calls it
    /// at every mutation rather than batching, because the moment the queue exists to survive - a
    /// closed tab, a crash, a reload - is exactly the moment an unwritten batch is lost.
    /// </para>
    /// </summary>
    public interface IPersistentStore
    {
        /// <summary>Reads a key, returning <paramref name="fallback"/> when it is absent.</summary>
        string GetString(string key, string fallback);

        void SetString(string key, string value);

        void DeleteKey(string key);

        /// <summary>Requests a flush to durable storage. See the type comment: this is a request.</summary>
        void Save();
    }
}
