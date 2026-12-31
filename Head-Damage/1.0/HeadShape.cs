using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;
using Object = UnityEngine.Object;

namespace RealKills
{
    internal sealed class HeadShape
    {
        readonly LimbBehaviour head;
        readonly PhysicalBehaviour physical;
        readonly SpriteRenderer renderer;
        readonly Sprite original;
        readonly Fracture grid;
        readonly Vector2 pivot, cell;
        readonly int w, h;
        readonly Color32[] skin, flesh, bone;
        readonly ShatteredObjectGenerator boneSource, fleshSource;
        readonly float mass;
        readonly Color32 blood;
        Brain brain;
        BrainTissue tissue;
        PolygonCollider2D collider;
        readonly List<SpriteRenderer> sections = new List<SpriteRenderer>();
        Sprite edge, silhouette;
        Texture2D silhouetteTexture;
        Texture2D edgeTexture;
        SpriteRenderer edgeRenderer;

        internal bool HasMaterial { get { return grid.Remaining > 0; } }

        internal HeadShape(LimbBehaviour limb, SpriteRenderer sr)
        {
            head = limb;
            physical = limb.PhysicalBehaviour;
            mass = physical.rigidbody.mass;
            renderer = sr;
            original = sr.sprite;
            Vector2 size = original.rect.size;
            float reduction = Mathf.Max(1f, Mathf.Max(size.x, size.y) / 32f);
            w = Mathf.Max(1, Mathf.RoundToInt(size.x / reduction));
            h = Mathf.Max(1, Mathf.RoundToInt(size.y / reduction));
            cell = new Vector2(size.x / w, size.y / h) / original.pixelsPerUnit;
            pivot = original.pivot / original.pixelsPerUnit;
            var layers = limb.ShatteredObjectGenerators;
            boneSource = layers ? layers.BoneGenerator : null;
            fleshSource = layers ? layers.FleshGenerator : null;
            skin = Sample(original);
            bone = Sample(boneSource ? boneSource.Sprite : null);
            flesh = Sample(fleshSource ? fleshSource.Sprite : null);
            var material = new bool[w * h];
            for (int i = 0; i < material.Length; i++) material[i] = skin[i].a > 64;
            grid = new Fracture(w, h, material, Random.Range(0, 100000000));
            var liquid = limb.GetOriginalBloodType();
            Color tint = liquid != null ? liquid.Color : new Color(.52f, .02f, .05f);
            tint.a = 1;
            blood = tint;
        }

        Color32[] Sample(Sprite sprite)
        {
            var pixels = new Color32[w * h];
            if (!sprite) return pixels;
            Texture2D texture = sprite.texture;
            Rect rect = sprite.rect;
            if (texture.isReadable)
            {
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    pixels[x + y * w] = texture.GetPixel((int)(rect.x + (x + .5f) * rect.width / w),
                        (int)(rect.y + (y + .5f) * rect.height / h));
                return pixels;
            }

            if (sprite == original)
                for (int i = 0; i < pixels.Length; i++)
                {
                    var point = Vector2.Scale(new Vector2(i % w + .5f, i / w + .5f), cell) - pivot;
                    if (head.Collider.OverlapPoint(head.transform.TransformPoint(point)))
                        pixels[i] = new Color32(210, 206, 203, 255);
                }
            return pixels;
        }

        Vector2 ToGrid(Vector2 p)
        {
            p += pivot;
            return new Vector2(p.x / cell.x, p.y / cell.y);
        }

        internal void AddBrain()
        {
            if (tissue == null && grid.Remaining > 0)
                tissue = new BrainTissue(grid, Random.Range(0, 100000000));
        }

        internal void RemoveBrain()
        {
            if (brain)
            {
                brain.gameObject.SetActive(false);
                Object.Destroy(brain.gameObject);
                brain = null;
            }
            if (!BrainSettings.Active) tissue = null;
        }

        internal void RefreshBrain(Head owner)
        {
            if (!BrainSettings.Active || tissue == null || tissue.Released) return;
            if (!brain)
            {
                brain = new GameObject("Real Kills Brain").AddComponent<Brain>();
                brain.Initialise(owner);
            }
            var material = fleshSource && fleshSource.PartsPhysicalProperties ?
                fleshSource.PartsPhysicalProperties : physical.Properties;
            brain.Refresh(tissue, grid, this, renderer, cell, pivot, material);
        }

