using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // MinigameStation: one system for the Day Shift and the Night Shift.
    //  - A job's Station step (NMJobs) is a place in the building with a minigame (Minigames/*.cs).
    //  - Press E there: you ask the host for the station (PlayerState.mgUid). The host gives it to one guard at a time
    //    (Job.lockBy) and sends that in its 15 Hz state, so two guards can't play the same station.
    //  - You play it on your own screen. ESC or right-click quick-exits; your progress on that station is kept (on your
    //    computer) until you come back to it. The host gets each mistake and the final score through the input message.
    //  - Night: finishing ticks the step off the checklist. Each mistake is a noise that pulls nearby animatronics in,
    //    and you're out in the open while you play: they can catch you. A warning pulses when one is close.
    //  - Day: finishing pays the team wallet (money, tickets, stars). See NMDay.cs.
    //  - Body cams: from the guard chair's cameras you can flick to any other guard's body cam, and if they're at a
    //    station you see their minigame's progress live.
    public partial class NMGame
    {
        public const float MISTAKE_NOISE = 9f;   // how far a mistake carries at night (running is 10 m)
        public const float DANGER_RANGE = 9f;    // the "something is close" warning while playing

        Minigame mg; int mgOpenUid = -1; float mgWait;
        readonly Dictionary<int, Minigame> mgCache = new Dictionary<int, Minigame>();
        public bool InMinigame => mg != null;

        // ---------------- 3D tasks (Minigame3D): built at the station on every computer ----------------
        readonly Dictionary<int, Minigame3D> tasks3d = new Dictionary<int, Minigame3D>();
        Font taskFont;
        public NMCast TaskCast => cast;
        public Vector3 LocalPlayerPos => players[me].pos;
        public Material TaskMat(Color c, bool glow = false) => Mat(c, glow);
        public Font TaskFont => taskFont != null ? taskFont : (taskFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
        static bool Is3D(MgKind k) => true;   // every task is hands-on 3D now (the 2D drawing path is kept for future ones)

        Minigame3D Task3D(Job j)
        {
            var s = j.Cur;
            int key = j.uid * 64 + j.si;
            if (tasks3d.TryGetValue(key, out var m) && m.root != null) return m;
            m = (Minigame3D)Minigame.Create(s.game);
            if (m is MgPizza pz && j.ty == JobType.Cook) pz.spec = j.pa;   // the kitchen's ticket (NMRush.cs)
            m.Init(s.game, j.uid * 7919 + j.si, !j.day, (night - 1) / 5f);
            m.onFloor = s.rot == Quaternion.identity;
            if (j.ty == JobType.Fault && s.game == MgKind.Wiring) m.pushOut = 0.1f;   // fault panels hang on a wall: clear of it (and of where the fuse box was)
            if (jobRoot == null) jobRoot = Group("Jobs (runtime)", Vector3.zero, transform);
            var floorAt = s.at; floorAt.y = FloorY(s.at);
            m.Build(this, jobRoot, s.hasIp ? s.ip : s.at + Vector3.up * 0.9f, floorAt);
            m.FollowProgress(j.hp);
            tasks3d[key] = m;
            return m;
        }

        // the job's visual while its current step is a 3D task (called from UpdateJobVisuals)
        void Station3DVisual(Job j)
        {
            var m = Task3D(j);
            if (j.vis != m.root) { if (j.vis != null) Kill(j.vis); j.vis = m.root; j.visKey = "3d"; }
            if (mg != m) { m.FollowProgress(j.hp); m.SetLocal(false, 0); }
            m.Animate(Time.deltaTime);
        }

        void PruneTasks3D()
        {
            var dead = new List<int>();
            foreach (var kv in tasks3d) if (kv.Value.root == null) dead.Add(kv.Key);
            foreach (var k in dead) tasks3d.Remove(k);
        }

        void DropMg()
        {
            EndTaskLook();
            if (mg is Minigame3D m3) m3.SetLocal(false, 0);
            mg = null; mgOpenUid = -1;
        }

        // ---------------- host ----------------
        void StationsHost()
        {
            foreach (var j in jobs)
            {
                if (j.lockBy < 0) continue;
                var p = players[j.lockBy];
                var s = j.Cur;
                if (!p.active || p.ko > 0 || p.mgUid != j.uid || s == null || s.k != StepKind.Station) j.lockBy = -1;
                else j.hp = p.mgProg / 255f;
            }
            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i];
                if (!p.active || p.ko > 0 || p.mgUid < 0) continue;
                bool holds = false; foreach (var q in jobs) if (q.lockBy == i) holds = true;
                if (holds) continue;
                var j = JobByUid(p.mgUid);
                if (j == null || j.lockBy >= 0 || j.Cur == null || j.Cur.k != StepKind.Station) continue;
                if (!MayJob(i, j)) continue;   // another role's job (NMRush.cs)
                if (!SupplyOk(j)) continue;    // out of mop water / wire spools (NMSupplies.cs)
                if ((j.Cur.at - p.pos).magnitude > j.Cur.r + 1.2f) continue;
                j.lockBy = i;
            }
        }

        void StationMistake(int slot)
        {
            if (phase == Phase.Day) { stars = Mathf.Clamp(stars - 0.03f, 0, 5); return; }
            if (RobotJolt(slot)) return;   // rewiring the broken animatronic: a slip can wake it (NMRush.cs)
            MistakeAlertsHunter(slot);   // only the task's own animatronic cares (NMTaskTools.cs)
        }

        void HostStationDone(int slot, int uid, int score)
        {
            var j = JobByUid(uid);
            if (j == null || j.lockBy != slot || j.Cur == null || j.Cur.k != StepKind.Station) return;
            j.lockBy = -1; j.hp = 0;
            dayActor = slot;
            SupplyUse(j);   // a bucket of mop water / a wire spool / the order's dough, cup and side (NMSupplies.cs)
            if (j.ty == JobType.Cook) { dayActor = -1; CookDone(j, slot, score); return; }      // the kitchen (NMRush.cs)
            if (j.ty == JobType.Dishes) { dayActor = -1; DishesDone(j, slot); return; }
            if (j.day) { DayReward(j, score); jobs.Remove(j); return; }
            j.si++; JobAdvance(j, jobs.IndexOf(j));
        }

        // ---------------- this guard ----------------
        // true while a minigame (or waiting for one) has the controls
        bool MinigameLocal(PlayerState p, float dt)
        {
            p.grip = 0;   // set again below while your hands are on a hands-on task
            if (cam != null) cam.nearClipPlane = 0.05f;
            if (p.mgUid < 0) { if (mg != null) CloseMinigame(true); return false; }
            var j = JobByUid(p.mgUid);
            if (p.ko > 0 || j == null || j.Cur == null || j.Cur.k != StepKind.Station) { CloseMinigame(true); return false; }
            if (!taskLook) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            bool quit = Pressed(Key.Escape) || (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame);
            if (mg == null)
            {
                prompt = "Waiting for the station...";
                if (quit) { p.mgUid = -1; return true; }
                if (j.lockBy == me) OpenMinigame(j);
                else if (j.lockBy >= 0) { ShowToast(players[j.lockBy].name + " is already using it"); p.mgUid = -1; }
                else if ((mgWait -= dt) <= 0) { ShowToast("Couldn't get the station"); p.mgUid = -1; }
                return true;
            }
            if (j.lockBy >= 0 && j.lockBy != me) { CloseMinigame(true); return false; }   // the host gave it to someone else
            if (TaskLookLocal(p, j, dt)) return true;   // F: look up from the task and use its tool (NMTaskTools.cs)
            if (quit) { CloseMinigame(true); return true; }

            var inp = ReadMgInput();
            mg.Tick(dt, inp);
            var m3 = mg as Minigame3D;
            p.mgKind = (byte)mg.kind; p.mgProg = (byte)Mathf.RoundToInt(Mathf.Clamp01(mg.Progress) * 255); p.mgStatus = Trim(mg.status, 60);
            p.noise = 0; p.run = false; p.crouch = false;
            if (mg.done && mg.t - mg.doneT > 0.8f)
            {
                p.mgDoneUid = mgOpenUid; p.mgScore = (byte)mg.score; p.cMgDone++;
                mgCache.Remove(mgOpenUid);
                DropMg(); p.mgUid = -1; p.mgProg = 0; p.mgStatus = "";
                return true;
            }
            if (m3 != null)
            {
                // hands-on: the camera moves in close to the panel; the mouse wheel leans you in and out
                m3.MarkLocal(); m3.SetLocal(true, inp.wheel);
                var eye3 = m3.EyePos;
                float k3 = Mathf.Min(1, dt * 8);
                camTf.position = Vector3.Lerp(camTf.position, eye3, k3);
                camTf.rotation = Quaternion.Slerp(camTf.rotation, Quaternion.LookRotation(m3.Focus - eye3), k3);
                m3.PoseHand(inp.hitPos, inp.down, m3.WantsTool, camTf.position);
                // your guard's body stands under your eyes, facing the way you look (behind the camera if it's low, so the chest
                // never fills the view); the arms reach out to the hands (NMGuard leans in or steps closer if it's far)
                var fw = m3.Focus - camTf.position; fw.y = 0; fw = fw.sqrMagnitude > 1e-4f ? fw.normalized : Vector3.forward;
                var camH = new Vector3(camTf.position.x, p.pos.y, camTf.position.z);
                p.grip = (byte)(1 | (m3.gripTwo ? 2 : 0) | (inp.down ? 4 : 0) | (m3.gripTool ? 8 : 0));
                p.gripR = m3.gripR; p.gripL = m3.gripL; p.gripAim = m3.gripAim;
                p.gripBody = camH - fw * (camTf.position.y - p.pos.y > 1.75f ? 0.12f : 0.3f); p.gripYaw = Mathf.Atan2(fw.x, fw.z) * Mathf.Rad2Deg;
                flashlight.enabled = false;
                return true;
            }
            // look at the station while you work
            var at = j.Cur.hasIp ? j.Cur.ip : j.Cur.at + Vector3.up * 0.4f;
            var eye = body.position + Vector3.up * 1.55f;
            camTf.position = eye; camTf.rotation = Quaternion.Slerp(camTf.rotation, Quaternion.LookRotation(at - eye), Mathf.Min(1, dt * 6));
            flashlight.enabled = false;
            return true;
        }

        void RequestStation(PlayerState p, Job j)
        {
            p.mgUid = j.uid; mgWait = 2.5f;
        }

        void OpenMinigame(Job j)
        {
            if (Is3D(j.Cur.game))
            {
                var m = Task3D(j);
                if (m.CanTurn) m.FaceTowards(players[me].pos);
                m.onMistake = why => { players[me].cMistake++; ShowToast(why); };
                mg = m; mgOpenUid = j.uid;
                return;
            }
            if (!mgCache.TryGetValue(j.uid, out mg))
            {
                var s = j.Cur;
                mg = Minigame.Create(s.game);
                mg.Init(s.game, j.uid * 7919 + j.si, !j.day, (night - 1) / 5f);
                mgCache[j.uid] = mg;
            }
            mg.onMistake = why => { players[me].cMistake++; ShowToast(why); };
            mgOpenUid = j.uid;
        }

        // keep = leave its progress for later (quick exit); otherwise forget it
        void CloseMinigame(bool keep)
        {
            if (mg != null && !keep) mgCache.Remove(mgOpenUid);
            DropMg();
            var p = players[me];
            p.mgUid = -1; p.mgProg = 0; p.mgStatus = "";
        }

        static string Trim(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s.Substring(0, n);

        Rect MgRect()
        {
            float w = Screen.width * 0.86f, h = w * Minigame.H / Minigame.W;
            if (h > Screen.height * 0.78f) { h = Screen.height * 0.78f; w = h * Minigame.W / Minigame.H; }
            return new Rect((Screen.width - w) / 2, (Screen.height - h) / 2 + 18, w, h);
        }

        MgInput ReadMgInput()
        {
            var i = new MgInput();
            var m = Mouse.current;
            if (m != null)
            {
                var sp = m.position.ReadValue();
                i.p = new MgGfx(MgRect()).ToVirtual(new Vector2(sp.x, Screen.height - sp.y));
                i.down = m.leftButton.isPressed; i.pressed = m.leftButton.wasPressedThisFrame; i.released = m.leftButton.wasReleasedThisFrame;
            }
            i.space = Pressed(Key.Space);
            i.hit = -1;
            if (mg is Minigame3D m3 && m != null)
            {
                i.has3d = true;
                i.ray = cam.ScreenPointToRay(m.position.ReadValue());
                if (m3.Pick(i.ray, out var id, out var hp)) { i.hit = id; i.hitPos = hp; }
                else i.hitPos = m3.AimPoint(i.ray);
                float wy = m.scroll.ReadValue().y; i.wheel = Mathf.Abs(wy) > 0.01f ? Mathf.Sign(wy) : 0;   // one notch, however the platform reports it
            }
            return i;
        }

        // nearest awake animatronic, as this computer sees them
        float NearestBot(Vector3 from)
        {
            float best = 99f;
            if (phase != Phase.Night) return best;
            foreach (var b in bots) if (b.Active && b.st != "home") best = Mathf.Min(best, (b.shownPos - from).magnitude);
            return best;
        }

        // ---------------- body cams: every other guard is an extra camera ----------------
        readonly List<int> bodyCams = new List<int>();
        void RefreshBodyCams()
        {
            bodyCams.Clear();
            for (int i = 0; i < players.Length; i++) if (i != me && players[i] != null && players[i].active) bodyCams.Add(i);
        }
        public int TotalCams { get { RefreshBodyCams(); return CamCount + bodyCams.Count; } }
        // -1 = a fixed camera, otherwise the guard's slot
        public int BodyCamSlot(int view) { RefreshBodyCams(); int k = view - CamCount; return k >= 0 && k < bodyCams.Count ? bodyCams[k] : -1; }
        public int ViewRoom(int view) { int s = BodyCamSlot(view); return s < 0 ? CamRoom(view) : RoomAt(players[s].pos); }
        public void ViewPose(int view, out Vector3 from, out Quaternion rot)
        {
            int s = BodyCamSlot(view);
            if (s < 0) { CamPose(view, out from, out rot); return; }
            var o = players[s];
            rot = Quaternion.Euler(12f, o.yaw, 0);
            from = o.pos + Vector3.up * (o.crouch ? 0.95f : 1.5f) + rot * Vector3.forward * 0.35f;   // just in front of their head
        }

        // ---------------- drawing (OnGUI) ----------------
        void DrawMinigame()
        {
            if (mg == null) return;
            if (taskLook) { DrawTaskLook(); DrawDanger(96); return; }
            bool is3d = mg is Minigame3D;
            float warnY;
            if (is3d)
            {
                // hands-on: the world is the minigame, so just the title, the hint and the status
                GUI.Label(new Rect(0, 18, Screen.width, 34), mg.Title, Tint(big, new Color(1f, 0.81f, 0.25f)));
                GUI.Label(new Rect(0, 52, Screen.width, 22), "ESC / RIGHT-CLICK  quick exit   ·   MOUSE WHEEL  lean in / out", small.Center());
                Fill(new Rect(Screen.width / 2 - 320, Screen.height - 74, 640, 34), new Color(0, 0, 0, 0.5f));
                GUI.Label(new Rect(0, Screen.height - 72, Screen.width, 30), mg.status, label.Center());
                Fill(new Rect(Screen.width / 2 - 160, Screen.height - 34, 320, 8), new Color(0, 0, 0, 0.6f));
                Fill(new Rect(Screen.width / 2 - 160, Screen.height - 34, 320 * Mathf.Clamp01(mg.Progress), 8), new Color(0.35f, 0.85f, 0.4f));
                var m3 = (Minigame3D)mg;
                if (m3.MeterLabel != null)
                {
                    float mv = Mathf.Clamp01(m3.MeterValue);
                    GUI.Label(new Rect(Screen.width - 230, Screen.height - 60, 210, 20), m3.MeterLabel, small.Right());
                    Fill(new Rect(Screen.width - 230, Screen.height - 36, 210, 10), new Color(0, 0, 0, 0.6f));
                    Fill(new Rect(Screen.width - 230, Screen.height - 36, 210 * mv, 10), mv >= 1f ? new Color(1f, 0.3f, 0.3f) : new Color(0.4f, 0.8f, 0.4f));
                }
                if (mg.done) GUI.Label(new Rect(0, Screen.height / 2 - 30, Screen.width, 60), "DONE ✓  " + mg.score + "%", Tint(title, new Color(0.5f, 1f, 0.5f)));
                warnY = 84;
            }
            else
            {
                var r = MgRect();
                Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.55f));
                Fill(new Rect(r.x - 6, r.y - 44, r.width + 12, r.height + 80), new Color(0.07f, 0.07f, 0.09f, 0.97f));
                GUI.Label(new Rect(r.x + 8, r.y - 40, r.width - 16, 32), mg.Title, Tint(big, new Color(1f, 0.81f, 0.25f)).Left());
                GUI.Label(new Rect(r.x + 8, r.y - 40, r.width - 16, 32), "ESC / RIGHT-CLICK  quick exit", small.Right());
                mg.Draw(new MgGfx(r));
                GUI.Label(new Rect(r.x + 8, r.yMax + 4, r.width - 16, 26), mg.status, label.Center());
                if (mg.done) GUI.Label(new Rect(r.x, r.y + r.height / 2 - 30, r.width, 60), "DONE ✓  " + mg.score + "%", Tint(title, new Color(0.5f, 1f, 0.5f)));
                warnY = r.y - 80;
            }

            DrawDanger(warnY);
            if (!taskLook && TaskToolHere() != TaskTool.None) GUI.Label(new Rect(0, warnY + 30, Screen.width, 22), "F  look up · " + ToolName(TaskToolHere()), small.Center());
        }

        // the danger feature: you're out in the open while you play (only the task's own animatronic hunts you)
        void DrawDanger(float warnY)
        {
            float d = NearestThreat(players[me].pos);
            if (d < DANGER_RANGE)
            {
                float k = 1f - d / DANGER_RANGE, pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * (6f + 10f * k));
                var c = new Color(0.9f, 0.05f, 0.05f, (0.25f + 0.5f * k) * pulse);
                float b = 18 + 30 * k;
                Fill(new Rect(0, 0, Screen.width, b), c); Fill(new Rect(0, Screen.height - b, Screen.width, b), c);
                Fill(new Rect(0, 0, b, Screen.height), c); Fill(new Rect(Screen.width - b, 0, b, Screen.height), c);
                GUI.Label(new Rect(0, warnY, Screen.width, 30), d < 4f ? (taskLook ? "IT'S RIGHT THERE - USE IT!" : "IT'S RIGHT BEHIND YOU - F!") : "Something is close...", Tint(big, new Color(1f, 0.35f, 0.3f)));
            }
        }

        // body cam: what another guard is up to, seen from the guard chair's cameras
        void DrawBodyCamPanel(int slot, float w, float h)
        {
            var o = players[slot];
            GUI.Label(new Rect(20, h - 120, 600, 26), "BODY CAM · " + (o.name.Length > 0 ? o.name : "Guard") + (o.ko > 0 ? " · NO SIGNAL" : ""), Tint(big, Color.white).Left());
            if (o.mgUid < 0 || o.ko > 0) return;
            var r = new Rect(w - 380, h - 190, 360, 150);
            Fill(r, new Color(0.05f, 0.05f, 0.07f, 0.9f));
            GUI.Label(new Rect(r.x + 10, r.y + 6, r.width - 20, 24), "LIVE · " + Minigame.Name((MgKind)o.mgKind), Tint(label, new Color(1f, 0.81f, 0.25f)));
            Fill(new Rect(r.x + 10, r.y + 40, r.width - 20, 16), new Color(0, 0, 0, 0.6f));
            Fill(new Rect(r.x + 10, r.y + 40, (r.width - 20) * o.mgProg / 255f, 16), new Color(0.35f, 0.85f, 0.4f));
            GUI.Label(new Rect(r.x + 10, r.y + 64, r.width - 20, 80), o.mgStatus, small);
        }
    }
}
