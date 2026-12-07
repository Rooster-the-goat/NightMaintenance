using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // Controls (keyboard + mouse):
    //   WASD move · mouse look · SHIFT run (loud) · CTRL crouch (harder to spot) · F flashlight · V mask (Hum leaves masked guards alone)
    //   E use: guard chair, lockers / stalls, office doors, pick up / put down job items · HOLD E: mop, scrub, assemble
    //   G ping where you're looking · TAB map · ESC menu
    //   In the guard chair: Q west door · R east door · W window blind · T turn round to the window · C cameras (A / D switch)
    //   on cameras: L lure, F flick lights, X flash (drives junkers off), G ping room · SPACE stand up
    public partial class NMGame
    {
        [SerializeField] Camera cam;
        [SerializeField] Transform camTf, body;
        [SerializeField] CharacterController cc;
        [SerializeField] Light flashlight;
        [SerializeField] List<Transform> avatars = new List<Transform>();
        [SerializeField] List<Renderer> avatarBodies = new List<Renderer>();
        [SerializeField] List<Light> avatarFlash = new List<Light>();
        float vy, lookYaw, lookPitch, seatYaw, seatBase, seatBaseShown;
        [System.NonSerialized] public bool turnedRound;
        bool lastDoorL, lastDoorR, lastBlind;
        int camIndex, hideIndex = -1, seenSpawn = -1;
        Vector3 beforeHide;
        [System.NonSerialized] public bool menuOpen, mapOpen;
        [System.NonSerialized] public string prompt = "";

        void BuildPlayerRig()
        {
            foreach (var t in new[] { body, camTf }) if (t != null) Kill(t.gameObject);
            foreach (var a in avatars) if (a != null) Kill(a.gameObject);
            avatars.Clear(); avatarBodies.Clear(); avatarFlash.Clear();

            body = new GameObject("Me").transform;
            body.SetParent(transform, false);
            body.position = SpawnPoint(0);
            cc = body.gameObject.AddComponent<CharacterController>();
            cc.height = 1.7f; cc.radius = 0.3f; cc.center = new Vector3(0, 0.85f, 0); cc.stepOffset = 0.62f;   // high enough to step up onto the stage

            var camGo = new GameObject("Camera");
            camTf = camGo.transform;
            camTf.SetParent(transform, false);
            MenuCameraPose();
            cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f; cam.fieldOfView = 72f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            camGo.AddComponent<AudioListener>();
            camGo.tag = "MainCamera";
            flashlight = camGo.AddComponent<Light>();
            flashlight.type = LightType.Spot; flashlight.range = 20f; flashlight.spotAngle = 55f; flashlight.intensity = 3f;
            flashlight.color = new Color(1f, 0.95f, 0.85f); flashlight.enabled = false; flashlight.shadows = LightShadows.Soft;

            // one avatar per player slot (yours stays hidden)
            var group = new GameObject("Guards").transform;
            group.SetParent(transform, false);
            for (int i = 0; i < MAXP; i++)
            {
                var a = new GameObject("Guard " + (i + 1)).transform;
                a.SetParent(group, false);
                // the stand-in guard (only when NMCast has no guard .glb): a uniformed guard, the shirt in the player's colour
                var skin = new Color(0.95f, 0.8f, 0.65f); var navy = new Color(0.12f, 0.15f, 0.3f); var blk = new Color(0.05f, 0.05f, 0.06f); var gold = new Color(1f, 0.8f, 0.3f);
                var bodyR = Box(new Vector3(0, 1.28f, 0), new Vector3(0.54f, 0.42f, 0.36f), COLORS[i], false, a, PrimitiveType.Capsule).GetComponent<Renderer>();   // the shirt
                foreach (int sd in new[] { -1, 1 })
                {
                    Box(new Vector3(sd * 0.13f, 0.47f, 0), new Vector3(0.21f, 0.45f, 0.21f), navy, false, a, PrimitiveType.Capsule);                  // trouser legs
                    Box(new Vector3(sd * 0.13f, 0.06f, 0.04f), new Vector3(0.18f, 0.12f, 0.3f), blk, false, a);                                       // boots
                    Box(new Vector3(sd * 0.25f, 1.53f, 0), new Vector3(0.14f, 0.03f, 0.16f), navy, false, a);                                        // epaulettes
                    Box(new Vector3(sd * 0.34f, 1.35f, 0), new Vector3(0.15f, 0.2f, 0.15f), COLORS[i], false, a, PrimitiveType.Capsule);             // sleeves
                }
                Box(new Vector3(-0.36f, 1.0f, 0.02f), new Vector3(0.11f, 0.2f, 0.11f), skin, false, a, PrimitiveType.Capsule);                          // the left forearm, down
                Box(new Vector3(-0.36f, 0.8f, 0.03f), new Vector3(0.1f, 0.1f, 0.1f), blk, false, a, PrimitiveType.Sphere);                              // a gloved hand
                Box(new Vector3(0.34f, 1.15f, 0.18f), new Vector3(0.11f, 0.2f, 0.11f), skin, false, a, PrimitiveType.Capsule).transform.localRotation = Quaternion.Euler(75, 0, 0);   // the right one, holding the torch out
                Box(new Vector3(0.34f, 1.12f, 0.36f), new Vector3(0.1f, 0.1f, 0.1f), blk, false, a, PrimitiveType.Sphere);
                Box(new Vector3(0, 0.93f, 0), new Vector3(0.5f, 0.04f, 0.36f), blk, false, a, PrimitiveType.Cylinder);                                  // the duty belt
                Box(new Vector3(0, 0.93f, 0.18f), new Vector3(0.08f, 0.06f, 0.02f), new Color(0.75f, 0.75f, 0.78f), false, a);                         // its buckle
                Box(new Vector3(-0.22f, 0.9f, 0.08f), new Vector3(0.08f, 0.12f, 0.06f), blk, false, a);                                                 // a holstered radio
                Box(new Vector3(0.13f, 1.4f, 0.19f), new Vector3(0.07f, 0.08f, 0.02f), gold, false, a);                                                  // the badge
                Box(new Vector3(-0.14f, 1.46f, 0.15f), new Vector3(0.06f, 0.09f, 0.04f), blk, false, a);                                                 // shoulder mic
                Box(new Vector3(0, 1.58f, 0), new Vector3(0.14f, 0.06f, 0.14f), skin, false, a, PrimitiveType.Cylinder);                                // neck
                Box(new Vector3(0, 1.76f, 0), new Vector3(0.3f, 0.34f, 0.3f), skin, false, a, PrimitiveType.Sphere);                                   // head
                foreach (int sd in new[] { -1, 1 }) { Box(new Vector3(sd * 0.065f, 1.78f, 0.135f), new Vector3(0.035f, 0.035f, 0.02f), blk, false, a, PrimitiveType.Sphere); Box(new Vector3(sd * 0.155f, 1.76f, 0), new Vector3(0.04f, 0.07f, 0.05f), skin, false, a, PrimitiveType.Sphere); }   // eyes, ears
                Box(new Vector3(0, 1.88f, -0.01f), new Vector3(0.32f, 0.08f, 0.32f), navy, false, a, PrimitiveType.Cylinder);                          // the cap
                Box(new Vector3(0, 1.84f, 0.18f), new Vector3(0.26f, 0.02f, 0.14f), navy, false, a).transform.localRotation = Quaternion.Euler(10, 0, 0);   // its peak
                Box(new Vector3(0, 1.89f, 0.15f), new Vector3(0.06f, 0.05f, 0.02f), gold, false, a);                                                     // cap badge
                Box(new Vector3(0.34f, 1.12f, 0.46f), new Vector3(0.05f, 0.07f, 0.05f), DARK, false, a, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(90, 0, 0);   // the torch
                Box(new Vector3(0.34f, 1.12f, 0.54f), new Vector3(0.07f, 0.02f, 0.07f), new Color(1f, 0.95f, 0.75f), false, a, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(90, 0, 0);
                var fl = new GameObject("Flashlight");
                fl.transform.SetParent(a, false);
                fl.transform.localPosition = new Vector3(0.34f, 1.12f, 0.58f);
                var l = fl.AddComponent<Light>();
                l.type = LightType.Spot; l.range = 16f; l.spotAngle = 50f; l.intensity = 2.5f; l.enabled = false;
                a.position = SpawnPoint(i);
                a.gameObject.SetActive(false);
                avatars.Add(a); avatarBodies.Add(bodyR); avatarFlash.Add(l);
            }
        }

        void ShowMenuCamera()
        {
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            if (flashlight != null) flashlight.enabled = false;
            menuOpen = false; mapOpen = false;
            MenuCameraPose();
        }

        // the menu's view: across the dining room to the show stage
        void MenuCameraPose()
        {
            camTf.position = VR(-3.85f, 2.6f, -19.2f);   // the dining area, looking up at the party pit
            camTf.rotation = Quaternion.LookRotation(VR(-10.85f, 1.3f, -33f) - camTf.position);
        }

        void SpawnLocal()
        {
            var p = players[me];
            seenSpawn = p.spawnN;
            TeleportLocal(p.spawnPos == Vector3.zero ? SpawnPoint(me) : p.spawnPos);
            lookYaw = 0; lookPitch = 0; vy = 0;
            p.camsOpen = false; p.crouch = false; p.flashlight = false; p.mask = false; p.work = -1;
            menuOpen = false; mapOpen = false;
        }

        void TeleportLocal(Vector3 pos)
        {
            var p = players[me];
            hideIndex = -1; p.hidden = false;
            cc.enabled = false; body.position = pos; cc.enabled = true;
            p.pos = pos;
        }

        static bool Pressed(Key k) => Keyboard.current != null && Keyboard.current[k].wasPressedThisFrame;
        static bool Held(Key k) => Keyboard.current != null && Keyboard.current[k].isPressed;

        void LocalPlayerUpdate(float dt)
        {
            var p = players[me];
            prompt = "";
            DogLocalTimers(dt);
            if (p.spawnN != seenSpawn) { seenSpawn = p.spawnN; TeleportLocal(p.spawnPos); }
            if (p.ko <= 0 && !menuOpen && MinigameLocal(p, dt)) { mapOpen = false; return; }   // playing a station: it has the mouse and keys
            if (p.ko > 0 && (mg != null || p.mgUid >= 0)) CloseMinigame(true);
            if ((shopOpen || wardrobeOpen) && (phase != Phase.Day || p.ko > 0)) { shopOpen = false; wardrobeOpen = false; }
            if (shopOpen || wardrobeOpen)   // at the shop computer / in the wardrobe: the screen has the mouse (NMShop.cs)
            {
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true; mapOpen = false;
                p.run = false; p.noise = 0; p.work = -1;
                PlaceCamera(p, false);
                return;
            }
            if (Pressed(Key.Escape)) menuOpen = !menuOpen;
            if (phase == Phase.Day) VoteKeys(p);
            mapOpen = Held(Key.Tab) && !menuOpen;
            bool locked = !menuOpen && !devOpen && result == 0 && !(seatedBy == me && p.camsOpen) && !RushNeedsMouse;   // (the cameras' map needs the mouse)

            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;

            Vector2 md = Vector2.zero;
            if (locked && Mouse.current != null) md = Mouse.current.delta.ReadValue() * 0.12f;
            bool seated = seatedBy == me;
            TvAimLocal(p, seated);   // the office TV's desk buttons / full screen (NMTv.cs)
            p.work = -1; p.noise = 0; p.run = false;

            if (p.ko > 0)
            {
                if (hideIndex >= 0) LeaveHide(p);   // dragged out of the vent / locker
                p.camsOpen = false; p.flashlight = false;
                camTf.position = p.pos + Vector3.up * 0.3f;
                camTf.rotation = Quaternion.Euler(-20f, lookYaw, 70f);
                flashlight.enabled = false;
                return;
            }
            if (menuOpen) { PlaceCamera(p, seated); return; }
            if (phase == Phase.Night && rolePick) { PlaceCamera(p, seated); return; }   // on the role cards (NMRush.cs)

            if (seated)
            {
                if (hideIndex >= 0) LeaveHide(p);
                p.flashlight = false; p.mask = false;
                if (Pressed(Key.Q)) p.cDoorL++;
                if (Pressed(Key.R)) p.cDoorR++;
                if (Pressed(Key.W)) p.cBlind++;
                if (Pressed(Key.V)) p.cVentDoor++;   // the vent door (NMVents.cs)
                if (Pressed(Key.T) && !p.camsOpen) { turnedRound = !turnedRound; seatBase = turnedRound ? 180f : 0f; seatYaw = 0; }
                if (Pressed(Key.C)) { if (p.camsOpen) p.camsOpen = false; else TvFullScreen(p); }   // full screen on the TV's camera (works with the power out)
                if (Pressed(Key.B)) RushSend(p, A_BATT);   // plug in a battery (NMSupplies.cs)
                if (p.camsOpen)
                {
                    int total = TotalCams;   // the fixed cameras, then a body cam for each other guard
                    if (camIndex < 0 || camIndex >= total) camIndex = 0;
                    if (Pressed(Key.D) || Pressed(Key.RightArrow)) camIndex = (camIndex + 1) % total;
                    if (Pressed(Key.A) || Pressed(Key.LeftArrow)) camIndex = (camIndex + total - 1) % total;
                    for (int n = 0; n < 9 && n < total; n++) if (Pressed(Key.Digit1 + n)) camIndex = n;
                    if (Pressed(Key.L)) { p.cTool++; p.toolKind = 1; p.toolRoom = ViewRoom(camIndex); }
                    if (Pressed(Key.F)) { p.cTool++; p.toolKind = 2; p.toolRoom = ViewRoom(camIndex); }
                    if (Pressed(Key.G)) { p.cTool++; p.toolKind = 3; p.toolRoom = ViewRoom(camIndex); }
                    if (Pressed(Key.X)) { p.cTool++; p.toolKind = 4; p.toolRoom = ViewRoom(camIndex); }
                    TvFollowFullScreen(p);
                }
                else
                {
                    seatYaw = Mathf.Clamp(seatYaw + md.x, -120f, 120f);
                    lookPitch = Mathf.Clamp(lookPitch - md.y, -40f, 40f);
                }
                // a camera fault: look at its side monitor and press E to fix it right there on the screen, without getting up (NMFaults.cs)
                var camFix = p.camsOpen ? null : SeatedCamFault();
                if (camFix != null)
                {
                    prompt = "E · fix the cameras on this monitor   ·   SPACE · stand up";
                    if (Pressed(Key.E)) { RequestStation(p, camFix); PlaceCamera(p, true); return; }
                    if (Pressed(Key.Space)) { p.cStand++; p.camsOpen = false; turnedRound = false; seatBase = 0; }
                }
                else if (Pressed(Key.Space) || Pressed(Key.E)) { p.cStand++; p.camsOpen = false; turnedRound = false; seatBase = 0; }
                p.pos = chairPos;
                PlaceCamera(p, true);
                return;
            }
            p.camsOpen = false; turnedRound = false; seatBase = 0;

            if (hideIndex >= 0)
            {
                prompt = "Hiding · E to come out";
                lookYaw = Mathf.Clamp(lookYaw + md.x * 0.4f, -35f, 35f);
                if (Pressed(Key.E)) LeaveHide(p);
                PlaceCamera(p, false);
                return;
            }

            // walking about
            lookYaw += md.x;
            lookPitch = Mathf.Clamp(lookPitch - md.y, -80f, 80f);
            p.crouch = Held(Key.LeftCtrl);
            p.run = Held(Key.LeftShift) && !p.crouch;
            var input = new Vector3((Held(Key.D) ? 1 : 0) - (Held(Key.A) ? 1 : 0), 0, (Held(Key.W) ? 1 : 0) - (Held(Key.S) ? 1 : 0));
            if (input.sqrMagnitude > 1) input.Normalize();
            bool moving = input.sqrMagnitude > 0.01f;
            if (!moving) p.run = false;
            float speed = (p.crouch ? 1.3f : p.run ? 4.2f : 2.3f) * (Supplied(1) ? 1.1f : 1f) * CarrySlow();   // (hauling the broken animatronic: slow, NMRush.cs)   // the web version's speeds (energy drinks: +10%)
            var move = Quaternion.Euler(0, lookYaw, 0) * input * speed;
            vy = cc.isGrounded ? -1f : vy - 20f * dt;
            move.y = vy;
            cc.Move(move * dt);
            p.pos = body.position;
            p.yaw = lookYaw;
            p.noise = (!moving ? 0 : p.run ? 10f : p.crouch ? 0 : 3.2f) * NoiseMul;   // calm after petting the dog: quieter (NMDog.cs)
            if (Pressed(Key.F)) { p.flashlight = !p.flashlight; if (p.flashlight) p.mask = false; }
            if (Pressed(Key.V)) { p.mask = !p.mask; if (p.mask) p.flashlight = false; }
            if (Pressed(Key.G)) Ping(p);
            Interact(p);
            PlaceCamera(p, false);
        }

        Transform doorLBot, doorRBot;
        // the scene's door slab becomes the top half; a copy of it becomes the bottom half (made once, at runtime)
        void DoorHalves(Transform top, ref Transform bot, Vector3 at, bool closed, bool jammed, float k)
        {
            if (top == null) return;
            if (bot == null)
            {
                var sc = top.localScale; sc.y = 1.5f; top.localScale = sc;
                bot = Instantiate(top.gameObject, top.parent).transform;
                bot.name = top.name + " (bottom half)";
                var ts = top.childCount > 0 ? top.GetChild(0) : null; var bs = bot.childCount > 0 ? bot.GetChild(0) : null;   // the hazard stripe sits on the meeting edges
                if (ts != null) ts.localPosition = new Vector3(0, -0.47f, 0);
                if (bs != null) bs.localPosition = new Vector3(0, 0.47f, 0);
            }
            float topY = closed ? 2.25f : jammed ? 3.0f : 3.85f;
            float botY = closed ? 0.75f : jammed ? -0.05f : -0.85f;
            top.position = Vector3.Lerp(top.position, at + Vector3.up * topY, k);
            bot.position = Vector3.Lerp(bot.position, at + Vector3.up * botY, k);
        }

        void Ping(PlayerState p)
        {
            var at = Physics.Raycast(camTf.position, camTf.forward, out var hit, 40f) ? hit.point : camTf.position + camTf.forward * 10f;
            p.pingPos = at; p.cPing++;
        }

        // what can I use here? (closest thing wins)
        void Interact(PlayerState p)
        {
            var pos = p.pos;
            if (SupplyInteract(p)) return;    // the supply racks, ENTER in the free roam (NMSupplies.cs)
            if (phase == Phase.Night && prepOn) return;   // the free roam: just restocking
            if (ShopInteract(p)) return;   // the shop computer and the time clock (Day Shift, NMShop.cs)
            if (DogInteract(p)) return;    // pet the office dog (NMDog.cs)
            if (VentInteract(p)) return;   // seal the office vent (NMVents.cs)
            if (seatedBy < 0 && (chairPos - pos).magnitude < 1.6f && !MayRole(me, R_SECURITY)) { prompt = "The guard chair is SECURITY's"; return; }   // (NMRush.cs)
            if (seatedBy < 0 && (chairPos - pos).magnitude < 1.6f)
            {
                prompt = "E · sit in the guard chair";
                if (Pressed(Key.E)) { p.cSeat++; seatYaw = 0; lookPitch = 0; seatBase = seatBaseShown = 0; turnedRound = false; }
                return;
            }
            for (int i = 0; i < hides.Count; i++)
            {
                var hp = hides[i].at; if (new Vector2(hp.x - pos.x, hp.z - pos.z).magnitude > 1.3f) continue;
                prompt = "E · hide " + (hides[i].kind == "curtain" ? "behind the curtain" : "in the " + hides[i].kind);
                if (Pressed(Key.E)) EnterHide(p, i);
                return;
            }
            if (InOffice(pos) && (WindowPos - pos).magnitude < 1.8f)
            {
                prompt = "E · " + (blind ? "raise" : "lower") + " the window blind";
                if (Pressed(Key.E)) p.cBlind++;
                return;
            }
            float dl = (OfficeDoorPos(true) - pos).magnitude, dr = (OfficeDoorPos(false) - pos).magnitude;
            if (dl < 2.2f || dr < 2.2f)
            {
                bool left = dl < dr;
                prompt = "E · " + ((left ? doorL : doorR) ? "open" : "close") + " the " + (left ? "west" : "east") + " door";
                if (Pressed(Key.E)) { if (left) p.cDoorL++; else p.cDoorR++; }
                return;
            }
            int best = -1; float bd = 99f; bool carrying = CarriedBy(me) >= 0; Job notMine = null;
            for (int ji = 0; ji < jobs.Count; ji++)
            {
                var j = jobs[ji]; var s = j.Cur;
                if (s == null || j.ty == JobType.Serve) continue;
                float d = (s.at - pos).magnitude;
                if (d > s.r || d >= bd) continue;
                if (!MayJob(me, j)) { notMine = j; continue; }   // another role's job (NMRush.cs)
                bool ok = s.k == StepKind.Hold || s.k == StepKind.Wait || (s.k == StepKind.Station && !carrying) || (s.k == StepKind.Pick && j.cb < 0 && !carrying) || (s.k == StepKind.Drop && j.cb == me);
                if (ok) { best = ji; bd = d; }
            }
            if (best < 0 && notMine != null && !carrying) { prompt = JobName(notMine.ty) + ": that's " + ROLE_NAMES[JobRole(notMine)] + "'s job"; return; }
            if (best < 0) { if (carrying) prompt = "Carrying the " + jobs[CarriedBy(me)].S[jobs[CarriedBy(me)].si - 1].item + " to " + jobs[CarriedBy(me)].Cur.to; return; }
            var jb = jobs[best]; var st = jb.Cur;
            switch (st.k)
            {
                case StepKind.Hold:
                    prompt = "Hold E · " + st.lab + "  " + Mathf.RoundToInt(jb.hp * 100) + "%";
                    if (Held(Key.E)) p.work = best;
                    break;
                case StepKind.Wait: prompt = "Baking... " + Mathf.CeilToInt(jb.wt) + "s"; break;
                case StepKind.Station:
                    if (jb.lockBy >= 0 && jb.lockBy != me) { prompt = "In use by " + players[jb.lockBy].name; break; }
                    if (!SupplyOk(jb)) { prompt = SupplyMsg(jb); break; }   // (NMSupplies.cs)
                    prompt = "E · " + (jb.ty == JobType.Fault ? "fix: " + FaultName(jb) : Minigame.Name(st.game)) + (jb.hp > 0.01f ? "  (" + Mathf.RoundToInt(jb.hp * 100) + "% done)" : "");
                    if (FuseKey(p, best)) prompt += "   ·   R · spare fuse (" + fusesNow + " left)";   // NMFaults.cs
                    if (Pressed(Key.E)) RequestStation(p, jb);
                    break;
                case StepKind.Pick:
                    if (!SupplyOk(jb)) { prompt = SupplyMsg(jb); break; }   // (NMSupplies.cs)
                    prompt = "E · pick up the " + st.item;
                    if (Pressed(Key.E)) { p.cAct++; p.actJob = best; p.actStep = jb.si; }
                    break;
                case StepKind.Drop:
                    prompt = "E · put the " + jb.S[jb.si - 1].item + " in " + st.to;
                    if (Pressed(Key.E)) { p.cAct++; p.actJob = best; p.actStep = jb.si; }
                    break;
            }
        }

        void EnterHide(PlayerState p, int i)
        {
            hideIndex = i; beforeHide = body.position;
            p.hidden = true; p.flashlight = false;
            cc.enabled = false;
            p.pos = hides[i].at;
            lookYaw = 0; lookPitch = 0;
        }

        void LeaveHide(PlayerState p)
        {
            hideIndex = -1; p.hidden = false;
            body.position = beforeHide; cc.enabled = true;
            p.pos = beforeHide;
        }

        const float CAM_PAN_DEG = 22f, CAM_PAN_PERIOD = 32f;   // (a slow sweep)
        const float CAM_FOV = 88f, CAM_FOV_MIN = 28f;          // scroll wheel zoom: from the wide lens down to this
        float camFov = CAM_FOV; int camFovFor = -1;   // how far each camera pans either way (degrees), and how long a sweep takes (s)

        void PlaceCamera(PlayerState p, bool seated)
        {
            if (seated && p.camsOpen)
            {
                ViewPose(camIndex, out var from, out var rot);
                if (BodyCamSlot(camIndex) < 0)   // the fixed cameras slowly pan left and right (a little out of step with each other)
                    rot = Quaternion.AngleAxis(Mathf.Sin(Time.time * (2 * Mathf.PI / CAM_PAN_PERIOD) + camIndex * 1.7f) * CAM_PAN_DEG, Vector3.up) * rot;
                camTf.position = from; camTf.rotation = rot;
                if (camFovFor != camIndex) { camFovFor = camIndex; camFov = CAM_FOV; }   // each new camera starts zoomed out
                float sc = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0;
                if (Mathf.Abs(sc) > 0.01f) camFov = Mathf.Clamp(camFov - Mathf.Sign(sc) * 6f, CAM_FOV_MIN, CAM_FOV);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, camFov, 1 - Mathf.Exp(-12f * Time.deltaTime));
                flashlight.enabled = false;
                return;
            }
            cam.fieldOfView = 72f;
            if (!seated) tvFocus = tvFocusTo = 0;
            if (seated)
            {
                seatBaseShown = Mathf.MoveTowardsAngle(seatBaseShown, seatBase, Time.deltaTime * 540f);   // a quick swivel
                camTf.position = chairPos + Vector3.up * (1.3f + (myLook.HeightMul - 1f) * 0.9f);
                camTf.rotation = Quaternion.Euler(lookPitch, seatBaseShown + seatYaw, 0);
                TvFocusPose();   // scroll up to lean in on the TV, scroll down to sit back (NMTv.cs)
            }
            else if (hideIndex >= 0)
            {
                var H = hides[hideIndex];
                camTf.position = H.eye;
                camTf.rotation = Quaternion.LookRotation(H.look - H.eye) * Quaternion.Euler(0, Mathf.Clamp(lookYaw, -35f, 35f), 0);
            }
            else
            {
                camTf.position = body.position + Vector3.up * (p.crouch ? 0.95f : 1.6f) * myLook.HeightMul;   // taller guards see from higher up
                camTf.rotation = Quaternion.Euler(lookPitch, lookYaw, 0);
            }
            flashlight.enabled = p.flashlight && hideIndex < 0;
        }

        // ---- everything you see, every frame ----
        void UpdateVisuals(float dt)
        {
            TvUpdate(dt);
            RushVisuals(dt);   // the kitchen stations and the peekers (NMRush.cs)
            SupplyVisuals();   // the supply racks (NMSupplies.cs)
            FaultVisuals();
            if (flashlight != null) { flashlight.range = 20f * (1f + 0.25f * upLv[3]); flashlight.spotAngle = 55f + 6f * upLv[3]; }   // Brighter flashlight (NMShop.cs)
            TaskToolVisuals(dt);
            bool isDay = phase == Phase.Day;
            if (phase != Phase.Night && !isDay) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            float k = 1f - Mathf.Exp(-12f * dt);
            bool inNight = phase == Phase.Night || phase == Phase.End;
            bool working = inNight || isDay;   // jobs and the other guards are shown on both shifts
            var amb = isDay ? new Color(0.42f, 0.40f, 0.36f) : new Color(0.05f, 0.05f, 0.065f);
            RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, amb, Mathf.Min(1f, dt * 2f));
            RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, isDay ? 0.006f : 0.035f, Mathf.Min(1f, dt * 2f));


            BandClock(dt, inNight, isDay);   // one beat for the whole band, synced to the host's clock (NMBand.cs)
            foreach (var b in bots)
            {
                BotSounds(b, inNight);
                if (isHost) { b.shownPos = b.pos; b.shownYaw = Mathf.LerpAngle(b.shownYaw, b.yaw, Mathf.Min(1f, dt * 8f)); }   // turn smoothly, not in snaps
                else { b.shownPos = (b.shownPos - b.pos).sqrMagnitude > 25f ? b.pos : Vector3.Lerp(b.shownPos, b.pos, k); b.shownYaw = Mathf.LerpAngle(b.shownYaw, b.yaw, k); }
                if (!inNight) { b.shownPos = homes[b.def.id].p; b.shownYaw = homes[b.def.id].yaw; b.mv = 0; }
                // no hopping: heavy animatronics stay on the floor (the old bob also fed back into the floor smoothing,
                // which made them bounce). Only stepping up onto the stage / platform is eased.
                b.mvS = Mathf.Lerp(b.mvS, b.mv, Mathf.Min(1f, dt * 6f));
                var fy = Mathf.MoveTowards(b.tf.position.y, FloorY(b.shownPos), dt * 1.5f);
                b.tf.position = new Vector3(b.shownPos.x, fy, b.shownPos.z);
                b.tf.rotation = Quaternion.Euler(0, b.shownYaw, 0);
                bool chasing = inNight && b.st == "chase";
                AnimateBot(b, chasing);
                var eye = chasing ? new Color(1f, 0.1f, 0.1f) : (inNight && b.Active) ? new Color(0.95f, 0.95f, 1f) : new Color(0.15f, 0.15f, 0.15f);
                foreach (var e in b.eyes) if (e != null) e.sharedMaterial = Mat(eye, true);
            }

            // the doors close from the top and the bottom at once, meeting in the middle (open: into the ceiling and the floor)
            DoorHalves(doorLTf, ref doorLBot, OfficeDoorPos(true), doorL, DoorJammed(true), k);   // jammed: stuck part-way (NMFaults.cs)
            DoorHalves(doorRTf, ref doorRBot, OfficeDoorPos(false), doorR, DoorJammed(false), k);

            if (working) UpdateJobVisuals(); else ClearJobVisuals();
            UpdateThreatVisuals(dt, k, inNight);
            if (cast != null && inNight)
            {
                if (doorL != lastDoorL) OneShotAt(OfficeDoorPos(true) + Vector3.up * 1.5f, cast.doorMove);
                if (doorR != lastDoorR) OneShotAt(OfficeDoorPos(false) + Vector3.up * 1.5f, cast.doorMove);
                if (blind != lastBlind) OneShotAt(WindowPos + Vector3.up * 1.6f, cast.blindMove);
            }
            lastDoorL = doorL; lastDoorR = doorR; lastBlind = blind;


            if (officeLight != null) officeLight.enabled = power > 0 || !inNight;
            for (int i = 0; i < roomLights.Count; i++)
            {
                var l = roomLights[i];
                if (l == null) continue;
                if (isDay) { l.enabled = true; continue; }   // the lights are steady by day
                if (inNight && power <= 0) { l.enabled = false; continue; }   // the power's out: every light's dead
                if (inNight && i < roomLightRoom.Count && RoomDark(roomLightRoom[i])) { l.enabled = false; continue; }   // a lights fault (NMFaults.cs)
                bool flick = (flickRoom >= 0 && i < roomLightRoom.Count && roomLightRoom[i] == flickRoom) || (inNight && i < roomLightRoom.Count && RoomFlicker(roomLightRoom[i]));   // (a flicker fault too)
                bool unsteady = i < roomLightFlicker.Count && roomLightFlicker[i];
                if (flick) l.enabled = Random.value < 0.5f;
                else if (Random.value < dt * (unsteady ? 0.9f : 0.05f)) l.enabled = !l.enabled || Random.value < 0.85f;
                else if (!l.enabled && Random.value < dt * 2f) l.enabled = true;
            }

            PoseSelf(working, dt);
            FirstPersonHands(working, dt);
            FixWorldText(dt);
            DogVisuals(dt);   // the office dog (NMDog.cs)
            VentVisuals(dt);  // the vent door, the seal, the crawlers (NMVents.cs)   // 3D labels stop showing through walls (NMText3D.cs)   // your own view's floating hands (NMFirstPerson.cs)   // your own guard model (NMShop.cs)
            // the other guards
            for (int i = 0; i < avatars.Count && i < MAXP; i++)
            {
                var a = avatars[i];
                if (a == null) continue;
                var o = players[i];
                bool show = working && i != me && o.active && !o.hidden;

                a.gameObject.SetActive(show);
                if (!show) continue;
                var target = seatedBy == i ? chairPos : o.pos;
                a.position = (a.position - target).sqrMagnitude > 9f ? target : Vector3.Lerp(a.position, target, k);
                a.rotation = o.ko > 0 ? Quaternion.Euler(-90f, o.yaw, 0) : Quaternion.Euler(0, o.yaw, 0);
                a.localScale = new Vector3(1, o.crouch ? 0.65f : 1f, 1);
                if (PoseGuard(i, a, o, dt)) a.localScale = Vector3.one;   // the studio's guard model, posed (NMShop.cs / NMGuard.cs)
                if (i < avatarBodies.Count && avatarBodies[i] != null) avatarBodies[i].sharedMaterial = Mat(COLORS[o.color % COLORS.Length]);
                if (i < avatarFlash.Count && avatarFlash[i] != null) avatarFlash[i].enabled = o.flashlight && o.ko <= 0;
            }
        }
    }
}
