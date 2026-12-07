using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NightMaintenance
{
    public enum JobType : byte { Mop, Scrub, Trash, Bus, Repair, Kitchen, Arcade, Sort, Patch, Fault, Serve, RobotFix, Cook, Dishes }   // Serve: the COOK's orders; RobotFix: MAINTENANCE's broken animatronic (NMRush.cs)   // Trash = carry a bag out; Sort = the recycling by the dumpster or the freezer's stock; Patch = rewire the sound booth's mixing desk
    public enum StepKind : byte { Hold, Pick, Drop, Wait, Station }   // Station = a minigame (NMStations.cs)

    public class JobStep
    {
        public StepKind k; public Vector3 at; public float dur, nz, r = 1.7f; public string lab = "", item = "", to = "";
        public bool hasIp; public Vector3 ip; public Quaternion rot = Quaternion.identity;   // where the thing is shown (if not on the floor at "at"), and how it's turned
        public MgKind game;   // for a Station step
    }

    public class Job
    {
        public JobType ty; public int[] pa; public List<JobStep> S; public int si, cb = -1; public float wt, hp;
        public int uid; public bool day; public int lockBy = -1;   // uid: the same job on every computer; lockBy: the guard playing its station
        public bool Done => si >= S.Count;
        public JobStep Cur => Done ? null : S[si];
        public GameObject vis; public string visKey = "";
        public bool extra;   // not on the checklist: a dirty table a served order left (a tip for the janitor, NMRush.cs)
    }

    // The night's checklist, the same jobs as the web version:
    //   MOP a spill (hold) · SCRUB grime (hold, noisy) · TRASH: a bag to the dumpster · BUS: dishes from a table to the sink
    //   REPAIR: three spare parts to the workbench · KITCHEN: dough, sauce, cheese to the prep counter, assemble, bake, serve
    public partial class NMGame
    {
        [System.NonSerialized] public readonly List<Job> jobs = new List<Job>();
        readonly List<int> doneOrder = new List<int>();
        static readonly string[] JOB_NAMES = { "Mop", "Scrub", "Trash run", "Bus a table", "Repair", "Kitchen order", "Arcade repair", "Sort (recycling / freezer stock)", "Patch the soundboard", "Fix a fault",
            "Serve kitchen orders", "Fix the broken animatronic", "Cook a ticket", "Wash the dishes" };
        int nextUid = 1;

        static readonly string[] PART_NAMES = { "servo", "wire bundle", "glass eye" };
        Transform jobRoot;

        JobStep Hold(Vector3 at, float dur, float nz, string lab, float r = 1.7f) => new JobStep { k = StepKind.Hold, at = at, dur = dur, nz = nz, lab = lab, r = r };
        JobStep Pick(Vector3 at, string item, float r = 1.7f) => new JobStep { k = StepKind.Pick, at = at, item = item, r = r };
        JobStep Pick(Spot s, string item, float r = 1.7f) => new JobStep { k = StepKind.Pick, at = s.s, item = item, r = r, hasIp = true, ip = s.d };
        JobStep Drop(Vector3 at, string to, float r = 2.0f) => new JobStep { k = StepKind.Drop, at = at, to = to, r = r };
        static JobStep Show(JobStep s, Vector3 ip) { s.hasIp = true; s.ip = ip; return s; }
        static JobStep Station(MgKind g, Vector3 at, float r = 1.8f) => new JobStep { k = StepKind.Station, game = g, at = at, r = r, lab = Minigame.Name(g) };
        static JobStep Station(MgKind g, Spot s, float r = 1.8f) { var st = Show(Station(g, s.s, r), s.d); st.rot = s.rot; return st; }
        public static MgKind GameOf(JobType ty) =>
            ty == JobType.Mop ? MgKind.Mop : ty == JobType.Scrub ? MgKind.Scrub : ty == JobType.Sort || ty == JobType.Trash ? MgKind.Trash : ty == JobType.Bus ? MgKind.Busing
            : ty == JobType.Repair || ty == JobType.Patch ? MgKind.Wiring : ty == JobType.Kitchen ? MgKind.Pizza : MgKind.Arcade;
        Vector3 SortAt(int i) => sortAts.Count == 0 ? sortAt : sortAts[Mathf.Clamp(i, 0, sortAts.Count - 1)];
        Vector3 SortStand(int i) => sortStands.Count == 0 ? sortStand : sortStands[Mathf.Clamp(i, 0, sortStands.Count - 1)];

        // each job's steps (the web version's spots in the building). By day a job is just its station.
        List<JobStep> JobSteps(JobType ty, int[] pa, bool day)
        {
            if (ty >= JobType.Serve) return RoleJobSteps(ty, pa);   // the roles' own jobs (NMRush.cs)
            var S = new List<JobStep>();
            if (ty == JobType.Fault)   // NMFaults.cs: cameras are fixed on the side monitor's own screen, the rest at a wiring panel
            {
                bool camF = pa[0] == F_CAMS_W || pa[0] == F_CAMS_E;
                S.Add(Station(camF ? MgKind.CamLink : MgKind.Wiring, FaultSpot(pa[0], pa.Length > 1 ? pa[1] : 0)));
                return S;
            }
            var G = GameOf(ty);
            if (day)
            {
                switch (ty)
                {
                    case JobType.Mop: S.Add(Station(G, spills[pa[0]])); break;
                    case JobType.Scrub: S.Add(Station(G, grime[pa[0]])); break;
                    case JobType.Trash: S.Add(Pick(bags[pa[0]], "trash bag")); S.Add(Drop(binAt, "the dumpster (back alley)", 2.3f)); break;   // just carry it out
                    case JobType.Sort: S.Add(Show(Station(G, SortStand(pa[0])), SortAt(pa[0]))); break;
                    case JobType.Patch: S.Add(Station(G, soundDesk)); break;
                    case JobType.Bus: S.Add(Station(G, tables[pa[0]])); break;
                    case JobType.Repair: S.Add(Show(Station(G, benchAt), V(-13, .95f, -22.2f))); break;
                    case JobType.Kitchen: S.Add(Show(Station(G, prepAt), V(13, .98f, -21.8f))); break;
                    case JobType.Arcade: S.Add(Station(G, arcadeSpots[pa[0]])); break;
                }
                return S;
            }
            switch (ty)
            {
                case JobType.Mop: S.Add(Station(G, spills[pa[0]])); break;
                case JobType.Scrub: S.Add(Station(G, grime[pa[0]])); break;
                case JobType.Trash: S.Add(Pick(bags[pa[0]], "trash bag")); S.Add(Drop(binAt, "the dumpster (back alley)", 2.3f)); break;
                case JobType.Sort: S.Add(Show(Station(G, SortStand(pa[0])), SortAt(pa[0]))); break;   // the recycling by the dumpster, or the freezer's stock table
                case JobType.Patch: S.Add(Station(G, soundDesk)); break;   // the sound booth's mixing desk
                case JobType.Bus:   // bus the table, carry the tub to the sink, wash every plate
                    S.Add(Station(G, tables[pa[0]]));
                    S.Add(Pick(tables[pa[0]], "bus tub")); S.Add(Drop(sinkAt, "the sink (kitchen)"));
                    S.Add(Show(Station(MgKind.Wash, sinkAt), V(15, .98f, -25.6f)));
                    break;
                case JobType.Repair:
                    for (int i = 0; i < 3; i++) { S.Add(Pick(parts[pa[i]], PART_NAMES[i])); S.Add(Drop(benchAt, "the repair bench (parts & service)")); }
                    S.Add(Show(Station(G, benchAt), V(-13, .95f, -22.2f)));
                    break;
                case JobType.Kitchen:
                    {
                        var T = tables[pa[0]];
                        S.Add(Pick(dough, "dough")); S.Add(Drop(prepAt, "the prep table (kitchen)"));
                        S.Add(Pick(sauce, "sauce")); S.Add(Drop(prepAt, "the prep table (kitchen)"));
                        S.Add(Pick(cheese, "cheese")); S.Add(Drop(prepAt, "the prep table (kitchen)"));
                        S.Add(Show(Station(G, prepAt), V(13, .98f, -21.8f)));
                        S.Add(Show(Pick(prepAt, "pizza"), V(13, .98f, -21.8f))); S.Add(Show(Drop(T.s, "a dining table"), T.d));
                        break;
                    }
                case JobType.Arcade: S.Add(Station(G, arcadeSpots[pa[0]])); break;
            }
            return S;
        }

        Job MakeJob(JobType ty, int[] pa, bool day = false, int uid = 0) => new Job { ty = ty, pa = pa, day = day, uid = uid == 0 ? nextUid++ : uid, S = JobSteps(ty, pa, day) };
        public Job JobByUid(int uid) { foreach (var j in jobs) if (j.uid == uid) return j; return null; }

        static List<int> Shuffled(int n) { var l = new List<int>(); for (int i = 0; i < n; i++) l.Add(i); for (int i = n - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (l[i], l[j]) = (l[j], l[i]); } return l; }

        // a random checklist, like the web version: 4 to 8 jobs
        void GenJobs()
        {
            jobs.Clear(); doneOrder.Clear();
            if (UseTaskRules) { GenRuleJobs(false); return; }   // the map editor's task list (NMMapEdits.cs)
            var sp = Shuffled(spills.Count); var gr = Shuffled(grime.Count); var bg = Shuffled(bags.Count);
            var tb = Shuffled(tables.Count); var pt = Shuffled(parts.Count); var tk = Shuffled(tables.Count);
            int si = 0, gi = 0, bi = 0, ti = 0, ki = 0;
            void Mop(int n) { for (int k = 0; k < n && si < sp.Count; k++) jobs.Add(MakeJob(JobType.Mop, new[] { sp[si++] })); }
            void Scrub(int n) { for (int k = 0; k < n && gi < gr.Count; k++) jobs.Add(MakeJob(JobType.Scrub, new[] { gr[gi++] })); }
            void Trash(int n) { for (int k = 0; k < n && bi < bg.Count; k++) jobs.Add(MakeJob(JobType.Trash, new[] { bg[bi++] })); }
            void Bus(int n) { for (int k = 0; k < n && ti < tb.Count; k++) jobs.Add(MakeJob(JobType.Bus, new[] { tb[ti++] })); }
            void Rep() { if (pt.Count >= 3) jobs.Add(MakeJob(JobType.Repair, new[] { pt[0], pt[1], pt[2] })); }
            void Kit() { if (ki < tk.Count) jobs.Add(MakeJob(JobType.Kitchen, new[] { tk[ki++] })); }
            void Arc() { jobs.Add(MakeJob(JobType.Arcade, new[] { Random.Range(0, arcadeSpots.Count) })); }
            Mop(Random.Range(1, 3)); Scrub(Random.Range(0, 3)); Trash(Random.Range(0, 3)); Bus(Random.Range(0, 3));
            if (Random.value < 0.5f) Arc();
            if (Random.value < 0.45f) jobs.Add(MakeJob(JobType.Sort, new[] { Random.Range(0, Mathf.Max(1, sortAts.Count)) }));
            if (Random.value < 0.4f) jobs.Add(MakeJob(JobType.Patch, new[] { 0 }));
            float r = Random.value;
            if (r < 0.4f) Rep(); else if (r < 0.8f) Kit(); else { Rep(); Kit(); }
            if (jobs.Count < 4) { Mop(1); Trash(1); }
            if (jobs.Count > 8) jobs.RemoveRange(8, jobs.Count - 8);
        }

        public int JobsDone() { int n = 0; foreach (var j in jobs) if (j.Done && j.ty != JobType.Fault && !j.extra) n++; return n; }
        public int ChecklistCount() { int n = 0; foreach (var j in jobs) if (j.ty != JobType.Fault && !j.extra) n++; return n; }   // (faults and extras aren't on it)
        public bool AllJobsDone() => JobsDone() == ChecklistCount();   // (a SECURITY-only night has no list: just survive)
        public int CarriedBy(int slot) { for (int i = 0; i < jobs.Count; i++) if (jobs[i].cb == slot && !jobs[i].Done) return i; return -1; }

        // ---- host: the job steps ----
        void HostJobAction(int slot, int ji, int si)
        {
            if (ji < 0 || ji >= jobs.Count) return;
            var j = jobs[ji];
            if (j.Done || j.si != si) return;
            var s = j.Cur; var p = players[slot];
            if ((s.at - p.pos).magnitude > s.r + 1f) return;
            if (!MayJob(slot, j)) return;   // another role's job (NMRush.cs)
            dayActor = slot;
            if (s.k == StepKind.Pick) { if (j.cb >= 0 || CarriedBy(slot) >= 0 || !SupplyOk(j)) return; SupplyUse(j); j.cb = slot; }   // (a trash run takes a bin liner, NMSupplies.cs)
            else if (s.k == StepKind.Drop) { if (j.cb != slot) return; j.cb = -1; }
            else return;
            j.si++; JobAdvance(j, ji);
        }

        void JobAdvance(Job j, int ji)
        {
            j.hp = 0;
            if (FaultFixed(j)) return;   // NMFaults.cs
            if (j.day && j.Done) { DayReward(j, 100); jobs.Remove(j); return; }   // a Day Shift ticket with no minigame (a trash run): paid when it's done
            if (j.extra) { if (j.Done) ExtraDone(j); return; }   // a dirty table (NMRush.cs)
            var s = j.Cur;
            if (s != null && s.k == StepKind.Wait) j.wt = s.dur;
            if (j.Done) { doneOrder.Add(ji); Announce(JobName(j.ty) + " - done · checklist " + JobsDone() + "/" + ChecklistCount() + (AllJobsDone() ? " · now survive till 6 AM" : "")); }
        }

        void JobsStep(float dt)
        {
            for (int ji = 0; ji < jobs.Count; ji++)
            {
                var j = jobs[ji]; var s = j.Cur;
                if (s == null || j.ty == JobType.Serve) continue;   // (the cook's orders tick it off, NMRush.cs)
                if (s.k == StepKind.Wait) { j.wt -= dt; if (j.wt <= 0) { j.wt = 0; j.si++; JobAdvance(j, ji); } continue; }
                if (s.k != StepKind.Hold) continue;
                for (int i = 0; i < MAXP; i++)
                {
                    var p = players[i];
                    if (!p.active || p.ko > 0 || p.work != ji || (s.at - p.pos).magnitude > s.r + 0.8f || !MayJob(i, j)) continue;
                    j.hp += dt / s.dur * WorkMul;   // Quick hands (NMShop.cs)
                    if (j.hp >= 1f) { dayActor = i; j.si++; JobAdvance(j, ji); break; }
                }
            }
        }

        // how loud a player is: running (from their input) or a noisy job they're doing
        float WorkNoise(int slot)
        {
            var p = players[slot];
            foreach (var j in jobs) if (j.lockBy == slot) return 1.2f;   // playing a station's minigame: quiet, but not silent
            if (p.work < 0 || p.work >= jobs.Count) return 0;
            var s = jobs[p.work].Cur;
            return s != null && s.k == StepKind.Hold ? s.nz : 0;
        }

        // knocked out: what you carry goes back, and one finished job is undone
        void JobsOnKO(int slot)
        {
            foreach (var j in jobs) if (j.cb == slot && !j.Done) { j.cb = -1; j.si = Mathf.Max(0, j.si - 1); }
            if (doneOrder.Count > 0)
            {
                int ji = doneOrder[doneOrder.Count - 1]; doneOrder.RemoveAt(doneOrder.Count - 1);
                if (ji < jobs.Count && jobs[ji].ty != JobType.Serve && jobs[ji].ty != JobType.RobotFix) { jobs[ji].si = 0; jobs[ji].cb = -1; jobs[ji].hp = 0; }   // (orders served and a fixed animatronic stay done)
            }
        }

        // ---- sending the checklist ----
        void WriteJobs(BinaryWriter w)
        {
            w.Write((byte)jobs.Count);
            foreach (var j in jobs)
            {
                w.Write((byte)j.ty); w.Write((byte)j.pa.Length); foreach (var a in j.pa) w.Write((byte)a);
                w.Write(j.uid); w.Write(j.day); w.Write(j.extra);
                w.Write((byte)j.si); w.Write((sbyte)j.cb); w.Write(j.hp); w.Write(j.wt); w.Write((sbyte)j.lockBy);
            }
        }

        void ReadJobs(BinaryReader r)
        {
            int n = r.ReadByte();
            bool rebuild = n != jobs.Count;
            var data = new List<(JobType ty, int[] pa, int uid, bool day, int si, int cb, float hp, float wt, int lk, bool ex)>();
            for (int i = 0; i < n; i++)
            {
                var ty = (JobType)r.ReadByte(); int pn = r.ReadByte(); var pa = new int[pn]; for (int k = 0; k < pn; k++) pa[k] = r.ReadByte();
                int uid = r.ReadInt32(); bool day = r.ReadBoolean(); bool ex = r.ReadBoolean();
                int si = r.ReadByte(); int cb = r.ReadSByte(); float hp = r.ReadSingle(), wt = r.ReadSingle(); int lk = r.ReadSByte();
                data.Add((ty, pa, uid, day, si, cb, hp, wt, lk, ex));
                if (!rebuild && jobs[i].uid != uid) rebuild = true;
            }
            if (rebuild) { ClearJobVisuals(); jobs.Clear(); foreach (var d in data) jobs.Add(MakeJob(d.ty, d.pa, d.day, d.uid)); }
            for (int i = 0; i < n; i++) { var d = data[i]; jobs[i].si = d.si; jobs[i].cb = d.cb; jobs[i].hp = d.hp; jobs[i].wt = d.wt; jobs[i].lockBy = d.lk; jobs[i].extra = d.ex; }
        }

        static bool SameInts(int[] a, int[] b) { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }

        // ---- what the jobs look like ----
        void ClearJobVisuals()
        {
            foreach (var j in jobs) { if (j.vis != null) Kill(j.vis); j.vis = null; j.visKey = ""; }
        }

        void UpdateJobVisuals()
        {
            if (jobRoot == null) jobRoot = Group("Jobs (runtime)", Vector3.zero, transform);
            PruneTasks3D();
            for (int ji = 0; ji < jobs.Count; ji++)
            {
                var j = jobs[ji]; var s = j.Cur;
                if (j.ty == JobType.Serve || (j.ty == JobType.RobotFix && (s == null || s.k != StepKind.Station))) { if (j.vis != null) Kill(j.vis); j.vis = null; j.visKey = ""; continue; }   // (the animatronic itself is the visual, NMRush.cs)
                if (s != null && s.k == StepKind.Station && Is3D(s.game)) { Station3DVisual(j); continue; }   // hands-on 3D task (NMStations)

                string key; Vector3 pos;
                JobStep shown = s;
                if (s == null) { shown = j.S[j.S.Count - 1]; key = j.ty == JobType.Kitchen ? "pizza-served" : ""; }
                else if (s.k == StepKind.Hold) key = j.ty == JobType.Mop ? "spill" : j.ty == JobType.Scrub ? "grime" : "dough-base";
                else if (s.k == StepKind.Station)
                    key = s.game == MgKind.Mop ? "spill" : s.game == MgKind.Scrub ? "grime" : s.game == MgKind.Pizza ? "dough-base" : s.game == MgKind.Trash ? "trash bag"
                        : s.game == MgKind.Busing || s.game == MgKind.Wash ? "dishes" : s.game == MgKind.Wiring ? "wire bundle" : "arcade-broken";
                else if (s.k == StepKind.Pick) key = s.item;
                else if (s.k == StepKind.Wait) key = "baking";
                else key = j.S[j.si - 1].item;   // a Drop: the item is being carried
                pos = shown.hasIp ? shown.ip : shown.at;
                if (key != j.visKey) { if (j.vis != null) Kill(j.vis); j.vis = key.Length > 0 ? MakeItem(key) : null; j.visKey = key; }
                if (j.vis == null) continue;
                var t = j.vis.transform;
                if (s != null && s.k == StepKind.Drop && j.cb >= 0 && HandsShowItem(j.cb)) { t.gameObject.SetActive(false); continue; }   // it's in the guard's hands
                if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                if (s != null && s.k == StepKind.Drop && j.cb >= 0)
                {
                    if (j.cb == me && (phase == Phase.Night || phase == Phase.Day)) { t.position = camTf.position + camTf.forward * 0.55f - camTf.up * 0.32f + camTf.right * 0.18f; t.rotation = camTf.rotation; }
                    else { var o = players[j.cb]; t.position = o.pos + Vector3.up * 1.05f + Quaternion.Euler(0, o.yaw, 0) * Vector3.forward * 0.45f; t.rotation = Quaternion.Euler(0, o.yaw, 0); }
                }
                else
                {
                    t.position = shown.hasIp ? pos : pos + Vector3.up * (FloorY(pos) + 0.01f);
                    t.rotation = shown.rot;
                }
                if (key == "spill" || key == "grime") { float left = 1f - j.hp * 0.85f; t.localScale = new Vector3(left, 1, left); }
            }
            // anything left over from a job that's gone (a Day Shift ticket that was finished or walked out)
            var live = new HashSet<GameObject>();
            foreach (var j in jobs) if (j.vis != null) live.Add(j.vis);
            for (int c = jobRoot.childCount - 1; c >= 0; c--) { var ch = jobRoot.GetChild(c).gameObject; if (!live.Contains(ch)) Kill(ch); }
        }


        GameObject MakeItem(string key)
        {
            var g = new GameObject(key);
            g.transform.SetParent(jobRoot, false);
            var t = g.transform;
            switch (key)
            {
                case "spill": Box(Vector3.up * 0.01f, new Vector3(1.2f, 0.01f, 0.95f), new Color(0.45f, 0.6f, 0.1f), false, t, PrimitiveType.Cylinder); break;
                case "grime": Box(Vector3.up * 0.01f, new Vector3(0.9f, 0.01f, 0.9f), new Color(0.16f, 0.11f, 0.05f), false, t, PrimitiveType.Cylinder); break;
                case "trash bag": Box(Vector3.up * 0.3f, new Vector3(0.5f, 0.6f, 0.5f), new Color(0.06f, 0.06f, 0.07f), false, t, PrimitiveType.Sphere); break;
                case "dishes":
                    for (int i = 0; i < 4; i++) Box(Vector3.up * (0.02f + i * 0.05f), new Vector3(0.34f, 0.02f, 0.34f), new Color(0.95f, 0.95f, 0.95f), false, t, PrimitiveType.Cylinder);
                    break;
                case "bus tub":
                    Box(Vector3.up * 0.09f, new Vector3(0.5f, 0.18f, 0.36f), new Color(.25f, .27f, .3f), false, t);
                    for (int i = 0; i < 3; i++) Box(Vector3.up * (0.19f + i * 0.03f), new Vector3(0.3f, 0.015f, 0.3f), new Color(0.95f, 0.95f, 0.95f), false, t, PrimitiveType.Cylinder);
                    break;
                case "servo": Box(Vector3.up * 0.1f, new Vector3(0.25f, 0.2f, 0.25f), new Color(0.5f, 0.5f, 0.55f), false, t); break;
                case "wire bundle": Box(Vector3.up * 0.06f, new Vector3(0.3f, 0.06f, 0.3f), new Color(0.85f, 0.2f, 0.15f), false, t, PrimitiveType.Cylinder); break;
                case "glass eye": Box(Vector3.up * 0.1f, Vector3.one * 0.18f, new Color(0.9f, 0.95f, 1f), false, t, PrimitiveType.Sphere); break;
                case "arcade-broken": Box(Vector3.zero, Vector3.one * 0.12f, new Color(1f, 0.85f, 0.3f), false, t, PrimitiveType.Sphere, true); break;   // a sparking screen

                case "dough": case "dough-base": Box(Vector3.up * 0.04f, new Vector3(0.4f, 0.04f, 0.4f), new Color(0.93f, 0.85f, 0.65f), false, t, PrimitiveType.Cylinder); break;
                case "sauce": Box(Vector3.up * 0.12f, new Vector3(0.2f, 0.12f, 0.2f), new Color(0.75f, 0.1f, 0.06f), false, t, PrimitiveType.Cylinder); break;
                case "cheese": Box(Vector3.up * 0.08f, new Vector3(0.28f, 0.16f, 0.2f), new Color(1f, 0.85f, 0.3f), false, t); break;
                case "raw pizza":
                case "baking":
                case "pizza":
                case "pizza-served":
                    Box(Vector3.up * 0.03f, new Vector3(0.6f, 0.03f, 0.6f), key == "raw pizza" ? new Color(0.95f, 0.8f, 0.4f) : new Color(0.85f, 0.45f, 0.15f), false, t, PrimitiveType.Cylinder);
                    if (key == "baking") Box(Vector3.up * 0.4f, Vector3.one * 0.4f, new Color(1f, 0.5f, 0.1f), false, t, PrimitiveType.Sphere, true);
                    break;
            }
            return g;
        }
    }
}
