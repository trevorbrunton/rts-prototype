using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Turns mouse, keyboard and touch input into selection and orders.
    /// Desktop: left-click select, drag to box-select, right-click to command.
    /// Touch: tap to select or command, drag to pan, pinch to zoom, long-press for attack-move or select-all-of-type.
    /// </summary>
    public class InputController : MonoBehaviour
    {
        public static InputController I;
        public enum Mode { Normal, Placing, AttackTarget, AbilityTarget, PowerTarget }

        public Mode mode = Mode.Normal;
        [System.NonSerialized] public BuildingDef placingDef;
        [System.NonSerialized] public AbilityDef targetingAbility;   // the ability waiting for a target in Mode.AbilityTarget
        /// <summary>Moorings: the hulk being placed in Mode.Placing (null when placing a new structure).</summary>
        public Building mooring;
        public bool boxArmed;          // touch: the next drag draws a selection box
        public bool setGroupArmed;     // touch: the next group button assigns instead of recalls
        public readonly List<Entity>[] groups = { new List<Entity>(), new List<Entity>(), new List<Entity>(), new List<Entity>(), new List<Entity>() };

        // pointer state (screen space, y up)
        bool pDown, dragging, boxing, waitAllUp, pinching, placeDrag;
        Vector2 pStart, pLast;
        float pDownTime, lastTapTime, lastPinchDist;
        Vector2 lastPinchMid;
        Entity lastTapEntity;
        readonly float[] lastGroupPress = new float[5];
        int lastIdleIndex;

        GameObject ghost;
        Renderer ghostRend;
        Vector2Int ghostCell;
        bool ghostValid;

        public bool IsBoxing => boxing && dragging;
        public Vector2 BoxStart => pStart;
        public Vector2 BoxEnd => pLast;

        void Awake() { I = this; }

        static GameManager GM => GameManager.I;
        static World W => World.I;
        bool Touch => GM != null && GM.touchMode;

        // ---------- Selection helpers ----------

        public static List<Unit> OwnSelectedUnits()
        {
            var list = new List<Unit>();
            if (W == null) return list;
            foreach (var e in W.selection) if (e is Unit u && u.alive && u.owner == W.local) list.Add(u);
            return list;
        }

        public static List<Building> OwnSelectedBuildings()
        {
            var list = new List<Building>();
            if (W == null) return list;
            foreach (var e in W.selection) if (e is Building b && b.alive && b.owner == W.local) list.Add(b);
            return list;
        }

        /// <summary>Goes up whenever the player changes the selection (not when a selected unit dies).</summary>
        public static int SelectionVersion { get; private set; }

        public void ClearSelection()
        {
            if (W == null) return;
            SelectionVersion++;
            foreach (var e in W.selection) if (e != null) e.SetSelected(false);
            W.selection.Clear();
        }

        public void Select(IEnumerable<Entity> items, bool add = false)
        {
            SelectionVersion++;
            if (!add) ClearSelection();
            foreach (var e in items)
            {
                if (e == null || !e.alive || W.selection.Contains(e)) continue;
                if (W.selection.Count >= 60) break;
                W.selection.Add(e);
                e.SetSelected(true);
            }
            if (mode == Mode.Placing && (mooring != null ? !W.selection.Contains(mooring) : !W.selection.Exists(x => x is Unit u && u.IsWorker))) CancelMode();
            CancelAbilityTargetIfNoCaster();
        }

        /// <summary>Ends ability targeting once no selected unit has that ability (deselected or killed).</summary>
        void CancelAbilityTargetIfNoCaster()
        {
            if (mode != Mode.AbilityTarget) return;
            foreach (var e in W.selection)
                if (e is Unit u && u.owner == W.local && AbilityOrders.IsCaster(u, targetingAbility)) return;
            CancelMode();
        }

        public void Select(Entity e) => Select(new[] { e });

        void PruneSelection()
        {
            if (W == null) return;
            W.selection.RemoveAll(e => e == null || !e.alive || (e.owner != W.local && !e.visibleToLocal));
            foreach (var g in groups) g.RemoveAll(e => e == null || !e.alive);
        }

        // ---------- Update ----------

        void Update()
        {
            if (GM == null || W == null || GM.state != GameState.Playing || GM.doctrinePending)   // the opening pick holds orders too
            {
                pDown = dragging = boxing = pinching = false;
                if (ghost != null) ghost.SetActive(false);
                return;
            }
            PruneSelection();
            CancelAbilityTargetIfNoCaster();
            if (Touch) HandleTouch(); else HandleMouse();
            HandleKeys();
            UpdateGhost();
        }

        // ---------- Desktop ----------

        void HandleMouse()
        {
            Vector2 mp = Input.mousePosition;
            bool overUI = HUD.IsPointerOverUI(mp);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.LeftCommand);

            if (Input.GetMouseButtonDown(0) && !overUI) { pDown = true; pStart = pLast = mp; dragging = false; boxing = mode == Mode.Normal; }
            if (pDown && Input.GetMouseButton(0))
            {
                pLast = mp;
                if (!dragging && (mp - pStart).magnitude > 8f && mode == Mode.Normal) dragging = true;
            }
            if (pDown && Input.GetMouseButtonUp(0))
            {
                pDown = false;
                if (dragging) BoxSelect(pStart, mp, shift);
                else LeftClick(mp, shift, ctrl);
                dragging = boxing = false;
            }
            if (Input.GetMouseButtonDown(1) && !overUI)
            {
                if (mode != Mode.Normal) CancelMode();
                else SmartCommand(mp);
            }
        }

        void LeftClick(Vector2 mp, bool shift, bool ctrl)
        {
            if (mode == Mode.Placing) { TryPlace(shift); return; }
            if (mode == Mode.AttackTarget) { IssueAttackMove(mp); if (!shift) mode = Mode.Normal; return; }
            if (mode == Mode.AbilityTarget) { CastTargetedAbility(mp, shift); return; }
            if (mode == Mode.PowerTarget) { CastPower(mp); return; }

            var e = PickEntity(mp);
            if (e == null) { if (!shift) ClearSelection(); return; }
            bool doubleClick = Time.unscaledTime - lastTapTime < 0.35f && lastTapEntity != null && SameType(lastTapEntity, e);
            lastTapTime = Time.unscaledTime; lastTapEntity = e;
            if (e.owner == W.local && (ctrl || doubleClick)) { SelectSameTypeOnScreen(e, shift); return; }
            if (shift && e.owner == W.local && OwnSelectionOnly())
            {
                if (W.selection.Contains(e)) { W.selection.Remove(e); e.SetSelected(false); SelectionVersion++; }
                else Select(new[] { e }, true);
                return;
            }
            Select(e);
        }

        bool OwnSelectionOnly() => W.selection.TrueForAll(x => x.owner == W.local);

        // ---------- Touch ----------

        struct Pointer { public int id; public Vector2 pos; public TouchPhase phase; }
        readonly List<Pointer> pointers = new List<Pointer>();

        void ReadPointers()
        {
            pointers.Clear();
            if (Input.touchCount > 0)
            {
                for (int i = 0; i < Input.touchCount; i++)
                {
                    var t = Input.GetTouch(i);
                    pointers.Add(new Pointer { id = t.fingerId, pos = t.position, phase = t.phase });
                }
                return;
            }
            // Touch controls on a desktop: the left mouse button stands in for one finger
            if (Application.isMobilePlatform) return;
            Vector2 mp = Input.mousePosition;
            if (Input.GetMouseButtonDown(0)) pointers.Add(new Pointer { id = 0, pos = mp, phase = TouchPhase.Began });
            else if (Input.GetMouseButtonUp(0)) pointers.Add(new Pointer { id = 0, pos = mp, phase = TouchPhase.Ended });
            else if (Input.GetMouseButton(0)) pointers.Add(new Pointer { id = 0, pos = mp, phase = (mp - pLast).sqrMagnitude > 0.01f ? TouchPhase.Moved : TouchPhase.Stationary });
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f) CameraRig.I.Zoom(wheel > 0 ? 0.88f : 1.14f);
        }

        void HandleTouch()
        {
            ReadPointers();
            if (pointers.Count >= 2)
            {
                // two fingers: pinch to zoom, move together to pan
                pDown = dragging = boxing = placeDrag = false;
                waitAllUp = true;
                Vector2 a = pointers[0].pos, b = pointers[1].pos;
                float dist = Vector2.Distance(a, b);
                Vector2 mid = (a + b) * 0.5f;
                if (!pinching) { pinching = true; lastPinchDist = dist; lastPinchMid = mid; return; }
                if (dist > 1f) CameraRig.I.Zoom(lastPinchDist / dist);
                CameraRig.I.PanScreen(lastPinchMid, mid);
                lastPinchDist = dist; lastPinchMid = mid;
                return;
            }
            pinching = false;
            if (pointers.Count == 0) { waitAllUp = false; if (pDown && !Input.GetMouseButton(0)) pDown = false; return; }
            if (waitAllUp) return;

            var p = pointers[0];
            switch (p.phase)
            {
                case TouchPhase.Began:
                    if (HUD.IsPointerOverUI(p.pos)) { pDown = false; return; }
                    CameraRig.I.StopGlide();
                    pDown = true; pStart = pLast = p.pos; pDownTime = Time.unscaledTime;
                    dragging = false; firstMoveStill = -1f;
                    boxing = boxArmed && mode == Mode.Normal;
                    placeDrag = mode == Mode.Placing;
                    if (placeDrag) SetGhostFromScreen(p.pos);
                    break;
                case TouchPhase.Moved:
                case TouchPhase.Stationary:
                    if (!pDown) return;
                    // how long the finger stayed still before it first moved at all (a slow drift counts as moving)
                    if (firstMoveStill < 0f && (p.pos - pStart).magnitude > DragThresholdPx * TouchGestures.StillShare)
                        firstMoveStill = Time.unscaledTime - pDownTime;
                    if (!dragging && (p.pos - pStart).magnitude > DragThresholdPx)
                    {
                        dragging = true;
                        // held still first, then dragged: a selection box instead of a pan (no Box press needed)
                        if (!placeDrag && mode == Mode.Normal &&
                            TouchGestures.OnDragStart(firstMoveStill < 0f ? 0f : firstMoveStill, boxArmed) == TouchGestures.Drag.Box)
                        {
                            boxing = true;
                            boxFromHold = !boxArmed;
                        }
                    }
                    if (dragging)
                    {
                        if (placeDrag) SetGhostFromScreen(p.pos);
                        else if (!boxing) CameraRig.I.PanScreen(pLast, p.pos);
                    }
                    pLast = p.pos;
                    break;
                case TouchPhase.Ended:
                case TouchPhase.Canceled:
                    if (!pDown) return;
                    pDown = false;
                    pLast = p.pos;
                    if (placeDrag) { SetGhostFromScreen(p.pos); TryPlace(false); }
                    else if (boxing && dragging) { BoxSelect(pStart, p.pos, false, clearIfEmpty: !boxFromHold); boxArmed = false; }
                    else if (dragging) CameraRig.I.EndDrag();
                    else
                    {
                        var lift = TouchGestures.OnLift(Time.unscaledTime - pDownTime, dragging);
                        if (lift == TouchGestures.Lift.LongPress && mode == Mode.Normal) LongPress(p.pos);
                        else if (lift != TouchGestures.Lift.None) Tap(p.pos);
                    }
                    dragging = boxing = placeDrag = boxFromHold = false;
                    break;
            }
        }

        void Tap(Vector2 pos)
        {
            if (mode == Mode.AttackTarget) { IssueAttackMove(pos); mode = Mode.Normal; return; }
            if (mode == Mode.AbilityTarget) { CastTargetedAbility(pos, false); return; }
            if (mode == Mode.PowerTarget) { CastPower(pos); return; }
            var e = PickEntity(pos);
            bool haveOwn = W.selection.Exists(x => x.owner == W.local);
            if (e != null && e.owner == W.local)
            {
                bool doubleTap = Time.unscaledTime - lastTapTime < 0.35f && lastTapEntity != null && SameType(lastTapEntity, e);
                lastTapTime = Time.unscaledTime; lastTapEntity = e;
                // tapping an unfinished building or a base with workers selected gives an order instead
                if (haveOwn && e is Building b && !W.selection.Contains(e) &&
                    (OwnSelectedUnits().Exists(u => u.IsWorker) && (!b.complete || b.def.dropOff) ||
                     b.IsGate && b.GatePartner != null && OwnSelectedUnits().Count > 0))   // tapping a linked Gate Anchor sends units through
                {
                    SmartCommand(pos);
                    return;
                }
                if (doubleTap) SelectSameTypeOnScreen(e, false); else Select(e);
                return;
            }
            if (haveOwn) { SmartCommand(pos); return; }
            if (e != null) Select(e);
        }

        void LongPress(Vector2 pos)
        {
            var e = PickEntity(pos);
            if (e != null && e.owner == W.local) { SelectSameTypeOnScreen(e, false); return; }
            if (OwnSelectedUnits().Count > 0) IssueAttackMove(pos);
        }

        // ---------- Keyboard (also works alongside touch controls on desktop) ----------

        void HandleKeys()
        {
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand);
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (mode != Mode.Normal) CancelMode();
                else GM.Pause();
                return;
            }
            for (int i = 0; i < 5; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                {
                    if (ctrl) AssignGroup(i); else RecallGroup(i);
                }
            }
            if (!ctrl && Input.GetKeyDown(GameSpeed.PauseKey)) GM.ToggleTacticalPause();
            if (!ctrl && (Input.GetKeyDown(GameSpeed.SlowerKey) || Input.GetKeyDown(KeyCode.KeypadMinus))) GM.ChangeSpeed(-1);
            if (!ctrl && (Input.GetKeyDown(GameSpeed.FasterKey) || Input.GetKeyDown(KeyCode.KeypadPlus))) GM.ChangeSpeed(1);
            if (Input.GetKeyDown(KeyCode.F1)) SelectIdleWorker();
            if (Input.GetKeyDown(KeyCode.F2)) SelectArmy();
            if (Input.GetKeyDown(KeyCode.Space) && W.lastAlertPos.HasValue) CameraRig.I.JumpTo(W.lastAlertPos.Value);
            if (Input.GetKeyDown(KeyCode.Backspace))
            {
                var hq = W.MainBase(W.local);
                if (hq != null) CameraRig.I.JumpTo(hq.Center);
            }

            if (!Input.anyKeyDown || ctrl) return;
            foreach (var b in CommandCard.Build())
            {
                if (b.key != KeyCode.None && Input.GetKeyDown(b.key)) { CommandCard.Press(b); break; }
            }
        }

        // ---------- Groups and shortcuts ----------

        public void AssignGroup(int i)
        {
            groups[i].Clear();
            foreach (var e in W.selection) if (e.owner == W.local) groups[i].Add(e);
            HUD.Message(groups[i].Count > 0 ? "Group " + (i + 1) + " set" : "Group " + (i + 1) + " cleared");
        }

        public void RecallGroup(int i)
        {
            groups[i].RemoveAll(e => e == null || !e.alive);
            if (groups[i].Count == 0) return;
            bool twice = Time.unscaledTime - lastGroupPress[i] < 0.4f;
            lastGroupPress[i] = Time.unscaledTime;
            Select(groups[i]);
            if (twice) CameraRig.I.JumpTo(Centroid(groups[i]));
        }

        public void GroupButton(int i)
        {
            if (setGroupArmed) { AssignGroup(i); setGroupArmed = false; }
            else RecallGroup(i);
        }

        public void SelectArmy()
        {
            var list = new List<Entity>();
            foreach (var u in W.units) if (u.owner == W.local && !u.IsWorker && u.alive) list.Add(u);
            if (list.Count == 0) { HUD.Message("You have no army units"); return; }
            Select(list);
        }

        /// <summary>Selects every unit of this type the player has (the select-by-type buttons); twice quickly jumps to them.</summary>
        public void SelectAllOfType(UnitDef def)
        {
            var all = W.units.FindAll(u => u != null && u.alive && u.owner == W.local && u.def == def);
            if (all.Count == 0) return;
            bool twice = lastTypeDef == def && Time.unscaledTime - lastTypeTime < 0.4f;
            lastTypeDef = def; lastTypeTime = Time.unscaledTime;
            Select(all.ConvertAll(u => (Entity)u));
            if (twice) CameraRig.I.JumpTo(Centroid(W.selection));   // what was selected (at most 60), not every unit of the type
        }
        UnitDef lastTypeDef;
        float lastTypeTime = -10f;

        public int IdleWorkerCount()
        {
            if (W == null) return 0;
            int n = 0;
            foreach (var u in W.units) if (u.owner == W.local && u.IsWorker && u.IsIdle) n++;
            return n;
        }

        public void SelectIdleWorker()
        {
            var idle = W.units.FindAll(u => u.owner == W.local && u.IsWorker && u.IsIdle);
            if (idle.Count == 0) { HUD.Message("No idle workers"); return; }
            lastIdleIndex = (lastIdleIndex + 1) % idle.Count;
            var u0 = idle[lastIdleIndex];
            Select(u0);
            CameraRig.I.JumpTo(u0.Pos);
        }

        static Vector3 Centroid(List<Entity> list)
        {
            Vector3 c = Vector3.zero;
            foreach (var e in list) c += e.Pos;
            return list.Count > 0 ? c / list.Count : c;
        }

        // ---------- Orders ----------

        public void BeginAttackTarget()
        {
            if (OwnSelectedUnits().Count == 0) return;
            CancelMode();
            mode = Mode.AttackTarget;
            HUD.Message(Touch ? "Tap where to attack-move" : "Left-click where to attack-move");
        }

        /// <summary>Waits for a ground or unit target for a targeted ability (click or tap), like attack-move.</summary>
        public void BeginAbilityTarget(AbilityDef a)
        {
            if (a == null || OwnSelectedUnits().Count == 0) return;
            CancelMode();
            mode = Mode.AbilityTarget;
            targetingAbility = a;
            HUD.Message(AbilityHint(a, Touch));
        }

        public static string AbilityHint(AbilityDef a, bool touch)
        {
            string what = a.targeting == AbilityTargeting.Point ? "where to " + a.name.ToLower()
                        : a.targeting == AbilityTargeting.Enemy ? "an enemy for " + a.name
                        : "a damaged friendly unit or structure for " + a.name;
            return (touch ? "Tap " : "Left-click ") + what + (touch ? "." : ". Right-click to cancel.");
        }

        /// <summary>Uses the pending targeted ability at a screen point. Shift keeps targeting for another use.</summary>
        public void CastTargetedAbility(Vector2 screen, bool keep)
        {
            var a = targetingAbility;
            if (a == null) { CancelMode(); return; }
            var units = OwnSelectedUnits();
            string why;
            if (a.targeting == AbilityTargeting.Point)
            {
                if (!CameraRig.I.ScreenToGround(screen, out var g)) return;
                var casters = new List<Unit>(units);
                // while time is held it is checked now (a press that can't work keeps targeting on) and runs on Go
                why = HeldCheck(casters, a, null);
                if (why == null && !GM.HoldUntilResume(a.name, casters, () => AbilityOrders.UseAtPoint(casters.FindAll(u => u != null && u.alive), a, g)))
                    why = AbilityOrders.UseAtPoint(units, a, g);
                if (why == null) Effect.Marker(g, new Color(0.4f, 0.9f, 1f));
            }
            else
            {
                var e = PickEntity(screen);
                if (e == null) why = a.targeting == AbilityTargeting.Enemy ? "Pick an enemy" : "Pick a friendly unit or structure";
                else
                {
                    var casters = new List<Unit>(units);
                    why = HeldCheck(casters, a, e);
                    if (why == null && !GM.HoldUntilResume(a.name, casters, () => e != null && e.alive ? AbilityOrders.UseOn(casters.FindAll(u => u != null && u.alive), a, e) : "The target is gone"))
                        why = AbilityOrders.UseOn(units, a, e);
                    if (why == null) Effect.Marker(e.Pos, a.targeting == AbilityTargeting.Enemy ? new Color(1f, 0.3f, 0.25f) : new Color(0.3f, 1f, 0.4f));
                }
            }
            if (why != null)
            {
                HUD.Message(a.name + ": " + why);
                Audio.UI(Sfx.Error);
                // a bad target leaves targeting on to try again; nothing ready ends it
                if (why.StartsWith("Recharging") || why.StartsWith("Not enough") || why == "Stunned") CancelMode();
                return;
            }
            if (!keep) CancelMode();
        }

        /// <summary>
        /// While time is held: why no selected caster could use this ability (on this target) right now, or null.
        /// Returns null whenever time runs, so the normal path decides.
        /// </summary>
        string HeldCheck(List<Unit> casters, AbilityDef a, Entity target)
        {
            if (GM == null || !GM.speed.Held) return null;
            string reason = null;
            foreach (var u in casters)
            {
                if (!AbilityOrders.IsCaster(u, a)) continue;
                if (target != null ? u.CanUseAbilityOn(target, out var r) : u.CanUseAbility(out r)) return null;
                reason ??= r;
            }
            return reason ?? AbilityOrders.NoCaster;
        }

        /// <summary>Moorings: places the outline of a hulk to choose where it moors (same controls as placing a structure).</summary>
        public void BeginMooring(Building b)
        {
            if (b == null || !b.Adrift) return;
            BeginPlacement(b.def);
            mooring = b;
            HUD.Message((Touch ? "Drag or tap" : "Left-click") + " open ground to moor the " + b.def.name);
        }

        public void BeginPlacement(BuildingDef def)
        {
            CancelMode();
            mode = Mode.Placing;
            placingDef = def;
            if (ghost == null)
            {
                ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(ghost.GetComponent<Collider>());
                ghost.name = "PlacementGhost";
                ghostRend = ghost.GetComponent<Renderer>();
            }
            ghost.transform.SetParent(World.Root, false);
            ghost.transform.localScale = new Vector3(def.size, 0.6f, def.size);
            ghost.SetActive(true);
            if (Touch)
            {
                // start the ghost in the middle of the screen; the player drags or taps to move it
                SetGhostFromScreen(new Vector2(Screen.width * 0.5f, Screen.height * 0.55f));
                HUD.Message("Drag or tap to place the " + def.name);
            }
        }

        /// <summary>The faction power button: the next click or tap on the ground is its target.</summary>
        public void BeginPowerTarget()
        {
            if (W == null || W.local == null) return;
            if (W.local.power < FactionPowers.Cost(W.local.powerUses)) { HUD.Message(FactionPowers.For(W.local.faction).name + ": needs " + FactionPowers.Cost(W.local.powerUses) + " " + FactionPowers.For(W.local.faction).currency); return; }
            CancelMode();
            mode = Mode.PowerTarget;
            HUD.Message(FactionPowers.For(W.local.faction).name + ": " + (Touch ? "tap" : "click") + " where it strikes");
        }

        void CastPower(Vector2 screen)
        {
            if (!CameraRig.I.ScreenToGround(screen, out var g)) return;
            CancelMode();
            if (!GM.UsePower(W.local, g, out var why)) HUD.Message(why);
        }

        public void CancelMode()
        {
            mode = Mode.Normal;
            placingDef = null;
            mooring = null;
            targetingAbility = null;
            if (ghost != null) ghost.SetActive(false);
        }

        void SetGhostFromScreen(Vector2 screen)
        {
            if (placingDef == null || !CameraRig.I.ScreenToGround(screen, out var g)) return;
            int s = placingDef.size;
            ghostCell = new Vector2Int(Mathf.RoundToInt(g.x - s * 0.5f), Mathf.RoundToInt(g.z - s * 0.5f));
        }

        void UpdateGhost()
        {
            if (mode != Mode.Placing || placingDef == null || ghost == null) return;
            if (!Touch) SetGhostFromScreen(Input.mousePosition);
            if (mooring != null && (!mooring.alive || !mooring.Adrift)) { CancelMode(); return; }
            ghostValid = mooring != null ? W.CanLand(mooring, ghostCell, out _) : W.CanPlace(placingDef, ghostCell, W.local, out _);
            int s = placingDef.size;
            ghost.transform.position = new Vector3(ghostCell.x + s * 0.5f, 0.3f, ghostCell.y + s * 0.5f);
            ghostRend.sharedMaterial = Visuals.Unlit(ghostValid ? new Color(0.2f, 1f, 0.4f, 0.45f) : new Color(1f, 0.2f, 0.2f, 0.45f));
        }

        public void TryPlace(bool keepPlacing)
        {
            if (placingDef == null) return;
            if (mooring != null)
            {
                if (!mooring.MoorAt(ghostCell, out var why)) { HUD.Message("Can't moor there: " + why); Audio.UI(Sfx.Error); return; }
                Effect.Marker(new Vector3(ghostCell.x + placingDef.size * 0.5f, 0, ghostCell.y + placingDef.size * 0.5f), new Color(0.3f, 1f, 0.4f));
                CancelMode();
                return;
            }
            var workers = OwnSelectedUnits().FindAll(u => u.IsWorker);
            if (workers.Count == 0) { HUD.Message("Select a worker first"); CancelMode(); return; }
            Vector3 site = new Vector3(ghostCell.x + placingDef.size * 0.5f, 0, ghostCell.y + placingDef.size * 0.5f);
            // prefer a worker that isn't already building
            Unit best = null; float bestD = float.MaxValue;
            foreach (var u in workers)
            {
                float d = Unit.Dist2D(u.Pos, site) + (u.order == OrderType.Build ? 1000f : 0f);
                if (d < bestD) { bestD = d; best = u; }
            }
            if (!W.TryStartBuilding(best, placingDef, ghostCell, out var reason)) { HUD.Message(reason); return; }
            Effect.Marker(site, new Color(0.3f, 1f, 0.4f));
            if (!keepPlacing) CancelMode();
        }

        public void IssueAttackMove(Vector2 screen)
        {
            if (!CameraRig.I.ScreenToGround(screen, out var g)) return;
            var units = OwnSelectedUnits();
            if (units.Count == 0) return;
            var targets = FormationPoints(g, units.Count);
            GM.CancelHeldFor(units);   // a later order replaces a held ability
            for (int i = 0; i < units.Count; i++) { units[i].followsCommander = false; units[i].AttackMoveTo(targets[i]); }   // a player order: out of the squad
            Effect.Marker(g, new Color(1f, 0.3f, 0.25f));
        }

        public void MoveOrderToWorld(Vector3 g, bool attack)
        {
            var units = OwnSelectedUnits();
            if (units.Count == 0)
            {
                foreach (var b in OwnSelectedBuildings())
                {
                    if (b.Adrift) b.DriftTo(g);   // Moorings: a hulk moves like a unit
                    else if (b.def.trains.Count > 0) b.SetRally(g, null);
                }
                return;
            }
            GM.CancelHeldFor(units);
            var targets = FormationPoints(g, units.Count);
            for (int i = 0; i < units.Count; i++)
            {
                units[i].followsCommander = false;   // a player order: out of the squad
                if (attack) units[i].AttackMoveTo(targets[i]); else units[i].MoveTo(targets[i]);
                if (units[i].IsWorker) units[i].parkedByPlayer = true;   // sent somewhere on purpose: automation waits longer
            }
            Effect.Marker(g, attack ? new Color(1f, 0.3f, 0.25f) : new Color(0.3f, 1f, 0.4f));
        }

        /// <summary>Right-click (desktop) or tap (touch): attack, gather, build, return cargo, move, or set a rally point.</summary>
        public void SmartCommand(Vector2 screen)
        {
            if (!CameraRig.I.ScreenToGround(screen, out var ground)) return;
            var e = PickEntity(screen);
            var node = PickResource(screen);
            var units = OwnSelectedUnits();

            if (units.Count == 0)
            {
                var bs = OwnSelectedBuildings();
                bool any = false, drift = false;
                foreach (var b in bs)
                {
                    if (b.Adrift) { b.DriftTo(ground); drift = true; }   // Moorings: a hulk moves like a unit
                    else if (b.def.trains.Count > 0) { b.SetRally(node != null ? node.Pos : ground, node); any = true; }
                }
                if (drift) Effect.Marker(ground, new Color(0.3f, 1f, 0.4f));
                else if (any) { Effect.Marker(node != null ? node.Pos : ground, new Color(0.3f, 1f, 0.4f)); HUD.Message("Rally point set"); }
                return;
            }
            GM.CancelHeldFor(units);   // whatever this right-click becomes, it replaces a held ability

            if (e != null && W.local != null && W.local.IsEnemy(e.owner) && W.CanSee(W.local, e))   // a click on an ally is a move
            {
                foreach (var u in units) u.Attack(e);
                Effect.Marker(e.Pos, new Color(1f, 0.3f, 0.25f));
                return;
            }
            if (node != null)
            {
                var others = new List<Unit>();
                foreach (var u in units) { if (u.IsWorker) u.Gather(node); else others.Add(u); }
                if (others.Count > 0) { var pts = FormationPoints(node.Pos, others.Count); for (int i = 0; i < others.Count; i++) { others[i].followsCommander = false; others[i].MoveTo(pts[i]); } }
                Effect.Marker(node.Pos, new Color(0.4f, 0.9f, 1f));
                return;
            }
            // an ally's linked Gate Anchors carry our units too (chapter 4, Borrowed Hulls)
            if (e is Building lent && lent.owner != W.local && W.local != null && W.local.IsAlly(lent.owner) && lent.IsGate && lent.GatePartner != null)
            {
                foreach (var u in units) { u.followsCommander = false; u.Transit(lent); }
                Effect.Marker(lent.Center, new Color(0.4f, 0.9f, 1f));
                return;
            }
            if (e is Building own && own.owner == W.local)
            {
                // Gate Anchors: right-clicking a linked anchor sends the selection through it
                if (own.IsGate && own.GatePartner != null)
                {
                    foreach (var u in units) { u.followsCommander = false; u.Transit(own); }
                    Effect.Marker(own.Center, new Color(0.4f, 0.9f, 1f));
                    return;
                }
                bool handled = false;
                foreach (var u in units)
                {
                    if (!u.IsWorker) continue;
                    if (!own.complete) { u.Build(own); handled = true; }
                    else if (own.def.dropOff && u.carry > 0) { u.ReturnCargo(); handled = true; }
                }
                if (handled) { Effect.Marker(own.Center, new Color(0.3f, 1f, 0.4f)); return; }
            }
            var targets = FormationPoints(ground, units.Count);
            for (int i = 0; i < units.Count; i++) { units[i].followsCommander = false; units[i].MoveTo(targets[i]); if (units[i].IsWorker) units[i].parkedByPlayer = true; }
            Effect.Marker(ground, new Color(0.3f, 1f, 0.4f));
        }

        /// <summary>Square-ish formation around a point so a group doesn't fight over one spot.</summary>
        static List<Vector3> FormationPoints(Vector3 center, int n)
        {
            var pts = new List<Vector3>(n);
            if (n == 1) { pts.Add(center); return pts; }
            int cols = Mathf.CeilToInt(Mathf.Sqrt(n));
            float spacing = 1.2f;
            int rows = Mathf.CeilToInt(n / (float)cols);
            for (int i = 0; i < n; i++)
            {
                int r = i / cols, c = i % cols;
                pts.Add(center + new Vector3((c - (cols - 1) * 0.5f) * spacing, 0, (r - (rows - 1) * 0.5f) * spacing));
            }
            return pts;
        }

        // ---------- Picking ----------

        /// <summary>Screen DPI, or a guess from the screen height when the platform doesn't report one.</summary>
        static float Dpi => HUD.DebugDpi > 0f ? HUD.DebugDpi : Screen.dpi > 0f ? Screen.dpi : (Application.isMobilePlatform ? 160f : 96f * Mathf.Max(1f, Screen.height / 720f));

        /// <summary>A finger must move about 2 mm before a touch counts as a drag, so taps on high-density phones stay taps.</summary>
        static float DragThresholdPx => Mathf.Max(14f, Dpi * 0.08f);

        /// <summary>Generous finger-sized pick radius (about 5 mm) on touch; a smaller one for the mouse.</summary>
        float PickRadiusPx => Touch ? Mathf.Max(40f, Dpi * 0.2f) : 20f * Mathf.Max(1f, Screen.height / 720f);

        public Entity PickEntity(Vector2 screen)
        {
            var cam = CameraRig.I.cam;
            var ray = cam.ScreenPointToRay(screen);
            var hits = Physics.RaycastAll(ray, 500f);
            Entity best = null; float bestD = float.MaxValue;
            foreach (var h in hits)
            {
                var e = h.collider.GetComponentInParent<Entity>();
                if (e == null || !e.alive || !(e.owner == W.local || e.visibleToLocal)) continue;
                if (h.distance < bestD) { bestD = h.distance; best = e; }
            }
            if (best != null) return best;
            // generous fallback for small units and fingers
            float bestPx = PickRadiusPx;
            foreach (var u in W.units)
            {
                if (!u.alive || !(u.owner == W.local || u.visibleToLocal)) continue;
                Vector3 sp = cam.WorldToScreenPoint(u.Pos + Vector3.up * 0.5f);
                if (sp.z <= 0) continue;
                float d = Vector2.Distance(screen, sp);
                if (d < bestPx) { bestPx = d; best = u; }
            }
            return best;
        }

        public ResourceNode PickResource(Vector2 screen)
        {
            var cam = CameraRig.I.cam;
            var ray = cam.ScreenPointToRay(screen);
            foreach (var h in Physics.RaycastAll(ray, 500f))
            {
                var r = h.collider.GetComponentInParent<ResourceNode>();
                if (r != null && !r.depleted && r.VisibleToLocal) return r;
            }
            ResourceNode best = null; float bestPx = PickRadiusPx * 0.8f;
            foreach (var r in W.resources)
            {
                if (!r.VisibleToLocal || r.depleted) continue;
                Vector3 sp = cam.WorldToScreenPoint(r.Pos + Vector3.up * 0.4f);
                if (sp.z <= 0) continue;
                float d = Vector2.Distance(screen, sp);
                if (d < bestPx) { bestPx = d; best = r; }
            }
            return best;
        }

        static bool SameType(Entity a, Entity b)
        {
            if (a is Unit ua && b is Unit ub) return ua.def == ub.def;
            if (a is Building ba && b is Building bb) return ba.def == bb.def;
            return false;
        }

        void SelectSameTypeOnScreen(Entity e, bool add)
        {
            var cam = CameraRig.I.cam;
            var list = new List<Entity>();
            IEnumerable<Entity> pool = e is Unit ? (IEnumerable<Entity>)W.units : W.buildings;
            foreach (var x in pool)
            {
                if (x.owner != W.local || !x.alive || !SameType(x, e)) continue;
                Vector3 vp = cam.WorldToViewportPoint(x.Pos);
                if (vp.z > 0 && vp.x >= 0 && vp.x <= 1 && vp.y >= 0 && vp.y <= 1) list.Add(x);
            }
            Select(list, add);
        }

        float firstMoveStill = -1f;
        bool boxFromHold;

        /// <summary>Selects what the box covers. An empty box clears the selection unless told not to (a box begun by holding).</summary>
        void BoxSelect(Vector2 a, Vector2 b, bool add, bool clearIfEmpty = true)
        {
            var cam = CameraRig.I.cam;
            Rect r = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            var picked = new List<Entity>();
            foreach (var u in W.units)
            {
                if (u.owner != W.local || !u.alive) continue;
                Vector3 sp = cam.WorldToScreenPoint(u.Pos + Vector3.up * 0.3f);
                if (sp.z > 0 && r.Contains(sp)) picked.Add(u);
            }
            // a box with army units in it leaves the workers out, as long as some army units were caught
            if (picked.Exists(x => !((Unit)x).IsWorker)) picked.RemoveAll(x => ((Unit)x).IsWorker);
            if (picked.Count == 0)
            {
                foreach (var bld in W.buildings)
                {
                    if (bld.owner != W.local || !bld.alive) continue;
                    Vector3 sp = cam.WorldToScreenPoint(bld.Center);
                    if (sp.z > 0 && r.Contains(sp)) picked.Add(bld);
                }
            }
            if (picked.Count == 0) { if (!add && clearIfEmpty) ClearSelection(); return; }
            Select(picked, add);
        }
    }
}