        internal bool Break(Vector2 localPoint, Vector2 localDirection, float damage, float force, bool brainOnly)
        {
            if (grid.Initial == 0) return false;
            Vector2 xy = ToGrid(localPoint);
            Vector2 d = new Vector2(localDirection.x / cell.x, localDirection.y / cell.y).normalized;
            if (d == Vector2.zero) d = (new Vector2(w * .5f, h * .5f) - xy).normalized;
            Vector2 root = head.Joint ? ToGrid(head.Joint.anchor) : new Vector2(w * .5f, 0);
            Vector2 direction = head.transform.TransformVector(Vector2.Scale(d, cell));
            float speed = Mathf.Clamp(1.2f + Mathf.Sqrt(force) * 4f + damage * .032f, 1.5f, 12f);
            if (!brainOnly)
            {
                var pieces = grid.Hit(xy.x, xy.y, d.x, d.y, root.x, root.y, damage, force);
                int count = 0;
                foreach (var piece in pieces)
                {
                    if (count++ >= 28) break;
                    Spawn(piece, direction.normalized, speed, grid.Remaining == 0, false);
                }
            }
            if (BrainSettings.Active && tissue != null && !tissue.Released)
            {
                var pieces = tissue.Hit(grid, xy.x, xy.y, d.x, d.y, damage, force, brainOnly);
                CheckBrainDamage();
                foreach (var piece in pieces)
                    Spawn(piece, direction.normalized, speed * .84f, grid.Remaining == 0, true);
                if (tissue.Released) RemoveBrain();
            }
            return grid.Remaining == 0;
        }

        internal void CheckBrainDamage()
        {
            if (tissue == null || !tissue.HasFatalDamage || !BrainSettings.Active ||
                !head || head.Health <= 0f || !Mod.Eligible(head)) return;
            var person = head.Person;
            if (!person || !person.IsAlive()) return;

            head.Damage(head.Health);
            person.Consciousness = 0f;
            person.Braindead = true;
        }

        static Vector2[] Quad(Fracture.Rect r, Vector2 unit, Vector2 offset)
        {
            float x = r.X * unit.x - offset.x, y = r.Y * unit.y - offset.y;
            float right = x + r.W * unit.x, top = y + r.H * unit.y;
            return new[] {new Vector2(x, y), new Vector2(x, top),
                new Vector2(right, top), new Vector2(right, y)};
        }

        internal void SetShape(PolygonCollider2D polygon, List<Fracture.Rect> rectangles, Vector2 origin)
        {
            polygon.offset = Vector2.zero;
            polygon.pathCount = rectangles.Count;
            for (int i = 0; i < rectangles.Count; i++)
                polygon.SetPath(i, Quad(rectangles[i], cell, origin));
        }

        void SetHeadCollider(List<Fracture.Rect> rectangles)
        {
            if (!collider)
            {
                var previous = head.Collider;
                collider = previous as PolygonCollider2D;
                if (!collider)
                {
                    collider = head.gameObject.AddComponent<PolygonCollider2D>();
                    collider.sharedMaterial = previous.sharedMaterial;
                }
                if (head.Person && previous != collider)
                    foreach (var limb in head.Person.Limbs)
                        if (limb && limb != head && limb.Collider && limb.Collider.enabled &&
                            Physics2D.GetIgnoreCollision(previous, limb.Collider))
                            Physics2D.IgnoreCollision(collider, limb.Collider, true);
                foreach (var other in head.GetComponents<Collider2D>())
                    if (other != collider && !other.isTrigger)
                    {
                        other.enabled = false;
                        other.isTrigger = true;
                    }
                head.Collider = collider;
                physical.colliders = new Collider2D[] { collider };
            }
            SetShape(collider, rectangles, pivot);
            physical.BakeColliderGridPoints();
            physical.rigidbody.mass = mass * Mathf.Max(.2f, (float)grid.Remaining / grid.Initial);
        }

        internal void UpdateHead()
        {
            if (grid.Remaining == grid.Initial) return;
            var rectangles = grid.Rectangles(grid.Solid);
            SetHeadCollider(rectangles);
            UpdateSections(rectangles);
            DrawEdge();
            if (grid.Detached && head.HasJoint && head.Joint) head.Slice();
        }

