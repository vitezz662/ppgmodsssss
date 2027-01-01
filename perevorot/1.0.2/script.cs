using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Mod
{
    public class Mod
    {
        internal const string ActionId = "Reverse";

        public static void OnLoad()
        {
            ModAPI.RegisterInput("Reverse", ActionId, KeyCode.B);
        }

        public static void Main()
        {
            ModAPI.Register<ReverseController>();
        }
    }

    [DefaultExecutionOrder(-9000)]
    public sealed class ReverseController : MonoBehaviour
    {
        private const string ButtonId = "perevorot.reverse";
        private SelectionController selection;
        private static int lastFrame = -1;
        private bool restoreFlip;
        private InputAction savedFlip;

        private void OnEnable() { BindSelection(); }

        private void OnDisable()
        {
            RestoreShortcut();
            if (selection != null) selection.SelectionChanged -= SelectionChanged;
            selection = null;
        }

        private void BindSelection()
        {
            if (selection == SelectionController.Main) return;
            if (selection != null) selection.SelectionChanged -= SelectionChanged;
            selection = SelectionController.Main;
            if (selection == null) return;
            selection.SelectionChanged += SelectionChanged;
            SelectionChanged(null, EventArgs.Empty);
        }

        private void SelectionChanged(object sender, EventArgs e)
        {
            foreach (PhysicalBehaviour item in selection.SelectedObjects)
            {
                if (!item || !item.ContextMenuOptions) continue;
                var buttons = item.ContextMenuOptions.Buttons;
                if (buttons == null) continue;
                foreach (var existing in buttons)
                    if (existing.Identity == ButtonId) return;
                var button = new ContextMenuButton(ButtonId, "Reverse",
                    "Mirror the selection, including held items and attached equipment.",
                    new UnityAction(Reverse));
                button.LabelWhenMultipleAreSelected = "Reverse";
                buttons.Add(button);
                return;
            }
        }

        private void Update()
        {
            BindSelection();
            if (selection == null || !Global.main || Global.main.GetPausedMenu() ||
                Global.ActiveUiBlock || DialogBox.IsAnyDialogboxOpen ||
                !InputSystem.Down(Mod.ActionId) || selection.SelectedObjects.Count == 0) return;

            if (InputSystem.Down("flip") && InputSystem.Actions.TryGetValue("flip", out savedFlip))
            {
                InputAction muted = savedFlip;
                muted.Key = KeyCode.None;
                InputSystem.Actions["flip"] = muted;
                restoreFlip = true;
            }
            Reverse();
        }

        private void LateUpdate() { RestoreShortcut(); }

        private void RestoreShortcut()
        {
            if (!restoreFlip) return;
            restoreFlip = false;
            if (InputSystem.Actions.TryGetValue("flip", out var current) && current.Key == KeyCode.None)
                InputSystem.Actions["flip"] = savedFlip;
        }

        private static void Reverse()
        {
            if (lastFrame == Time.frameCount || SelectionController.Main == null) return;
            lastFrame = Time.frameCount;
            try
            {
                new ReflectionGroup().Run(SelectionController.Main.SelectedObjects);
            }
            catch (Exception ex)
            {
                Debug.LogError("[Reverse Selection] " + ex);
                ModAPI.Notify("Reverse: could not finish. See the game log.");
            }
        }
    }

    internal sealed class JointState
    {
        private readonly Joint2D joint;
        private readonly Rigidbody2D other;
        private readonly bool moveOwner, moveOther, autoAnchor, autoLength;
        private readonly Vector2 anchor, connected;
        private readonly float length, span, angle;
        private readonly JointAngleLimits2D hingeLimits;
        private readonly JointMotor2D motor;
        private readonly JointTranslationLimits2D slideLimits;
        private readonly Vector2 linearOffset;

        internal JointState(Joint2D j, bool ownerMoves, bool otherMoves)
        {
            joint = j;
            other = j.connectedBody;
            moveOwner = ownerMoves;
            moveOther = otherMoves;
            if (j is AnchoredJoint2D a)
            {
                anchor = a.anchor;
                connected = a.connectedAnchor;
                autoAnchor = a.autoConfigureConnectedAnchor;
                span = Span(connected);
            }
            if (j is DistanceJoint2D cable)
            {
                length = cable.distance;
                autoLength = cable.autoConfigureDistance;
            }
            else if (j is SpringJoint2D spring)
            {
                length = spring.distance;
                autoLength = spring.autoConfigureDistance;
            }
            else if (j is HingeJoint2D hinge)
            {
                hingeLimits = hinge.limits;
                motor = hinge.motor;
            }
            else if (j is SliderJoint2D slide)
            {
                slideLimits = slide.limits;
                angle = slide.angle;
                motor = slide.motor;
            }
            else if (j is WheelJoint2D wheel)
            {
                angle = wheel.suspension.angle;
                motor = wheel.motor;
            }
            else if (j is TargetJoint2D target) connected = target.target;
            else if (j is RelativeJoint2D relative)
            {
                linearOffset = relative.linearOffset;
                angle = relative.angularOffset;
            }
        }

        private float Span(Vector2 end)
        {
            Vector2 start = joint.transform.TransformPoint(anchor);
            if (other) end = other.transform.TransformPoint(end);
            return Vector2.Distance(start, end);
        }

        private bool LooseEnd => other && moveOwner != moveOther;

        internal void LockAnchors()
        {
            if (!joint) return;
            if (joint is AnchoredJoint2D a && autoAnchor) a.autoConfigureConnectedAnchor = false;
            if (joint is DistanceJoint2D cable && autoLength) cable.autoConfigureDistance = false;
            if (joint is SpringJoint2D spring && autoLength) spring.autoConfigureDistance = false;
        }

        private static JointMotor2D ReverseMotor(JointMotor2D value)
        {
            value.motorSpeed = -value.motorSpeed;
            return value;
        }

        internal void Restore(float axis)
        {
            if (!joint) return;
            Vector2 end = connected;
            if (!other && moveOwner) end.x = 2f * axis - end.x;
            if (joint is TargetJoint2D target)
            {
                if (!target.autoConfigureTarget) target.target = end;
                return;
            }
            if (joint is RelativeJoint2D relative)
            {
                if (!relative.autoConfigureOffset)
                {
                    relative.linearOffset = new Vector2(-linearOffset.x, linearOffset.y);
                    relative.angularOffset = -angle;
                }
                return;
            }
            if (!(joint is AnchoredJoint2D a)) return;
            if (joint is FixedJoint2D && other && joint.connectedBody == other)
            {
                joint.connectedBody = null;
                joint.connectedBody = other;
            }
            if (joint.connectedBody != other) return;
            a.anchor = anchor;
            a.connectedAnchor = end;
            a.autoConfigureConnectedAnchor = autoAnchor;

            if (joint is DistanceJoint2D cable)
            {
                cable.distance = LooseEnd ? Mathf.Max(0f, length + (Span(end) - span)) : length;
                cable.autoConfigureDistance = autoLength;
            }
            else if (joint is SpringJoint2D spring)
            {
                spring.distance = LooseEnd ? Mathf.Max(0f, length + (Span(end) - span)) : length;
                spring.autoConfigureDistance = autoLength;
            }
            else if (joint is HingeJoint2D hinge)
            {
                if (hinge.useLimits) hinge.limits = new JointAngleLimits2D
                    { min = -hingeLimits.max, max = -hingeLimits.min };
                if (hinge.useMotor) hinge.motor = ReverseMotor(motor);
            }
            else if (joint is SliderJoint2D slide)
            {
                if (slide.GetComponentInParent<PistonBehaviour>()) return;
                if (!slide.autoConfigureAngle) slide.angle = -angle;
                if (slide.useLimits) slide.limits = new JointTranslationLimits2D
                    { min = -slideLimits.max, max = -slideLimits.min };
                if (slide.useMotor) slide.motor = ReverseMotor(motor);
            }
            else if (joint is WheelJoint2D wheel)
            {
                var suspension = wheel.suspension;
                suspension.angle = 180f - angle;
                wheel.suspension = suspension;
                if (wheel.useMotor) wheel.motor = ReverseMotor(motor);
            }
        }
    }

    internal sealed class ReflectionGroup
    {
        private readonly HashSet<Transform> roots = new HashSet<Transform>();
        private readonly HashSet<Transform> excluded = new HashSet<Transform>();
        private readonly List<Transform> pending = new List<Transform>();
        private readonly Dictionary<Transform, List<Transform>> neighbours =
            new Dictionary<Transform, List<Transform>>();
        private readonly List<JointState> joints = new List<JointState>();
        private readonly List<BodyState> bodies = new List<BodyState>();
        private readonly List<Messages.IOnPreFlip> before = new List<Messages.IOnPreFlip>();
        private readonly List<Messages.IOnFlip> after = new List<Messages.IOnFlip>();

        private void Include(Transform root)
        {
            if (!root || roots.Contains(root) || excluded.Contains(root)) return;
            if (root.CompareTag("World") || root.CompareTag("Map") ||
                root.GetComponentInChildren<Undraggable>(true) || root.GetComponentInChildren<DragTool>())
            {
                excluded.Add(root);
                return;
            }
            var parts = root.GetComponentsInChildren<PhysicalBehaviour>();
            foreach (var item in parts)
            {
                if (item.CompareTag("Map") || item.CompareTag("World"))
                {
                    excluded.Add(root);
                    return;
                }
            }
            if (parts.Length == 0)
            {
                var body = root.GetComponent<Rigidbody2D>();
                if (!body || body.bodyType == RigidbodyType2D.Static || !root.GetComponentInChildren<SpriteRenderer>())
                {
                    excluded.Add(root);
                    return;
                }
            }
            roots.Add(root);
            pending.Add(root);
        }

        private void Connect(Transform owner, Transform other)
        {
            if (!neighbours.TryGetValue(owner, out var list))
                neighbours.Add(owner, list = new List<Transform>());
            list.Add(other);
        }

        private void Collect(Joint2D[] all)
        {
            foreach (var joint in all)
            {
                if (!joint || !joint.enabled || !joint.connectedBody) continue;
                var a = joint.transform.root;
                var b = joint.connectedBody.transform.root;
                if (a == b) continue;
                if (joint is SpringJoint2D || (joint is DistanceJoint2D cable && cable.maxDistanceOnly))
                    continue;
                Connect(a, b);
                Connect(b, a);
            }
            for (int i = 0; i < pending.Count; ++i)
            {
                var root = pending[i];
                if (neighbours.TryGetValue(root, out var list))
                    foreach (var next in list) Include(next);
                foreach (var grip in root.GetComponentsInChildren<GripBehaviour>())
                    if (grip.CurrentlyHolding) Include(grip.CurrentlyHolding.transform.root);
                foreach (var person in root.GetComponentsInChildren<PersonBehaviour>())
                {
                    if (person.Limbs == null) continue;
                    foreach (var limb in person.Limbs)
                        if (limb && limb.Person == person) Include(limb.transform.root);
                }
                foreach (var item in root.GetComponentsInChildren<PhysicalBehaviour>())
                {
                    if (item.victimPenetrations == null) continue;
                    foreach (var hit in item.victimPenetrations)
                        if (hit != null && hit.Active && hit.Stabber) Include(hit.Stabber.transform.root);
                }
            }
        }

        private Vector3 Centre()
        {
            float left = float.PositiveInfinity, right = float.NegativeInfinity;
            float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
            foreach (var root in pending)
            {
                bool found = false;
                foreach (var p in root.GetComponentsInChildren<PhysicalBehaviour>())
                {
                    if (p.isDisintegrated || p.GetComponent<Optout>()) continue;
                    var sprite = p.spriteRenderer;
                    Bounds bounds = sprite && sprite.sprite ? sprite.bounds :
                        new Bounds(p.transform.position, Vector3.zero);
                    left = Mathf.Min(left, bounds.min.x);
                    right = Mathf.Max(right, bounds.max.x);
                    bottom = Mathf.Min(bottom, bounds.min.y);
                    top = Mathf.Max(top, bounds.max.y);
                    found = true;
                }
                if (!found)
                {
                    var point = root.position;
                    left = Mathf.Min(left, point.x);
                    right = Mathf.Max(right, point.x);
                    bottom = Mathf.Min(bottom, point.y);
                    top = Mathf.Max(top, point.y);
                }
            }
            return new Vector3((left + right) * 0.5f, (bottom + top) * 0.5f, 0f);
        }

        internal void Run(IEnumerable<PhysicalBehaviour> selection)
        {
            foreach (var p in selection)
            {
                if (!p || !p.Selectable || !p.Deletable || p.isDisintegrated) continue;
                Include(p.transform.root);
                var limb = p.GetComponent<LimbBehaviour>();
                if (limb && limb.Person) Include(limb.Person.transform.root);
            }
            if (pending.Count == 0) return;
            Physics2D.SyncTransforms();
            Vector3 centre = Centre();
            if (float.IsNaN(centre.x) || float.IsInfinity(centre.x)) return;
            var all = UnityEngine.Object.FindObjectsOfType<Joint2D>();
            Collect(all);

            foreach (var root in pending)
            {
                foreach (var rb in root.GetComponentsInChildren<Rigidbody2D>())
                    if (rb.bodyType == RigidbodyType2D.Dynamic) bodies.Add(new BodyState(rb));
                before.AddRange(root.GetComponentsInChildren<Messages.IOnPreFlip>());
                after.AddRange(root.GetComponentsInChildren<Messages.IOnFlip>());
            }
            foreach (var joint in all)
            {
                if (!joint || !joint.enabled) continue;
                bool owner = roots.Contains(joint.transform.root);
                bool other = joint.connectedBody && roots.Contains(joint.connectedBody.transform.root);
                if (!owner && !other) continue;
                if (joint.connectedBody && owner != other &&
                    !(joint is DistanceJoint2D || joint is SpringJoint2D)) continue;
                joints.Add(new JointState(joint, owner, other));
            }

            foreach (var listener in before)
            {
                try { listener.OnPreFlip(centre); }
                catch (Exception e) { Debug.LogWarning("[Reverse] OnPreFlip: " + e.Message); }
            }
            try
            {
                foreach (var state in joints) state.LockAnchors();
                foreach (var root in pending)
                {
                    if (!root || root.parent) continue;
                    var pos = root.position;
                    var rot = root.rotation;
                    var scale = root.localScale;
                    pos.x = 2f * centre.x - pos.x;
                    scale.x = -scale.x;
                    root.SetPositionAndRotation(pos, new Quaternion(rot.x, -rot.y, -rot.z, rot.w));
                    root.localScale = scale;
                }
                Physics2D.SyncTransforms();
                foreach (var listener in after)
                {
                    try { listener.OnFlip(centre); }
                    catch (Exception e) { Debug.LogWarning("[Reverse] OnFlip: " + e.Message); }
                }
                Physics2D.SyncTransforms();
            }
            finally
            {
                foreach (var state in joints)
                {
                    try { state.Restore(centre.x); }
                    catch (Exception e) { Debug.LogWarning("[Reverse] Joint: " + e.Message); }
                }
                foreach (var body in bodies) body.Apply();
            }
        }

        private struct BodyState
        {
            private readonly Rigidbody2D rb;
            private readonly Vector2 speed;
            private readonly float spin;
            internal BodyState(Rigidbody2D body)
            {
                rb = body;
                speed = body.velocity;
                spin = body.angularVelocity;
            }
            internal void Apply()
            {
                if (!rb || rb.bodyType != RigidbodyType2D.Dynamic) return;
                rb.velocity = new Vector2(-speed.x, speed.y);
                rb.angularVelocity = -spin;
            }
        }
    }
}
