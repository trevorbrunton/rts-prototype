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
        static readonly string[] accentNames = { "team", "accent", "metalred", "colorred", "crystal" };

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
        /// <param name="shade">When set, every other material is turned to its grey value times this colour, so a model
        /// borrowed from another faction reads as a different one.</param>
        public static Transform Spawn(string path, Transform parent, Vector2 footprint, float maxHeight, float yaw, Color? tint, float accentMix = 1f, bool castShadows = true, Color? shade = null)
        {
            var prefab = Prefab(path);
            if (prefab == null) return null;
            var holder = new GameObject("Model").transform;
            holder.SetParent(parent, false);
            var inst = Object.Instantiate(prefab, holder, false);
            inst.transform.localRotation = Quaternion.Euler(0, yaw, 0) * inst.transform.localRotation;
            foreach (var c in inst.GetComponentsInChildren<Collider>(true)) RuntimeObjects.Destroy(c);
            foreach (var a in inst.GetComponentsInChildren<Animator>(true)) a.cullingMode = AnimatorCullingMode.CullCompletely;

            var rends = inst.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) return holder;
            var b = LocalBounds(holder, rends);
            float sx = footprint.x / Mathf.Max(0.01f, b.size.x), sz = footprint.y / Mathf.Max(0.01f, b.size.z);
            float sy = maxHeight > 0f ? maxHeight / Mathf.Max(0.01f, b.size.y) : float.MaxValue;
            float k = Mathf.Min(sx, sz, sy);
            // scale about the holder origin, then move the footprint centre to x/z = 0 and the base to y = 0
            inst.transform.localScale *= k;
            inst.transform.localPosition = inst.transform.localPosition * k - new Vector3(b.center.x * k, b.min.y * k, b.center.z * k);

            string dir = path.Contains("/") ? path.Substring(0, path.LastIndexOf('/')) : "";
            bool livery = path.StartsWith("Models/Frontier/", System.StringComparison.Ordinal);
            foreach (var r in rends)
            {
                r.shadowCastingMode = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = true;
                if (livery)
                {
                    r.sharedMaterial = Livery(tint ?? Color.white);
                    continue;
                }
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    // atlas materials whose texture the FBX didn't link: use a texture of the same name beside the model
                    if (mats[i].mainTexture == null && mats[i].name.StartsWith("Atlas"))
                    {
                        mats[i] = WithTexture(mats[i], Texture(dir + "/" + mats[i].name));
                        changed = true;
                    }
                    bool accent = tint != null && IsAccent(mats[i].name);
                    bool crystal = mats[i].name == "crystal";
                    if (tint.HasValue && mats[i].renderQueue <= 2500)
                    {
                        mats[i] = Hull(mats[i], accent, crystal);
                        changed = true;
                    }
                    if (shade != null && !accent) { mats[i] = Shaded(mats[i], shade.Value); changed = true; continue; }
                    if (recolor.TryGetValue(mats[i].name, out var rc)) { mats[i] = Tinted(mats[i], rc); changed = true; continue; }
                    if (!accent) continue;
                    mats[i] = Tinted(mats[i], Color.Lerp(Color.white, tint.Value, accentMix));
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
            return holder;
        }

        static Shader hullShader;
        static readonly Dictionary<(Material, bool, bool), Material> finishes = new Dictionary<(Material, bool, bool), Material>();

        static readonly Dictionary<Color, Material> liveries = new Dictionary<Color, Material>();

        static Material Livery(Color teamColor)
        {
            if (liveries.TryGetValue(teamColor, out var m) && m != null) return m;
            if (hullShader == null) hullShader = Resources.Load<Shader>("Frontier/Hull");
            if (hullShader == null) return Visuals.Lit(teamColor);
            m = new Material(hullShader) { name = "Frontier livery", mainTexture = Texture("Frontier/Livery"), enableInstancing = true };
            m.SetColor("_TeamColor", teamColor);
            m.SetFloat("_Livery", 1f);
            liveries[teamColor] = m;
            return m;
        }

        static Material Hull(Material src, bool accent, bool crystal)
        {
            var key = (src, accent, crystal);
            if (finishes.TryGetValue(key, out var m) && m != null) return m;
            if (hullShader == null) hullShader = Resources.Load<Shader>("Frontier/Hull");
            if (hullShader == null) return src;
            bool metal = src.name.StartsWith("metal") || src.name == "dark";
            m = new Material(hullShader) { name = src.name, mainTexture = src.mainTexture, color = src.color, enableInstancing = true };
            m.mainTextureScale = src.mainTextureScale;
            m.mainTextureOffset = src.mainTextureOffset;
            if (src.name == "metalDark") m.color = new Color(.30f, .36f, .41f);
            else if (src.name == "metal") m.color = new Color(.68f, .73f, .72f);
            m.SetFloat("_Metallic", metal ? .48f : .10f);
            m.SetFloat("_Glossiness", crystal ? .78f : metal ? .52f : .28f);
            m.SetFloat("_Signal", crystal ? .50f : accent ? .12f : 0f);
            finishes[key] = m;
            return m;
        }

        static readonly Dictionary<Material, Material> textured = new Dictionary<Material, Material>();

        static Material WithTexture(Material src, Texture2D tex)
        {
            if (tex == null) return src;
            if (textured.TryGetValue(src, out var m) && m != null) return m;
            m = new Material(src) { name = src.name, mainTexture = tex, color = Color.white, enableInstancing = true };
            textured[src] = m;
            return m;
        }

        /// <summary>Calmer colours for the bright nature-kit materials so rocks and plants sit on an alien world.</summary>
        static readonly Dictionary<string, Color> recolor = new Dictionary<string, Color>
        {
            { "grass", new Color(0.36f, 0.46f, 0.36f) },
            { "dirt", new Color(0.46f, 0.42f, 0.4f) },
            { "rock", new Color(0.52f, 0.47f, 0.44f) },
            { "rockDark", new Color(0.34f, 0.31f, 0.3f) },
            { "rockTrack", new Color(0.44f, 0.4f, 0.38f) },
            { "leafsGreen", new Color(0.35f, 0.6f, 0.38f) },
        };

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
            m = new Material(src) { name = src.name + " (team)", enableInstancing = true };
            // accent parts take the owner colour outright (a multiply would muddy it against orange or red trim)
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            tinted[(src, c)] = m;
            return m;
        }

        static readonly Dictionary<(Material, Color), Material> shaded = new Dictionary<(Material, Color), Material>();

        /// <summary>Shared copy of a material in its own grey value times a colour (lighter parts stay lighter).</summary>
        public static Material Shaded(Material src, Color c)
        {
            if (shaded.TryGetValue((src, c), out var m) && m != null) return m;
            m = new Material(src) { name = src.name + " (shaded)", enableInstancing = true };
            Color baseColor = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            float grey = Mathf.Lerp(0.45f, 1f, baseColor.grayscale);
            var col = new Color(c.r * grey, c.g * grey, c.b * grey, baseColor.a);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            shaded[(src, c)] = m;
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

        /// <summary>Finds a child whose name is, or failing that contains, one of the given words (case-insensitive).
        /// Exact names win over partial matches, and the instantiated model root itself (named "...(Clone)") is skipped,
        /// so a model called "turret_double" doesn't match "turret" before its real "turret" child does.</summary>
        public static Transform FindChild(Transform root, params string[] words)
        {
            var all = root.GetComponentsInChildren<Transform>(true);
            foreach (var w in words)
                foreach (var t in all)
                    if (t != root && !t.name.EndsWith("(Clone)") && t.name.ToLowerInvariant() == w) return t;
            foreach (var w in words)
                foreach (var t in all)
                    if (t != root && !t.name.EndsWith("(Clone)") && t.name.ToLowerInvariant().Contains(w)) return t;
            return null;
        }
    }
}
