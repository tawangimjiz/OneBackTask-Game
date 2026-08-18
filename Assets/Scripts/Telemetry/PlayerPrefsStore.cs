using UnityEngine;

namespace OneBack.Telemetry
{
    /// <summary>
    /// The offline queue's storage on a real player. Four one-line methods on purpose: everything
    /// that can be reasoned about lives in <see cref="OfflineQueue"/>, in OneBack.Core, where an
    /// EditMode test can drive it without an engine.
    ///
    /// <para>
    /// WHAT SAVE() DOES AND DOES NOT GUARANTEE ON WEBGL. PlayerPrefs maps to IndexedDB (spec 5).
    /// <c>PlayerPrefs.Save()</c> hands the data to the browser's asynchronous storage; it returns
    /// before the bytes have landed and there is no completion signal anywhere in the chain that
    /// managed code could wait on. So a tab closed in the same frame as a Save() may still lose the
    /// write, and the browser may evict the whole store later regardless. Two consequences, both
    /// deliberate in this design:
    /// </para>
    /// <list type="bullet">
    /// <item>The queue saves at EVERY mutation instead of batching, so the window between "we decided
    /// to keep this" and "we asked the browser to keep this" is as short as it can be made.</item>
    /// <item>Nothing downstream may treat a queued session as delivered, or even as stored. The queue
    /// raises the odds; the only thing that proves delivery is the platform acknowledging a POST.</item>
    /// </list>
    /// </summary>
    public sealed class PlayerPrefsStore : IPersistentStore
    {
        public string GetString(string key, string fallback) => PlayerPrefs.GetString(key, fallback);

        public void SetString(string key, string value) => PlayerPrefs.SetString(key, value);

        public void DeleteKey(string key) => PlayerPrefs.DeleteKey(key);

        public void Save() => PlayerPrefs.Save();
    }
}
