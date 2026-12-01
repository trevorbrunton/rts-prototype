using System.Collections.Generic;
using UnityEngine;

namespace RTS.UI
{
    /// <summary>
    /// Icons for units and structures: the def's icon texture when it has one, otherwise a small portrait
    /// rendered once from its model. Returns null when neither exists, and the UI shows the name instead.
    /// </summary>
    public static class Portraits
    {
        const int Size = 128;
        const int Layer = 31;
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
        static Camera cam;
        static Light light;

        public static Sprite For(UnitDef d, Color owner) => Get("u:" + d.id + ColorKey(owner), d.icon, d.model, d.modelYaw, owner);
        public static Sprite For(BuildingDef d, Color owner) => Get("b:" + d.id + ColorKey(owner), d.icon, d.model, d.modelYaw, owner);

        public static Sprite For(Entity e)
        {
            if (e is Unit u) return For(u.def, u.owner.color);
            if (e is Building b) return For(b.def, b.owner.color);
            return null;
        }

        static string ColorKey(Color c) => ((Color32)c).GetHashCode().ToString();

        static Sprite Get(string key, string icon, string model, float yaw, Color owner)
        {
            if (cache.TryGetValue(key, out var s)) return s;
            Texture2D tex = Art.Texture(icon);
            if (tex == null && Art.Prefab(model) != null) tex = Render(model, yaw, owner);
            s = tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
            cache[key] = s;
            return s;
        }

        static Texture2D Render(string model, float yaw, Color owner)
        {
            var root = new GameObject("PortraitSubject");
            root.transform.position = new Vector3(0, -500f, 0);
            var t = Art.Spawn(model, root.transform, new Vector2(1f, 1f), 1.2f, yaw + 200f, owner, 0.85f);
            if (t == null) { Object.Destroy(root); return null; }
            foreach (var tr in root.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = Layer;
            var rends = root.GetComponentsInChildren<Renderer>();
            var b = Art.LocalBounds(root.transform, rends);

            if (cam == null)
            {
                var go = new GameObject("PortraitCamera");
                Object.DontDestroyOnLoad(go);
                cam = go.AddComponent<Camera>();
                cam.enabled = false;
                cam.cullingMask = 1 << Layer;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0, 0, 0, 0);
                cam.orthographic = true;
                cam.nearClipPlane = 0.1f; cam.farClipPlane = 20f;
                var lg = new GameObject("PortraitLight");
                Object.DontDestroyOnLoad(lg);
                lg.transform.SetParent(go.transform, false);
                light = lg.AddComponent<Light>();
                light.type = LightType.Directional;
                light.cullingMask = 1 << Layer;
                light.intensity = 1.2f;
            }
            Vector3 center = root.transform.position + b.center;
            cam.transform.position = center + new Vector3(0, 0.7f, -1.6f).normalized * 6f;
            cam.transform.LookAt(center);
            cam.orthographicSize = Mathf.Max(b.size.y, b.size.x, b.size.z) * 0.62f;
            light.transform.rotation = Quaternion.Euler(40f, -30f, 0f);

            var rt = RenderTexture.GetTemporary(Size, Size, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(root);
            return tex;
        }
    }
}
