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
        float timer;
        public bool enabled = true;

        public Texture2D Texture => tex;

        public FogOfWar(World world)
        {
            this.world = world;
            w = world.width; h = world.height;
            state = new byte[w * h];
            tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            pixels = new Color32[w * h];

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(quad.GetComponent<Collider>());
            quad.name = "Fog";
            quad.transform.SetParent(World.Root, false);
            quad.transform.position = new Vector3(w * 0.5f, 0.06f, h * 0.5f);
            quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(w, h, 1f);
            var mat = Visuals.NewUnlit(Color.white);
            mat.mainTexture = tex;
            quad.GetComponent<Renderer>().sharedMaterial = mat;
            Refresh();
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
            Refresh();
        }

        public void Tick(float dt)
        {
            timer -= dt;
            if (timer > 0f) return;
            timer = 0.2f;
            Refresh();
        }

        /// <summary>The local player's own or an ally's (allies share sight, chapter 4).</summary>
        static bool Friendly(Player me, Player owner) => me != null && me.IsAlly(owner);

        public void Refresh()
        {
            for (int i = 0; i < state.Length; i++) if (state[i] == 2) state[i] = 1;
            var me = world.local;
            // allies share sight (chapter 4): their units light the fog and are always shown, like your own
            foreach (var u in world.units) if (Friendly(me, u.owner) && u.alive) Reveal(u.Pos, u.vision);
            foreach (var b in world.buildings) if (Friendly(me, b.owner) && b.alive) Reveal(b.Center, b.vision + b.radius * 0.5f);

            foreach (var u in world.units)
                if (u.owner == me) continue;
                else if (Friendly(me, u.owner)) u.SetVisible(!u.InGate);   // an ally inside a gate stays hidden (ShowInGate)
                else u.SetVisible(IsVisible(u.Pos) && u.Targetable);   // a unit in the Seam can't be seen
            foreach (var b in world.buildings)
            {
                if (b.owner == me) continue;
                if (Friendly(me, b.owner)) { b.seenByLocal = true; b.SetVisible(true); continue; }
                bool vis = IsVisible(b.Center) || IsVisible(b.ClosestPoint(b.Center + Vector3.one * 99f)) || IsVisible(b.ClosestPoint(b.Center - Vector3.one * 99f));
                // a hulk adrift (Moorings) shows only while in sight, like a unit; it is remembered again once moored
                if (b.Adrift) { b.SetVisible(vis); continue; }
                if (vis) b.seenByLocal = true;
                b.SetVisible(b.seenByLocal);
            }

            for (int i = 0; i < state.Length; i++)
            {
                byte a = !enabled ? (byte)0 : state[i] == 2 ? (byte)0 : state[i] == 1 ? (byte)140 : (byte)235;
                pixels[i] = new Color32(6, 8, 14, a);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false);
        }

        void Reveal(Vector3 p, float r)
        {
            int cx = Mathf.FloorToInt(p.x), cy = Mathf.FloorToInt(p.z);
            int ir = Mathf.CeilToInt(r);
            float r2 = r * r;
            for (int y = cy - ir; y <= cy + ir; y++)
            {
                if (y < 0 || y >= h) continue;
                for (int x = cx - ir; x <= cx + ir; x++)
                {
                    if (x < 0 || x >= w) continue;
                    float dx = x + 0.5f - p.x, dy = y + 0.5f - p.z;
                    if (dx * dx + dy * dy <= r2) state[y * w + x] = 2;
                }
            }
        }
    }
}
