using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // Faults (night): now and then something in the building breaks, and someone has to go and fix it at the panel
    // beside what broke, with the hands-on wiring task (the cover's screws, then the wires).
    //   - West / east door jams half open: it can't be shut until it's fixed (panel in the passage outside it).
    //   - West / east cameras drop to static: fixed at the office's left / right side monitor.
    //   - The office vent fan stops: power drains 20% faster (panel on the office's front wall).
    //   - A hall's lights black out (the fuse box in that hall).
    // Every fault is a MapFault (NMMapData.cs): the map editor can change any of these six and add your own (what it does,
    // where and how it's fixed, who fixes it, how likely, its panel's model). Nothing set = the six as described above.
    // A fault is a Job (JobType.Fault, pa = { kind, hall, when it broke / 4 s }), so it's synced, locked and played like any station,
    // but it isn't on the checklist. Not often: about one a night at first, a few by night 6, at most one or two at once.
    // The seated guard gets the desk's warning lamp; everyone sees faults on the map (red). Spare fuses (a supply)
    // fix one on the spot (R at the panel). Sturdy wiring (an upgrade) makes them rarer.
    public partial class NMGame
    {
        // the six built-in faults (their numbers in the fault list; yours come after them)
        public const int F_DOOR_L = 0, F_DOOR_R = 1, F_CAMS_W = 2, F_CAMS_E = 3, F_FAN = 4, F_LIGHTS = 5, F_BUILTIN = 6;
        static readonly string[] FAULT_NAMES = { "West door jammed", "East door jammed", "West cameras down", "East cameras down", "Office fan stopped", "Lights out" };

        // the fault list: the map editor's (NMMapData.faults), or the built-in six as they always were
        public static List<MapFault> DefaultFaults(bool[] on = null)
        {
            MapFault F(string n, FaultFx fx, FaultPlace pl, FaultWho who, float str = 0.2f) => new MapFault { name = n, effect = fx, place = pl, who = who, strength = str };
            var l = new List<MapFault>
            {
                F(FAULT_NAMES[0], FaultFx.JamWestDoor, FaultPlace.OwnPanel, FaultWho.Maintenance),
                F(FAULT_NAMES[1], FaultFx.JamEastDoor, FaultPlace.OwnPanel, FaultWho.Maintenance),
                F(FAULT_NAMES[2], FaultFx.CamsWest, FaultPlace.LeftMonitor, FaultWho.Security),
                F(FAULT_NAMES[3], FaultFx.CamsEast, FaultPlace.RightMonitor, FaultWho.Security),
                F(FAULT_NAMES[4], FaultFx.PowerDrain, FaultPlace.OwnPanel, FaultWho.Maintenance, 0.2f),
                F(FAULT_NAMES[5], FaultFx.LightsOut, FaultPlace.AnyFuseBox, FaultWho.Maintenance),
            };
            if (on != null) for (int k = 0; k < l.Count && k < on.Length; k++) l[k].on = on[k];
            return l;
        }
        [System.NonSerialized] List<MapFault> builtInFaults;
        public List<MapFault> FaultDefs => map != null && map.faults != null && map.faults.Count >= F_BUILTIN ? map.faults : (builtInFaults ??= DefaultFaults(map != null ? map.faultsOn : null));
        MapFault Def(int k) { var l = FaultDefs; return l[Mathf.Clamp(k, 0, l.Count - 1)]; }
        MapFault Def(Job j) => Def(j.pa[0]);

        // where each fault is fixed: its own panel ([fault number]; null = it has none yet), or one fuse box per hall
        [System.NonSerialized] public Spot[] faultSpots = new Spot[F_BUILTIN];
        [System.NonSerialized] public readonly List<Spot> hallFuse = new List<Spot>();
        readonly Spot[] monitorSpots = new Spot[2];   // the side monitors' screens
        readonly List<int> hallFuseRoom = new List<int>();
        float faultT, spoilT;

        // (from ParseMap) the panels. Spot.d is the panel (the task's box is built there), Spot.s where you stand.
        void ParseFaultSpots()
        {
            faultSpots = new Spot[Mathf.Max(F_BUILTIN, FaultDefs.Count)];
            Spot W(Vector3 d, Vector3 s) => new Spot { d = d, s = s };
            // old-coordinate rooms (the office and its passages never moved): V
            faultSpots[F_DOOR_L] = W(V(-5.0f, 1.0f, -1.17f), V(-5.0f, -0.3f));   // the west passage's north wall
            faultSpots[F_DOOR_R] = W(V(5.0f, 1.0f, -1.17f), V(5.0f, -0.3f));
            faultSpots[F_CAMS_W] = W(V(-0.9f, 1.05f, 0.12f), V(-0.9f, 1.05f));    // ON the left side monitor's screen (the task is the screen)
            faultSpots[F_CAMS_E] = W(V(0.9f, 1.05f, 0.12f), V(0.9f, 1.05f));
            monitorSpots[0] = faultSpots[F_CAMS_W]; monitorSpots[1] = faultSpots[F_CAMS_E];   // (kept apart: the map editor can give a camera fault a panel instead)
            faultSpots[F_FAN] = W(V(2.0f, 0.95f, -2.33f), V(2.0f, -1.45f));       // the office's front wall, right of the desk
            hallFuse.Clear(); hallFuseRoom.Clear();
            void H(float dx, float dz, float sx, float sz, bool newCoords)
            {
                var d = newCoords ? VR(dx, 1.0f, dz) : V(dx, 1.0f, dz);
                var s = newCoords ? VR(sx, sz) : V(sx, sz);
                hallFuse.Add(W(d, s)); hallFuseRoom.Add(RoomAt(s));
            }
            H(2.0f, -14.33f, 2.0f, -15.18f, true);        // MAIN HALL, south wall
            H(-28.27f, -37.1f, -27.42f, -37.1f, true);    // NORTH HALL WEST, west wall
            H(3.0f, -38.67f, 3.0f, -37.82f, true);        // NORTH HALL EAST, north wall
            H(-18.43f, -25f, -19.28f, -25f, true);        // STAGE HALL, east wall
            H(.17f, -23f, -.68f, -23f, true);             // KITCHEN HALL, east wall
            H(-18.43f, -3f, -19.28f, -3f, true);          // PARTY HALL, east wall
            H(-29.03f, -11f, -29.88f, -11f, true);        // ARCADE HALL, east wall
            H(-6.73f, -8f, -7.58f, -8f, false);           // WEST HALL, east wall
            H(6.73f, -8f, 7.58f, -8f, false);             // EAST HALL, west wall
        }

        // where a fault is fixed (the monitors for the camera ones, a fuse box, or its own panel)
        Spot FaultSpot(int kind, int hall)
        {
            var f = Def(kind);
            if (f.place == FaultPlace.LeftMonitor) return monitorSpots[0];
            if (f.place == FaultPlace.RightMonitor) return monitorSpots[1];
            if (f.place == FaultPlace.AnyFuseBox) return hallFuse.Count > 0 ? hallFuse[Mathf.Clamp(hall, 0, hallFuse.Count - 1)] : null;
            return kind >= 0 && kind < faultSpots.Length ? faultSpots[kind] : null;
        }
        // the room a fault is in (its fuse box's hall, or its panel's room)
        int FaultRoom(Job j)
        {
            var f = Def(j);
            if (f.place == FaultPlace.AnyFuseBox) return j.pa.Length > 1 && j.pa[1] >= 0 && j.pa[1] < hallFuseRoom.Count ? hallFuseRoom[j.pa[1]] : -1;
            var sp = FaultSpot(j.pa[0], 0); return sp != null ? RoomAt(sp.s) : -1;
        }
        public string FaultName(Job j)
        {
            var f = Def(j); string n = string.IsNullOrEmpty(f.name) ? "A fault" : f.name;
            if (f.place == FaultPlace.AnyFuseBox) n += " · " + RoomName(FaultRoom(j));
            return n;
        }
        string RoomName(int r) => r >= 0 && r < rooms.Count ? rooms[r].name : "a hall";
        public bool FaultOnMonitor(Job j) { var p = Def(j).place; return p == FaultPlace.LeftMonitor || p == FaultPlace.RightMonitor; }
        // the task that fixes it, and how hard
        MgKind FaultGame(int kind)
        {
            var f = Def(kind);
            if (f.place == FaultPlace.LeftMonitor || f.place == FaultPlace.RightMonitor) return MgKind.CamLink;
            switch (f.fixWith) { case MinigameKind.Arcade: return MgKind.Arcade; case MinigameKind.Mop: return MgKind.Mop; case MinigameKind.Scrub: return MgKind.Scrub; case MinigameKind.Wash: return MgKind.Wash; }
            return MgKind.Wiring;
        }
        float StationDiff(Job j) => j.ty == JobType.Fault && Def(j).difficulty >= 0 ? Mathf.Clamp01(Def(j).difficulty) : (night - 1) / 5f;
        int FaultRole(Job j) { var w = Def(j).who; return w == FaultWho.Security ? R_SECURITY : w == FaultWho.Anyone ? -1 : R_MAINT; }

        public bool FaultOn(int kind, int hall = -1)
        {
            foreach (var j in jobs) if (j.ty == JobType.Fault && !j.Done && j.pa[0] == kind && (hall < 0 || j.pa[1] == hall)) return true;
            return false;
        }
        // is any broken fault doing this?
        bool FxOn(FaultFx fx)
        {
            foreach (var j in jobs) if (j.ty == JobType.Fault && !j.Done && Def(j).effect == fx) return true;
            return false;
        }
        public int FaultCount() { int n = 0; foreach (var j in jobs) if (j.ty == JobType.Fault && !j.Done) n++; return n; }
        public bool CamDown(int c) => c >= 0 && c < CamCount && (FxOn(FaultFx.CamsAll) || FxOn(cams[c].eye.x < 0 ? FaultFx.CamsWest : FaultFx.CamsEast));
        public bool DoorJammed(bool west) => FxOn(west ? FaultFx.JamWestDoor : FaultFx.JamEastDoor);
        bool RoomFx(int room, FaultFx fx)
        {
            foreach (var j in jobs) if (j.ty == JobType.Fault && !j.Done && Def(j).effect == fx && FaultRoom(j) == room) return true;
            return false;
        }
        public bool RoomDark(int room) => RoomFx(room, FaultFx.LightsOut);
        public bool RoomFlicker(int room) => RoomFx(room, FaultFx.LightsFlicker);
        public float FaultDrainMul
        {
            get { float m = 1f; foreach (var j in jobs) if (j.ty == JobType.Fault && !j.Done && Def(j).effect == FaultFx.PowerDrain) m *= 1f + Mathf.Max(0, Def(j).strength); return m; }
        }

        // ---- host: when the next one breaks ----
        void FaultsNightStart() { faultT = FaultFirst; spoilT = 0; fusesNow = (byte)Mathf.Max(fusesNow, Supplied(3) ? 2 : 0); }   // (fuses from the cabinet carry over, NMSupplies.cs)

        // can this fault break now (on, a place to fix it, not already broken there)?
        bool FaultCanBreak(int kind, int hall)
        {
            var f = Def(kind);
            if (!f.on || f.chance <= 0) return false;
            if (f.place == FaultPlace.AnyFuseBox && hallFuse.Count == 0) return false;
            var sp = FaultSpot(kind, hall); if (sp == null) return false;
            if (FaultOn(kind, f.place == FaultPlace.AnyFuseBox ? hall : -1)) return false;
            return !TaskNear(sp);   // never on top of another task's station
        }

        public void BreakFault(int kind, int hall, string prefix = "")
        {
            var j = MakeJob(JobType.Fault, new[] { kind, hall, Mathf.Clamp(Mathf.RoundToInt(clock / 4f), 0, 255) });   // (when it broke, in 4 s steps: pa is synced as bytes)
            jobs.Add(j);
            var f = Def(kind);
            Announce(prefix + (string.IsNullOrEmpty(f.breakMsg) ? "FAULT · " + FaultName(j) + " · fix it at its " + (FaultOnMonitor(j) ? "monitor" : "panel") : f.breakMsg));
        }

        void FaultsStep(float dt)
        {
            FaultsOngoing(dt);
            faultT -= dt;
            if (faultT > 0) return;
            float k = (night - 1) / 5f;
            faultT = FaultGap(k) * (1f + 0.25f * upLv[5]) * Random.Range(0.8f, 1.2f);   // ~1 a night on night 1, 3-4 by night 6 (the map editor can change it)
            if (FaultCount() >= FaultMax) return;
            var defs = FaultDefs; float total = 0; foreach (var f in defs) if (f.on) total += Mathf.Max(0, f.chance);
            if (total <= 0) return;
            for (int tries = 0; tries < 12; tries++)
            {
                float r = Random.value * total; int kind = 0;   // a weighted pick
                for (int i = 0; i < defs.Count; i++) { if (!defs[i].on) continue; r -= Mathf.Max(0, defs[i].chance); if (r <= 0) { kind = i; break; } }
                int hall = Def(kind).place == FaultPlace.AnyFuseBox ? Random.Range(0, Mathf.Max(1, hallFuse.Count)) : 0;
                if (!FaultCanBreak(kind, hall)) continue;
                BreakFault(kind, hall);
                return;
            }
        }

        // (host) what broken faults do over time: fixing themselves, the kitchen's stock spoiling
        void FaultsOngoing(float dt)
        {
            bool spoil = false; float every = 30f;
            for (int i = jobs.Count - 1; i >= 0; i--)
            {
                var j = jobs[i]; if (j.ty != JobType.Fault || j.Done) continue;
                var f = Def(j);
                if (f.autoFix > 0 && j.pa.Length > 2 && clock - j.pa[2] * 4f >= f.autoFix && j.lockBy < 0)
                {
                    jobs.RemoveAt(i);
                    Announce(FaultName(j) + " · it came back on by itself");
                    continue;
                }
                if (f.effect == FaultFx.SpoilKitchen) { spoil = true; every = Mathf.Min(every, Mathf.Max(5f, f.strength)); }
            }
            if (!spoil) { spoilT = 0; return; }
            spoilT += dt;
            if (spoilT < every) return;
            spoilT = 0;
            var have = new List<int>(); for (int k = 1; k < K_COUNT; k++) if (K_ROLE[k] == R_COOK && Stock(k) > 0) have.Add(k);
            if (have.Count == 0) return;
            int s = have[Random.Range(0, have.Count)]; SetStock(s, Stock(s) - 1);
            Announce("Some " + K_NAMES[s] + " spoiled! (" + Stock(s) + " left)");
        }

        // ---- host: the effects that are the host's to apply (every night step) ----
        void FaultEffects()
        {
            if (DoorJammed(true)) doorL = false;   // jammed open
            if (DoorJammed(false)) doorR = false;
            if (FxOn(FaultFx.JamBlind)) blind = false;
        }

        // ---- host: a spare fuse swapped in (R at a fault's panel) ----
        void HostFuse(int slot, int ji)
        {
            if (fusesNow == 0 || ji < 0 || ji >= jobs.Count) return;
            var j = jobs[ji]; var p = players[slot];
            if (j.ty != JobType.Fault || j.Done || (j.lockBy >= 0 && j.lockBy != slot) || !Def(j).fuseFixes) return;
            if ((j.Cur.at - p.pos).magnitude > j.Cur.r + 1f) return;
            fusesNow--;
            j.lockBy = -1; j.si = j.S.Count; jobs.RemoveAt(ji);
            Announce("Fixed with a spare fuse · " + FaultName(j) + " (" + fusesNow + " left)");
        }

        // a fault finished (from JobAdvance): off the list, it's working again
        bool FaultFixed(Job j)
        {
            if (j.ty != JobType.Fault || !j.Done) return false;
            jobs.Remove(j);
            var f = Def(j);
            Announce(string.IsNullOrEmpty(f.fixMsg) ? "Fixed · " + FaultName(j) : f.fixMsg);
            return true;
        }

        bool FuseKey(PlayerState p, int ji)
        {
            if (fusesNow == 0 || ji < 0 || ji >= jobs.Count || jobs[ji].ty != JobType.Fault || !Def(jobs[ji]).fuseFixes) return false;
            if (Pressed(Key.R)) { p.actJob = ji; p.cFuse++; }
            return true;
        }

        // ---- visuals (every computer) ----
        Renderer faultLamp; bool faultLampTried;
        static Texture2D staticTex;

        public static Texture2D StaticTex
        {
            get
            {
                if (staticTex != null) return staticTex;
                staticTex = new Texture2D(96, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point, name = "Static" };
                var px = new Color32[96 * 64];
                for (int i = 0; i < px.Length; i++) { byte v = (byte)Random.Range(20, 235); px[i] = new Color32(v, v, v, 255); }
                staticTex.SetPixels32(px); staticTex.Apply();
                return staticTex;
            }
        }

        // seated: the camera fault whose side monitor you're looking at (null if none)
        Job SeatedCamFault()
        {
            foreach (var j in jobs)
            {
                if (j.Done || j.ty != JobType.Fault || !FaultOnMonitor(j)) continue;
                var s = j.Cur; if (s == null || s.k != StepKind.Station || (j.lockBy >= 0 && j.lockBy != me)) continue;
                var at = s.hasIp ? s.ip : s.at;
                if (Vector3.Angle(camTf.forward, at - camTf.position) < 22f) return j;
            }
            return null;
        }

        // is another unfinished task's station (or its 3D panel) within 1.6 m of this fault's panel?
        bool TaskNear(Spot sp)
        {
            foreach (var j in jobs)
            {
                if (j.Done || j.ty == JobType.Fault) continue;
                foreach (var st in j.S)
                {
                    if (st.k != StepKind.Station) continue;
                    var at = st.hasIp ? st.ip : st.at;
                    var d = at - sp.d; d.y = 0; var d2 = st.at - sp.s; d2.y = 0;
                    if (d.sqrMagnitude < 1.6f * 1.6f || d2.sqrMagnitude < 1.6f * 1.6f) return true;
                }
            }
            return false;
        }

        // the fixed fuse boxes / panels step aside while their fault's repair panel is out (so the two never sit inside each other)
        // kind -2 = a hall's fuse box (any fuse-box fault in that hall)
        readonly List<(Transform box, int kind, int hall)> fuseBoxes = new List<(Transform, int, int)>();
        bool fuseBoxesTried;
        void FindFuseBoxes()
        {
            fuseBoxesTried = true; fuseBoxes.Clear();
            Transform grp = null;
            foreach (var t in levelRoot.GetComponentsInChildren<Transform>(true)) if (t.name == "Fault panels") { grp = t; break; }
            if (grp == null) return;
            foreach (Transform b in grp)
            {
                if (b.name.StartsWith("Fault panel ") && int.TryParse(b.name.Substring(12), out int k)) fuseBoxes.Add((b, k, -1));
                else if (b.name.StartsWith("Fuse box (hall lights ") && int.TryParse(b.name.Substring(22).TrimEnd(')'), out int h)) fuseBoxes.Add((b, -2, h - 1));
            }
        }
        bool HallFuseBroken(int hall)
        {
            foreach (var j in jobs) if (j.ty == JobType.Fault && !j.Done && j.pa.Length > 1 && j.pa[1] == hall && Def(j).place == FaultPlace.AnyFuseBox) return true;
            return false;
        }

        void FaultVisuals()
        {
            if (!fuseBoxesTried && levelRoot != null) FindFuseBoxes();
            foreach (var fb in fuseBoxes)
            {
                bool broken = phase == Phase.Night && (fb.kind == -2 ? HallFuseBroken(fb.hall) : FaultOn(fb.kind) && Def(fb.kind).place == FaultPlace.OwnPanel);
                if (fb.box != null && fb.box.gameObject.activeSelf == broken) fb.box.gameObject.SetActive(!broken);
            }
            if (!faultLampTried && levelRoot != null)
            {
                faultLampTried = true;
                foreach (var t in levelRoot.GetComponentsInChildren<Transform>(true)) if (t.name == "Fault lamp") { faultLamp = t.GetComponent<Renderer>(); break; }
            }
            if (faultLamp != null)
            {
                bool on = phase == Phase.Night && FaultCount() > 0 && (int)(Time.time * 2.5f) % 2 == 0;
                faultLamp.sharedMaterial = Mat(on ? new Color(1f, 0.12f, 0.08f) : new Color(0.25f, 0.06f, 0.05f), on);
            }
        }

        // the seated guard's warning (under the power readout)
        void DrawFaultWarning(float w)
        {
            if (seatedBy != me || FaultCount() == 0) return;
            float y = 124;
            foreach (var j in jobs)
            {
                if (j.ty != JobType.Fault || j.Done) continue;
                bool blink = (int)(Time.time * 2.5f) % 2 == 0;
                GUI.Label(new Rect(w - 420, y, 400, 22), "⚠ FAULT · " + FaultName(j), Tint(small, blink ? new Color(1f, 0.35f, 0.3f) : new Color(0.75f, 0.2f, 0.18f)).Right());
                y += 20;
            }
            if (fusesNow > 0) GUI.Label(new Rect(w - 420, y, 400, 22), "Spare fuses: " + fusesNow + " (R at a fault's panel)", small.Right());
        }
    }
}
