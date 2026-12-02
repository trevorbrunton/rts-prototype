using System.Collections.Generic;
using UnityEngine;

namespace RTS.UI
{
    /// <summary>
    /// Icons for units and structures: a small portrait rendered once from the model. Returns null when there is no model, and the UI shows the name instead.
    /// </summary>
    public static class Portraits
    {
        const int Size = 128;
        const int Layer = 31;
        static readonly Dictionary<(object def, Color32 owner), Sprite> cache = new Dictionary<(object, Color32), Sprite>();
        static Camera cam;
        static Light light;

        public static Sprite For(UnitDef d, Color owner) => Get(d, d.model, d.modelYaw, owner, d.modelTint);
        public static Sprite For(BuildingDef d, Color owner) => Get(d, d.model, d.modelYaw, owner, d.modelTint);

        /// <summary>Renders every unit and structure icon for these factions up front, so the HUD never stalls mid-game.</summary>
        public static void Prewarm(IEnumerable<(FactionDef faction, Color color)> owners)
        {
            foreach (var (f, c) in owners)
            {
                foreach (var u in f.units.Values) For(u, c);
                if (f.commander != null) For(f.commander, c);
                foreach (var b in f.buildings.Values) For(b, c);
            }
        }

        public static Sprite For(Entity e)
        {
            if (e is Unit u) return For(u.def, u.owner.color);
            if (e is Building b) return For(b.def, b.owner.color);
            return null;
        }


        static Sprite Get(object def, string model, float yaw, Color owner, Color? shade)
        {
            var key = (def, (Color32)owner);
            if (cache.TryGetValue(key, out var s)) return s;
            Texture2D tex = Art.Prefab(model) != null ? Render(model, yaw, owner, shade) : null;
            s = tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
            cache[key] = s;
            return s;
        }

        static Texture2D Render(string model, float yaw, Color owner, Color? shade)
        {
            var root = new GameObject("PortraitSubject");
            root.transform.position = new Vector3(0, -500f, 0);
            var t = Art.Spawn(model, root.transform, new Vector2(1f, 1f), 1.2f, yaw + 200f, owner, 0.85f, true, shade);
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
