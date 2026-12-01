using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Loads optional 3D models from Resources and fits them to a footprint.
    /// When a model is missing the callers fall back to the primitive shapes, so the game always runs.
    /// </summary>
    public static class Art
    {
        static readonly Dictionary<string, GameObject> cache = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
        static readonly Dictionary<(Material, Color), Material> tinted = new Dictionary<(Material, Color), Material>();

        /// <summary>Material names that take the owner's colour. Anything else keeps its own colour.</summary>
        static readonly string[] accentNames = { "team", "accent", "metalred", "red", "_main", "skin" };

        public static GameObject Prefab(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (cache.TryGetValue(path, out var go)) return go;
            go = Resources.Load<GameObject>(path);
            cache[path] = go;
            if (go == null) Debug.LogWarning("RTS: model not found at Resources/" + path + "; using the placeholder shape.");
            return go;
        }

        public static Texture2D Texture(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (texCache.TryGetValue(path, out var t)) return t;
            t = Resources.Load<Texture2D>(path);
            texCache[path] = t;
            return t;
        }

        /// <summary>
        /// Instantiates a model under 'parent', removes its colliders, and scales it uniformly so its
        /// footprint fits 'footprint' (x/z) and its height does not exceed 'maxHeight'. The model sits on y = 0.
        /// Returns the holder transform, or null when the model is missing.
        /// </summary>
        public static Transform Spawn(string path, Transform parent, Vector2 footprint, float maxHeight, float yaw, Color? tint, float accentMix = 1f)
        {
            var prefab = Prefab(path);
            if (prefab == null) return null;
            var holder = new GameObject("Model").transform;
            holder.SetParent(parent, false);
            var inst = Object.Instantiate(prefab, holder, false);
            inst.transform.localRotation = Quaternion.Euler(0, yaw, 0) * inst.transform.localRotation;
            foreach (var c in inst.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            foreach (var a in inst.GetComponentsInChildren<Animator>(true)) a.cullingMode = AnimatorCullingMode.CullCompletely;

            var rends = inst.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) return holder;
            var b = LocalBounds(holder, rends);
            float sx = footprint.x / Mathf.Max(0.01f, b.size.x), sz = footprint.y / Mathf.Max(0.01f, b.size.z);
            float sy = maxHeight > 0f ? maxHeight / Mathf.Max(0.01f, b.size.y) : float.MaxValue;
            float k = Mathf.Min(sx, sz, sy);
            inst.transform.localScale *= k;
            inst.transform.localPosition = new Vector3(-b.center.x * k, -b.min.y * k, -b.center.z * k);

            foreach (var r in rends)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
                if (tint == null) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !IsAccent(mats[i].name)) continue;
                    mats[i] = Tinted(mats[i], Color.Lerp(Color.white, tint.Value, accentMix));
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
            return holder;
        }

        static bool IsAccent(string name)
        {
            name = name.ToLowerInvariant();
            foreach (var a in accentNames) if (name.Contains(a)) return true;
            return false;
        }

        /// <summary>Shared copy of a material multiplied by a colour, so each owner colour costs one material.</summary>
        public static Material Tinted(Material src, Color c)
        {
            if (tinted.TryGetValue((src, c), out var m) && m != null) return m;
            m = new Material(src) { name = src.name + " (team)" };
            if (m.HasProperty("_Color")) m.SetColor("_Color", src.HasProperty("_Color") ? src.GetColor("_Color") * c : c);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            tinted[(src, c)] = m;
            return m;
        }

        public static Bounds LocalBounds(Transform space, Renderer[] rends)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var r in rends)
            {
                if (r is ParticleSystemRenderer) continue;
                var wb = r.bounds;
                var c = wb.center; var e = wb.extents;
                for (int i = 0; i < 8; i++)
                {
                    var p = c + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var lp = space.InverseTransformPoint(p);
                    if (!any) { b = new Bounds(lp, Vector3.zero); any = true; }
                    else b.Encapsulate(lp);
                }
            }
            return b;
        }

        /// <summary>A pick collider on the entity root, so mouse and touch picking work with any model.</summary>
        public static void AddPickCollider(GameObject root, Vector3 size, Vector3 center)
        {
            var bc = root.AddComponent<BoxCollider>();
            bc.size = size; bc.center = center;
        }

        /// <summary>Finds a child whose name contains any of the given words (case-insensitive).</summary>
        public static Transform FindChild(Transform root, params string[] words)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root) continue;
                var n = t.name.ToLowerInvariant();
                foreach (var w in words) if (n.Contains(w)) return t;
            }
            return null;
        }
    }
}
