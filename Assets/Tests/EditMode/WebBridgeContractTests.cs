using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    /// <summary>
    /// WHY THIS TEST READS SOURCE FILES AS TEXT.
    ///
    /// The WebGL build module is not installed in this project (only windowsstandalonesupport
    /// exists), so UNITY_WEBGL is never defined and every #if UNITY_WEBGL block in WebBridge.cs is
    /// not merely untested - it is not compiled. No syntax check, no type check, no name resolution.
    /// The classic failure that follows is NAME DRIFT: somebody renames the jslib function or the
    /// extern, nothing anywhere complains, and the defect surfaces as "function not found" in a
    /// browser, months later, on a tablet, with a patient waiting.
    ///
    /// Reading both files as text is not elegant, but it is the only check available in this project
    /// that can see that failure, and it costs milliseconds in the EditMode suite. It deliberately
    /// asserts BOTH directions: an extern with no jslib function, and a jslib function nothing
    /// calls.
    ///
    /// This fixture uses System.IO only - no UnityEngine - so it stays inside the engine-free
    /// EditMode suite.
    /// </summary>
    public class WebBridgeContractTests
    {
        private const string JslibRelative = "Assets/Plugins/WebGL/OneBackBridge.jslib";
        private const string BridgeRelative = "Assets/Scripts/Platform/WebBridge.cs";

        // ---------------------------------------------------------------- the contract

        [Test]
        public void EveryExternHasAJslibFunctionAndEveryJslibFunctionHasAnExtern()
        {
            var exported = JslibExports(ReadProjectFile(JslibRelative));
            var externs = InternalExterns(ReadProjectFile(BridgeRelative));

            Assert.IsNotEmpty(exported, "no exported functions were found in " + JslibRelative);
            Assert.IsNotEmpty(externs, "no [DllImport(\"__Internal\")] externs were found in " + BridgeRelative);

            var missingInJslib = externs.Except(exported).OrderBy(n => n).ToList();
            var missingInCSharp = exported.Except(externs).OrderBy(n => n).ToList();

            // BOTH directions are reported in ONE assertion on purpose. A rename breaks the pair in
            // both directions at once, and two sequential asserts would show only the first - which
            // is exactly the half a reader would then "fix" while leaving an orphan behind.
            var problems = new List<string>();

            if (missingInJslib.Count > 0)
                problems.Add(
                    "declared [DllImport(\"__Internal\")] in " + BridgeRelative + " but NOT exported " +
                    "by " + JslibRelative + ": " + Join(missingInJslib) + " -- in a WebGL player " +
                    "that is a link-time 'function not found'");

            if (missingInCSharp.Count > 0)
                problems.Add(
                    "exported by " + JslibRelative + " but NOT declared in " + BridgeRelative + ": " +
                    Join(missingInCSharp) + " -- either the managed caller was renamed and the " +
                    "JavaScript was not, or dead JavaScript is being shipped into the build");

            Assert.IsEmpty(problems,
                "the .jslib and its externs have drifted apart. Nothing in this project compiles the " +
                "#if UNITY_WEBGL code path, so this test is the only thing that can see it. " +
                string.Join(" | ", problems));
        }

        /// <summary>
        /// A declared-but-never-called extern is the half of name drift that set equality cannot
        /// see: the pair matches, and the function is simply unreachable. Every extern must appear
        /// at least twice in the file - once declared, once called.
        /// </summary>
        [Test]
        public void EveryExternIsActuallyCalledFromManagedCode()
        {
            string bridge = ReadProjectFile(BridgeRelative);

            foreach (var name in InternalExterns(bridge))
            {
                int uses = Regex.Matches(bridge, @"\b" + Regex.Escape(name) + @"\b").Count;
                Assert.Greater(uses, 1,
                    "extern '" + name + "' is declared in " + BridgeRelative + " but never called, " +
                    "so the browser behaviour it wraps can never happen.");
            }
        }

        /// <summary>
        /// EntryPoint= would decouple the C# method name from the exported symbol, which would make
        /// every assertion in this fixture meaningless while still passing. Refuse it outright
        /// rather than trying to parse it.
        /// </summary>
        [Test]
        public void NoDllImportRemapsItsEntryPointBehindThisTestsBack()
        {
            string bridge = ReadProjectFile(BridgeRelative);

            Assert.IsFalse(Regex.IsMatch(bridge, @"DllImport\s*\(\s*""__Internal""[^)]*EntryPoint"),
                BridgeRelative + " uses DllImport(..., EntryPoint = ...), which breaks the " +
                "name-for-name matching this fixture relies on. Either drop EntryPoint or teach " +
                "this test to read it.");
        }

        /// <summary>
        /// The unmarshalling side of the same unverifiable block. PtrToStringAuto is UTF-16 on
        /// Windows and the jslib writes UTF-8, so a pure-ASCII query string would survive either
        /// way - the defect only appears once a percent-decoded Thai value arrives. See
        /// BridgeStringMarshallingTests for the behavioural proof that these two differ.
        /// </summary>
        [Test]
        public void TheQueryStringIsUnmarshalledAsUtf8NotAuto()
        {
            string bridge = ReadProjectFile(BridgeRelative);

            Assert.IsTrue(bridge.Contains("Marshal.PtrToStringUTF8"),
                BridgeRelative + " does not use Marshal.PtrToStringUTF8. The jslib writes UTF-8 " +
                "via stringToUTF8.");
            Assert.IsFalse(bridge.Contains("PtrToStringAuto"),
                BridgeRelative + " uses Marshal.PtrToStringAuto, which is UTF-16 on Windows and " +
                "would mojibake any non-ASCII patient_id.");
        }

        /// <summary>
        /// Spec 9.3's abandoned-session beacon. application/json is not a CORS-safelisted request
        /// content type, so a cross-origin beacon with that type needs a preflight - and a beacon
        /// fired during unload cannot wait for one. The payload is then dropped with no error, which
        /// is precisely the partial data the spec says must arrive labelled as partial.
        /// </summary>
        [Test]
        public void TheBeaconUsesACorsSafelistedContentType()
        {
            string jslib = ReadProjectFile(JslibRelative);

            Assert.IsTrue(jslib.Contains("text/plain"),
                JslibRelative + " does not send the beacon as text/plain. Only text/plain, " +
                "application/x-www-form-urlencoded and multipart/form-data are CORS-safelisted.");
            Assert.IsFalse(jslib.Contains("application/json"),
                JslibRelative + " sends the abandoned-session beacon as application/json, which " +
                "requires a CORS preflight the unload path cannot wait for. The payload is then " +
                "discarded silently.");
        }

        /// <summary>
        /// Spec 9.3's blur handling cannot be built on a callback or a poll. While a tab is hidden
        /// the browser stops requestAnimationFrame, so Unity's player loop is suspended: by the time
        /// anything managed runs again, document.hidden is already false. Only a latch set by the
        /// visibilitychange event - which fires while the page is still running - survives that.
        /// Assert the latch exists and that no SendMessage-into-Unity callback has crept back in.
        /// </summary>
        [Test]
        public void VisibilityIsLatchedInJavaScriptRatherThanPushedIntoUnity()
        {
            string jslib = ReadProjectFile(JslibRelative);

            Assert.IsTrue(jslib.Contains("visibilitychange"),
                JslibRelative + " does not listen for visibilitychange at all.");
            Assert.IsFalse(jslib.Contains("SendMessage"),
                JslibRelative + " calls SendMessage back into Unity. That needs the player loop to " +
                "be running, which it is not while the tab is hidden, and it needs a global " +
                "unityInstance, which Unity 6's Default template does not guarantee.");
            Assert.IsFalse(Regex.IsMatch(jslib, @"return\s+document\.hidden"),
                JslibRelative + " returns document.hidden directly. An instantaneous poll can never " +
                "observe the hidden period, because the player loop only resumes once the tab is " +
                "visible again.");
        }

        // ---------------------------------------------------------------- the importer

        /// <summary>
        /// A .jslib whose importer has WebGL disabled is silently not linked into the build - the
        /// same "function not found" failure, with no symbol to blame. Asserted on the .meta text
        /// because the PluginImporter API is not reachable from this engine-free assembly, and
        /// because the .meta is what is actually committed.
        /// </summary>
        [Test]
        public void TheJslibImporterEnablesWebGl()
        {
            string meta = ReadProjectFile(JslibRelative + ".meta");

            Assert.IsTrue(meta.Contains("PluginImporter"),
                JslibRelative + ".meta is not a PluginImporter, so Unity is not treating the file " +
                "as a native plugin at all. Actual head of the meta: " + Head(meta));

            var webgl = Regex.Match(
                meta,
                @"first:\s*\r?\n\s*WebGL:\s*WebGL\s*\r?\n\s*second:\s*\r?\n\s*enabled:\s*(\d+)");

            Assert.IsTrue(webgl.Success,
                JslibRelative + ".meta has no WebGL entry in platformData, so the plugin is not " +
                "enabled for the only platform this project ships to. Actual platformData: " +
                Section(meta, "platformData"));

            Assert.AreEqual("1", webgl.Groups[1].Value,
                JslibRelative + ".meta has WebGL enabled: " + webgl.Groups[1].Value +
                ". A disabled .jslib is not linked and every extern in WebBridge.cs fails at " +
                "runtime with nothing to blame.");
        }

        // ---------------------------------------------------------------- extraction

        /// <summary>
        /// Names of the functions the .jslib merges into LibraryManager.library. Scanned with brace
        /// depth tracking rather than a line regex so that object literals inside the function
        /// bodies (a Blob's { type: ... }, for instance) cannot be mistaken for exports.
        /// </summary>
        internal static HashSet<string> JslibExports(string source)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            var unclassified = new List<string>();

            int depth = 0;
            string pendingKey = null;
            var token = new System.Text.StringBuilder();

            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];

                // Comments.
                if (c == '/' && i + 1 < source.Length && source[i + 1] == '/')
                {
                    while (i < source.Length && source[i] != '\n') i++;
                    continue;
                }
                if (c == '/' && i + 1 < source.Length && source[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < source.Length && !(source[i] == '*' && source[i + 1] == '/')) i++;
                    i++;
                    continue;
                }

                // String literals.
                if (c == '"' || c == '\'' || c == '`')
                {
                    char quote = c;
                    i++;
                    while (i < source.Length && source[i] != quote)
                    {
                        if (source[i] == '\\') i++;
                        i++;
                    }
                    token.Clear();
                    continue;
                }

                if (c == '{') { depth++; token.Clear(); continue; }
                if (c == '}') { depth--; token.Clear(); continue; }

                if (depth != 1)
                {
                    token.Clear();
                    continue;
                }

                if (c == '_' || c == '$' || char.IsLetterOrDigit(c))
                {
                    token.Append(c);
                    continue;
                }

                if (c == ':' && token.Length > 0)
                {
                    pendingKey = token.ToString();
                    token.Clear();

                    string rest = source.Substring(i + 1).TrimStart();
                    bool isFunction = rest.StartsWith("function", StringComparison.Ordinal) ||
                                      rest.StartsWith("(", StringComparison.Ordinal) ||
                                      rest.StartsWith("async", StringComparison.Ordinal);

                    // Emscripten metadata keys are not exported symbols.
                    bool metadata = pendingKey.StartsWith("$", StringComparison.Ordinal) ||
                                    pendingKey.EndsWith("__deps", StringComparison.Ordinal) ||
                                    pendingKey.EndsWith("__postset", StringComparison.Ordinal) ||
                                    pendingKey.EndsWith("__sig", StringComparison.Ordinal) ||
                                    pendingKey.EndsWith("__docs", StringComparison.Ordinal);

                    if (metadata) { /* ignored on purpose */ }
                    else if (isFunction) result.Add(pendingKey);
                    else unclassified.Add(pendingKey);

                    continue;
                }

                token.Clear();
            }

            Assert.IsEmpty(unclassified,
                "these top-level keys in the .jslib are neither functions nor recognised Emscripten " +
                "metadata, so this fixture cannot tell whether they are exported symbols: " +
                Join(unclassified) + ". Keep the .jslib to plain 'name: function () {}' entries, or " +
                "extend JslibExports.");

            return result;
        }

        /// <summary>Method names declared [DllImport("__Internal")] in the given C# source.</summary>
        internal static HashSet<string> InternalExterns(string source)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);

            foreach (Match m in Regex.Matches(
                         source,
                         @"\[DllImport\s*\(\s*""__Internal""\s*\)\s*\][^;(]*?\bextern\b[^;(]*?(\w+)\s*\(",
                         RegexOptions.Singleline))
            {
                result.Add(m.Groups[1].Value);
            }

            return result;
        }

        // ---------------------------------------------------------------- plumbing

        private static string ReadProjectFile(string relative)
        {
            string full = Path.Combine(ProjectRoot(), relative.Replace('/', Path.DirectorySeparatorChar));
            Assert.IsTrue(File.Exists(full), "expected file does not exist: " + full);
            return File.ReadAllText(full);
        }

        /// <summary>
        /// Finds the project root without UnityEngine. Application.dataPath would be the obvious
        /// answer but would pull an engine reference into the engine-free EditMode assembly, so this
        /// walks up from both the working directory and the compiled test assembly's own location
        /// looking for the pair of folders that only a Unity project root has.
        /// </summary>
        private static string ProjectRoot()
        {
            var starts = new List<string> { Directory.GetCurrentDirectory() };

            string asm = typeof(WebBridgeContractTests).Assembly.Location;
            if (!string.IsNullOrEmpty(asm)) starts.Add(Path.GetDirectoryName(asm));

            foreach (var start in starts)
            {
                string dir = start;
                while (!string.IsNullOrEmpty(dir))
                {
                    if (Directory.Exists(Path.Combine(dir, "Assets")) &&
                        Directory.Exists(Path.Combine(dir, "ProjectSettings")))
                        return dir;

                    dir = Path.GetDirectoryName(dir);
                }
            }

            throw new AssertionException(
                "could not locate the Unity project root from any of: " + Join(starts));
        }

        private static string Join(IEnumerable<string> names) =>
            names == null || !names.Any() ? "(none)" : string.Join(", ", names);

        private static string Head(string text) =>
            text.Length <= 200 ? text : text.Substring(0, 200);

        private static string Section(string text, string key)
        {
            int at = text.IndexOf(key, StringComparison.Ordinal);
            if (at < 0) return "(no '" + key + "' in the file)";
            return text.Substring(at, Math.Min(400, text.Length - at));
        }
    }
}
