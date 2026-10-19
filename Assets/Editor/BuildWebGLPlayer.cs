using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Builds the WebGL player from batch mode, so that the third of Task 13 which lives inside
    /// <c>#if UNITY_WEBGL &amp;&amp; !UNITY_EDITOR</c> gets compiled by something.
    ///
    /// WHY THIS FILE EXISTS. Until the WebGL build module was installed, UNITY_WEBGL was never
    /// defined anywhere in this project, so the four <c>[DllImport("__Internal")]</c> declarations in
    /// OneBack.Platform.WebBridge and every call site inside their #if branches were not merely
    /// untested - they were not compiled. No syntax check, no type check, no name resolution. The
    /// text-matching guards in WebBridgeContractTests were built precisely because no compiler could
    /// look at that code. They are still worth keeping (they catch drift against the .jslib, which no
    /// C# compiler reads either), but a real player build is strictly stronger for the managed half.
    ///
    /// Run it headless:
    ///   Unity.exe -batchmode -nographics -quit -projectPath &lt;proj&gt; \
    ///     -executeMethod OneBack.EditorTools.BuildWebGLPlayer.Build -logFile &lt;log&gt;
    ///
    /// The output directory comes from the ONEBACK_WEBGL_OUT environment variable and defaults to a
    /// temp folder. It must NOT be inside the project, or Unity re-imports the build output as assets.
    ///
    /// Exit code 0 on BuildResult.Succeeded, 1 on anything else, so a shell can tell without parsing
    /// the log.
    /// </summary>
    public static class BuildWebGLPlayer
    {
        private const string Tag = "[OneBackWebGLBuild]";

        /// <summary>
        /// Task 16 / A2, A3, A4: the settings the plan wrote were either wrong (A2's
        /// "PROJECT:Default" template does not exist), self-contradicting (A3's exception-support
        /// comment argues for catching silent failures and then picks the setting that permits
        /// them), or based on a misunderstanding of what the API does (A4's mip-limit line, see
        /// below). This method applies the settings this task actually decided on, so the
        /// committed project state matches what was reasoned about rather than what the plan
        /// typed.
        ///
        /// A2 - TEMPLATE: "PROJECT:OneBack" (Assets/WebGLTemplates/OneBack), forked from the
        /// built-in "APPLICATION:Default" with one change - the game canvas always fills the
        /// browser viewport instead of sitting in a small fixed-size window that needs a manual
        /// click on a fullscreen button, which is what Default did on every non-phone user agent.
        /// A tablet browser is this instrument's only real deployment target and its CanvasScaler
        /// is already sized for whatever viewport it gets (spec 5.1/5.2), so a windowed desktop
        /// presentation was never the intended experience - see
        /// Assets/WebGLTemplates/OneBack/index.html for the fork's own comment.
        ///
        /// This still does not depend on a custom template existing for the reason the original
        /// note here was about: the host-page JS-bridge global WebBridge.GetHostPageContext reads
        /// (window.oneBackPatientContext) is set by a clinic's own host HTML before the loader
        /// script runs, and a deployment that just serves the generated index.html directly uses
        /// the URL query-string channel instead - neither reads anything from this template.
        ///
        /// A3 - EXCEPTIONS: measured both ways. ExplicitlyThrownExceptionsOnly produced a
        /// 24,910,880-byte build; FullWithoutStacktrace produced 25,215,091 bytes - a 304,211-byte
        /// (~1.2%) difference, almost all of it in the wasm payload (14,112,295 vs 14,416,322
        /// bytes gzip-compressed). That is little, so this instrument takes
        /// FullWithoutStacktrace: null derefs and out-of-bounds access - the most common runtime
        /// error class, and NOT caught by ExplicitlyThrownExceptionsOnly - become reported
        /// failures instead of undefined behaviour, for about a quarter of a megabyte. The
        /// project's own explicit throws (CardCatalog's validation latch, TrialRunner.Bind's
        /// null-seam refusal and re-entry guard, Run's pre-Bind check) are caught either way, so
        /// they are not the reason for this choice.
        ///
        /// ONEBACK_WEBGL_EXCEPTIONS=explicit reverts to ExplicitlyThrownExceptionsOnly for anyone
        /// who wants the smaller build back; anything else, including unset, builds
        /// FullWithoutStacktrace.
        ///
        /// A4 - MIPMAPS: QualitySettings.globalTextureMipmapLimit is deliberately NOT set here.
        /// "0" means "use the full-resolution mip", i.e. discard nothing - it does not disable mip
        /// *generation*, which is a per-texture-importer setting. Mip generation for the card and
        /// UI atlases is already disabled at the importer level
        /// (Assets/Editor/ImportCardSprites.cs sets importer.mipmapEnabled = false), which is the
        /// thing the removed line's comment actually claimed to be doing.
        /// </summary>
        private static void ConfigureForTask16()
        {
            PlayerSettings.WebGL.template = "PROJECT:OneBack";

            string exceptionMode = Environment.GetEnvironmentVariable("ONEBACK_WEBGL_EXCEPTIONS");
            PlayerSettings.WebGL.exceptionSupport =
                string.Equals(exceptionMode, "explicit", StringComparison.OrdinalIgnoreCase)
                    ? WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly
                    : WebGLExceptionSupport.FullWithoutStacktrace;

            // The CogniCare web app (Next.js) serves the build as static files and sets no
            // Content-Encoding for .br/.gz, so a compressed build does not load there: Compression
            // Format = Disabled is the default. ONEBACK_WEBGL_COMPRESSION=gzip builds the old
            // standalone flavour (Gzip + decompressionFallback, for a host with no headers either).
            bool gzip = string.Equals(Environment.GetEnvironmentVariable("ONEBACK_WEBGL_COMPRESSION"),
                                      "gzip", StringComparison.OrdinalIgnoreCase);
            PlayerSettings.WebGL.compressionFormat =
                gzip ? WebGLCompressionFormat.Gzip : WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.decompressionFallback = gzip;

            AssetDatabase.SaveAssets();
        }

        public static void Build()
        {
            var log = new StringBuilder();
            void Say(string line)
            {
                log.AppendLine(Tag + " " + line);
                Debug.Log(Tag + " " + line);
            }

            try
            {
                ConfigureForTask16();
                Say("PlayerSettings.WebGL.template = " + PlayerSettings.WebGL.template);
                Say("PlayerSettings.WebGL.exceptionSupport = " + PlayerSettings.WebGL.exceptionSupport);
                Say("PlayerSettings.WebGL.compressionFormat = " + PlayerSettings.WebGL.compressionFormat);
                Say("PlayerSettings.WebGL.decompressionFallback = " + PlayerSettings.WebGL.decompressionFallback);

                // Recorded for contrast with what the player actually gets. This number is the
                // EDITOR's Mono-on-Windows value; the #if UNITY_WEBGL code never runs on this
                // runtime. See BridgeStringMarshallingTests for why the distinction matters.
                Say("editor runtime Marshal.SystemDefaultCharSize = " + Marshal.SystemDefaultCharSize);
                Say("editor runtime RuntimeInformation.OSDescription = " + RuntimeInformation.OSDescription);

                string outDir = Environment.GetEnvironmentVariable("ONEBACK_WEBGL_OUT");
                if (string.IsNullOrWhiteSpace(outDir))
                    outDir = Path.Combine(Path.GetTempPath(), "OneBackWebGL");
                Directory.CreateDirectory(outDir);
                Say("output directory = " + outDir);

                var scenes = EditorBuildSettings.scenes
                    .Where(s => s.enabled)
                    .Select(s => s.path)
                    .ToArray();
                Say("scenes = " + (scenes.Length == 0 ? "(none)" : string.Join(", ", scenes)));

                Say("BuildPipeline.IsBuildTargetSupported(WebGL) = " +
                    BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL));

                var options = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = outDir,
                    target = BuildTarget.WebGL,
                    targetGroup = BuildTargetGroup.WebGL,
                    options = BuildOptions.None,
                };

                BuildReport report = BuildPipeline.BuildPlayer(options);
                BuildSummary summary = report.summary;

                Say("result = " + summary.result);
                Say("totalErrors = " + summary.totalErrors +
                    "  totalWarnings = " + summary.totalWarnings);
                Say("totalSize = " + summary.totalSize + " bytes  totalTime = " + summary.totalTime);
                Say("outputPath = " + summary.outputPath);

                foreach (BuildStep step in report.steps)
                {
                    foreach (BuildStepMessage m in step.messages)
                    {
                        if (m.type == LogType.Error || m.type == LogType.Exception ||
                            m.type == LogType.Assert || m.type == LogType.Warning)
                        {
                            Say("step '" + step.name + "' " + m.type + ": " + m.content);
                        }
                    }
                }

                // What actually landed on disk, so the report can quote it rather than assume it.
                if (Directory.Exists(outDir))
                {
                    var files = Directory.GetFiles(outDir, "*", SearchOption.AllDirectories)
                        .OrderBy(f => f, StringComparer.Ordinal)
                        .ToList();
                    Say("produced " + files.Count + " files:");
                    foreach (var f in files)
                        Say("  " + f.Substring(outDir.Length).TrimStart('\\', '/') +
                            "  (" + new FileInfo(f).Length + " bytes)");

                    ReportJslibSurvival(outDir, Say);
                }

                Debug.Log(Tag + " ---- summary block ----\n" + log);

                EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogError(Tag + " threw: " + e);
                EditorApplication.Exit(2);
            }
        }

        /// <summary>
        /// F1a: the .jslib uses lengthBytesUTF8, _malloc, stringToUTF8 and UTF8ToString. Emscripten's
        /// own libraries annotate __deps for those so its JS dead-code pass keeps them. If the pass
        /// dropped one, the failure mode is a boot-time ReferenceError inside a jslib call - the
        /// instrument does not start at all. Grep the emitted framework JS and say what is there.
        ///
        /// Task 16 FIX: this used to read every "*.framework.js*" file with File.ReadAllText and
        /// text-search it directly. That is correct for Brotli (".br" stays readable enough for
        /// Contains() to still find ASCII symbol names) but silently WRONG for Gzip: a
        /// ".framework.js.unityweb" file under Gzip compression is a real gzip stream, and reading
        /// its compressed bytes as text finds nothing - every symbol was reported "absent" here even
        /// though all of them survive, which was caught only by manually decompressing the file and
        /// grepping it during this task. A check that confidently reports a false negative is worse
        /// than no check, so this now gunzip-decompresses any ".unityweb" file before scanning it.
        /// </summary>
        private static void ReportJslibSurvival(string outDir, Action<string> say)
        {
            var jsFiles = Directory.GetFiles(outDir, "*.js", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(outDir, "*.framework.js*", SearchOption.AllDirectories))
                .Distinct()
                .ToList();

            string[] wanted =
            {
                "OneBackGetQueryString", "OneBackStageHostAbandon", "CogniCareSend", "CogniCareListen",
                "OneBackInstallHiddenLatch", "OneBackConsumeHiddenLatch",
                "lengthBytesUTF8", "stringToUTF8", "UTF8ToString", "_malloc",
            };

            foreach (var js in jsFiles)
            {
                string text;
                try { text = ReadPossiblyGzippedText(js); }
                catch (Exception e) { say("could not read " + js + ": " + e.Message); continue; }

                var found = new List<string>();
                var absent = new List<string>();
                foreach (var w in wanted)
                {
                    if (text.Contains(w)) found.Add(w); else absent.Add(w);
                }

                say("symbols in " + Path.GetFileName(js) + " (" + text.Length + " chars" +
                    (js.EndsWith(".unityweb", StringComparison.OrdinalIgnoreCase) ? ", gunzip'd" : "") +
                    "): present=[" + string.Join(", ", found) + "] absent=[" + string.Join(", ", absent) + "]");
            }

            if (jsFiles.Count == 0)
                say("no .js files found under the output directory to scan for jslib symbols");
        }

        /// <summary>
        /// Reads a file as text, transparently gunzipping it first if its name ends in ".unityweb"
        /// (Unity's Gzip WebGL build marks compressed files that way) or if its first two bytes are
        /// the gzip magic number - belt and braces, since the naming convention is Unity's choice,
        /// not a format guarantee.
        /// </summary>
        private static string ReadPossiblyGzippedText(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            bool looksGzipped = bytes.Length >= 2 && bytes[0] == 0x1f && bytes[1] == 0x8b;
            if (!looksGzipped)
                return Encoding.UTF8.GetString(bytes);

            using var input = new MemoryStream(bytes);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            gzip.CopyTo(output);
            return Encoding.UTF8.GetString(output.ToArray());
        }
    }
}
