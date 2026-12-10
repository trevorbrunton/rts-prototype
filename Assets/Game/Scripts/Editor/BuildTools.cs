using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace RTS.EditorTools
{
    /// <summary>
    /// Batch-mode build helpers.
    ///   macOS (development): -executeMethod RTS.EditorTools.BuildTools.BuildMac -rts-out PATH
    ///   Linux (x86_64):      -executeMethod RTS.EditorTools.BuildTools.BuildLinux [-rts-out PATH] [-rts-dev]
    ///   iOS (Xcode project): -executeMethod RTS.EditorTools.BuildTools.BuildIOS [-rts-out DIR] [-rts-dev] [-rts-team TEAMID]
    /// The iOS build writes an Xcode project (tools/build-ios.sh then builds and installs it with Xcode); it needs a Mac
    /// with Xcode and Unity's "iOS Build Support" module. -rts-team turns on automatic signing with that Apple team.
    /// The Linux build is a release player unless -rts-dev is given; -rts-dev makes a development player,
    /// which the -rts-aitest, -rts-stress and other test flags need. Building for Linux needs Unity's
    /// "Linux Build Support (Mono)" module for this editor version.
    /// </summary>
    public static class BuildTools
    {
        const string Scene = "Assets/Game/Main.unity";

        public static void BuildMac()
        {
            Build(BuildTarget.StandaloneOSX, ArgValue("-rts-out", "Builds/Mac/RTS.app"), development: true);
        }

        public static void BuildLinux()
        {
            Build(BuildTarget.StandaloneLinux64, ArgValue("-rts-out", "Builds/Linux/ShatteredMeridian.x86_64"), HasArg("-rts-dev"));
        }

        public static void BuildIOS()
        {
            // the team signs this build only: the project settings keep no one's Apple team id
            string team = ArgValue("-rts-team", "");
            bool wasAuto = PlayerSettings.iOS.appleEnableAutomaticSigning;
            string wasTeam = PlayerSettings.iOS.appleDeveloperTeamID;
            bool ok = false;
            try
            {
                if (team.Length > 0)
                {
                    PlayerSettings.iOS.appleEnableAutomaticSigning = true;
                    PlayerSettings.iOS.appleDeveloperTeamID = team;
                }
                ok = Build(BuildTarget.iOS, ArgValue("-rts-out", "Builds/iOS"), HasArg("-rts-dev"), exitOnFail: false);
            }
            finally
            {
                PlayerSettings.iOS.appleEnableAutomaticSigning = wasAuto;
                PlayerSettings.iOS.appleDeveloperTeamID = wasTeam;
                AssetDatabase.SaveAssets();
            }
            // exit only after the settings are back, so a failed build can't leave the team id in ProjectSettings
            if (!ok) EditorApplication.Exit(1);
        }

        /// <summary>Builds the player; true when it succeeded. With exitOnFail the editor exits with 1 on a failure.</summary>
        static bool Build(BuildTarget target, string outPath, bool development, bool exitOnFail = true)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(target), target))
            {
                Debug.LogError("RTS build: " + target + " is not installed for this editor. Add its Build Support module in Unity Hub.");
                if (exitOnFail) EditorApplication.Exit(1);
                return false;
            }
            // automated runs keep going when the window is behind others; only for development builds, restored afterwards
            bool wasRunInBackground = PlayerSettings.runInBackground;
            if (development) PlayerSettings.runInBackground = true;
            BuildReport r;
            try
            {
                r = BuildPipeline.BuildPlayer(new[] { Scene }, outPath, target, development ? BuildOptions.Development : BuildOptions.None);
            }
            finally
            {
                PlayerSettings.runInBackground = wasRunInBackground;
                AssetDatabase.SaveAssets();
            }
            Debug.Log("RTS build: " + r.summary.result + " -> " + outPath + " (" + target + (development ? ", development" : "") + ")");
            bool ok = r.summary.result == BuildResult.Succeeded;
            if (!ok && exitOnFail) EditorApplication.Exit(1);
            return ok;
        }

        static string ArgValue(string name, string fallback)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return fallback;
        }

        static bool HasArg(string name)
        {
            foreach (var a in System.Environment.GetCommandLineArgs()) if (a == name) return true;
            return false;
        }
    }
}
