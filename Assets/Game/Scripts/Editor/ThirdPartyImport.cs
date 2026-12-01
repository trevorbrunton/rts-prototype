using UnityEditor;
using UnityEngine;

namespace RTS.EditorTools
{
    /// <summary>
    /// Import rules for the CC0 models in Assets/ThirdParty:
    /// Quaternius characters get a Generic rig with an avatar so their clips play through an Animator;
    /// static Kenney props import without animation or rig; every model gets generated Mesh LODs;
    /// Quaternius atlas materials get their atlas texture.
    /// </summary>
    public class ThirdPartyImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/ThirdParty/")) return;
            var mi = (ModelImporter)assetImporter;
            if (assetPath.Contains("/Quaternius-"))
            {
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = true;
            }
            else
            {
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
            }
            // Unity 6 Mesh LOD: the importer builds simplified versions of each mesh and picks one by screen size
            mi.generateMeshLods = true;
            mi.importCameras = false;
            mi.importLights = false;
            // static props are combined into batches at runtime, which needs readable meshes; animated characters don't
            mi.isReadable = !assetPath.Contains("/Quaternius-");
        }

        /// <summary>Music streams from disk (decompressing it would cost tens of MB of memory); effects stay in memory.</summary>
        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/ThirdParty/")) return;
            var ai = (AudioImporter)assetImporter;
            var settings = ai.defaultSampleSettings;
            if (assetPath.Contains("/Audio/Music/"))
            {
                settings.loadType = AudioClipLoadType.Streaming;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.6f;
                ai.loadInBackground = true;
            }
            else
            {
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
            }
            ai.defaultSampleSettings = settings;
        }

        void OnPostprocessMaterial(Material m)
        {
            if (!assetPath.StartsWith("Assets/ThirdParty/") || m.mainTexture != null) return;
            string dir = System.IO.Path.GetDirectoryName(assetPath).Replace('\\', '/');
            foreach (var name in new[] { m.name, "Atlas", "Atlas_Monsters" })
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + name + ".png");
                if (tex == null) continue;
                m.mainTexture = tex;
                m.color = Color.white;
                return;
            }
        }
    }
}
