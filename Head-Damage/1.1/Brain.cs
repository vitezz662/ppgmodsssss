using UnityEngine;

namespace RealKills
{
    public sealed class Brain : MonoBehaviour, Messages.IShot, Messages.IExitShot
    {
        internal static readonly Color32 Blood = new Color32(150, 4, 17, 255);
        internal Head Owner { get; private set; }
        SpriteRenderer display;
        PolygonCollider2D exposed;
        PhysicalBehaviour physical;
        Texture2D texture;
        Sprite image;

        internal void Initialise(Head owner)
        {
            Owner = owner;
            gameObject.layer = owner.gameObject.layer;
            gameObject.AddComponent<Optout>();
            gameObject.AddComponent<PseudoBloodImpactHelper>().Color = Blood;
            display = gameObject.AddComponent<SpriteRenderer>();
            Align();
        }

        void Align()
        {
            if (!Owner) { Destroy(gameObject); return; }
            Transform t = Owner.transform;
            if (transform.localScale != t.lossyScale) transform.localScale = t.lossyScale;
            transform.SetPositionAndRotation(t.position, t.rotation);
        }

        void FixedUpdate() { Align(); }
        void LateUpdate() { Align(); }

        internal static Color32 Colour(int x, int y, bool cut)
        {
            int pattern = (x * 3 + y * 7 + (x * y) % 5) % 11;
            if (cut) return pattern < 5 ? new Color32(155, 48, 73, 255) : new Color32(204, 84, 99, 255);
            if (pattern < 3) return new Color32(170, 66, 89, 255);
            if (pattern < 7) return new Color32(222, 113, 127, 255);
            return new Color32(247, 158, 150, 255);
        }

        internal void Refresh(BrainTissue tissue, Fracture skull, HeadShape shape,
            SpriteRenderer skin, Vector2 cell, Vector2 pivot, PhysicalProperties material)
        {
            Fracture grid = tissue.Cells;
            int w = grid.Width, h = grid.Height;
            var mask = new bool[w * h];
            var colors = new Color32[mask.Length];
            int count = 0;
            for (int i = 0; i < mask.Length; i++)
            {
                if (!grid.Solid[i]) continue;
                colors[i] = Colour(i % w, i / w, grid.Cut[i]);
                if (skull.Solid[i]) continue;
                mask[i] = true;
                count++;
            }
            if (!texture)
            {
                texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
                texture.filterMode = FilterMode.Point;
                texture.wrapMode = TextureWrapMode.Clamp;
                image = Sprite.Create(texture, new Rect(0, 0, w, h),
                    new Vector2(pivot.x / (w * cell.x), pivot.y / (h * cell.y)),
                    1f / cell.x, 0, SpriteMeshType.FullRect);
                display.sprite = image;
                display.sortingLayerID = skin.sortingLayerID;
                display.sortingOrder = skin.sortingOrder - 1;
            }
            texture.SetPixels32(colors);
            texture.Apply(false);
            if (count == 0)
            {
                if (exposed) exposed.enabled = false;
                return;
            }
            if (!exposed)
            {
                gameObject.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
                exposed = gameObject.AddComponent<PolygonCollider2D>();
            }
            exposed.enabled = true;
            shape.SetShape(exposed, grid.Rectangles(mask), pivot);
            var head = Owner.GetComponent<LimbBehaviour>();
            if (head.Collider) Physics2D.IgnoreCollision(exposed, head.Collider);
            if (head.Person && head.Person.Limbs != null)
                foreach (var limb in head.Person.Limbs)
                    if (limb && limb != head && limb.PhysicalBehaviour && limb.PhysicalBehaviour.colliders != null)
                        foreach (var other in limb.PhysicalBehaviour.colliders)
                            if (other && other.enabled && other.gameObject.activeInHierarchy)
                                Physics2D.IgnoreCollision(exposed, other);
            if (!physical)
            {
                gameObject.AddComponent<AudioSourceTimeScaleBehaviour>();
                physical = gameObject.AddComponent<PhysicalBehaviour>();
                physical.Properties = material;
                physical.SpawnSpawnParticles = false;
                physical.HasOutline = false;
                physical.Selectable = false;
                physical.PlaySliderSound = false;
                physical.DisplayBloodDecals = false;
            }
            physical.BakeColliderGridPoints();
        }

        public void Shot(Shot shot)
        {
            if (Owner && BrainSettings.Active) Owner.QueueHit(shot, true);
        }

        public void ExitShot(Shot shot)
        {
            if (Owner && BrainSettings.Active) Owner.ExitShot(shot);
        }

        void OnDestroy()
        {
            if (image) Destroy(image);
            if (texture) Destroy(texture);
        }
    }
}
