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
    // A fault is a Job (JobType.Fault, pa = { kind, hall }), so it's synced, locked and played like any station,
    // but it isn't on the checklist. Not often: about one a night at first, a few by night 6, at most one or two at once.
    // The seated guard gets the desk's warning lamp; everyone sees faults on the map (red). Spare fuses (a supply)
    // fix one on the spot (R at the panel). Sturdy wiring (an upgrade) makes them rarer.
    public partial class NMGame
    {
        public const int F_DOOR_L = 0, F_DOOR_R = 1, F_CAMS_W = 2, F_CAMS_E = 3, F_FAN = 4, F_LIGHTS = 5;
        static readonly string[] FAULT_NAMES = { "West door jammed", "East door jammed", "West cameras down", "East cameras down", "Office fan stopped", "Lights out" };

        // where each fault is fixed: [kind] for 0..4, and one fuse box per hall for the lights
        [System.NonSerialized] public Spot[] faultSpots = new Spot[5];
        [System.NonSerialized] public readonly System.Collections.Generic.List<Spot> hallFuse = new System.Collections.Generic.List<Spot>();
        readonly System.Collections.Generic.List<int> hallFuseRoom = new System.Collections.Generic.List<int>();
        float faultT;

        // (from ParseJobSpots) the panels. Spot.d is the panel (the task's box is built there), Spot.s where you stand.
        void ParseFaultSpots()
        {
            Spot W(Vector3 d, Vector3 s) => new Spot { d = d, s = s };
            // old-coordinate rooms (the office and its passages never moved): V
            faultSpots[F_DOOR_L] = W(V(-5.0f, 1.0f, -1.17f), V(-5.0f, -0.3f));   // the west passage's north wall
            faultSpots[F_DOOR_R] = W(V(5.0f, 1.0f, -1.17f), V(5.0f, -0.3f));
            faultSpots[F_CAMS_W] = W(V(-0.9f, 1.05f, 0.12f), V(-0.9f, 1.05f));    // ON the left side monitor's screen (the task is the screen)
            faultSpots[F_CAMS_E] = W(V(0.9f, 1.05f, 0.12f), V(0.9f, 1.05f));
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

        Spot FaultSpot(int kind, int hall) => kind == F_LIGHTS ? hallFuse[Mathf.Clamp(hall, 0, hallFuse.Count - 1)] : faultSpots[Mathf.Clamp(kind, 0, 4)];
        public string FaultName(Job j) => j.pa[0] == F_LIGHTS ? "Lights out · " + RoomName(hallFuseRoom[Mathf.Clamp(j.pa[1], 0, hallFuseRoom.Count - 1)]) : FAULT_NAMES[Mathf.Clamp(j.pa[0], 0, 4)];
        string RoomName(int r) => r >= 0 && r < rooms.Count ? rooms[r].name : "a hall";

        public bool FaultOn(int kind, int hall = -1)
        {
            foreach (var j in jobs) if (j.ty == JobType.Fault && !j.Done && j.pa[0] == kind && (hall < 0 || j.pa[1] == hall)) return true;
            return false;
        }
        public int FaultCount() { int n = 0; foreach (var j in jobs) if (j.ty == JobType.Fault && !j.Done) n++; return n; }
        public bool CamDown(int c) => c >= 0 && c < CamCount && FaultOn(cams[c].eye.x < 0 ? F_CAMS_W : F_CAMS_E);
        public bool RoomDark(int room)
        {
            foreach (var j in jobs) if (j.ty == JobType.Fault && !j.Done && j.pa[0] == F_LIGHTS && j.pa[1] < hallFuseRoom.Count && hallFuseRoom[j.pa[1]] == room) return true;
            return false;
        }
        public float FaultDrainMul => FaultOn(F_FAN) ? 1.2f : 1f;

        // ---- host: when the next one breaks ----
        void FaultsNightStart() { faultT = FaultFirst; /* (the map editor's settings, NMMapEdits.cs) */ fusesNow = (byte)Mathf.Max(fusesNow, Supplied(3) ? 2 : 0); }   // (fuses from the cabinet carry over, NMSupplies.cs)

        void FaultsStep(float dt)
        {
            faultT -= dt;
            if (faultT > 0) return;
            float k = (night - 1) / 5f;
            faultT = FaultGap(k) * (1f + 0.25f * upLv[5]) * Random.Range(0.8f, 1.2f);   // ~1 a night on night 1, 3-4 by night 6 (the map editor can change it)
            if (FaultCount() >= FaultMax) return;
            for (int tries = 0; tries < 10; tries++)
            {
                int kind = Random.Range(0, 6), hall = kind == F_LIGHTS ? Random.Range(0, hallFuse.Count) : 0;
                if (!FaultAllowed(kind) || (kind == F_LIGHTS && hallFuse.Count == 0)) continue;   // switched off in the map editor
                if (FaultOn(kind, kind == F_LIGHTS ? hall : -1)) continue;
                if (TaskNear(FaultSpot(kind, hall))) continue;   // never on top of another task's station
                var j = MakeJob(JobType.Fault, new[] { kind, hall });
                jobs.Add(j);
                Announce("FAULT · " + FaultName(j) + " · fix it at its panel");
                return;
            }
        }

        // ---- host: the effects that are the host's to apply (every night step) ----
        void FaultEffects()
        {
            if (FaultOn(F_DOOR_L)) doorL = false;   // jammed open
            if (FaultOn(F_DOOR_R)) doorR = false;
        }

        // ---- host: a spare fuse swapped in (R at a fault's panel) ----
        void HostFuse(int slot, int ji)
        {
            if (fusesNow == 0 || ji < 0 || ji >= jobs.Count) return;
            var j = jobs[ji]; var p = players[slot];
            if (j.ty != JobType.Fault || j.Done || (j.lockBy >= 0 && j.lockBy != slot)) return;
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
            Announce("Fixed · " + FaultName(j));
            return true;
        }

        // ---- this guard: R at a fault's panel ----
        bool FuseKey(PlayerState p, int ji)
        {
            if (fusesNow == 0 || ji < 0 || ji >= jobs.Count || jobs[ji].ty != JobType.Fault) return false;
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
                if (j.Done || j.ty != JobType.Fault || (j.pa[0] != F_CAMS_W && j.pa[0] != F_CAMS_E)) continue;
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

        // the fixed fuse boxes step aside while their fault's repair panel is out (so the two never sit inside each other)
        readonly System.Collections.Generic.List<(Transform box, Transform sticker, int kind, int hall)> fuseBoxes = new System.Collections.Generic.List<(Transform, Transform, int, int)>();
        bool fuseBoxesTried;
        void FindFuseBoxes()
        {
            fuseBoxesTried = true; fuseBoxes.Clear();
            Transform grp = null;
            foreach (var t in levelRoot.GetComponentsInChildren<Transform>(true)) if (t.name == "Fault panels") { grp = t; break; }
            if (grp == null) return;
            foreach (Transform b in grp)
            {
                int kind = -1, hall = 0;
                if (b.name == "Fuse box (west door)") kind = F_DOOR_L;
                else if (b.name == "Fuse box (east door)") kind = F_DOOR_R;
                else if (b.name == "Fan control box") kind = F_FAN;
                else if (b.name.StartsWith("Fuse box (hall lights ")) { kind = F_LIGHTS; int.TryParse(b.name.Substring(22).TrimEnd(')'), out hall); hall -= 1; }
                if (kind < 0) continue;
                Transform sticker = null;   // the hazard sticker is the small box just above it
                foreach (Transform o in grp) if (o != b && o.name != b.name && !o.name.StartsWith("Fuse") && !o.name.StartsWith("Fan") && (o.position - (b.position + Vector3.up * 0.18f)).magnitude < 0.12f) { sticker = o; break; }
                fuseBoxes.Add((b, sticker, kind, hall));
            }
        }

        void FaultVisuals()
        {
            if (!fuseBoxesTried && levelRoot != null) FindFuseBoxes();
            foreach (var fb in fuseBoxes)
            {
                bool broken = phase == Phase.Night && FaultOn(fb.kind, fb.kind == F_LIGHTS ? fb.hall : -1);
                if (fb.box != null && fb.box.gameObject.activeSelf == broken) fb.box.gameObject.SetActive(!broken);
                if (fb.sticker != null && fb.sticker.gameObject.activeSelf == broken) fb.sticker.gameObject.SetActive(!broken);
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
