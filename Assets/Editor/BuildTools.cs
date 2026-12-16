#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BombTag.Editor
{
    public static class BuildTools
    {
        const string MainScene = "Assets/Scenes/Empty.unity";

        [MenuItem("Tools/Bomb Tag/Build Headless Windows Trainer")]
        public static void BuildHeadlessWindowsTrainer()
        {
            BuildHeadless(BuildTarget.StandaloneWindows64, "BombTagHeadlessWin", "BombTag.exe",
                "Now run: MLAgents\\train_fast_windows.bat");
        }

        [MenuItem("Tools/Bomb Tag/Build Headless Linux Trainer")]
        public static void BuildHeadlessLinuxTrainer()
        {
            BuildHeadless(BuildTarget.StandaloneLinux64, "BombTagHeadless", "BombTag.x86_64",
                "Now run: ./MLAgents/train_fast.sh");
        }

        [MenuItem("Tools/Bomb Tag/Build Headless macOS Trainer")]
        public static void BuildHeadlessMacTrainer()
        {
            BuildHeadless(BuildTarget.StandaloneOSX, "BombTagHeadlessMac", "BombTag.app",
                "Now run: ./MLAgents/train_fast.sh");
        }

        static void BuildHeadless(BuildTarget target, string folderName, string exeName, string nextStep)
        {
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", folderName));
            Directory.CreateDirectory(outDir);
            string exePath = Path.Combine(outDir, exeName);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { MainScene },
                locationPathName = exePath,
                target = target,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == BuildResult.Succeeded)
                Debug.Log("[BombTag] Headless trainer built at: " + exePath + "\n" + nextStep);
            else
                Debug.LogError("[BombTag] Build failed: " + report.summary.result);
        }

        [MenuItem("Tools/Bomb Tag/Build Playable Linux Game")]
        public static void BuildPlayableLinuxGame()
        {
            BuildPlayable(BuildTarget.StandaloneLinux64, "BombTagPlayable", "BombTag.x86_64");
        }

        [MenuItem("Tools/Bomb Tag/Build Playable Windows Game")]
        public static void BuildPlayableWindowsGame()
        {
            BuildPlayable(BuildTarget.StandaloneWindows64, "BombTagWindows", "BombTag.exe");
        }

        [MenuItem("Tools/Bomb Tag/Build Playable macOS Game")]
        public static void BuildPlayableMacGame()
        {
            BuildPlayable(BuildTarget.StandaloneOSX, "BombTagMac", "BombTag.app");
        }

        static void BuildPlayable(BuildTarget target, string folderName, string exeName)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outDir = Path.Combine(projectRoot, "Builds", folderName);
            Directory.CreateDirectory(outDir);
            string exePath = Path.Combine(outDir, exeName);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { MainScene },
                locationPathName = exePath,
                target = target,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError("[BombTag] Playable build failed: " + report.summary.result);
                return;
            }

            // Copy MLAgents configs and pre-trained checkpoint alongside the standalone build.
            CopyFile(Path.Combine(projectRoot, "MLAgents", "live_play.yaml"),
                Path.Combine(outDir, "MLAgents", "live_play.yaml"));
            CopyFile(Path.Combine(projectRoot, "MLAgents", "bomb_tag.yaml"),
                Path.Combine(outDir, "MLAgents", "bomb_tag.yaml"));

            string pretrainedSrc = Path.Combine(projectRoot, "MLAgents", "results", "BombTagPretrained");
            string pretrainedDst = Path.Combine(outDir, "MLAgents", "results", "BombTagPretrained");
            if (Directory.Exists(pretrainedSrc))
                CopyDirectory(pretrainedSrc, pretrainedDst);

            Debug.Log("[BombTag] Playable build ready at: " + exePath);
        }

        /// <summary>
        /// Web build into Builds/WebGL. Uses the PC quality level (the look the arena and menu were tuned with)
        /// and keeps Brotli compression with the decompression fallback on, so it also runs from a plain
        /// local web server that doesn't send Content-Encoding headers.
        /// </summary>
        [MenuItem("Tools/Bomb Tag/Build Web (WebGL)")]
        public static void BuildWebGL()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outDir = Path.Combine(projectRoot, "Builds", "WebGL");

            PlayerSettings.WebGL.decompressionFallback = true;
            SetWebGLQuality("PC");

            var options = new BuildPlayerOptions
            {
                scenes = new[] { MainScene },
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };

            // Bake lighter graphics into the shipped pipeline asset (not at runtime: the build strips the shader
            // variants that its settings don't use, so switching settings in the browser breaks the lit materials).
            BuildReport report;
            var pcAsset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(PcPipelineAsset);
            string original = pcAsset != null ? EditorJsonUtility.ToJson(pcAsset) : null;
            try
            {
                if (pcAsset != null) ApplyWebGraphics(pcAsset);
                report = BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                if (pcAsset != null)
                {
                    EditorJsonUtility.FromJsonOverwrite(original, pcAsset);
                    EditorUtility.SetDirty(pcAsset);
                    AssetDatabase.SaveAssets();
                }
            }
            if (report.summary.result == BuildResult.Succeeded)
                RenderAtStandardPixelDensity(Path.Combine(outDir, "index.html"));
            if (report.summary.result == BuildResult.Succeeded)
                Debug.Log($"[BombTag] Web build ready at: {outDir} ({report.summary.totalSize / (1024f * 1024f):0.0} MB, " +
                          $"{report.summary.totalTime.TotalMinutes:0.0} min)");
            else
                Debug.LogError("[BombTag] Web build failed: " + report.summary.result);
        }

        const string PcPipelineAsset = "Assets/Settings/PC_RPAsset.asset";

        /// <summary>Web build graphics: hard shadows, 2 cascades at 1024 px, no extra-light shadows, no HDR.</summary>
        static void ApplyWebGraphics(ScriptableObject urpAsset)
        {
            var so = new SerializedObject(urpAsset);
            so.FindProperty("m_SupportsHDR").boolValue = false;
            so.FindProperty("m_SoftShadowsSupported").boolValue = false;
            so.FindProperty("m_ShadowCascadeCount").intValue = 2;
            so.FindProperty("m_MainLightShadowmapResolution").intValue = 1024;
            so.FindProperty("m_AdditionalLightShadowsSupported").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Unity's web template renders at the screen's pixel density (2x on Retina = 4x the pixels), and its own
        /// <c>devicePixelRatio = 1</c> option only covers phones. Set it for every device: much cooler laptops,
        /// slightly softer image.
        /// </summary>
        static void RenderAtStandardPixelDensity(string indexHtml)
        {
            if (!File.Exists(indexHtml)) return;
            string html = File.ReadAllText(indexHtml);
            const string marker = "if (/iPhone|iPad|iPod|Android/i.test(navigator.userAgent)) {";
            const string setting = "config.devicePixelRatio = 1;   // Bomb Tag: standard pixel density on every device\n\n      ";
            if (html.Contains("Bomb Tag: standard pixel density")) return;
            int at = html.IndexOf(marker, System.StringComparison.Ordinal);
            if (at < 0)
            {
                Debug.LogWarning("[BombTag] index.html: couldn't set devicePixelRatio — page renders at full Retina resolution.");
                return;
            }
            File.WriteAllText(indexHtml, html.Insert(at, setting));
        }

        /// <summary>Makes the named quality level the WebGL default (QualitySettings has no public API for this).</summary>
        static void SetWebGLQuality(string levelName)
        {
            int index = System.Array.IndexOf(QualitySettings.names, levelName);
            if (index < 0) return;
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0];
            var so = new SerializedObject(asset);
            var perPlatform = so.FindProperty("m_PerPlatformDefaultQuality");
            for (int i = 0; i < perPlatform.arraySize; i++)
            {
                var entry = perPlatform.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("first").stringValue == "WebGL")
                    entry.FindPropertyRelative("second").intValue = index;
            }
            so.ApplyModifiedProperties();
        }

        static void CopyFile(string src, string dst)
        {
            if (!File.Exists(src)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(src, dst, overwrite: true);
        }

        static void CopyDirectory(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(src))
                CopyDirectory(dir, Path.Combine(dst, Path.GetFileName(dir)));
        }
    }
}
#endif
