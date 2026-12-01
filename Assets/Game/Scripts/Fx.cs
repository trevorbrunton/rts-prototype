using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    public enum FxType { Muzzle, Sparks, Explosion, Smoke, Dust, Sparkle }

    /// <summary>
    /// Particle effects. Each effect type is one shared ParticleSystem that emits at any position,
    /// so a big battle costs a handful of draw calls instead of one object per shot.
    /// </summary>
    public class Fx : MonoBehaviour
    {
        static Fx inst;
        readonly Dictionary<FxType, ParticleSystem> systems = new Dictionary<FxType, ParticleSystem>();
        static Texture2D soft, spark;
        static Material additive, alpha;

        public static Fx I
        {
            get
            {
                if (inst == null)
                {
                    var go = new GameObject("Effects");
                    if (Application.isPlaying) Object.DontDestroyOnLoad(go);   // edit-mode tests kill units too
                    inst = go.AddComponent<Fx>();
                }
                return inst;
            }
        }

        public static void Play(FxType type, Vector3 pos, Color color, float size = 1f, int count = -1)
        {
            if (!Application.isPlaying) return;   // edit-mode tests step units without a running game
            if (World.I != null && World.I.fog != null && World.I.fog.enabled && !World.I.fog.IsVisible(pos)) return;
            // low tier: drop some of the small effects; explosions always play
            if (QualityTier.Current == Tier.Low && type != FxType.Explosion && Random.value > QualityTier.EffectKeepChance) return;
            I.Emit(type, pos, color, size, count);
        }

        void Emit(FxType type, Vector3 pos, Color color, float size, int count)
        {
            var ps = Get(type);
            var ep = new ParticleSystem.EmitParams { position = pos, applyShapeToPosition = true };
            switch (type)
            {
                case FxType.Muzzle:
                    ep.startColor = Color.Lerp(color, Color.white, 0.5f);
                    ep.startSize = 0.45f * size;
                    ps.Emit(ep, count < 0 ? 2 : count);
                    break;
                case FxType.Sparks:
                    ep.startColor = Color.Lerp(color, new Color(1f, 0.85f, 0.5f), 0.6f);
                    ps.Emit(ep, count < 0 ? 6 : count);
                    break;
                case FxType.Explosion:
                    for (int i = 0; i < (count < 0 ? 14 : count); i++)
                    {
                        ep.startSize = Random.Range(0.6f, 1.3f) * size;
                        ep.velocity = Random.onUnitSphere * Random.Range(1f, 3.5f) * Mathf.Sqrt(size) + Vector3.up * 1.5f;
                        ep.startColor = Color.Lerp(new Color(1f, 0.55f, 0.15f), new Color(1f, 0.9f, 0.5f), Random.value);
                        ps.Emit(ep, 1);
                    }
                    Play(FxType.Smoke, pos, Color.gray, size, Mathf.RoundToInt(6 * size) + 2);
                    Play(FxType.Sparks, pos, Color.white, size, 10);
                    break;
                case FxType.Smoke:
                    for (int i = 0; i < (count < 0 ? 4 : count); i++)
                    {
                        ep.startSize = Random.Range(0.8f, 1.6f) * size;
                        ep.velocity = new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(0.6f, 1.4f), Random.Range(-0.6f, 0.6f)) * Mathf.Sqrt(size);
                        ps.Emit(ep, 1);
                    }
                    break;
                case FxType.Dust:
                    ep.startSize = 0.7f * size;
                    ps.Emit(ep, count < 0 ? 3 : count);
                    break;
                case FxType.Sparkle:
                    ep.startColor = Color.Lerp(color, Color.white, 0.3f);
                    ps.Emit(ep, count < 0 ? 6 : count);
                    break;
            }
        }

        ParticleSystem Get(FxType type)
        {
            if (systems.TryGetValue(type, out var ps) && ps != null) return ps;
            var go = new GameObject("Fx " + type);
            go.transform.SetParent(transform, false);
            ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 600;
            main.loop = false;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.05f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var sol = ps.sizeOverLifetime; sol.enabled = true;

            switch (type)
            {
                case FxType.Muzzle:
                    main.startLifetime = 0.07f; main.startSpeed = 0f; main.startSize = 0.45f;
                    r.sharedMaterial = Mat("muzzle", true);
                    col.color = Fade(Color.white, 1f, 0f);
                    sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1f, 1, 0.4f));
                    break;
                case FxType.Sparks:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
                    main.gravityModifier = 1.2f;
                    shape.radius = 0.1f;
                    r.sharedMaterial = AdditiveSpark;
                    r.renderMode = ParticleSystemRenderMode.Stretch;
                    r.velocityScale = 0.05f; r.lengthScale = 1.5f;
                    col.color = Fade(Color.white, 1f, 0f);
                    break;
                case FxType.Explosion:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
                    main.startSpeed = 0f;
                    shape.radius = 0.3f;
                    r.sharedMaterial = Additive;
                    col.color = Fade(Color.white, 1f, 0f);
                    sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.5f, 1, 1.6f));
                    break;
                case FxType.Smoke:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2f);
                    main.startSpeed = 0f;
                    main.startColor = new Color(0.25f, 0.24f, 0.23f, 0.6f);
                    shape.radius = 0.3f;
                    r.sharedMaterial = Mat("smoke", false);
                    col.color = Fade(Color.white, 0.6f, 0f);
                    sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 1.8f));
                    break;
                case FxType.Dust:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
                    main.startColor = new Color(0.62f, 0.56f, 0.46f, 0.55f);
                    main.gravityModifier = -0.05f;
                    shape.shapeType = ParticleSystemShapeType.Hemisphere; shape.radius = 0.5f;
                    r.sharedMaterial = Mat("smoke", false);
                    col.color = Fade(Color.white, 0.55f, 0f);
                    sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 1.5f));
                    break;
                case FxType.Sparkle:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
                    main.gravityModifier = -0.3f;
                    shape.radius = 0.3f;
                    r.sharedMaterial = Mat("star", true);
                    col.color = Fade(Color.white, 1f, 0f);
                    break;
            }
            ps.Play();
            systems[type] = ps;
            return ps;
        }

        static Gradient Fade(Color c, float a0, float a1)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                      new[] { new GradientAlphaKey(a0, 0f), new GradientAlphaKey(a0, 0.3f), new GradientAlphaKey(a1, 1f) });
            return g;
        }

        static Texture2D SoftDot
        {
            get
            {
                if (soft != null) return soft;
                soft = Art.Texture("Fx/soft") ?? MakeDot(64, 2.2f);
                return soft;
            }
        }

        static Texture2D SparkDot
        {
            get
            {
                if (spark != null) return spark;
                spark = Art.Texture("Fx/spark") ?? MakeDot(32, 4f);
                return spark;
            }
        }

        static Texture2D MakeDot(int n, float falloff)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy)), falloff);
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            t.Apply();
            return t;
        }

        static Shader ParticleShader(bool add) =>
            Shader.Find(add ? "Legacy Shaders/Particles/Additive" : "Legacy Shaders/Particles/Alpha Blended")
            ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default");

        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

        /// <summary>A particle material from Resources/Fx/&lt;name&gt;, falling back to the generated soft dot.</summary>
        static Material Mat(string name, bool add)
        {
            string key = name + add;
            if (mats.TryGetValue(key, out var m) && m != null) return m;
            var tex = Art.Texture("Fx/" + name);
            m = tex == null ? (add ? Additive : AlphaBlend) : new Material(ParticleShader(add)) { mainTexture = tex };
            mats[key] = m;
            return m;
        }

        static Material Additive => additive != null ? additive : additive = new Material(ParticleShader(true)) { mainTexture = SoftDot };
        static Material sparkMat;
        static Material AdditiveSpark => sparkMat != null ? sparkMat : sparkMat = new Material(ParticleShader(true)) { mainTexture = SparkDot };
        static Material AlphaBlend => alpha != null ? alpha : alpha = new Material(ParticleShader(false)) { mainTexture = SoftDot };
    }
}