        void UpdateSections(List<Fracture.Rect> rectangles)
        {
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            Vector2 pixels = cell * original.pixelsPerUnit;
            for (int i = 0; i < rectangles.Count; i++)
            {
                if (i == sections.Count)
                {
                    var go = new GameObject("Head section");
                    go.transform.SetParent(head.transform, false);
                    sections.Add(go.AddComponent<SpriteRenderer>());
                }
                var section = sections[i];
                var r = rectangles[i];
                Vector2 min = new Vector2(r.X * pixels.x, r.Y * pixels.y);
                Vector2 max = Vector2.Min(original.rect.size,
                    new Vector2((r.X + r.W) * pixels.x, (r.Y + r.H) * pixels.y));
                Rect uv = new Rect(original.rect.position + min, max - min);
                Vector2 center = (min + max) * .5f / original.pixelsPerUnit - pivot;
                section.transform.localPosition = center;
                if (section.sprite) Object.Destroy(section.sprite);
                section.sprite = Sprite.Create(original.texture, uv, new Vector2(.5f, .5f),
                    original.pixelsPerUnit, 0, SpriteMeshType.FullRect);
                section.sharedMaterial = renderer.sharedMaterial;
                section.SetPropertyBlock(properties);
                section.color = renderer.color;
                section.sortingLayerID = renderer.sortingLayerID;
                section.sortingOrder = renderer.sortingOrder;
                section.enabled = true;
            }
            for (int i = rectangles.Count; i < sections.Count; i++) sections[i].enabled = false;
            renderer.forceRenderingOff = true;

            var proxy = head.transform.Find("fakeHead/fakeHeadS");
            if (proxy)
            {
                var copy = proxy.GetComponent<SpriteRenderer>();
                if (copy && copy.sprite == original) copy.forceRenderingOff = true;
            }

            if (physical.HasOutline && physical.selectionOutlineObject)
            {
                if (!silhouetteTexture)
                {
                    silhouetteTexture = Texture(w, h);
                    silhouette = Sprite.Create(silhouetteTexture, new Rect(0, 0, w, h),
                        new Vector2(pivot.x / (w * cell.x), pivot.y / (h * cell.y)),
                        1f / cell.x, 0, SpriteMeshType.FullRect);
                }
                var colors = new Color32[w * h];
                for (int i = 0; i < colors.Length; i++)
                    if (grid.Solid[i]) colors[i] = skin[i];
                silhouetteTexture.SetPixels32(colors);
                silhouetteTexture.Apply(false);
                renderer.sprite = silhouette;
                try { physical.RefreshOutline(); }
                finally { renderer.sprite = original; }
            }
        }
        Color32 Interior(int i, bool skull)
        {
            if (skull && bone[i].a > 100) return bone[i];
            if (flesh[i].a > 100) return flesh[i];
            return skull ? new Color32(231, 211, 176, 255) : blood;
        }

        void DrawEdge()
        {
            if (!edgeRenderer)
            {
                var go = new GameObject("Fracture edge");
                go.transform.SetParent(head.transform, false);
                edgeRenderer = go.AddComponent<SpriteRenderer>();
                edgeRenderer.sortingLayerID = renderer.sortingLayerID;
                edgeRenderer.sortingOrder = renderer.sortingOrder + 1;
                edgeTexture = Texture(w, h);
                edge = Sprite.Create(edgeTexture, new Rect(0, 0, w, h),
                    new Vector2(pivot.x / (cell.x * w), pivot.y / (cell.y * h)),
                    1f / cell.x, 0, SpriteMeshType.FullRect);
                edgeRenderer.sprite = edge;
                go.transform.localScale = new Vector3(1, cell.y / cell.x, 1);
            }
            var colors = new Color32[w * h];
            for (int i = 0; i < colors.Length; i++)
                if (grid.Solid[i] && grid.Cut[i])
                    colors[i] = i % 3 == 0 ? blood : Interior(i, i % 2 == 0);
            edgeTexture.SetPixels32(colors);
            edgeTexture.Apply(false);
        }

