using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealKills
{
    public static class Mod
    {
        static SceneWatcher watcher;

        public static void Main()
        {
            ModAPI.OnItemSpawned -= OnItemSpawned;
            ModAPI.OnItemSpawned += OnItemSpawned;
            ModAPI.OnGunShot -= OnGunShot;
            ModAPI.OnGunShot += OnGunShot;

            EnsureWatcher();
            BrainSettings.Register();
        }

        static SceneWatcher EnsureWatcher()
        {
            if (!watcher)
            {
                watcher = new GameObject("Real Kills").AddComponent<SceneWatcher>();
                watcher.Scan();
            }
            return watcher;
        }

        static void OnItemSpawned(object sender, UserSpawnEventArgs args)
        {
            EnsureWatcher();
            if (args.Instance)
                foreach (var limb in args.Instance.transform.root.GetComponentsInChildren<LimbBehaviour>(true))
                    Attach(limb);
        }

        static void OnGunShot(object sender, FirearmBehaviour gun)
        {
            EnsureWatcher().CheckSpawns();
            if (!gun || gun.BallisticsEmitter == null) return;
            gun.BallisticsEmitter.BulletEntryCallback -= OnEntry;
            gun.BallisticsEmitter.BulletEntryCallback += OnEntry;
        }

        internal static void Attach(LimbBehaviour limb)
        {
            if (limb && limb.RoughClassification == LimbBehaviour.BodyPart.Head && !limb.IsAndroid &&
                !limb.GetComponent<Head>()) limb.gameObject.AddComponent<Head>();
        }

        internal static bool Eligible(LimbBehaviour limb)
        {
            return limb && limb.RoughClassification == LimbBehaviour.BodyPart.Head &&
                !limb.ImmuneToDamage && !limb.IsAndroid && limb.PhysicalBehaviour &&
                !limb.PhysicalBehaviour.isDisintegrated && limb.PhysicalBehaviour.Deletable &&
                limb.PhysicalBehaviour.Disintegratable;
        }

        static void OnEntry(BallisticsEmitter.CallbackParams hit)
        {
            if (!hit.HitObject) return;
            Head part = hit.HitObject.GetComponent<Head>();
            if (!part)
            {
                var brain = hit.HitObject.GetComponent<Brain>();
                if (brain) part = brain.Owner;
            }
            if (part) part.SetDirection(hit.Position, hit.Direction);
        }
    }

    public sealed class SceneWatcher : MonoBehaviour
    {
        GameObject lastSpawn;
        float nextCheck;

        void Update()
        {
            CheckSpawns();
            if (Time.unscaledTime >= nextCheck) Scan();
        }

        internal void CheckSpawns()
        {
            var spawned = CatalogBehaviour.SpawnedGameObjects;
            if (spawned == null || spawned.Count == 0)
            {
                lastSpawn = null;
                return;
            }
            for (int i = spawned.Count - 1; i >= 0; i--)
            {
                var item = spawned[i];
                if (item == lastSpawn) break;
                if (item) AttachPerson(item.GetComponent<PersonBehaviour>());
            }
            lastSpawn = spawned[spawned.Count - 1];
        }

        internal void Scan()
        {
            nextCheck = Time.unscaledTime + 2f;
            foreach (var person in UnityEngine.Object.FindObjectsOfType<PersonBehaviour>())
                AttachPerson(person);
        }

        static void AttachPerson(PersonBehaviour person)
        {
            if (!person || person.Limbs == null) return;
            foreach (var limb in person.Limbs) Mod.Attach(limb);
        }
    }

    public sealed class Head : MonoBehaviour, Messages.IShot, Messages.IExitShot
    {
        sealed class Impact
        {
            internal Vector2 World, Point, Direction;
            internal float Damage, Force;
            internal bool HasDirection, BrainOnly;
        }

        readonly List<Impact> pending = new List<Impact>();
        LimbBehaviour limb;
        HeadShape shape;
        bool failed;
        bool checkCrush;
        float shotTime;

        void OnEnable() { SyncBrain(); }

        void OnDisable()
        {
            checkCrush = false;
            pending.Clear();
            if (shape != null) shape.RemoveBrain();
        }

        bool EnsureShape()
        {
            if (failed) return false;
            if (shape != null) return true;
            if (!limb) limb = GetComponent<LimbBehaviour>();
            if (!limb || !limb.PhysicalBehaviour || !limb.PhysicalBehaviour.rigidbody || !limb.Collider)
                return false;
            var sr = limb.PhysicalBehaviour.spriteRenderer;
            if (!sr || !sr.sprite) return false;
            try { shape = new HeadShape(limb, sr); }
            catch (Exception e)
            {
                failed = true;
                Debug.LogException(e);
                return false;
            }
            return true;
        }

        internal void SyncBrain()
        {
            if (shape == null) return;
            if (!BrainSettings.Active)
            {
                shape.RemoveBrain();
                return;
            }
            if (!isActiveAndEnabled || !Mod.Eligible(limb)) return;
            shape.AddBrain();
            shape.RefreshBrain(this);
        }

        public void ExitShot(Shot shot)
        {
            if (pending.Count == 0) return;
            var hit = pending[pending.Count - 1];
            Vector2 delta = shot.point - hit.World;
            if (delta.sqrMagnitude > .0001f && !hit.HasDirection)
                hit.Direction = transform.InverseTransformVector(delta);
        }

        public void Shot(Shot shot) { QueueHit(shot, false); }

        internal void QueueHit(Shot shot, bool brainOnly)
        {
            if (shot.damage <= 0f || !EnsureShape() || !Mod.Eligible(limb) || !shape.HasMaterial) return;
            if (BrainSettings.Active) shape.AddBrain();
            float nominal = shot.cartridge && shot.cartridge.Damage > 0f ?
                shot.cartridge.Damage : shot.damage;
            float strength = Mathf.Clamp(shot.damage / Mathf.Max(.01f, nominal), .1f, 1.3f);
            float force = shot.cartridge ? shot.cartridge.ImpactForce : nominal * .01f;
            pending.Add(new Impact {
                BrainOnly = brainOnly,
                World = shot.point,
                Point = transform.InverseTransformPoint(shot.point),
                Direction = transform.InverseTransformVector(-shot.normal),
                Damage = Mathf.Min(shot.damage, nominal * 1.3f),
                Force = Mathf.Max(0, force) * Mathf.Min(1, Mathf.Sqrt(strength))
            });
            if (!brainOnly && shot.CanCrush)
            {
                checkCrush = true;
                shotTime = Time.time;
            }
        }

        void CancelShotCrush()
        {
            if (!checkCrush) return;
            checkCrush = false;
            if (failed || pending.Count == 0 || !Mod.Eligible(limb)) return;
            var skin = limb.SkinMaterialHandler;
            if (!skin || skin.damagePoints == null) return;
            int count = Mathf.Min(skin.currentDamagePointCount, skin.damagePoints.Length);
            int marker = FindCrushPoint(skin.damagePoints, count);
            if (marker < 0 && count < skin.damagePoints.Length) return;

            limb.StopAllCoroutines();
            if (marker < 0) return;
            Vector4 point = skin.damagePoints[marker];
            float intensity = Mathf.Clamp(15f * skin.intensityMultiplier, 0f, 100f) * .1f;
            if (point.x * point.x + point.y * point.y > .000001f ||
                !Mathf.Approximately(point.z, intensity) || skin.damagePointTimeStamps == null ||
                marker >= skin.damagePointTimeStamps.Length || skin.damagePointTimeStamps[marker] != shotTime)
                return;
            skin.damagePoints[marker].z = 0f;
            skin.Sync();
        }

        internal static int FindCrushPoint(Vector4[] points, int count)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                var p = points[i];
                if (p.w == (float)DamageType.Dismemberment && p.z > 0f &&
                    p.x * p.x + p.y * p.y <= .05f * .05f) return i;
            }
            return -1;
        }

        void FixedUpdate()
        {
            if (checkCrush) CancelShotCrush();
            if (shape != null && !failed) shape.CheckBrainDamage();
        }

        internal void SetDirection(Vector2 point, Vector2 direction)
        {
            if (pending.Count == 0 || direction.sqrMagnitude < .0001f) return;
            var hit = pending[pending.Count - 1];
            if ((point - hit.World).sqrMagnitude < .0001f)
            {
                hit.HasDirection = true;
                hit.Direction = transform.InverseTransformVector(direction);
            }
        }

        void LateUpdate()
        {
            if (pending.Count == 0) return;
            try
            {
                if (!Mod.Eligible(limb)) return;
                CancelShotCrush();
                bool changed = false;
                for (int i = 0; i < pending.Count; i++)
                {
                    var hit = pending[i];
                    changed |= !hit.BrainOnly;
                    if (shape.Break(hit.Point, hit.Direction, hit.Damage, hit.Force, hit.BrainOnly))
                    {
                        limb.CurrentlyShattered = LimbBehaviour.ShatterFlags.All;
                        limb.PhysicalBehaviour.Disintegrate();
                        return;
                    }
                }
                if (changed) shape.UpdateHead();
                shape.RefreshBrain(this);
            }
            catch (Exception e)
            {
                failed = true;
                Debug.LogException(e);
            }
            finally
            {
                checkCrush = false;
                pending.Clear();
            }
        }

        void OnDestroy()
        {
            if (shape != null) shape.Dispose();
        }
    }
}
