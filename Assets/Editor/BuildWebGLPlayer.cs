using System;
using System.Collections.Generic;
using System.IO;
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
        /// </summary>
        private static void ReportJslibSurvival(string outDir, Action<string> say)
        {
            var jsFiles = Directory.GetFiles(outDir, "*.js", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(outDir, "*.framework.js*", SearchOption.AllDirectories))
                .Distinct()
                .ToList();

            string[] wanted =
            {
                "OneBackGetQueryString", "OneBackSendBeacon",
                "OneBackInstallHiddenLatch", "OneBackConsumeHiddenLatch",
                "lengthBytesUTF8", "stringToUTF8", "UTF8ToString", "_malloc",
            };

            foreach (var js in jsFiles)
            {
                string text;
                try { text = File.ReadAllText(js); }
                catch (Exception e) { say("could not read " + js + ": " + e.Message); continue; }

                var found = new List<string>();
                var absent = new List<string>();
                foreach (var w in wanted)
                {
                    if (text.Contains(w)) found.Add(w); else absent.Add(w);
                }

                say("symbols in " + Path.GetFileName(js) + " (" + text.Length + " chars): present=[" +
                    string.Join(", ", found) + "] absent=[" + string.Join(", ", absent) + "]");
            }

            if (jsFiles.Count == 0)
                say("no .js files found under the output directory to scan for jslib symbols");
        }
    }
}
