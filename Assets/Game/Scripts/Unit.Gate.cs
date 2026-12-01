using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Travel through Gate Anchors (the Compact's signature). A Transit order walks the unit to one of its owner's anchors;
    /// once there and the anchor takes it (Building.TryAccept), it is inside the gate for GateTuning.TransitDelay seconds:
    /// out of reach like a phased unit (untargetable, unseen, unhurt, can't act; orders given meanwhile wait), then it
    /// comes out beside the other anchor. If that anchor fell meanwhile it comes back out where it went in.
    /// </summary>
    public partial class Unit
    {
        Building transitAnchor;   // the anchor a Transit order walks to
        bool inGate;
        float gateLeft;
        Building gateTo;          // the anchor it comes out of

        /// <summary>Inside a Gate Anchor on the way to the other one.</summary>
        public bool InGate => inGate;
        public float GateTimeLeft => inGate ? gateLeft : 0f;
        public Building GateDestination => inGate ? gateTo : null;
        public Building TransitAnchor => order == OrderType.Transit ? transitAnchor : null;

        /// <summary>Walk to one of our own anchors and step through it. Ignored for anything that isn't our anchor.</summary>
        public void Transit(Building anchor)
        {
            if (anchor == null || !anchor.alive || !anchor.IsGate || anchor.owner != owner) return;
            ClearOrder(); gatherNode = null;
            order = OrderType.Transit;
            transitAnchor = anchor;
        }

        void UpdateTransit(float dt)
        {
            var a = transitAnchor;
            // a lone anchor (or one destroyed, or never finished) goes nowhere: drop the order
            if (a == null || !a.alive || a.GatePartner == null) { transitAnchor = null; order = OrderType.Idle; moving = false; path = null; return; }
            float d = a.EdgeDistance(Pos) - radius;
            if (d <= GateTuning.EntryReach)
            {
                moving = false; path = null;
                a.TryAccept(this, out _);   // recharging: wait here and try again next step
                return;
            }
            ApproachPoint(a.ClosestPoint(Pos), dt, d);
        }

        /// <summary>Called by the anchor that takes this unit: in the gate for <paramref name="seconds"/>, then out at <paramref name="to"/>.</summary>
        internal void EnterGate(Building to, float seconds)
        {
            Stop();
            inGate = true; gateLeft = seconds; gateTo = to;
            ShowInGate(true);
            Fx.Play(FxType.Sparkle, Pos + Vector3.up * def.Height * 0.5f, owner.color, 1.4f, 10);
        }

        void TickGate(float dt)
        {
            moving = false;
            gateLeft -= dt;
            if (gateLeft <= 0f) ExitGate();
        }

        void ExitGate()
        {
            inGate = false; gateLeft = 0f;
            var to = gateTo; gateTo = null;
            if (to != null && to.alive)
            {
                // out on the side facing the middle of the map, where the fighting usually is
                var w = World.I;
                var mid = new Vector3(w.width * 0.5f, 0f, w.height * 0.5f);
                transform.position = w.FreeSpotNear(to, mid);
            }
            ShowInGate(false);
            if (order == OrderType.Move || order == OrderType.AttackMove) SetPath(destination);   // an order given on the way starts now
            scanTimer = 0f;
            stuckCheckPos = Pos;
            Fx.Play(FxType.Sparkle, Pos + Vector3.up * def.Height * 0.5f, owner.color, 1.4f, 10);
        }

        /// <summary>Hides the unit while it is in the gate (the fog shows it again to others once it is out).</summary>
        void ShowInGate(bool on)
        {
            if (model != null) model.gameObject.SetActive(!on);
            if (on && World.I != null && owner != World.I.local) SetVisible(false);
        }

        /// <summary>Puts a saved trip back: in the gate for <paramref name="secondsLeft"/> more seconds, coming out at <paramref name="to"/>.</summary>
        public void RestoreGate(float secondsLeft, Building to)
        {
            if (!(secondsLeft > 0f)) return;
            inGate = true;
            gateLeft = Mathf.Min(secondsLeft, GateTuning.TransitDelay);
            gateTo = to;
            ShowInGate(true);
        }
    }
}
