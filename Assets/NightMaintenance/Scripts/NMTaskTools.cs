using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // Task tools: fighting back while you work (night only; animatronics are harmless by day).
    //  - Each task has ONE animatronic that hunts guards doing it (the pizza station: Rattle, and so on). Every other
    //    animatronic leaves a guard at a task alone. A while after you start, or at once if you make a mistake, the
    //    task's hunter comes for you: it walks up (no lunge). The red warning shows how close it is.
    //  - Each task has its own tool. Press F to look up from the task (it stays yours, with its progress), aim with
    //    the mouse, left-click to use the tool, F again to get back to work. Looking up is the cost: you're not working.
    //  - Teammates can help: a guard who isn't at a task can shine their flashlight on a hunter to stop it for a moment.
    //    It only works once per hunt, and the hunter turns on whoever flashed it, so helping always costs the helper.
    //  - Tools have cooldowns, not charges. Set TOOL_CHARGES above 0 to limit uses per task if it's too easy.
    public enum TaskTool : byte { None, Prod, Flash, Extinguisher, WetSign, Plate, Lantern, Floodlight }

    public class TaskProp { public byte kind; public Vector3 pos; public float t; public int owner; }   // 1 wet floor sign, 2 smashed plate

    public partial class NMGame
    {
        public const int TOOL_KIND_BASE = 10;   // PlayerState.toolKind values from here on are task tools (below are the guard chair's)
        public const int TOOL_CHARGES = 0;      // 0 = unlimited (cooldowns only)
        const float HELP_STALL = 4f, HELP_RANGE = 9f;

        class ToolDef
        {
            public string name, hint, repel; public float range, cone, stun, cd;
            public ToolDef(string n, string h, string rp, float r, float c, float s, float cd_) { name = n; hint = h; repel = rp; range = r; cone = c; stun = s; cd = cd_; }
        }
        static readonly ToolDef[] TOOLS =
        {
            null,
            new ToolDef("SHOCK PROD",        "Let it get close, then click to zap it.",            "got zapped and backed off", 3.5f, 0.3f, 6f, 3.5f),
            new ToolDef("FLASHLIGHT BURST",  "Aim at its face and click to blind it.",             "was blinded by a flashlight", 14f, 0.8f, 5f, 4f),
            new ToolDef("FIRE EXTINGUISHER", "Click to blast it with foam. Short range.",          "got a face full of foam", 6.5f, 0.55f, 6f, 5f),
            new ToolDef("WET FLOOR SIGN",    "Click the floor to put a sign down. It slips on it.", "slipped on a wet floor sign", 5f, 0f, 6f, 2f),
            new ToolDef("PLATE",             "Click somewhere far away to throw a plate. It goes to the smash.", "went to look at the smashed plate", 18f, 0f, 0f, 5f),
            new ToolDef("LANTERN",           "Hold the mouse to keep the light on it. It can't move while lit, and gives up after 2 seconds.", "gave up and slunk off", 11f, 0.75f, 0.4f, 0.2f),
            new ToolDef("ALLEY FLOODLIGHT",  "Aim roughly at it and click to hit the floodlight.", "was dazzled by the floodlight", 14f, 0.3f, 8f, 8f),
        };

        public static TaskTool ToolFor(MgKind k)
        {
            switch (k)
            {
                case MgKind.Wiring: return TaskTool.Prod;
                case MgKind.Arcade: return TaskTool.Flash;
                case MgKind.Pizza: return TaskTool.Extinguisher;
                case MgKind.Mop: return TaskTool.WetSign;
                case MgKind.Busing: case MgKind.Wash: return TaskTool.Plate;
                case MgKind.Scrub: return TaskTool.Lantern;
                case MgKind.Trash: return TaskTool.Floodlight;   // the recycling station in the back alley
                default: return TaskTool.None;
            }
        }
        // the one animatronic that hunts guards at each task
        public static string HunterId(MgKind k)
        {
            switch (k)
            {
                case MgKind.Wiring: return "thump";
                case MgKind.Arcade: return "honk";
                case MgKind.Pizza: return "rattle";
                case MgKind.Mop: return "drip";
                case MgKind.Busing: case MgKind.Wash: return "crank";
                case MgKind.Scrub: return "hum";
                case MgKind.Trash: return "mopsy";
                default: return "";
            }
        }
        public static string ToolName(TaskTool t) => t == TaskTool.None ? "" : TOOLS[(int)t].name;

        BotState HunterFor(MgKind k) { var id = HunterId(k); foreach (var b in bots) if (b.def.id == id) return b; return null; }
        bool HunterOutTonight(MgKind k) => night >= 1 && night < NIGHTS.Length && NIGHTS[night] != null && NIGHTS[night].ai.ContainsKey(HunterId(k));

        // ================= host =================
        [System.NonSerialized] public readonly List<TaskProp> taskProps = new List<TaskProp>();
        readonly float[] ambushT = new float[MAXP], toolCD = new float[MAXP];
        readonly int[] ambushUid = { -1, -1, -1, -1 }, toolUses = new int[MAXP];

        // is guard i at a night task right now (and which one)?
        bool Working(int i, out MgKind k)
        {
            k = MgKind.Pizza;
            if (phase != Phase.Night || i < 0 || i >= MAXP) return false;
            var p = players[i];
            if (!p.active || p.ko > 0 || p.mgUid < 0) return false;
            foreach (var j in jobs)
                if (j.lockBy == i && j.uid == p.mgUid && j.Cur != null && j.Cur.k == StepKind.Station) { k = j.Cur.game; return true; }
            return false;
        }

        bool IgnoresWorker(BotState b, int i)
        {
            if (!Working(i, out var k)) return false;
            return b.calm > 0 || HunterFor(k) != b;
        }

        bool HuntOk(BotState b) => b.hunt >= 0 && b.calm <= 0 && Working(b.hunt, out var k) && HunterFor(k) == b;

        bool HunterFree(BotState b) => b.Active && b.woke && b.hunt < 0 && b.calm <= 0 && b.stall <= 0 && b.st != "lurk" && b.st != "bang" && b.st != "chase" && b.st != "home";

        void StartHunt(BotState b, int i)
        {
            b.hunt = i; b.helped = false; b.stareT = 0;
            b.offCD = Mathf.Max(b.offCD, 10f);   // it isn't going to wander off to the office now
        }

        // stunned (or lured) off the hunt: it stands there for a moment, then wanders off and leaves workers alone for a while
        void Repel(BotState b, float stun)
        {
            b.stall = Mathf.Max(b.stall, stun); b.hunt = -1; b.calm = stun + 8f; b.stareT = 0;
            b.st = "search"; b.t = 0.3f; b.going = false;
            if (b.ag != null && b.ag.isOnNavMesh) b.ag.ResetPath();
            for (int i = 0; i < MAXP; i++) if (Working(i, out var k) && HunterFor(k) == b) ambushT[i] = Mathf.Max(ambushT[i], Random.Range(22f, 32f));
        }

        void TaskThreatsHost(float dt)
        {
            foreach (var b in bots) b.calm = Mathf.Max(0, b.calm - dt);
            for (int i = 0; i < MAXP; i++)
            {
                toolCD[i] -= dt;
                if (!Working(i, out var k)) { ambushUid[i] = -1; continue; }
                int uid = players[i].mgUid;
                if (ambushUid[i] != uid) { ambushUid[i] = uid; toolUses[i] = 0; ambushT[i] = -1; }   // -1 = not scheduled yet
                var b = HunterFor(k);
                if (b == null || !b.Active || !b.woke) continue;
                if (ambushT[i] < 0) ambushT[i] = Mathf.Max(15f, Random.Range(20f, 30f) - b.ai * 0.2f);   // a grace period when you start
                if (b.hunt == i) continue;
                ambushT[i] = Mathf.Max(0, ambushT[i] - dt);
                if (ambushT[i] <= 0 && HunterFree(b)) StartHunt(b, i);   // (if it's busy, as soon as it's free)
            }

            // props: wet floor signs trip whoever walks over them; smashed plates just fade
            for (int n = taskProps.Count - 1; n >= 0; n--) { taskProps[n].t -= dt; if (taskProps[n].t <= 0) taskProps.RemoveAt(n); }
            foreach (var b in bots)
            {
                if (!b.Active || !b.woke || b.stall > 0) continue;
                for (int n = taskProps.Count - 1; n >= 0; n--)
                {
                    var pr = taskProps[n];
                    if (pr.kind != 1) continue;
                    var d = pr.pos - b.pos; d.y = 0;
                    if (d.magnitude > 0.9f) continue;
                    taskProps.RemoveAt(n);
                    Repel(b, TOOLS[(int)TaskTool.WetSign].stun);
                    Announce(DisplayName(b.def) + " " + TOOLS[(int)TaskTool.WetSign].repel + "!");
                    break;
                }
            }

            // teammates' help: a flashlight on a hunter stops it once, and it turns on the helper
            foreach (var b in bots)
            {
                if (b.hunt < 0 || b.helped || b.stall > 0) continue;
                for (int h = 0; h < MAXP; h++)
                {
                    var o = players[h];
                    if (h == b.hunt || !o.active || o.ko > 0 || !o.flashlight || o.hidden || Working(h, out _)) continue;
                    var to = b.pos - o.pos; to.y = 0; float d = to.magnitude;
                    if (d > HELP_RANGE || d < 0.01f) continue;
                    var fwd = Quaternion.Euler(0, o.yaw, 0) * Vector3.forward;
                    if (Vector3.Dot(fwd, to / d) < 0.85f || !LineOfSight(o.pos, b.pos)) continue;
                    int was = b.hunt;
                    b.helped = true; b.hunt = -1; b.calm = 12f; b.stall = HELP_STALL;
                    b.st = "chase"; b.tk = h; b.last = o.pos; b.lost = 0; b.repath = 0;
                    ambushT[was] = Mathf.Max(ambushT[was], Random.Range(20f, 28f));
                    Announce((o.name.Length > 0 ? o.name : "A guard") + " flashed " + DisplayName(b.def) + " - now it's after them!");
                    break;
                }
            }
        }

        // a mistake at a task: its hunter hears it and comes sooner (the others don't care)
        void MistakeAlertsHunter(int slot)
        {
            if (!Working(slot, out var k)) return;
            var b = HunterFor(k);
            if (b == null || !b.Active || !b.woke || b.hunt == slot) return;
            if ((b.pos - players[slot].pos).magnitude < MISTAKE_NOISE * 2.5f) ambushT[slot] = ambushT[slot] < 0 ? 5f : Mathf.Min(ambushT[slot], 5f);
        }

        bool Aimed(BotState b, Vector3 from, Vector3 dir, float range, float cone)
        {
            var bp = b.pos + Vector3.up * 1.2f;
            var v = bp - from; float d = v.magnitude;
            if (d > range || d < 0.01f) return false;
            if (Vector3.Dot(dir, v / d) < cone) return false;
            return LineOfSight(from, b.pos);
        }

        void UseTaskTool(int i, TaskTool tool)
        {
            if (tool == TaskTool.None || (int)tool >= TOOLS.Length) return;
            if (!Working(i, out var k) || ToolFor(k) != tool) return;
            if (toolCD[i] > 0) return;
            if (TOOL_CHARGES > 0 && tool != TaskTool.Lantern && toolUses[i] >= TOOL_CHARGES) return;
            var D = TOOLS[(int)tool];
            toolCD[i] = Mathf.Max(0, D.cd - 0.25f);   // a little slack for the network
            var p = players[i];
            var from = p.toolFrom; var aim = p.toolAim;
            var dir = (aim - from).sqrMagnitude > 1e-4f ? (aim - from).normalized : Quaternion.Euler(0, p.yaw, 0) * Vector3.forward;
            var b = HunterFor(k);
            bool live = b != null && b.Active && b.woke && b.st != "lurk" && b.st != "bang";
            if (tool != TaskTool.Lantern) toolUses[i]++;
            switch (tool)
            {
                case TaskTool.WetSign:
                    {
                        var flat = aim - p.pos; flat.y = 0;
                        if (flat.magnitude > D.range) return;
                        int mine = 0, oldest = -1;
                        for (int n = 0; n < taskProps.Count; n++) if (taskProps[n].kind == 1 && taskProps[n].owner == i) { mine++; if (oldest < 0) oldest = n; }
                        if (mine >= 2 && oldest >= 0) taskProps.RemoveAt(oldest);   // two signs each
                        aim.y = FloorY(aim);
                        taskProps.Add(new TaskProp { kind = 1, pos = aim, t = 45f, owner = i });
                        break;
                    }
                case TaskTool.Plate:
                    {
                        if ((aim - p.pos).magnitude > D.range) return;
                        aim.y = FloorY(aim);
                        taskProps.Add(new TaskProp { kind = 2, pos = aim, t = 3f, owner = i });
                        if (!live) return;
                        if ((b.pos - aim).magnitude > 30f) return;   // too far away to hear it
                        Repel(b, 0f);
                        b.stall = 0;
                        Go(b, aim, "invest");   // it turns and runs for the smash straight away
                        b.rush = 8f;
                        Announce(DisplayName(b.def) + " " + D.repel + ".");
                        break;
                    }
                case TaskTool.Lantern:
                    if (!live || !Aimed(b, from, dir, D.range, D.cone)) { if (b != null) b.stareT = Mathf.Max(0, b.stareT - 0.1f); return; }
                    b.stall = Mathf.Max(b.stall, D.stun);
                    b.stareT += 0.2f;
                    if (b.stareT >= 2f) { Repel(b, 1f); Announce(DisplayName(b.def) + " " + D.repel + "."); }
                    break;
                default:   // the stuns: prod, flashlight burst, extinguisher, floodlight
                    if (!live || !Aimed(b, from, dir, D.range, D.cone)) return;
                    Repel(b, D.stun);
                    Announce(DisplayName(b.def) + " " + D.repel + "!");
                    break;
            }
        }

        void WriteTaskProps(BinaryWriter w)
        {
            int n = Mathf.Min(taskProps.Count, 32);
            w.Write((byte)n);
            for (int k = 0; k < n; k++) { var pr = taskProps[k]; w.Write(pr.kind); w.Write(pr.pos.x); w.Write(pr.pos.y); w.Write(pr.pos.z); w.Write(pr.t); }
        }

        void ReadTaskProps(BinaryReader r)
        {
            int n = r.ReadByte();
            taskProps.Clear();
            for (int k = 0; k < n; k++) taskProps.Add(new TaskProp { kind = r.ReadByte(), pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), t = r.ReadSingle() });
        }

        // ================= this guard =================
        [System.NonSerialized] public bool taskLook;
        float lookCD, fxFlash, flashBase = -1;
        GameObject heldTool;
        readonly List<GameObject> propVis = new List<GameObject>();
        class ToolFx { public GameObject g; public float t, life; public Vector3 a, b; public float grow; }
        readonly List<ToolFx> toolFx = new List<ToolFx>();

        TaskTool TaskToolHere() => phase == Phase.Night && mg != null ? ToolFor(mg.kind) : TaskTool.None;

        // nearest animatronic that can actually hurt you right now (at a task, only its hunter)
        float NearestThreat(Vector3 from)
        {
            if (phase != Phase.Night) return 99f;
            if (mg == null) return NearestBot(from);
            var b = HunterFor(mg.kind);
            if (b == null || !b.Active || b.st == "home") return 99f;
            return (b.shownPos - from).magnitude;
        }

        // F while at a task: look up and use its tool. True while looking up (it has the controls).
        bool TaskLookLocal(PlayerState p, Job j, float dt)
        {
            var tool = TaskToolHere();
            if (!taskLook)
            {
                if (tool == TaskTool.None || !Pressed(Key.F)) return false;
                taskLook = true;
                lookYaw = camTf.eulerAngles.y;
                float px = camTf.eulerAngles.x; if (px > 180f) px -= 360f;
                lookPitch = Mathf.Clamp(px, -80f, 80f);
                lookCD = 0;
                if (mg is Minigame3D m3) m3.SetLocal(false, 0);
                MakeHeldTool(tool);
                return true;
            }
            var mouse = Mouse.current;
            if (Pressed(Key.F) || Pressed(Key.Escape) || (mouse != null && mouse.rightButton.wasPressedThisFrame)) { EndTaskLook(); return true; }   // back to work

            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            var md = mouse != null ? mouse.delta.ReadValue() * 0.12f : Vector2.zero;
            lookYaw += md.x; lookPitch = Mathf.Clamp(lookPitch - md.y, -80f, 80f);
            camTf.position = Vector3.Lerp(camTf.position, body.position + Vector3.up * 1.6f, Mathf.Min(1, dt * 12));
            camTf.rotation = Quaternion.Euler(lookPitch, lookYaw, 0);
            cam.fieldOfView = 72f;
            p.yaw = lookYaw; p.noise = 0; p.run = false; p.crouch = false;

            lookCD -= dt;
            bool hold = mouse != null && mouse.leftButton.isPressed;
            bool fire = tool == TaskTool.Lantern ? hold : mouse != null && mouse.leftButton.wasPressedThisFrame;
            if (fire && lookCD <= 0 && HunterOutTonight(mg.kind))
            {
                bool hitSomething = Physics.Raycast(camTf.position, camTf.forward, out var hit, 25f);
                var aim = hitSomething ? hit.point : camTf.position + camTf.forward * 20f;
                if (tool != TaskTool.WetSign || hitSomething)
                {
                    p.toolFrom = camTf.position; p.toolAim = aim; p.toolKind = (byte)(TOOL_KIND_BASE + (int)tool); p.cTool++;
                    lookCD = Mathf.Max(0.2f, TOOLS[(int)tool].cd);
                    LocalToolFx(tool, aim);
                }
            }
            if (flashBase < 0) flashBase = flashlight.intensity;
            flashlight.enabled = (tool == TaskTool.Lantern && hold) || fxFlash > 0;
            flashlight.intensity = fxFlash > 0 ? flashBase * (tool == TaskTool.Floodlight ? 4f : 2.5f) : flashBase;
            if (heldTool != null)
            {
                float kick = lookCD > 0 && tool != TaskTool.Lantern ? Mathf.Clamp01(lookCD / Mathf.Max(0.2f, TOOLS[(int)tool].cd)) : 0;
                heldTool.transform.localPosition = new Vector3(0.26f, -0.24f - kick * 0.06f, 0.55f);
            }
            return true;
        }

        void EndTaskLook()
        {
            if (!taskLook) return;
            taskLook = false;
            if (heldTool != null) Kill(heldTool);
            heldTool = null;
            fxFlash = 0;
            if (flashlight != null) { flashlight.enabled = false; if (flashBase > 0) flashlight.intensity = flashBase; }
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }

        GameObject ToolPrim(PrimitiveType t, Transform parent, Vector3 lp, Vector3 size, Color c, bool glow = false, Quaternion? rot = null)
        {
            var g = GameObject.CreatePrimitive(t);
            var col = g.GetComponent<Collider>(); if (col != null) Destroy(col);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = lp; g.transform.localRotation = rot ?? Quaternion.identity; g.transform.localScale = size;
            var r = g.GetComponent<Renderer>(); r.sharedMaterial = Mat(c, glow); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g;
        }

        // what you hold while looking up: your model from NMCast, or a stand-in
        void MakeHeldTool(TaskTool tool)
        {
            if (heldTool != null) Kill(heldTool);
            GameObject model = null;
            if (cast != null)
                switch (tool)
                {
                    case TaskTool.Prod: model = cast.prodModel; break;
                    case TaskTool.Flash: model = cast.flashBurstModel; break;
                    case TaskTool.Extinguisher: model = cast.extinguisherModel; break;
                    case TaskTool.WetSign: model = cast.wetSignModel; break;
                    case TaskTool.Plate: model = cast.plateModel; break;
                    case TaskTool.Lantern: model = cast.lanternModel; break;
                    case TaskTool.Floodlight: model = cast.floodRemoteModel; break;
                }
            if (model != null) { heldTool = Instantiate(model, camTf); heldTool.transform.localPosition = new Vector3(0.26f, -0.24f, 0.55f); return; }
            heldTool = new GameObject("Held tool"); var t = heldTool.transform;
            t.SetParent(camTf, false); t.localPosition = new Vector3(0.26f, -0.24f, 0.55f);
            var fwd = Quaternion.Euler(90, 0, 0);
            switch (tool)
            {
                case TaskTool.Prod:
                    ToolPrim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.1f), new Vector3(0.035f, 0.2f, 0.035f), new Color(.15f, .15f, .17f), false, fwd);
                    ToolPrim(PrimitiveType.Sphere, t, new Vector3(0, 0, 0.31f), Vector3.one * 0.04f, new Color(.4f, .7f, 1f), true);
                    break;
                case TaskTool.Flash:
                    ToolPrim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.06f), new Vector3(0.05f, 0.1f, 0.05f), new Color(.1f, .1f, .1f), false, fwd);
                    ToolPrim(PrimitiveType.Cylinder, t, new Vector3(0, 0, 0.165f), new Vector3(0.06f, 0.005f, 0.06f), new Color(1f, .95f, .8f), true, fwd);
                    break;
                case TaskTool.Extinguisher:
                    ToolPrim(PrimitiveType.Cylinder, t, new Vector3(0, -0.05f, 0), new Vector3(0.11f, 0.14f, 0.11f), new Color(.8f, .1f, .08f));
                    ToolPrim(PrimitiveType.Cylinder, t, new Vector3(0, 0.1f, 0.08f), new Vector3(0.025f, 0.08f, 0.025f), new Color(.1f, .1f, .1f), false, fwd);
                    break;
                case TaskTool.WetSign:
                    ToolPrim(PrimitiveType.Cube, t, new Vector3(0, 0, 0.05f), new Vector3(0.2f, 0.3f, 0.02f), new Color(1f, .85f, .1f), false, Quaternion.Euler(-12, 0, 0));
                    ToolPrim(PrimitiveType.Cube, t, new Vector3(0, 0.02f, 0.04f), new Vector3(0.12f, 0.04f, 0.025f), new Color(.1f, .1f, .1f), false, Quaternion.Euler(-12, 0, 0));
                    break;
                case TaskTool.Plate:
                    ToolPrim(PrimitiveType.Cylinder, t, Vector3.zero, new Vector3(0.2f, 0.008f, 0.2f), new Color(.95f, .95f, .93f), false, Quaternion.Euler(-60, 0, 0));
                    break;
                case TaskTool.Lantern:
                    ToolPrim(PrimitiveType.Cube, t, Vector3.zero, new Vector3(0.09f, 0.12f, 0.09f), new Color(.25f, .2f, .12f));
                    ToolPrim(PrimitiveType.Cube, t, new Vector3(0, 0, 0.046f), new Vector3(0.07f, 0.09f, 0.005f), new Color(1f, .8f, .4f), true);
                    break;
                case TaskTool.Floodlight:
                    ToolPrim(PrimitiveType.Cube, t, Vector3.zero, new Vector3(0.07f, 0.03f, 0.13f), new Color(.4f, .42f, .45f));
                    ToolPrim(PrimitiveType.Cylinder, t, new Vector3(0, 0.02f, 0.02f), new Vector3(0.03f, 0.008f, 0.03f), new Color(1f, .15f, .1f), true);
                    break;
            }
        }

        // what you see and hear when you use it (only on your own screen; everyone sees the result)
        void LocalToolFx(TaskTool tool, Vector3 aim)
        {
            var from = camTf.position + camTf.forward * 0.6f - camTf.up * 0.15f;
            switch (tool)
            {
                case TaskTool.Prod:
                    OneShotAt(from, cast != null ? cast.taskZap : null);
                    AddFx(PrimitiveType.Sphere, from + camTf.forward * 0.4f, from + camTf.forward * 1.8f, 0.15f, new Color(.4f, .7f, 1f), 0.18f, 4f);
                    break;
                case TaskTool.Flash: OneShotAt(from, cast != null ? cast.cameraFlash : null); fxFlash = 0.3f; break;
                case TaskTool.Floodlight: OneShotAt(from, cast != null ? cast.cameraFlash : null); fxFlash = 0.7f; break;
                case TaskTool.Extinguisher:
                    for (int n = 0; n < 6; n++)
                        AddFx(PrimitiveType.Sphere, from, from + (camTf.forward + Random.insideUnitSphere * 0.15f).normalized * (2.5f + n * 0.5f), 0.12f, new Color(.95f, .97f, 1f), 0.5f + n * 0.05f, 6f);
                    break;
                case TaskTool.Plate:
                    AddFx(PrimitiveType.Cylinder, from, aim, 0.18f, new Color(.95f, .95f, .93f), 0.45f, 0f);
                    break;
                case TaskTool.WetSign: OneShotAt(aim, cast != null ? cast.taskClick : null); break;
            }
        }

        void AddFx(PrimitiveType t, Vector3 a, Vector3 b, float size, Color c, float life, float grow)
        {
            var g = ToolPrim(t, null, a, Vector3.one * size, c, true);
            if (t == PrimitiveType.Cylinder) g.transform.localScale = new Vector3(size, 0.01f, size);
            toolFx.Add(new ToolFx { g = g, life = life, a = a, b = b, grow = grow });
        }

        // every frame: effects, and the signs / smashed plates everyone can see
        void TaskToolVisuals(float dt)
        {
            fxFlash = Mathf.Max(0, fxFlash - dt);
            for (int n = toolFx.Count - 1; n >= 0; n--)
            {
                var f = toolFx[n]; f.t += dt;
                if (f.g == null || f.t >= f.life)
                {
                    if (f.g != null && f.grow == 0) OneShotAt(f.b, cast != null ? cast.taskZap : null);   // the plate lands: smash
                    if (f.g != null) Kill(f.g);
                    toolFx.RemoveAt(n); continue;
                }
                float k = f.t / f.life;
                f.g.transform.position = Vector3.Lerp(f.a, f.b, k) + (f.grow == 0 ? Vector3.up * Mathf.Sin(k * Mathf.PI) * 1.2f : Vector3.zero);
                if (f.grow > 0) f.g.transform.localScale *= 1f + f.grow * dt;
                else f.g.transform.Rotate(0, 0, 900f * dt);
            }
            if (phase != Phase.Night) { if (taskProps.Count > 0 && !isHost) taskProps.Clear(); }
            while (propVis.Count > taskProps.Count) { Kill(propVis[propVis.Count - 1]); propVis.RemoveAt(propVis.Count - 1); }
            for (int n = 0; n < taskProps.Count; n++)
            {
                var pr = taskProps[n];
                string key = pr.kind == 1 ? "Wet floor sign" : "Smashed plate";
                if (n >= propVis.Count) propVis.Add(null);
                if (propVis[n] == null || propVis[n].name != key) { if (propVis[n] != null) Kill(propVis[n]); propVis[n] = MakePropVis(pr.kind, key); }
                propVis[n].transform.position = pr.pos;
            }
        }

        GameObject MakePropVis(byte kind, string key)
        {
            GameObject model = kind == 1 && cast != null ? cast.wetSignModel : null;
            if (model != null) { var m = Instantiate(model); m.name = key; return m; }
            var g = new GameObject(key); var t = g.transform;
            if (jobRoot != null) t.SetParent(jobRoot, true);
            if (kind == 1)
            {
                ToolPrim(PrimitiveType.Cube, t, new Vector3(0, 0.3f, 0.1f), new Vector3(0.4f, 0.62f, 0.02f), new Color(1f, .85f, .1f), false, Quaternion.Euler(-15, 0, 0));
                ToolPrim(PrimitiveType.Cube, t, new Vector3(0, 0.3f, -0.1f), new Vector3(0.4f, 0.62f, 0.02f), new Color(1f, .85f, .1f), false, Quaternion.Euler(15, 0, 0));
                ToolPrim(PrimitiveType.Cube, t, new Vector3(0, 0.35f, 0.115f), new Vector3(0.22f, 0.06f, 0.01f), new Color(.1f, .1f, .1f), false, Quaternion.Euler(-15, 0, 0));
            }
            else
                for (int s = 0; s < 6; s++)
                    ToolPrim(PrimitiveType.Cube, t, new Vector3(Random.Range(-0.3f, 0.3f), 0.01f, Random.Range(-0.3f, 0.3f)), new Vector3(0.08f, 0.01f, 0.05f), new Color(.95f, .95f, .93f), false, Quaternion.Euler(0, Random.Range(0, 360f), 0));
            return g;
        }

        // looking up: the crosshair and what the tool does
        void DrawTaskLook()
        {
            var tool = TaskToolHere();
            if (tool == TaskTool.None) return;
            var D = TOOLS[(int)tool];
            float w = Screen.width, h = Screen.height;
            GUI.Label(new Rect(0, 18, w, 34), "LOOKING UP · " + D.name, Tint(big, new Color(1f, 0.81f, 0.25f)));
            var bot = HunterFor(mg.kind);
            string who = bot != null ? DisplayName(bot.def) : "Nothing";
            string sub = HunterOutTonight(mg.kind) ? D.hint + "   (" + who + " hunts guards at this task)" : who + " isn't out tonight. This task is safe.";
            GUI.Label(new Rect(0, 54, w, 22), sub, small.Center());
            GUI.Label(new Rect(0, h - 64, w, 22), "MOUSE  aim   ·   LEFT-CLICK  use   ·   F / ESC  back to the task (it's waiting for you)", small.Center());
            Fill(new Rect(w / 2 - 1, h / 2 - 9, 2, 18), new Color(1, 1, 1, 0.8f));
            Fill(new Rect(w / 2 - 9, h / 2 - 1, 18, 2), new Color(1, 1, 1, 0.8f));
            if (lookCD > 0 && tool != TaskTool.Lantern)
            {
                float k = Mathf.Clamp01(lookCD / Mathf.Max(0.2f, D.cd));
                Fill(new Rect(w / 2 - 60, h / 2 + 20, 120, 6), new Color(0, 0, 0, 0.6f));
                Fill(new Rect(w / 2 - 60, h / 2 + 20, 120 * (1 - k), 6), new Color(1f, 0.81f, 0.25f));
            }
        }
    }
}
