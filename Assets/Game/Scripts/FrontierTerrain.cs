using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Shared geology for the maps. Each obstacle uses the grid rectangle for its extent.</summary>
    static class FrontierTerrain
    {
        static readonly Dictionary<Color, Material> surfaces = new Dictionary<Color, Material>();
        static readonly Mesh[] shelves = new Mesh[6];
        static Material basalt;

        static Material Surface(Color tint, bool cliff)
        {
            var shader = Resources.Load<Shader>("Frontier/Geology");
            if (shader == null) return Visuals.Lit(tint);
            var m = new Material(shader);
            m.name = cliff ? "Banded basalt" : "Regolith";
            m.mainTexture = Art.Texture("Frontier/Regolith");
            m.color = tint;
            m.SetFloat("_Cliff", cliff ? 1f : 0f);
            return m;
        }

        public static Material Ground(Color region)
        {
            if (!surfaces.TryGetValue(region, out var m) || m == null)
            {
                // Retain the map designer's warm/cool regional differences on the shared mineral bed.
                var tint = new Color(0.93f + (region.r - 0.23f) * 4f,
                                     0.95f + (region.g - 0.23f) * 4f,
                                     1.00f + (region.b - 0.23f) * 4f);
                surfaces[region] = m = Surface(tint, false);
            }
            return m;
        }

        public static void Outcrop(Transform parent, RectInt area, float height)
        {
            if (basalt == null) basalt = Surface(new Color(0.92f, 0.91f, 0.93f), true);
            var rng = new System.Random(area.x * 7919 + area.y * 104729 + area.width);
            int nx = Mathf.Max(1, Mathf.RoundToInt(area.width / 3.2f));
            int nz = Mathf.Max(1, Mathf.RoundToInt(area.height / 3.2f));
            float dx = (float)area.width / nx, dz = (float)area.height / nz;
            for (int x = 0; x < nx; x++)
                for (int z = 0; z < nz; z++)
                {
                    int variant = rng.Next(shelves.Length);
                    if (shelves[variant] == null) shelves[variant] = Shelf(variant);
                    var go = new GameObject("Basalt shelf", typeof(MeshFilter), typeof(MeshRenderer));
                    go.transform.SetParent(parent, false);
                    go.transform.localPosition = new Vector3(area.x + (x + 0.5f) * dx, -0.05f, area.y + (z + 0.5f) * dz);
                    go.transform.localScale = new Vector3(dx * 1.07f, height * (0.70f + 0.52f * (float)rng.NextDouble()), dz * 1.07f);
                    go.GetComponent<MeshFilter>().sharedMesh = shelves[variant];
                    go.GetComponent<Renderer>().sharedMaterial = basalt;
                }
        }

        // Chipped corners, recessed seams and an inclined cap give each shelf a distinct silhouette.
        static Mesh Shelf(int variant)
        {
            var rng = new System.Random(731 + variant * 821);
            var profile = new[] { new Vector2(-0.49f,-0.30f), new Vector2(-0.30f,-0.49f),
                new Vector2(0.28f,-0.49f), new Vector2(0.49f,-0.26f), new Vector2(0.49f,0.29f),
                new Vector2(0.24f,0.49f), new Vector2(-0.33f,0.49f), new Vector2(-0.49f,0.24f) };
            float[] width = { 1.04f, 0.97f, 0.88f, 0.95f, 0.89f, 0.80f, 0.85f, 0.71f };
            float[] level = { 0f, 0.24f, 0.31f, 0.36f, 0.60f, 0.67f, 0.72f, 0.92f };
            Color[] beds = { new Color(.57f,.64f,.70f), new Color(.83f,.76f,.66f),
                new Color(.48f,.49f,.51f), new Color(.72f,.77f,.82f), new Color(.90f,.79f,.65f),
                new Color(.44f,.50f,.56f), new Color(.93f,.91f,.85f) };
            var rings = new Vector3[level.Length, profile.Length];
            for (int i = 0; i < profile.Length; i++)
            {
                var p = profile[i] * (0.92f + (float)rng.NextDouble() * 0.15f);
                float dip = 0.24f * p.x - 0.16f * p.y + (float)rng.NextDouble() * 0.12f;
                for (int j = 0; j < level.Length; j++)
                    rings[j,i] = new Vector3(p.x * width[j] + level[j] * 0.06f,
                        level[j] * (1f + dip), p.y * width[j]);
            }
            var verts = new List<Vector3>();
            var indices = new List<int>();
            var colors = new List<Color>();
            void Face(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                int first = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                indices.Add(first); indices.Add(first + 1); indices.Add(first + 2);
                colors.Add(color); colors.Add(color); colors.Add(color);
            }
            for (int i = 0; i < profile.Length; i++)
            {
                int n = (i + 1) % profile.Length;
                float value = 0.90f + (float)rng.NextDouble() * 0.16f;
                for (int j = 0; j < beds.Length; j++)
                {
                    Face(rings[j,i], rings[j+1,i], rings[j,n], beds[j] * value);
                    Face(rings[j,n], rings[j+1,i], rings[j+1,n], beds[j] * value);
                }
                int top = level.Length - 1;
                Face(rings[top,n], rings[top,i], new Vector3(.04f, 1f, -.03f), new Color(1.00f,.96f,.88f) * value);
            }
            var mesh = new Mesh { name = "Basalt shelf " + variant };
            mesh.SetVertices(verts); mesh.SetColors(colors); mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
