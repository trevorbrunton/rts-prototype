using UnityEngine;

namespace RTS
{
    /// <summary>An ore crystal or a flux vent. Workers take a fixed amount per trip until it runs dry.</summary>
    public class ResourceNode : MonoBehaviour
    {
        public ResourceType type;
        public int amount;
        public Vector2Int cell;
        public float radius = 0.6f;
        public bool depleted;
        public bool seenByLocal;
        Transform model;

        public int TripAmount => type == ResourceType.Ore ? 5 : 4;
        public float MineTime => type == ResourceType.Ore ? 2.0f : 2.5f;
        public string DisplayName => type == ResourceType.Ore ? "Ore crystal" : "Flux vent";
        public Vector3 Pos => transform.position;

        public static ResourceNode Create(ResourceType type, Vector2Int cell, int amount)
        {
            var go = new GameObject(type == ResourceType.Ore ? "Ore" : "Flux");
            go.transform.SetParent(World.Root, false);
            go.transform.position = MapGrid.CellCenter(cell);
            var n = go.AddComponent<ResourceNode>();
            n.type = type; n.cell = cell; n.amount = amount;
            if (type == ResourceType.Ore)
            {
                var m = Visuals.Prim(PrimitiveType.Cube, go.transform, new Vector3(0, 0.45f, 0), new Vector3(0.75f, 0.9f, 0.75f), Visuals.Lit(new Color(0.35f, 0.85f, 1f)));
                m.transform.localRotation = Quaternion.Euler(0, Random.Range(0f, 90f), 12f);
                n.model = m.transform;
            }
            else
            {
                var m = Visuals.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0, 0.25f, 0), new Vector3(1.6f, 0.25f, 1.6f), Visuals.Lit(new Color(0.55f, 1f, 0.35f)));
                Visuals.Prim(PrimitiveType.Sphere, go.transform, new Vector3(0, 0.55f, 0), new Vector3(0.8f, 0.5f, 0.8f), Visuals.Lit(new Color(0.85f, 1f, 0.5f)));
                n.model = m.transform;
                n.radius = 0.9f;
            }
            World.I.grid.SetRect(cell.x, cell.y, 1, 1, 3);
            World.I.resources.Add(n);
            return n;
        }

        /// <summary>Takes up to one trip's worth. Returns the amount taken.</summary>
        public int Take()
        {
            if (depleted) return 0;
            int got = Mathf.Min(TripAmount, amount);
            amount -= got;
            if (model != null && type == ResourceType.Ore)
            {
                float k = Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(amount / 900f));
                model.localScale = new Vector3(0.75f * k, 0.9f * k, 0.75f * k);
            }
            if (amount <= 0) Deplete();
            return got;
        }

        void Deplete()
        {
            depleted = true;
            World.I.grid.SetRect(cell.x, cell.y, 1, 1, 0);
            World.I.resources.Remove(this);
            Destroy(gameObject);
        }
    }
}
