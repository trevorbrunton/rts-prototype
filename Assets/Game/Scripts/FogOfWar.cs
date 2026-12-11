using UnityEngine;

namespace RTS
{
    /// <summary>Fog of war for the local player: unexplored (black), explored (dim) and currently visible.</summary>
    public class FogOfWar
    {
        readonly World world;
        readonly byte[] state;  // 0 unexplored, 1 explored, 2 visible
        readonly int w, h;
        readonly Texture2D tex;
        readonly Color32[] pixels;
        readonly byte[] opacity, horizontal;
        readonly Material material;
        bool textureReady;
        public bool enabled = true;

        public FogOfWar(World world)
        {
            this.world = world;
            w = world.width; h = world.height;
            state = new byte[w * h];
            tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            pixels = new Color32[w * h];
            opacity = new byte[w * h];
            horizontal = new byte[w * h];
            Shader.SetGlobalTexture("_MeridianVisibility", tex);
            Shader.SetGlobalVector("_MeridianMapScale", new Vector4(1f / w, 1f / h, 1f, 0f));

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            RuntimeObjects.Destroy(quad.GetComponent<Collider>());
            quad.name = "Fog";
            quad.transform.SetParent(World.Root, false);
            quad.transform.position = new Vector3(w * 0.5f, 0.06f, h * 0.5f);
            quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(w, h, 1f);
            material = Visuals.NewUnlit(Color.white);
            material.mainTexture = tex;
            quad.GetComponent<Renderer>().sharedMaterial = material;
        }

        public bool IsVisible(Vector2Int c) => !enabled || (c.x >= 0 && c.y >= 0 && c.x < w && c.y < h && state[c.y * w + c.x] == 2);
        public bool IsExplored(Vector2Int c) => !enabled || (c.x >= 0 && c.y >= 0 && c.x < w && c.y < h && state[c.y * w + c.x] >= 1);
        public bool IsVisible(Vector3 p) => IsVisible(world.grid.WorldToCell(p));
        public byte StateAt(int x, int y) => enabled ? state[y * w + x] : (byte)2;

        /// <summary>One byte per cell: 1 if the player has explored it. For saving.</summary>
        public byte[] ExploredMask()
        {
            var m = new byte[state.Length];
            for (int i = 0; i < state.Length; i++) m[i] = state[i] >= 1 ? (byte)1 : (byte)0;
            return m;
        }

        /// <summary>Marks cells explored from a saved mask; ignores a mask of the wrong size.</summary>
        public void LoadExplored(byte[] mask)
        {
            if (mask == null || mask.Length != state.Length) return;
            for (int i = 0; i < state.Length; i++) if (mask[i] != 0 && state[i] == 0) state[i] = 1;
        }

        /// <summary>The local player's own or an ally's (allies share sight, chapter 4).</summary>
        static bool Friendly(Player me, Player owner) => me != null && me.IsAlly(owner);

        internal void Refresh(VisionMap vision)
        {
            vision?.UpdateExplored(state);
            var me = world.local;
            foreach (var u in world.units)
                if (u.owner == me) continue;
                else if (Friendly(me, u.owner)) u.SetVisible(!u.InGate);   // an ally inside a gate stays hidden (ShowInGate)
                else u.SetVisible(IsVisible(u.Pos) && u.Targetable);   // a unit in the Seam can't be seen
            foreach (var b in world.buildings)
            {
                if (b.owner == me) continue;
                if (Friendly(me, b.owner)) { b.seenByLocal = true; b.SetVisible(true); continue; }
                bool vis = !enabled || (vision != null && vision.SeesRect(b.cell, b.def.size));
                // a hulk adrift (Moorings) shows only while in sight, like a unit; it is remembered again once moored
                if (b.Adrift) { b.SetVisible(vis); continue; }
                if (vis) b.seenByLocal = true;
                b.SetVisible(b.seenByLocal);
            }

            foreach (var node in world.resources)
            {
                if (enabled && IsExplored(node.cell)) node.seenByLocal = true;
                node.RefreshVisibility(!enabled || node.seenByLocal);
            }

            bool changed = false;
            for (int i = 0; i < state.Length; i++)
            {
                byte a = !enabled ? (byte)0 : state[i] == 2 ? (byte)0 : state[i] == 1 ? (byte)140 : (byte)235;
                if (textureReady && opacity[i] == a) continue;
                changed = true;
                opacity[i] = a;
            }
            if (!changed) return;
            // Feather the visual boundary only. Orders, targeting and saves still use exact cell visibility.
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    horizontal[i] = (byte)((opacity[i - Mathf.Min(2, x)] + 2 * opacity[i - Mathf.Min(1, x)] +
                        4 * opacity[i] + 2 * opacity[i + Mathf.Min(1, w - 1 - x)] + opacity[i + Mathf.Min(2, w - 1 - x)]) / 10);
                }
            for (int y = 0; y < h; y++)
            {
                int above = Mathf.Min(1, h-1-y) * w, above2 = Mathf.Min(2, h-1-y) * w;
                int below = Mathf.Min(1, y) * w, below2 = Mathf.Min(2, y) * w;
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    byte alpha = (byte)((horizontal[i-below2] + 2 * horizontal[i-below] + 4 * horizontal[i] +
                        2 * horizontal[i+above] + horizontal[i+above2]) / 10);
                    pixels[i] = new Color32(16, 24, 32, alpha);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false);
            textureReady = true;
        }

        internal void Dispose()
        {
            if (Shader.GetGlobalTexture("_MeridianVisibility") == tex)
            {
                Shader.SetGlobalTexture("_MeridianVisibility", null);
                Shader.SetGlobalVector("_MeridianMapScale", Vector4.zero);
            }
            RuntimeObjects.Destroy(material);
            RuntimeObjects.Destroy(tex);
        }
    }
}
