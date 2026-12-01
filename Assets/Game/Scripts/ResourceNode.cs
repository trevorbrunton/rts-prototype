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
        Vector3 modelBase = Vector3.one;
        float ventTimer;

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
            var art = Art.Spawn(type == ResourceType.Ore ? Theme.OreModel : Theme.FluxModel, go.transform,
                type == ResourceType.Ore ? new Vector2(1.0f, 1.0f) : new Vector2(1.7f, 1.7f), type == ResourceType.Ore ? 1.3f : 0.5f, Random.Range(0f, 360f), type == ResourceType.Ore ? new Color(0.35f, 0.8f, 1f) : (Color?)null);
            if (art != null)
            {
                n.model = art;
                n.modelBase = art.localScale;
                Art.AddPickCollider(go, new Vector3(1f, 1f, 1f), new Vector3(0, 0.5f, 0));
                if (type == ResourceType.Flux)
                {
                    n.radius = 0.9f;
                    // glowing pool in the crater so vents read as flux from far away
                    Visuals.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0, 0.08f, 0), new Vector3(0.9f, 0.01f, 0.9f), Visuals.Unlit(new Color(0.6f, 1f, 0.35f, 0.85f)), false);
                }
            }
            else if (type == ResourceType.Ore)
            {
                var m = Visuals.Prim(PrimitiveType.Cube, go.transform, new Vector3(0, 0.45f, 0), new Vector3(0.75f, 0.9f, 0.75f), Visuals.Lit(new Color(0.35f, 0.85f, 1f)));
                m.transform.localRotation = Quaternion.Euler(0, Random.Range(0f, 90f), 12f);
                n.model = m.transform;
                n.modelBase = m.transform.localScale;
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
                model.localScale = modelBase * k;
            }
            if (amount <= 0) Deplete();
            return got;
        }

        void Update()
        {
            // flux vents puff now and then so they read as vents
            if (type != ResourceType.Flux) return;
            ventTimer -= Time.deltaTime;
            if (ventTimer > 0f) return;
            ventTimer = Random.Range(1.2f, 2.4f);
            Fx.Play(FxType.Sparkle, Pos + Vector3.up * 0.5f, new Color(0.6f, 1f, 0.35f), 1f, 3);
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
