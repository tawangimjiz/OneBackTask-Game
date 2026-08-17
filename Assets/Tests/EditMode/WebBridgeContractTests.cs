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
        /// see: the pair matches, and the function is simply unreachable.
        ///
        /// THIS TEST WAS SATISFIED BY A CODE COMMENT. It used to count occurrences of the bare symbol
        /// across the whole file and require more than one. A reviewer deleted the ONLY real call -
        /// `var ptr = OneBackGetQueryString();` replaced with `IntPtr.Zero` - and the suite stayed
        /// fully green, because the name still occurred on the declaration and in a `//` comment two
        /// lines above. The consequence had it been real: GetQueryString() returns empty in a WebGL
        /// build, so EVERY patient hits spec 9.3's missing-patient_id hard fail, and the one test that
        /// exists to catch that says nothing. Margins were 3, 3, 2 and 2 occurrences per symbol.
        ///
        /// It now counts CALL SITES in code with comments and string literals blanked out, and
        /// subtracts the declaration itself by position rather than by guessing at a count.
        /// </summary>
        [Test]
        public void EveryExternIsActuallyCalledFromManagedCode()
        {
            string bridge = ReadProjectFile(BridgeRelative);
            string codeOnly = BlankOut(bridge, cSharp: true, blankStringLiterals: true);

            var declarations = ExternDeclarations(bridge);
            Assert.IsNotEmpty(declarations,
                "no [DllImport(\"__Internal\")] externs were found in " + BridgeRelative);

            foreach (var declaration in declarations)
            {
                var calls = Regex.Matches(codeOnly, @"\b" + Regex.Escape(declaration.Name) + @"\s*\(")
                    .Cast<Match>()
                    .Where(m => m.Index != declaration.NameIndex)
                    .ToList();

                Assert.IsNotEmpty(calls,
                    "extern '" + declaration.Name + "' is declared in " + BridgeRelative + " but is " +
                    "never CALLED from executable code, so the browser behaviour it wraps can never " +
                    "happen. Occurrences in comments and string literals do not count - that is " +
                    "exactly the hole this test used to have.");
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
        /// Names matching is not enough: the ARITY has to match too.
        ///
        /// The name guard catches a rename. It says nothing about a jslib function that grows a
        /// parameter while its extern does not, or the reverse. In a WebGL build that is not a link
        /// error - the call still resolves - the callee simply reads a garbage argument or undefined,
        /// and the failure surfaces as wrong behaviour rather than as a crash. Since nothing in this
        /// project compiled the #if UNITY_WEBGL block until the WebGL module was installed, arity
        /// drift was exactly as invisible as name drift, and the extractor already had both numbers
        /// in hand.
        ///
        /// Void-returning jslib functions with no C# counterpart are the name guard's business, not
        /// this one's: this test only compares the pairs that DO match by name.
        /// </summary>
        [Test]
        public void EveryExternAgreesWithItsJslibFunctionOnParameterCount()
        {
            string jslib = ReadProjectFile(JslibRelative);
            string bridge = ReadProjectFile(BridgeRelative);

            var jsArity = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(jslib, @"^\s{2}(\w+)\s*:\s*function\s*\(([^)]*)\)",
                                              RegexOptions.Multiline))
            {
                string args = m.Groups[2].Value.Trim();
                jsArity[m.Groups[1].Value] =
                    args.Length == 0 ? 0 : args.Split(',').Length;
            }

            var csArity = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(
                         bridge,
                         @"\[DllImport\s*\(\s*""__Internal""\s*\)\s*\][^;(]*?\bextern\b[^;(]*?(\w+)\s*\(([^)]*)\)",
                         RegexOptions.Singleline))
            {
                string args = m.Groups[2].Value.Trim();
                csArity[m.Groups[1].Value] =
                    args.Length == 0 ? 0 : args.Split(',').Length;
            }

            Assert.IsNotEmpty(csArity, "no externs parsed from " + BridgeRelative);

            var mismatches = new List<string>();
            foreach (var pair in csArity)
            {
                if (!jsArity.TryGetValue(pair.Key, out int jsCount)) continue; // name guard's job
                if (jsCount != pair.Value)
                    mismatches.Add(pair.Key + ": C# declares " + pair.Value +
                                   " parameter(s), the .jslib function takes " + jsCount);
            }

            Assert.IsEmpty(mismatches,
                "extern and .jslib signatures disagree on parameter count. In a WebGL player this " +
                "is not a link error - the call resolves and the callee reads undefined - so it " +
                "shows up as wrong behaviour, not as a crash:\n  " + string.Join("\n  ", mismatches));
        }

        /// <summary>
        /// The unmarshalling side of the same unverifiable block: the jslib writes UTF-8 via
        /// stringToUTF8, so the managed side must read UTF-8.
        ///
        /// WHAT THIS IS NOT. An earlier version of this test - and the commit message that came with
        /// it - claimed PtrToStringAuto would "mojibake any non-ASCII patient_id", on the strength of
        /// BridgeStringMarshallingTests observing Marshal.SystemDefaultCharSize == 2 and UTF-16
        /// mangling. That observation is real but it is the EDITOR's Mono-on-Windows runtime, and the
        /// line it justifies only ever executes under IL2CPP/Emscripten. The generated player code
        /// settles it - mscorlib__17.cpp, Marshal's class constructor:
        ///
        ///     L_0 = Environment_get_IsRunningOnWindows(...);
        ///     if (L_0) goto IL_0010;   // Windows -> 2
        ///     G_B3_0 = 1;              // not Windows -> 1
        ///     ___SystemDefaultCharSize = G_B3_0;
        ///
        /// In a WebGL player IsRunningOnWindows is false, so SystemDefaultCharSize is 1 and
        /// PtrToStringAuto takes the ANSI path, which marshals UTF-8. It would most likely have
        /// WORKED.
        ///
        /// So this guard exists to remove a PLATFORM-DEPENDENT AMBIGUITY from code that no compiler
        /// in this project could check until the WebGL module was installed - not to fix a live bug.
        /// PtrToStringAuto's meaning depends on the host OS; PtrToStringUTF8's does not, and the
        /// jslib's encoding is not in question.
        ///
        /// It asserts against the CALL SITE, not the file's text. Both halves used to be defeatable:
        /// the "uses UTF8" half passed with the real call deleted, because a doc comment contains the
        /// literal "Marshal.PtrToStringUTF8"; and the "not Auto" half let Marshal.PtrToStringUni
        /// through - a genuinely wrong UTF-16 reader that simply is not spelled "Auto".
        /// </summary>
        [Test]
        public void TheQueryStringIsUnmarshalledAsUtf8NotAnAmbiguousOrUtf16Reader()
        {
            string bridge = ReadProjectFile(BridgeRelative);
            string codeOnly = BlankOut(bridge, cSharp: true, blankStringLiterals: true);

            Assert.IsTrue(Regex.IsMatch(codeOnly, @"\bMarshal\s*\.\s*PtrToStringUTF8\s*\("),
                BridgeRelative + " never CALLS Marshal.PtrToStringUTF8. The jslib writes UTF-8 via " +
                "stringToUTF8, so the managed side must read UTF-8. Occurrences in comments do not " +
                "count - that is exactly the hole this test used to have.");

            // Every reader whose result is UTF-16, or whose encoding depends on the host OS.
            foreach (var banned in new[] { "PtrToStringAuto", "PtrToStringUni", "PtrToStringBSTR" })
            {
                Assert.IsFalse(Regex.IsMatch(codeOnly, @"\bMarshal\s*\.\s*" + banned + @"\s*\("),
                    BridgeRelative + " calls Marshal." + banned + ". " +
                    (banned == "PtrToStringAuto"
                        ? "Auto's encoding depends on the host OS (UTF-16 where SystemDefaultCharSize " +
                          "is 2, UTF-8 where it is 1), and that ambiguity is the thing this project " +
                          "chose to remove."
                        : banned + " decodes UTF-16, and the jslib writes UTF-8."));
            }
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


        /// <summary>
        /// One [DllImport("__Internal")] extern, with the character offset of its own name so a
        /// call-site scan can exclude the declaration by POSITION rather than by assuming how many
        /// times the name is allowed to appear. Counting was the bug this replaces.
        /// </summary>
        internal readonly struct ExternDeclaration
        {
            public readonly string Name;
            public readonly int NameIndex;

            public ExternDeclaration(string name, int nameIndex)
            {
                Name = name;
                NameIndex = nameIndex;
            }
        }

        internal static List<ExternDeclaration> ExternDeclarations(string source)
        {
            var result = new List<ExternDeclaration>();

            foreach (Match m in Regex.Matches(
                         source,
                         @"\[DllImport\s*\(\s*""__Internal""\s*\)\s*\][^;(]*?\bextern\b[^;(]*?(\w+)\s*\(",
                         RegexOptions.Singleline))
            {
                result.Add(new ExternDeclaration(m.Groups[1].Value, m.Groups[1].Index));
            }

            return result;
        }

        /// <summary>
        /// Replaces comments - and optionally string literals - with spaces of the SAME LENGTH, so
        /// every surviving character keeps its original index and a caller can still compare
        /// positions against the untouched source.
        ///
        /// Blanking rather than deleting is the whole point: ExternDeclarations records the
        /// declaration's offset in the raw text, and the call-site scan runs over the blanked text.
        /// Those two indices only mean the same thing if the transformation preserves length.
        /// </summary>
        internal static string BlankOut(string source, bool cSharp, bool blankStringLiterals)
        {
            var chars = source.ToCharArray();
            int i = 0;

            while (i < chars.Length)
            {
                char c = chars[i];
                char next = i + 1 < chars.Length ? chars[i + 1] : '\0';

                if (c == '/' && next == '/')
                {
                    while (i < chars.Length && chars[i] != '\n') chars[i++] = ' ';
                    continue;
                }

                if (c == '/' && next == '*')
                {
                    while (i < chars.Length && !(chars[i] == '*' && i + 1 < chars.Length && chars[i + 1] == '/'))
                    {
                        if (chars[i] != '\n') chars[i] = ' ';
                        i++;
                    }
                    // The closing */ itself.
                    if (i < chars.Length) chars[i++] = ' ';
                    if (i < chars.Length) chars[i++] = ' ';
                    continue;
                }

                if (blankStringLiterals && (c == '"' || c == '\''))
                {
                    char quote = c;
                    // Verbatim strings have no escapes; @ sits one character back.
                    bool verbatim = quote == '"' && i > 0 && chars[i - 1] == '@';
                    chars[i++] = ' ';

                    while (i < chars.Length)
                    {
                        if (!verbatim && chars[i] == '\\' && i + 1 < chars.Length)
                        {
                            chars[i] = ' ';
                            chars[i + 1] = ' ';
                            i += 2;
                            continue;
                        }

                        if (chars[i] == quote)
                        {
                            // "" inside a verbatim string is an escaped quote, not the end.
                            if (verbatim && i + 1 < chars.Length && chars[i + 1] == quote)
                            {
                                chars[i] = ' ';
                                chars[i + 1] = ' ';
                                i += 2;
                                continue;
                            }

                            chars[i++] = ' ';
                            break;
                        }

                        if (chars[i] != '\n') chars[i] = ' ';
                        i++;
                    }

                    continue;
                }

                i++;
            }

            return new string(chars);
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