        static Texture2D Texture(int width, int height)
        {
            return new Texture2D(width, height, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        }

        void Spawn(List<int> part, Vector2 direction, float speed, bool burst, bool isBrain)
        {
            int left = w, bottom = h, right = 0, top = 0;
            var mask = new bool[w * h];
            foreach (int i in part)
            {
                left = Mathf.Min(left, i % w);
                right = Mathf.Max(right, i % w + 1);
                bottom = Mathf.Min(bottom, i / w);
                top = Mathf.Max(top, i / w + 1);
                mask[i] = true;
            }
            int width = right - left, height = top - bottom;
            Vector2 center = Vector2.Scale(new Vector2(left + width * .5f, bottom + height * .5f), cell);
            Vector2 local = center - pivot;
            bool skull = !isBrain && Random.value < .53f;
            var source = skull ? boneSource : fleshSource;
            var colors = new Color32[width * height];
            foreach (int i in part)
            {
                float roll = Random.value;
                var color = isBrain ? Brain.Colour(i % w, i / w, roll < .35f) :
                    roll < .15f ? blood : (roll < (skull ? .28f : .52f) ?
                    skin[i] : Interior(i, skull));
                colors[(i / w - bottom) * width + i % w - left] = color;
            }
            var go = new GameObject(isBrain ? "Brain fragment" : skull ? "Skull fragment" : "Head fragment");
            var owner = go.AddComponent<Fragment>();
            owner.Texture = Texture(width, height);
            owner.Texture.SetPixels32(colors);
            owner.Texture.Apply(false);
            owner.Image = Sprite.Create(owner.Texture, new Rect(0, 0, width, height),
                new Vector2(.5f, .5f), 1f / cell.x, 0, SpriteMeshType.FullRect);

            Transform t = head.transform;
            go.layer = source ? source.PartsLayer : head.gameObject.layer;
            go.transform.SetPositionAndRotation(t.TransformPoint(local), t.rotation);
            go.transform.localScale = t.lossyScale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = owner.Image;
            sr.sortingLayerID = renderer.sortingLayerID;
            sr.sortingOrder = renderer.sortingOrder + 2;
            var polygon = go.AddComponent<PolygonCollider2D>();
            SetShape(polygon, grid.Rectangles(mask), center);
            var rb = go.AddComponent<Rigidbody2D>();
            rb.mass = isBrain ? Mathf.Max(.001f, mass * .075f * part.Count / tissue.Cells.Initial)
                : Mathf.Max(.002f, mass * part.Count / grid.Initial);
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.drag = .19f;
            rb.angularDrag = .6f;
            Vector2 radial = ((Vector2)t.TransformVector(local)).normalized;
            Vector2 flight = direction * (burst ? .5f : 1f) + radial * (burst ? 1.15f : .45f)
                + Random.insideUnitCircle * (burst ? .85f : .55f);
            rb.velocity = physical.rigidbody.GetPointVelocity(rb.position)
                + flight.normalized * speed * Random.Range(.48f, 1.26f);
            rb.angularVelocity = physical.rigidbody.angularVelocity + Random.Range(-750f, 750f);

            go.AddComponent<Optout>();
            go.AddComponent<DebrisComponent>();
            go.AddComponent<AudioSourceTimeScaleBehaviour>();
            var item = go.AddComponent<PhysicalBehaviour>();
            item.Properties = source && source.PartsPhysicalProperties ?
                source.PartsPhysicalProperties : physical.Properties;
            item.SpawnSpawnParticles = false;
            item.HasOutline = false;
            item.DisplayBloodDecals = false;
            item.PlaySliderSound = false;
            item.OverrideShotSounds = new AudioClip[0];
            item.OverrideImpactSounds = new AudioClip[0];
            go.AddComponent<PseudoBloodImpactHelper>().Color = isBrain ? Brain.Blood : blood;
            if (head.Collider) Physics2D.IgnoreCollision(polygon, head.Collider, true);
            Object.Destroy(go, part.Count < 3 ? 15f : 60f);
        }

        internal void Dispose()
        {
            RemoveBrain();
            foreach (var section in sections)
                if (section && section.sprite) Object.Destroy(section.sprite);
            if (silhouette) Object.Destroy(silhouette);
            if (silhouetteTexture) Object.Destroy(silhouetteTexture);
            if (edge) Object.Destroy(edge);
            if (edgeTexture) Object.Destroy(edgeTexture);
        }
    }

    public sealed class Fragment : MonoBehaviour
    {
        internal Texture2D Texture;
        internal Sprite Image;

        void OnDestroy()
        {
            if (Image) Object.Destroy(Image);
            if (Texture) Object.Destroy(Texture);
        }
    }
}
