using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RTS.EditorTools
{
    /// <summary>
    /// One-time project setup for the prototype:
    /// - the game reads input through Unity's classic Input class, so "Active Input Handling" must include it;
    /// - a Main scene is created and added to the build so phone builds have something to load.
    /// Run from the menu (RTS > Set up project) or in batch mode with -executeMethod RTS.EditorTools.EditorSetup.Setup
    /// </summary>
    [InitializeOnLoad]
    public static class EditorSetup
    {
        const string ScenePath = "Assets/Game/Main.unity";
        /// <summary>Placeholder: replace with a reverse-domain id you own before any store build.</summary>
        const string BundleId = "com.example.shatteredmeridian";

        static EditorSetup()
        {
            EditorApplication.delayCall += CheckInputHandling;
        }

        static void CheckInputHandling()
        {
            if (Application.isBatchMode) return;
            int current = GetInputHandler();
            if (current == 1)
            {
                SetInputHandler(2);
                EditorUtility.DisplayDialog("RTS prototype setup",
                    "Active Input Handling has been set to \"Both\" so the game's controls work.\n\nPlease close and reopen Unity for this to take effect.", "OK");
            }
        }

        [MenuItem("RTS/Set up project")]
        public static void Setup()
        {
            SetInputHandler(2);

            if (!File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            var scenes = EditorBuildSettings.scenes;
            bool listed = false;
            foreach (var s in scenes) if (s.path == ScenePath) listed = true;
            if (!listed)
            {
                var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(scenes);
                list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = list.ToArray();
            }
            IncludeShaders("Standard", "Sprites/Default", "Universal Render Pipeline/Lit", "Universal Render Pipeline/Unlit",
                "Legacy Shaders/Particles/Additive", "Legacy Shaders/Particles/Alpha Blended", "UI/Default");
            // phone builds: name, placeholder bundle id (change before publishing), landscape only
            PlayerSettings.companyName = "Prototype";   // placeholder
            PlayerSettings.productName = "Shattered Meridian (prototype)";
            PlayerSettings.bundleVersion = "0.3.0";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS, BundleId);
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, BundleId);
            PlayerSettings.iOS.hideHomeButton = true;
            PlayerSettings.iOS.deferSystemGesturesMode = UnityEngine.iOS.SystemGestureDeferMode.All;   // edge drags pan the camera, not open Control Centre
            PlayerSettings.statusBarHidden = true;
            PlayerSettings.Android.renderOutsideSafeArea = true;   // the HUD fits itself to the safe area
            PlayerSettings.runInBackground = false;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            AssetDatabase.SaveAssets();
            Debug.Log("RTS prototype: project set up. Open " + ScenePath + " and press Play.");
        }

        /// <summary>The game creates materials in code, so phone builds must not strip these shaders.</summary>
        static void IncludeShaders(params string[] names)
        {
            var gs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (gs == null || gs.Length == 0) return;
            var so = new SerializedObject(gs[0]);
            var arr = so.FindProperty("m_AlwaysIncludedShaders");
            if (arr == null) return;
            foreach (var n in names)
            {
                var sh = Shader.Find(n);
                if (sh == null) continue;
                bool present = false;
                for (int i = 0; i < arr.arraySize; i++)
                    if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) present = true;
                if (present) continue;
                arr.InsertArrayElementAtIndex(arr.arraySize);
                arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
            }
            so.ApplyModifiedProperties();
        }

        /// <summary>0 = classic Input only, 1 = Input System package only, 2 = both.</summary>
        static int GetInputHandler()
        {
            var so = ProjectSettingsObject();
            var prop = so?.FindProperty("activeInputHandler");
            return prop != null ? prop.intValue : -1;
        }

        static void SetInputHandler(int value)
        {
            var so = ProjectSettingsObject();
            var prop = so?.FindProperty("activeInputHandler");
            if (prop == null || prop.intValue == value) return;
            prop.intValue = value;
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }

        static SerializedObject ProjectSettingsObject()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            return assets != null && assets.Length > 0 ? new SerializedObject(assets[0]) : null;
        }
    }
}
