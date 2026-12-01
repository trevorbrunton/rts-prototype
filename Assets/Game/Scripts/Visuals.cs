using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Placeholder visuals built from Unity primitives so the game runs with no art assets.</summary>
    public static class Visuals
    {
        static readonly Dictionary<Color, Material> lit = new Dictionary<Color, Material>();
        static readonly Dictionary<Color, Material> unlit = new Dictionary<Color, Material>();
        static Shader litShader, unlitShader;
        static Texture2D white;

        public static Texture2D White
        {
            get
            {
                if (white == null) { white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); }
                return white;
            }
        }

        static Shader LitShader
        {
            get
            {
                if (litShader == null)
                    litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
                return litShader;
            }
        }

        static Shader UnlitShader
        {
            get
            {
                if (unlitShader == null)
                    unlitShader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                return unlitShader;
            }
        }

        public static Material Lit(Color c)
        {
            if (lit.TryGetValue(c, out var m) && m != null) return m;
            m = new Material(LitShader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.2f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.2f);
            lit[c] = m;
            return m;
        }

        /// <summary>Unlit, supports transparency through the colour's alpha.</summary>
        public static Material Unlit(Color c)
        {
            if (unlit.TryGetValue(c, out var m) && m != null) return m;
            m = new Material(UnlitShader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            m.color = c;
            m.renderQueue = 3000;
            unlit[c] = m;
            return m;
        }

        public static Material NewUnlit(Color c)
        {
            var m = new Material(UnlitShader);
            m.color = c;
            m.renderQueue = 3000;
            return m;
        }

        public static PrimitiveType ToPrimitive(Shape s)
        {
            switch (s)
            {
                case Shape.Sphere: return PrimitiveType.Sphere;
                case Shape.Capsule: return PrimitiveType.Capsule;
                case Shape.Cylinder: return PrimitiveType.Cylinder;
                default: return PrimitiveType.Cube;
            }
        }

        public static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider = true)
        {
            var go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider) Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>Flat ring under a selected unit or building.</summary>
        public static GameObject SelectionRing(Transform parent, float radius, Color c)
        {
            var go = Prim(PrimitiveType.Cylinder, parent, new Vector3(0, 0.03f, 0), new Vector3(radius * 2.3f, 0.01f, radius * 2.3f), Unlit(new Color(c.r, c.g, c.b, 0.45f)), false);
            go.name = "SelectionRing";
            go.SetActive(false);
            return go;
        }

        public static Color Darken(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);
    }

    /// <summary>Short-lived visual effects: shot tracers, hit flashes, explosions, command markers.</summary>
    public class Effect : MonoBehaviour
    {
        float life, age;
        Vector3 startScale, endScale;
        LineRenderer line;
        Renderer rend;
        Color color;

        public static void Tracer(Vector3 from, Vector3 to, Color c)
        {
            var go = new GameObject("Tracer");
            go.transform.SetParent(World.Root, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.SetPosition(0, from); lr.SetPosition(1, to);
            lr.startWidth = 0.08f; lr.endWidth = 0.04f;
            lr.sharedMaterial = Visuals.Unlit(c);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var e = go.AddComponent<Effect>();
            e.life = 0.08f; e.line = lr;
        }

        public static void Burst(Vector3 pos, float size, Color c, float life = 0.35f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(World.Root, false);
            go.transform.position = pos;
            var e = go.AddComponent<Effect>();
            e.rend = go.GetComponent<Renderer>();
            e.rend.material = Visuals.NewUnlit(new Color(c.r, c.g, c.b, 0.7f));
            e.color = c;
            e.life = life;
            e.startScale = Vector3.one * size * 0.3f;
            e.endScale = Vector3.one * size;
            go.transform.localScale = e.startScale;
        }

        public static void Marker(Vector3 pos, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(World.Root, false);
            go.transform.position = pos + Vector3.up * 0.05f;
            var e = go.AddComponent<Effect>();
            e.rend = go.GetComponent<Renderer>();
            e.rend.material = Visuals.NewUnlit(new Color(c.r, c.g, c.b, 0.8f));
            e.color = c;
            e.life = 0.45f;
            e.startScale = new Vector3(1.4f, 0.01f, 1.4f);
            e.endScale = new Vector3(0.2f, 0.01f, 0.2f);
            go.transform.localScale = e.startScale;
        }

        void Update()
        {
            age += Time.deltaTime;
            float t = Mathf.Clamp01(age / life);
            if (rend != null)
            {
                transform.localScale = Vector3.Lerp(startScale, endScale, t);
                var c = color; c.a = 0.7f * (1f - t);
                rend.material.color = c;
            }
            if (age >= life) Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (rend != null && rend.material != null) Destroy(rend.material);
        }
    }
}
