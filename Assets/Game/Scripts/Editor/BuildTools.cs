using UnityEditor;
using UnityEngine;

namespace RTS.EditorTools
{
    /// <summary>Batch-mode build helpers: -executeMethod RTS.EditorTools.BuildTools.BuildMac -rts-out PATH</summary>
    public static class BuildTools
    {
        public static void BuildMac()
        {
            string outPath = "Builds/Mac/RTS.app";
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-rts-out") outPath = args[i + 1];
            // automated runs keep going when the window is behind others; only for this build, restored afterwards
            bool wasRunInBackground = PlayerSettings.runInBackground;
            PlayerSettings.runInBackground = true;
            var r = BuildPipeline.BuildPlayer(new[] { "Assets/Game/Main.unity" }, outPath, BuildTarget.StandaloneOSX, BuildOptions.Development);
            PlayerSettings.runInBackground = wasRunInBackground;
            AssetDatabase.SaveAssets();
            Debug.Log("RTS build: " + r.summary.result + " -> " + outPath);
            if (r.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
