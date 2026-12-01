using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace RTS.EditorTools
{
    /// <summary>Lists every model under Resources/Models with its materials, notable children and clips. Batch: -executeMethod RTS.EditorTools.ArtReport.Run</summary>
    public static class ArtReport
    {
        static string LodCounts(GameObject go)
        {
            var parts = new System.Collections.Generic.List<string>();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh) parts.Add(mf.sharedMesh.lodCount.ToString());
            foreach (var sm in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (sm.sharedMesh) parts.Add(sm.sharedMesh.lodCount.ToString());
            return string.Join("/", parts);
        }

        public static void Run()
        {
            AssetDatabase.ImportAsset("Assets/ThirdParty", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            var sb = new StringBuilder();
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/ThirdParty" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) continue;
                var rends = go.GetComponentsInChildren<Renderer>(true);
                var mats = rends.SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.name + (m.mainTexture ? "[tex]" : "") + "#" + ColorUtility.ToHtmlStringRGB(m.HasProperty("_Color") ? m.color : Color.white)).Distinct();
                var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).Select(c => c.name);
                var kids = go.GetComponentsInChildren<Transform>(true).Select(t => t.name).Where(n => n != go.name).Take(12);
                var b = new Bounds(); bool any = false;
                foreach (var r in rends) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                int tris = 0;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh) tris += mf.sharedMesh.triangles.Length / 3;
                foreach (var sm in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (sm.sharedMesh) tris += sm.sharedMesh.triangles.Length / 3;
                sb.AppendLine(System.IO.Path.GetFileNameWithoutExtension(path) + " | size " + b.size.ToString("F2") + " | tris " + tris + " | lods " + LodCounts(go) + " | anim " + (go.GetComponentInChildren<Animator>() != null) +
                              "\n   mats: " + string.Join(", ", mats) + "\n   clips: " + string.Join(", ", clips) + "\n   kids: " + string.Join(", ", kids));
            }
            System.IO.File.WriteAllText("Logs/art-report.txt", sb.ToString());
            Debug.Log("RTS art report written");
        }
    }
}
