using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // ROLES and THE KITCHEN: part of every Night Shift (this used to be the separate NIGHT RUSH mode).
    //  - Every night starts on the "Choose Your Role" cards (the clock waits). In co-op everyone has their own jobs:
    //      COOK        the kitchen: orders come in all night (main + side + drink on the tray, ring the bell) for tips,
    //                  and serving tonight's orders is on the checklist
    //      SECURITY    the guard chair is theirs: cameras, doors, the blind, lure, flick and flash. Peekers lean into the
    //                  kitchen: flash the KITCHEN camera (X) to drive one off (the cook can stare it down too)
    //      MAINTENANCE faults, repairs, the soundboard, the arcade, and tonight's broken animatronic: haul it off its
    //                  spot to Parts & Service and rewire it at the bench (a mistake can jolt it awake...)
    //      JANITOR     mop, scrub, trash runs, the recycling and bussing tables. When their list runs low, every order
    //                  the cook serves leaves a dirty table (an extra job for a tip)
    //    A role's jobs are only that guard's, unless nobody picked the role or that guard is knocked out.
    //  - The checklist is built from the roles that were picked. Solo: pick one role (your list is that role's), or
    //    ALL JOBS for the classic night.
    //  - Tips go into the team wallet when the night ends.
    // The host runs it; players send station clicks (cRush / rushAct / rushArg) like every other action.
    public partial class NMGame
    {
        // ---- roles ----
        public const int R_COOK = 0, R_SECURITY = 1, R_MAINT = 2, R_JANITOR = 3, R_ALL = 4;
        static readonly string[] ROLE_NAMES = { "COOK", "SECURITY", "MAINTENANCE", "JANITOR", "ALL JOBS" };
        static readonly string[] ROLE_TAGS = { "Run the kitchen", "Guard the office", "Fix what's broken", "Keep it clean", "The classic night" };
        static readonly string[][] ROLE_LINES =
        {
            new[] { "Orders come in all night", "Tray, bell, tips", "Serving them is on the list" },
            new[] { "The guard chair is yours", "Cams, doors, lure, flash", "Flash kitchen peekers (X)" },
            new[] { "Faults, repairs, the arcade", "Tonight: a broken animatronic", "Haul it to Parts & Service" },
            new[] { "Mop, scrub, trash, recycling", "Bus the tables", "Diners leave dirty tables" },
            new[] { "You do every job", "No kitchen orders", "Solo only" },
        };
        static readonly Color[] ROLE_COLS = { new Color(0.86f, 0.32f, 0.2f), new Color(0.2f, 0.38f, 0.78f), new Color(0.92f, 0.62f, 0.14f), new Color(0.2f, 0.62f, 0.4f), new Color(0.45f, 0.45f, 0.5f) };

        // ---- stations ----
        const int S_TRASH = 0, S_BOX_B = 1, S_BOX_N = 2, S_DOUGH = 3, S_BOARD = 4, S_SAUCE = 5, S_OVEN = 6, S_ROLLER = 7, S_MICRO = 8,
                  S_BEANS = 9, S_CORN = 10, S_CUPS = 11, S_FOUNTAIN = 12, S_TRAY = 13, S_BELL = 14, S_COUNT = 15;
        const int A_SAUCE_CYCLE = 20, A_CODE = 21, A_ROLE = 100;
        static readonly string[] SAUCES = { "cheese", "guac", "hot" };
        static readonly Color[] SAUCE_COLS = { new Color(1f, 0.82f, 0.3f), new Color(0.45f, 0.75f, 0.25f), new Color(0.85f, 0.18f, 0.1f) };
        const float BAKE = 6f, BURN = 28f, ROLL = 3f, MICRO = 5f, POUR = 3f;

        // every station's place (old map coordinates, through V): the build and the rush jobs both use this table, so a
        // guest rebuilds the same job steps from just the station's id
        struct RushDef
        {
            public int id; public string name; public float x, z, standZ, y; public Vector3 size; public Color col;
            public RushDef(int id, string name, float x, float z, Vector3 size, Color col, float standZ, float y = -1f)
            { this.id = id; this.name = name; this.x = x; this.z = z; this.size = size; this.col = col; this.standZ = standZ; this.y = y; }
        }
        const float RUSH_TOP = 0.945f;   // the kitchen counters' tops
        static readonly RushDef[] RUSH_DEFS =
        {
            // the cooking line (the long counter on the south wall): stand at z -24.55
            new RushDef(S_DOUGH, "DOUGH", 9.2f, -25.6f, new Vector3(0.36f, 0.2f, 0.3f), new Color(0.88f, 0.78f, 0.56f), -24.55f, 1.15f),   // (on the old dough tray)
            new RushDef(S_OVEN, "OVEN", 10.5f, -25.65f, new Vector3(0.7f, 0.42f, 0.5f), new Color(0.27f, 0.27f, 0.29f), -24.55f),
            new RushDef(S_BOARD, "BOARD", 11.55f, -25.6f, new Vector3(0.45f, 0.05f, 0.35f), new Color(0.6f, 0.48f, 0.29f), -24.55f),
            new RushDef(S_SAUCE, "SAUCE GUN", 12.3f, -25.6f, new Vector3(0.24f, 0.2f, 0.14f), new Color(0.75f, 0.25f, 0.19f), -24.55f),
            new RushDef(S_ROLLER, "ROLLER", 13.0f, -25.6f, new Vector3(0.42f, 0.22f, 0.32f), new Color(0.33f, 0.33f, 0.35f), -24.55f),
            new RushDef(S_MICRO, "MICROWAVE", 13.85f, -25.62f, new Vector3(0.5f, 0.32f, 0.4f), new Color(0.55f, 0.55f, 0.57f), -24.55f),
            // the freezer's door (the tall unit at the line's east end)
            new RushDef(S_BOX_B, "BURRITO BOXES", 16.6f, -24.82f, new Vector3(0.7f, 0.45f, 0.03f), new Color(0.23f, 0.42f, 0.6f), -24.0f, 1.35f),
            new RushDef(S_BOX_N, "NACHOS BOXES", 16.6f, -24.82f, new Vector3(0.7f, 0.45f, 0.03f), new Color(0.42f, 0.35f, 0.16f), -24.0f, 0.75f),
            // the prep island (the pass): stand on its north side
            new RushDef(S_CUPS, "CUPS", 11.6f, -21.8f, new Vector3(0.2f, 0.24f, 0.2f), new Color(0.87f, 0.87f, 0.93f), -20.75f),
            new RushDef(S_FOUNTAIN, "SODA", 12.05f, -21.85f, new Vector3(0.36f, 0.5f, 0.3f), new Color(0.29f, 0.48f, 0.54f), -20.75f),
            new RushDef(S_TRAY, "TRAY", 12.65f, -21.8f, new Vector3(0.55f, 0.03f, 0.38f), new Color(0.35f, 0.35f, 0.38f), -20.75f),
            new RushDef(S_BELL, "BELL", 13.2f, -21.8f, new Vector3(0.16f, 0.1f, 0.16f), new Color(0.82f, 0.63f, 0.13f), -20.75f),
            new RushDef(S_BEANS, "BEANS", 13.7f, -21.8f, new Vector3(0.3f, 0.25f, 0.3f), new Color(0.48f, 0.29f, 0.16f), -20.75f),
            new RushDef(S_CORN, "CORN", 14.25f, -21.8f, new Vector3(0.3f, 0.25f, 0.3f), new Color(0.85f, 0.69f, 0.19f), -20.75f),
            new RushDef(S_TRASH, "TRASH", 15.2f, -21.8f, new Vector3(0.4f, 0.6f, 0.4f), new Color(0.13f, 0.13f, 0.13f), -20.9f, 0.3f),
        };
        static RushDef RDef(int id) { foreach (var d in RUSH_DEFS) if (d.id == id) return d; return RUSH_DEFS[0]; }
        static Vector3 RAt(RushDef d) => V(d.x, d.y < 0 ? RUSH_TOP + d.size.y / 2 : d.y, d.z);
        static Vector3 RFloor(RushDef d) => V(d.x, d.standZ);

        // ---- the roles' own checklist jobs (NMJobs.cs builds their steps through here) ----
        static readonly Vector3 ROBOT_SPOT = new Vector3(0.9f, 0f, 0.6f);   // where the broken animatronic is propped, from the bench
        List<JobStep> RoleJobSteps(JobType ty, int[] pa)
        {
            var S = new List<JobStep>();
            if (ty == JobType.Serve)   // one step per order (the host ticks them off as the cook serves): never worked by hand
            {
                var at = RFloor(RDef(S_TRAY));
                int n = Mathf.Clamp(pa.Length > 0 ? pa[0] : 3, 1, 20);
                for (int k = 0; k < n; k++) S.Add(new JobStep { k = StepKind.Wait, at = at, lab = "serve an order", r = 0f });
                return S;
            }
            // RobotFix: carry the broken animatronic off its spot to Parts & Service, then rewire it at the bench
            int bi = Mathf.Clamp(pa.Length > 0 ? pa[0] : 0, 0, Mathf.Max(0, bots.Count - 1));
            string nm = bots.Count > 0 ? DisplayName(bots[bi].def) : "animatronic";
            var home = bots.Count > 0 && homes.ContainsKey(bots[bi].def.id) ? homes[bots[bi].def.id].p : benchAt;
            S.Add(Pick(home, "broken " + nm, 2.2f));
            S.Add(Drop(benchAt, "Parts & Service (the repair bench)", 2.3f));
            S.Add(Show(Station(MgKind.Wiring, benchAt + ROBOT_SPOT * 0.5f), V(-12.2f, .95f, -22.2f)));
            return S;
        }


        class RushStation
        {
            public int id, role; public string name; public Vector3 at, size, stand; public Color col;
            public Transform tf; public TextMesh label;
        }
        readonly List<RushStation> rushSt = new List<RushStation>();

        // ---- the host's state (sent to everyone) ----
        [System.NonSerialized] public bool rolePick;   // the role cards are up (the night's clock waits)
        [System.NonSerialized] public bool kitchenOn;  // somebody is the COOK tonight: orders and peekers
        sbyte brokenBot = -1;                          // tonight's broken animatronic (MAINTENANCE), -1 none
        byte rushStreak, rushServed, rushShoos, rushWrongs;
        float rushOrderAge, rushNextOrder, peekNext; int rushTips;
        byte orderMain, orderSide; bool orderOn;
        byte trayMain, traySide, trayDrink;
        byte boardSt, boardFlat, boardSauce, gunSauce;      // board: 0 empty, 1 raw dough, 2 flat, 3 sauced
        bool ovenOn, rollOn; float ovenT, rollT; byte ovenSauce, rollSauce;
        byte mwSt, mwKind; short mwCode; float mwT;         // microwave: 0 empty, 1 waiting for the code, 2 cooking, 3 done
        byte ftSt; float ftT;                                // fountain: 0 empty, 1 pouring, 2 done
        sbyte peekSpot = -1; float peekT, peekProg, peekWait;
        readonly sbyte[] rushRole = { -1, -1, -1, -1 };
        readonly int[] rushHand = new int[MAXP];
        readonly int[] rushSayN = new int[MAXP];
        readonly string[] rushSay = { "", "", "", "" };
        bool rushPaid;

        // ---- items: type | sub << 4 | flags | code << 8 ----
        const int I_DOUGH = 1, I_RAW = 2, I_BAKED = 3, I_BOX = 4, I_MEAL = 5, I_LADLE = 6, I_CUP = 7, I_SODA = 8;
        const int F_BURNT = 64, F_ROLLED = 128;
        static int Item(int t, int sub = 0, int flags = 0, int code = 0) => t | (sub << 4) | flags | (code << 8);
        static int ITy(int it) => it & 15;
        static int ISub(int it) => (it >> 4) & 3;
        static int ICode(int it) => it >> 8;
        static bool IHas(int it, int f) => (it & f) != 0;
        // a finished main: 1-3 pizza (sauce), 4-6 pizzarito, 7 burrito meal, 8 nachos meal, 9 burnt
        static int MainOf(int it)
        {
            if (ITy(it) == I_BAKED) return IHas(it, F_BURNT) ? 9 : IHas(it, F_ROLLED) ? 4 + ISub(it) : 1 + ISub(it);
            if (ITy(it) == I_MEAL) return 7 + ISub(it);
            return 0;
        }
        static string MainName(int m) => m >= 1 && m <= 3 ? SAUCES[m - 1] + " pizza" : m >= 4 && m <= 6 ? SAUCES[m - 4] + " pizzarito" : m == 7 ? "burrito meal" : m == 8 ? "nachos meal" : m == 9 ? "burnt pizza" : "-";
        static string SideName(int s) => s == 1 ? "beans" : s == 2 ? "corn" : "-";
        static string ItemName(int it)
        {
            switch (ITy(it))
            {
                case I_DOUGH: return "dough";
                case I_RAW: return "raw " + SAUCES[ISub(it)] + " pizza";
                case I_BAKED: return MainName(MainOf(it));
                case I_BOX: return (ISub(it) == 0 ? "burrito" : "nachos") + " box (code " + ICode(it) + ")";
                case I_MEAL: return MainName(MainOf(it));
                case I_LADLE: return "a ladle of " + (ISub(it) == 0 ? "beans" : "corn");
                case I_CUP: return "an empty cup";
                case I_SODA: return "a soda";
            }
            return "nothing";
        }

        // ================= the night's start (host) =================
        // (from HostStartNight) the role cards come up; the clock waits until the host starts
        void RolesNightStart()
        {
            rolePick = true; prepOn = false; kitchenOn = false; brokenBot = -1; rushPaid = false;
            rushTips = 0; rushStreak = rushServed = rushShoos = rushWrongs = 0;
            rushOrderAge = 0; rushNextOrder = 8f;
            orderMain = orderSide = 0; orderOn = false; trayMain = traySide = trayDrink = 0;
            boardSt = boardFlat = boardSauce = gunSauce = 0; ovenOn = rollOn = false; ovenT = rollT = 0; ovenSauce = rollSauce = 0;
            mwSt = mwKind = 0; mwCode = 0; mwT = 0; ftSt = 0; ftT = 0;
            peekSpot = -1; peekT = peekProg = 0; peekWait = 30f;
            for (int i = 0; i < MAXP; i++)
            {
                rushHand[i] = 0;
                if (!players[i].active) rushRole[i] = -1;
                else if (Coop && rushRole[i] == R_ALL) rushRole[i] = -1;   // ALL JOBS is solo only
            }
            if (Coop)   // two guards can't keep the same role from last night
                for (int i = 0; i < MAXP; i++) for (int k = 0; k < i; k++) if (rushRole[i] >= 0 && rushRole[k] == rushRole[i]) rushRole[i] = -1;
        }

        bool RoleIn(int r) { for (int i = 0; i < MAXP; i++) if (players[i].active && rushRole[i] == r) return true; return false; }
        bool ClassicNight => !Coop && rushRole[me] == R_ALL;

        // (host, the START button) everyone has a role: build tonight's checklist from them and go
        void RolesBegin()
        {
            if (!isHost || !rolePick) return;
            for (int i = 0; i < MAXP; i++) if (players[i].active && rushRole[i] < 0) return;
            rolePick = false;
            if (!ClassicNight)
            {
                kitchenOn = RoleIn(R_COOK);
                if (RoleIn(R_MAINT) && bots.Count > 0)
                {
                    brokenBot = (sbyte)Random.Range(0, bots.Count);
                    var b = bots[brokenBot]; b.ai = 0; b.st = "home"; b.going = false; b.mv = 0;   // it's off tonight, until it's fixed
                }
                GenRoleJobs();
            }
            int k = 0;
            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i]; if (!p.active) continue;
                var ps = RoleSpot(rushRole[i], k++) + Vector3.up * 0.05f;
                p.spawnPos = ps; p.spawnN++; p.pos = ps;
            }
            prepOn = true; for (int i = 0; i < MAXP; i++) prepReady[i] = false;   // free roam first (NMSupplies.cs)
            Announce("Free roam: restock your supplies, then press ENTER when you're ready");
        }

        Vector3 RoleSpot(int r, int k)
        {
            var off = new Vector3(0.4f * (k % 2), 0, 0.35f * (k / 2));
            if (r == R_COOK) return V(11.6f, -24.55f) + off;
            if (r == R_MAINT) return benchAt + new Vector3(0, 0, -0.9f) + off;
            return SpawnPoint(k);   // SECURITY and JANITOR start in the office
        }

        // tonight's checklist, from the roles that were picked
        void GenRoleJobs()
        {
            jobs.Clear(); doneOrder.Clear();
            if (RoleIn(R_JANITOR))
            {
                var sp = Shuffled(spills.Count); var gr = Shuffled(grime.Count); var bg = Shuffled(bags.Count); var tb = Shuffled(tables.Count);
                int nm = Random.Range(1, 3), ns = Random.Range(0, 3), nt = Random.Range(1, 3), nb = Random.Range(1, 3);
                for (int i = 0; i < nm && i < sp.Count; i++) jobs.Add(MakeJob(JobType.Mop, new[] { sp[i] }));
                for (int i = 0; i < ns && i < gr.Count; i++) jobs.Add(MakeJob(JobType.Scrub, new[] { gr[i] }));
                for (int i = 0; i < nt && i < bg.Count; i++) jobs.Add(MakeJob(JobType.Trash, new[] { bg[i] }));
                for (int i = 0; i < nb && i < tb.Count; i++) jobs.Add(MakeJob(JobType.Bus, new[] { tb[i] }));
                if (Random.value < 0.5f) jobs.Add(MakeJob(JobType.Sort, new[] { Random.Range(0, Mathf.Max(1, sortAts.Count)) }));
            }
            if (RoleIn(R_MAINT))
            {
                if (brokenBot >= 0) jobs.Add(MakeJob(JobType.RobotFix, new[] { (int)brokenBot }));
                var pt = Shuffled(parts.Count);
                if (Random.value < 0.6f && pt.Count >= 3) jobs.Add(MakeJob(JobType.Repair, new[] { pt[0], pt[1], pt[2] }));
                if (Random.value < 0.5f) jobs.Add(MakeJob(JobType.Patch, new[] { 0 }));
                if (Random.value < 0.5f && arcadeSpots.Count > 0) jobs.Add(MakeJob(JobType.Arcade, new[] { Random.Range(0, arcadeSpots.Count) }));
            }
            if (RoleIn(R_COOK)) jobs.Add(MakeJob(JobType.Serve, new[] { 2 + night }));   // night 1: 3 orders ... night 6: 8
        }

        void NewOrder()
        {
            int pool = night <= 1 ? 5 : 8;   // the first night has no pizzaritos
            int pick = Random.Range(0, pool);
            orderMain = (byte)(night <= 1 ? (pick < 3 ? 1 + pick : 7 + (pick - 3)) : 1 + pick);
            orderSide = (byte)Random.Range(1, 3);
            orderOn = true; rushOrderAge = 0;
        }

        // ================= the host's step (from SimStep, and while the role cards are up) =================
        void RolesStep(float dt)
        {
            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i]; if (!p.active) continue;
                if (p.cRush != p.aRush) { p.aRush = p.cRush; RushAct(i, p.rushAct, p.rushArg); }
                if (p.ko > 0) supHand[i] = 0;   // knocked out: the crate's dropped
            }
            if (phase != Phase.Night || rolePick) return;   // (by day only the supply actions run)
            if (prepOn) { PrepStep(); return; }   // the free roam (NMSupplies.cs)
            RobotHaul();
            if (!kitchenOn) return;
            if (orderOn) rushOrderAge += dt;
            else if ((rushNextOrder -= dt) <= 0) NewOrder();
            if (ovenOn) ovenT += dt;
            if (rollOn) rollT += dt;
            if (mwSt == 2 && (mwT += dt) >= MICRO) mwSt = 3;
            if (ftSt == 1 && (ftT += dt) >= POUR) ftSt = 2;
            RushPeekers(dt);
        }

        // the broken animatronic goes where MAINTENANCE takes it (it's off: the bots' brain leaves it alone)
        void RobotHaul()
        {
            if (brokenBot < 0 || brokenBot >= bots.Count) return;
            var b = bots[brokenBot];
            Job j = null; foreach (var q in jobs) if (q.ty == JobType.RobotFix) j = q;
            var home = homes[b.def.id];
            if (j == null || j.si == 0) { b.pos = home.p; b.yaw = home.yaw; }
            else if (j.si == 1 && j.cb >= 0) { var c = players[j.cb]; var fw = Quaternion.Euler(0, c.yaw, 0) * Vector3.forward; b.pos = c.pos - fw * 0.9f; b.pos.y = 0; b.yaw = c.yaw; }
            else { b.pos = benchAt + ROBOT_SPOT; b.yaw = 180f; }
            b.mv = 0; b.st = "home";
        }

        // (host, from StationMistake) a slip while rewiring the broken animatronic can jolt it awake
        bool RobotJolt(int slot)
        {
            foreach (var j in jobs)
            {
                if (j.ty != JobType.RobotFix || j.lockBy != slot) continue;
                if (Random.value > 0.3f) return false;
                var p = players[slot];
                p.ko = KO_TIME; p.work = -1; j.lockBy = -1; j.hp = 0;
                Announce("The broken " + (brokenBot >= 0 ? DisplayName(bots[brokenBot].def) : "animatronic") + " jolted awake and grabbed " + PName(slot) + "!");
                return true;
            }
            return false;
        }

        // (host, from RushRing) an order went out: tick the checklist, and maybe leave a dirty table for the janitor
        void OrderServed()
        {
            for (int ji = 0; ji < jobs.Count; ji++)
            {
                var j = jobs[ji];
                if (j.ty != JobType.Serve || j.Done) continue;
                j.si++; JobAdvance(j, ji);
                break;
            }
            if (!RoleIn(R_JANITOR) || tables.Count == 0) return;
            int open = 0; var used = new HashSet<int>();
            foreach (var j in jobs)
            {
                if (j.Done || JobRole(j) != R_JANITOR) continue;
                open++; if (j.ty == JobType.Bus) used.Add(j.pa[0]);
            }
            if (open >= 2) return;
            var free = new List<int>(); for (int t = 0; t < tables.Count; t++) if (!used.Contains(t)) free.Add(t);
            if (free.Count == 0) return;
            var nj = MakeJob(JobType.Bus, new[] { free[Random.Range(0, free.Count)] }); nj.extra = true;
            jobs.Add(nj);
            Announce("A diner left a messy table · JANITOR: bus it for a tip");
        }

        // (host, from JobAdvance) an extra job (a dirty table) was finished: a tip, not the checklist
        void ExtraDone(Job j) { rushTips += 4; Announce("Table bussed · +$4 tip"); }

        // (host, when the night ends) the tips go into the team wallet (NMDay.cs), the cook's tickets too
        void RushPay()
        {
            rushPaid = true;
            if (rushTips <= 0) return;
            money += rushTips; SaveWallet();
            for (int i = 0; i < MAXP; i++) if (players[i].active) players[i].tix += rushServed + rushTips / 10;
            Announce("Tonight's tips: +$" + rushTips + " to the team wallet");
        }

        void RushSay(int i, string s) { rushSay[i] = s; rushSayN[i]++; }

        // ---- everyone has their own jobs: only that role's guard, unless nobody has it or they're knocked out ----
        bool RoleUp(int r) { for (int i = 0; i < MAXP; i++) if (players[i].active && players[i].ko <= 0 && rushRole[i] == r) return true; return false; }
        public bool MayRole(int i, int r) => phase != Phase.Night || rushRole[i] == r || !RoleUp(r);
        bool RushMayCook(int i) => MayRole(i, R_COOK);
        int JobRole(Job j)
        {
            switch (j.ty)
            {
                case JobType.Mop: case JobType.Scrub: case JobType.Trash: case JobType.Bus: case JobType.Sort: return R_JANITOR;
                case JobType.Repair: case JobType.Arcade: case JobType.Patch: case JobType.RobotFix: return R_MAINT;
                case JobType.Fault: return j.pa[0] == F_CAMS_W || j.pa[0] == F_CAMS_E ? R_SECURITY : R_MAINT;   // the cameras are fixed from the chair
                case JobType.Kitchen: case JobType.Serve: return R_COOK;
            }
            return -1;
        }
        public bool MayJob(int i, Job j) { int r = JobRole(j); return r < 0 || MayRole(i, r); }

        void RushAct(int i, int act, int arg)
        {
            if (act >= A_ROLE && act < A_ROLE + 5)
            {
                if (!rolePick) return;
                int r = act - A_ROLE;
                if (r == R_ALL && Coop) return;   // ALL JOBS is solo only
                for (int k = 0; k < MAXP; k++) if (k != i && players[k].active && rushRole[k] == r && Coop) { RushSay(i, ROLE_NAMES[r] + " is taken"); return; }
                rushRole[i] = (sbyte)r; return;
            }
            if (SupplyAct(i, act, arg)) return;   // taking stock, stocking a station, ready (NMSupplies.cs)
            if (rolePick || prepOn || !kitchenOn || phase != Phase.Night) return;
            var p = players[i]; if (p.ko > 0) return;
            if (!RushMayCook(i)) { RushSay(i, "That's the COOK's station."); return; }
            int h = rushHand[i];
            void Full() => RushSay(i, "Your hands are full.");
            switch (act)
            {
                case A_SAUCE_CYCLE: gunSauce = (byte)((gunSauce + 1) % 3); RushSay(i, "Sauce gun: " + SAUCES[gunSauce]); return;
                case A_CODE:
                    if (mwSt != 1) return;
                    if (arg == mwCode) { mwSt = 2; mwT = 0; RushSay(i, "Cooking..."); } else RushSay(i, "Wrong code!");
                    return;
                case S_TRASH:
                    if (h != 0) { rushHand[i] = 0; RushSay(i, "Dumped."); }
                    else if (trayMain != 0 || traySide != 0 || trayDrink != 0) { trayMain = traySide = trayDrink = 0; RushSay(i, "Tray dumped."); }
                    return;
                case S_BOX_B: case S_BOX_N:
                    if (h != 0) { Full(); return; }
                    if (!KitchenTake(i, act)) return;
                    rushHand[i] = Item(I_BOX, act == S_BOX_B ? 0 : 1, 0, Random.Range(100, 1000)); RushSay(i, "Took a " + (act == S_BOX_B ? "burrito" : "nachos") + " box."); return;
                case S_DOUGH: if (h != 0) { Full(); return; } if (!KitchenTake(i, act)) return; rushHand[i] = Item(I_DOUGH); return;
                case S_BOARD:
                    if (boardSt == 0) { if (ITy(h) == I_DOUGH) { boardSt = 1; boardFlat = 0; rushHand[i] = 0; RushSay(i, "Click the board to flatten it."); } else RushSay(i, "Put dough on the board."); }
                    else if (boardSt == 1) { if (h == 0) { if (++boardFlat >= 4) { boardSt = 2; RushSay(i, "Flat! Sauce it with the sauce gun."); } } else Full(); }
                    else if (boardSt == 2) RushSay(i, "Sauce it: click the SAUCE GUN (C changes the sauce).");
                    else { if (h == 0) { rushHand[i] = Item(I_RAW, boardSauce); boardSt = 0; } else Full(); }
                    return;
                case S_SAUCE:
                    if (boardSt == 2) { boardSt = 3; boardSauce = gunSauce; RushSay(i, SAUCES[gunSauce] + " sauce on."); }
                    else { gunSauce = (byte)((gunSauce + 1) % 3); RushSay(i, "Sauce gun: " + SAUCES[gunSauce]); }
                    return;
                case S_OVEN:
                    if (ITy(h) == I_RAW) { if (ovenOn) { RushSay(i, "The oven is full."); return; } ovenOn = true; ovenT = 0; ovenSauce = (byte)ISub(h); rushHand[i] = 0; RushSay(i, "Baking..."); }
                    else if (h == 0 && !ovenOn && boardSt == 3) { ovenOn = true; ovenT = 0; ovenSauce = boardSauce; boardSt = 0; RushSay(i, "Baking..."); }
                    else if (h == 0 && ovenOn) { if (ovenT < BAKE) { RushSay(i, "Still baking..."); return; } rushHand[i] = Item(I_BAKED, ovenSauce, ovenT > BURN ? F_BURNT : 0); ovenOn = false; RushSay(i, ovenT > BURN ? "It's burnt! Trash it." : "Baked!"); }
                    else if (h != 0) RushSay(i, "That doesn't go in the oven.");
                    return;
                case S_ROLLER:
                    if (ITy(h) == I_BAKED && !IHas(h, F_ROLLED) && !IHas(h, F_BURNT)) { if (rollOn) { RushSay(i, "The roller is busy."); return; } rollOn = true; rollT = 0; rollSauce = (byte)ISub(h); rushHand[i] = 0; RushSay(i, "Rolling it up..."); }
                    else if (h == 0 && rollOn) { if (rollT < ROLL) { RushSay(i, "Still rolling..."); return; } rushHand[i] = Item(I_BAKED, rollSauce, F_ROLLED); rollOn = false; RushSay(i, "Pizzarito!"); }
                    else RushSay(i, "Feed a baked pizza into the roller.");
                    return;
                case S_MICRO:
                    if (mwSt == 0) { if (ITy(h) == I_BOX) { mwKind = (byte)ISub(h); mwCode = (short)ICode(h); mwSt = 1; rushHand[i] = 0; RushSay(i, "Type the box's code: " + mwCode); } else RushSay(i, "Put a frozen box in."); }
                    else if (mwSt == 1) RushSay(i, "Type the code " + mwCode + " on the keypad.");
                    else if (mwSt == 2) RushSay(i, "Still cooking...");
                    else { if (h != 0) { Full(); return; } rushHand[i] = Item(I_MEAL, mwKind); mwSt = 0; RushSay(i, "Hot meal!"); }
                    return;
                case S_BEANS: case S_CORN:
                    if (h == 0) { if (KitchenTake(i, act)) rushHand[i] = Item(I_LADLE, act == S_BEANS ? 0 : 1); }
                    else if (ITy(h) == I_LADLE) rushHand[i] = 0;
                    else Full();
                    return;
                case S_CUPS: if (h != 0) { Full(); return; } if (!KitchenTake(i, act)) return; rushHand[i] = Item(I_CUP); return;
                case S_FOUNTAIN:
                    if (ITy(h) == I_CUP && ftSt == 0) { ftSt = 1; ftT = 0; rushHand[i] = 0; RushSay(i, "Pouring..."); }
                    else if (h == 0 && ftSt == 2) { rushHand[i] = Item(I_SODA); ftSt = 0; }
                    else if (ftSt == 1) RushSay(i, "Still pouring...");
                    else RushSay(i, "Put a cup under it.");
                    return;
                case S_TRAY:
                    {
                        if (h == 0) return;
                        int m = MainOf(h);
                        if (ITy(h) == I_BAKED || ITy(h) == I_MEAL) { if (trayMain != 0) { RushSay(i, "There's already a main."); return; } trayMain = (byte)m; }
                        else if (ITy(h) == I_LADLE) { if (traySide != 0) { RushSay(i, "There's already a side."); return; } traySide = (byte)(ISub(h) + 1); }
                        else if (ITy(h) == I_SODA) { if (trayDrink != 0) { RushSay(i, "There's already a drink."); return; } trayDrink = 1; }
                        else { RushSay(i, ITy(h) == I_RAW ? "Bake it first." : "That doesn't go on the tray."); return; }
                        rushHand[i] = 0;
                        return;
                    }
                case S_BELL: RushRing(i); return;
            }
        }

        void RushRing(int i)
        {
            if (!orderOn) return;
            if (trayMain == 0 || traySide == 0 || trayDrink == 0) { RushSay(i, "The tray isn't complete."); return; }
            if (trayMain == orderMain && traySide == orderSide)
            {
                int tip = 5 + Mathf.Max(0, Mathf.RoundToInt((60f - rushOrderAge) / 4f)) + rushStreak * 2;
                rushTips += tip; rushStreak++; rushServed++;
                trayMain = traySide = trayDrink = 0; orderOn = false;
                rushNextOrder = Random.Range(6f, 12f);
                Announce("Order up! +$" + tip + " tip" + (rushStreak > 1 ? "  ·  streak x" + rushStreak : ""));
                OrderServed();
            }
            else
            {
                rushStreak = 0; rushWrongs++;
                Announce("\"That's not my order!\" Dump the tray in the TRASH and remake it.");
            }
        }

        // ---- the peekers: crank at the hall door / the freezer door, skitter at the ceiling vent ----
        Vector3 PeekShown(int s) => s == 0 ? VR(0.05f, 0, -33f) : s == 1 ? VR(5.25f, 0, -27.05f) : VR(2.5f, 2.62f, -29.2f);
        Vector3 PeekHidden(int s) => s == 0 ? VR(-0.7f, 0, -33f) : s == 1 ? VR(5.25f, 0, -26.3f) : VR(2.5f, 3.5f, -29.2f);
        Vector3 PeekEye(int s) => s == 2 ? PeekShown(2) + Vector3.up * 0.1f : PeekShown(s) + Vector3.up * 1.55f;
        static readonly string[] PEEK_WHERE = { "the hall door", "the freezer door", "the ceiling vent" };
        int KitchenRoom => RoomAt(RFloor(RDef(S_TRAY)));
        bool InKitchen(Vector3 p) => RoomAt(p) == KitchenRoom;

        void RushPeekers(float dt)
        {
            if (peekSpot < 0)
            {
                if ((peekWait -= dt) > 0) return;
                peekSpot = (sbyte)Random.Range(0, 3); peekT = 0; peekProg = 0;
                Announce("Something's peeking into the kitchen from " + PEEK_WHERE[peekSpot] + "! SECURITY: flash the KITCHEN camera");
                return;
            }
            peekT += dt;
            var eye = PeekEye(peekSpot);
            for (int i = 0; i < MAXP; i++)   // a guard in the kitchen can stare it down
            {
                var p = players[i]; if (!p.active || p.ko > 0 || seatedBy == i) continue;
                var from = p.pos + Vector3.up * 1.6f;
                var to = eye - from; if (to.magnitude > 15f) continue;
                var fwd = Quaternion.Euler(p.rushPitch, p.yaw, 0) * Vector3.forward;
                if (Vector3.Angle(fwd, to) < 10f) peekProg += dt;
            }
            if (peekProg >= 1f) { PeekGone("It slunk away from " + PEEK_WHERE[peekSpot] + "."); return; }
            if (peekT >= 14f - night)
            {
                // it gets the nearest guard in the kitchen, or wrecks the tray if nobody's there
                int best = -1; float bd = float.MaxValue;
                for (int i = 0; i < MAXP; i++) { var p = players[i]; if (!p.active || p.ko > 0 || seatedBy == i || !InKitchen(p.pos)) continue; float d = (p.pos - eye).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
                string who = PeekName(peekSpot);
                peekSpot = -1; peekWait = Random.Range(25f, 45f) - night * 2f;
                if (best >= 0)
                {
                    var p = players[best]; p.ko = KO_TIME; p.work = -1; JobsOnKO(best);
                    Announce(who + " got " + PName(best) + " in the kitchen!");
                }
                else { trayMain = traySide = trayDrink = 0; rushStreak = 0; Announce(who + " wrecked the tray in the empty kitchen!"); }
            }
        }

        void PeekGone(string why)
        {
            rushShoos++; Announce(why);
            peekSpot = -1; peekWait = Random.Range(25f, 45f) - night * 2f;
        }

        // (host, from CamFlash) SECURITY flashed a camera: a peeker in that room bolts
        void RushFlash(int room)
        {
            if (!kitchenOn || peekSpot < 0 || room != KitchenRoom) return;
            PeekGone("The camera flash sent " + PeekName(peekSpot) + " running!");
        }

        string PName(int i) => players[i].name != null && players[i].name.Length > 0 ? players[i].name : "a guard";
        string PeekName(int s)
        {
            string id = s == 2 ? "skitter" : "crank";
            var c = cast != null ? cast.Get(id) : null;
            if (c != null && !string.IsNullOrWhiteSpace(c.displayName)) return c.displayName;
            return char.ToUpper(id[0]) + id.Substring(1);
        }

        // ================= sync =================
        void WriteRush(BinaryWriter w)
        {
            w.Write(rolePick); w.Write(kitchenOn); w.Write(brokenBot);
            w.Write(prepOn); w.Write(stock); for (int i = 0; i < MAXP; i++) { w.Write(supHand[i]); w.Write(prepReady[i]); }
            w.Write(rushTips); w.Write(rushStreak); w.Write(rushServed); w.Write(rushShoos); w.Write(rushWrongs);
            w.Write(orderMain); w.Write(orderSide); w.Write(orderOn); w.Write(rushOrderAge);
            w.Write(trayMain); w.Write(traySide); w.Write(trayDrink);
            w.Write(boardSt); w.Write(boardFlat); w.Write(boardSauce); w.Write(gunSauce);
            w.Write(ovenOn); w.Write(ovenT); w.Write(ovenSauce); w.Write(rollOn); w.Write(rollT); w.Write(rollSauce);
            w.Write(mwSt); w.Write(mwKind); w.Write(mwCode); w.Write(mwT); w.Write(ftSt); w.Write(ftT);
            w.Write(peekSpot); w.Write(peekT); w.Write(peekProg);
            for (int i = 0; i < MAXP; i++) { w.Write(rushRole[i]); w.Write(rushHand[i]); w.Write(rushSayN[i]); w.Write(rushSay[i] ?? ""); }
        }

        void ReadRush(BinaryReader r)
        {
            rolePick = r.ReadBoolean(); kitchenOn = r.ReadBoolean(); brokenBot = r.ReadSByte();
            prepOn = r.ReadBoolean(); var sk = r.ReadBytes(stock.Length); System.Array.Copy(sk, stock, sk.Length); for (int i = 0; i < MAXP; i++) { supHand[i] = r.ReadByte(); prepReady[i] = r.ReadBoolean(); }
            rushTips = r.ReadInt32(); rushStreak = r.ReadByte(); rushServed = r.ReadByte(); rushShoos = r.ReadByte(); rushWrongs = r.ReadByte();
            orderMain = r.ReadByte(); orderSide = r.ReadByte(); orderOn = r.ReadBoolean(); rushOrderAge = r.ReadSingle();
            trayMain = r.ReadByte(); traySide = r.ReadByte(); trayDrink = r.ReadByte();
            boardSt = r.ReadByte(); boardFlat = r.ReadByte(); boardSauce = r.ReadByte(); gunSauce = r.ReadByte();
            ovenOn = r.ReadBoolean(); ovenT = r.ReadSingle(); ovenSauce = r.ReadByte(); rollOn = r.ReadBoolean(); rollT = r.ReadSingle(); rollSauce = r.ReadByte();
            mwSt = r.ReadByte(); mwKind = r.ReadByte(); mwCode = r.ReadInt16(); mwT = r.ReadSingle(); ftSt = r.ReadByte(); ftT = r.ReadSingle();
            peekSpot = r.ReadSByte(); peekT = r.ReadSingle(); peekProg = r.ReadSingle();
            for (int i = 0; i < MAXP; i++) { rushRole[i] = r.ReadSByte(); rushHand[i] = r.ReadInt32(); rushSayN[i] = r.ReadInt32(); rushSay[i] = r.ReadString(); }
        }

        // ================= local: aiming at stations, the keypad, sounds =================
        int rushAim = -1; string rushCodeIn = ""; int rushSaySeen; float rushSayT; string rushSayShown = "";
        int lastTips, lastWrongs; sbyte lastPeek = -1;

        static readonly Key[] DIGITS = { Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
        static readonly Key[] NUMPAD = { Key.Numpad0, Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4, Key.Numpad5, Key.Numpad6, Key.Numpad7, Key.Numpad8, Key.Numpad9 };
        void RushSend(PlayerState p, int act, int arg = 0) { p.rushAct = (byte)act; p.rushArg = arg; p.cRush++; }

        bool RushNeedsMouse => phase == Phase.Night && rolePick;

        // (from Interact) aim at a kitchen station, click (or E) to use it. true if it took the controls this frame
        bool KitchenInteract(PlayerState p)
        {
            rushAim = -1;
            bool stockOnly = phase == Phase.Day || prepOn;   // by day and in the free roam the kitchen only takes crates
            if ((!kitchenOn && phase != Phase.Day) || rolePick || p.ko > 0 || rushRoot == null) return false;
            if (stockOnly && supHand[me] == 0) return false;
            var o = camTf.position; var f = camTf.forward;
            float best = 1f;
            for (int k = 0; k < rushSt.Count; k++)
            {
                var s = rushSt[k];
                var q = s.at - o; float t = Vector3.Dot(q, f);
                if (t < 0.15f || t > 2.6f) continue;
                float rad = Mathf.Max(s.size.x, Mathf.Max(s.size.y, s.size.z)) * 0.6f + 0.07f;
                float d = (q - f * t).magnitude / rad;
                if (d < best) { best = d; rushAim = k; }
            }
            if (rushAim < 0) { rushCodeIn = ""; return false; }
            var st = rushSt[rushAim];
            if (!RushMayCook(me)) { rushCodeIn = ""; prompt = st.name + ": the COOK's station"; return true; }
            if (supHand[me] != 0)
            {
                rushCodeIn = "";
                prompt = "Click / E · stock the " + st.name + " with " + K_NAMES[supHand[me]];
                if (Clicked || Pressed(Key.E)) RushSend(p, st.id);
                return true;
            }
            if (Pressed(Key.C)) RushSend(p, A_SAUCE_CYCLE);
            if (st.id == S_MICRO && mwSt == 1)
            {
                for (int dgt = 0; dgt < 10; dgt++)
                    if (Pressed(DIGITS[dgt]) || Pressed(NUMPAD[dgt])) rushCodeIn += dgt;
                if (Pressed(Key.Backspace) && rushCodeIn.Length > 0) rushCodeIn = rushCodeIn.Substring(0, rushCodeIn.Length - 1);
                if (rushCodeIn.Length >= 3) { RushSend(p, A_CODE, int.Parse(rushCodeIn)); rushCodeIn = ""; }
                prompt = "Type the code " + mwCode + " :  " + (rushCodeIn + "___").Substring(0, 3);
                return true;
            }
            rushCodeIn = "";
            prompt = "Click / E · " + st.name + RushHint(st.id, rushHand[me]) + "   ·   C sauce";
            if (Clicked || Pressed(Key.E)) RushSend(p, st.id);
            return true;
        }

        string RushHint(int id, int h)
        {
            switch (id)
            {
                case S_TRASH: return h != 0 ? ": dump what you hold" : ": dump the tray";
                case S_BOARD: return boardSt == 1 ? ": flatten (" + boardFlat + "/4)" : boardSt == 3 && h == 0 ? ": pick up the pizza" : "";
                case S_SAUCE: return boardSt == 2 ? ": spray " + SAUCES[gunSauce] : ": switch sauce (now " + SAUCES[gunSauce] + ")";
                case S_OVEN: return ovenOn ? (ovenT < BAKE ? ": baking " + Mathf.CeilToInt(BAKE - ovenT) + "s" : ovenT > BURN ? ": BURNT" : ": take it out") : "";
                case S_ROLLER: return rollOn ? (rollT < ROLL ? ": rolling" : ": take the pizzarito") : "";
                case S_MICRO: return mwSt == 2 ? ": cooking" : mwSt == 3 ? ": take the meal" : "";
                case S_FOUNTAIN: return ftSt == 1 ? ": pouring" : ftSt == 2 ? ": take the soda" : "";
                case S_TRAY: return h != 0 ? ": put it on" : "";
                case S_BELL: return ": serve!";
            }
            return "";
        }

        // the broken animatronic is heavy: you walk slowly while you haul it (NMPlayer's speed)
        public float CarrySlow()
        {
            int c = CarriedBy(me);
            return c >= 0 && jobs[c].ty == JobType.RobotFix ? 0.55f : 1f;
        }

        // ---- the NEXT line on the HUD: your role's own thing ----
        string RoleTip()
        {
            switch (rushRole[me])
            {
                case R_COOK:
                    {
                        if (supHand[me] != 0) return "Stock the " + RDef(K_STATION[supHand[me]]).name + " (click it)";
                        var c = RushCookNext(); int k = c.station >= 0 ? System.Array.IndexOf(K_STATION, c.station) : -1;
                        return k > 0 && stock[k] == 0 ? "Out of " + K_NAMES[k] + ": grab a crate at the " + SrcOf(k) : c.text;
                    }
                case R_SECURITY: return peekSpot >= 0 ? "Peeker in the kitchen! Cameras: KITCHEN, then X to flash it" : "Guard chair: cameras, doors and the blind. Keep the others safe";
                case R_MAINT:
                    foreach (var j in jobs)
                        if (j.ty == JobType.RobotFix && !j.Done)
                            return j.si == 0 ? "Pick up the broken " + DisplayName(bots[Mathf.Clamp(j.pa[0], 0, bots.Count - 1)].def) + " (E)"
                                 : j.si == 1 ? "Haul it to Parts & Service (the repair bench)" : "Rewire it at the bench. Careful: a slip can wake it";
                    return "Fix the faults and repairs on the checklist";
                case R_JANITOR: return "Mop, scrub, trash, recycling and tables: your checklist";
            }
            return "";
        }

        (string text, int station, int role) RushCookNext()
        {
            var hints = new List<(string, int, int)>();
            bool HandHas(System.Func<int, bool> f) { for (int i = 0; i < MAXP; i++) if (players[i].active && f(rushHand[i])) return true; return false; }
            if (!orderOn) return ("Next customer coming...", -1, -1);
            if (trayMain != 0 && trayMain != orderMain) return ("Wrong main on the tray: click TRASH empty-handed to dump the tray", S_TRASH, R_COOK);
            if (traySide != 0 && traySide != orderSide) return ("Wrong side on the tray: click TRASH empty-handed to dump the tray", S_TRASH, R_COOK);
            if (trayMain == 0)
            {
                int m = orderMain;
                if (HandHas(h => MainOf(h) == m)) hints.Add(("Put the " + MainName(m) + " on the TRAY", S_TRAY, R_COOK));
                else if (m >= 7)
                {
                    int kind = m - 7;
                    if (mwSt == 3 && mwKind == kind) hints.Add(("Take the meal out of the MICROWAVE", S_MICRO, R_COOK));
                    else if (mwSt == 2) hints.Add(("The microwave is cooking...", S_MICRO, R_COOK));
                    else if (mwSt == 1) hints.Add(("Type the code " + mwCode + " at the MICROWAVE", S_MICRO, R_COOK));
                    else if (HandHas(h => ITy(h) == I_BOX && ISub(h) == kind)) hints.Add(("Put the box in the MICROWAVE", S_MICRO, R_COOK));
                    else hints.Add(("Grab a " + (kind == 0 ? "BURRITO" : "NACHOS") + " box from the FREEZER", kind == 0 ? S_BOX_B : S_BOX_N, R_COOK));
                }
                else
                {
                    int s = (m - 1) % 3; bool roll = m >= 4;
                    if (roll && rollOn) hints.Add((rollT < ROLL ? "Rolling..." : "Take the pizzarito from the ROLLER", S_ROLLER, R_COOK));
                    else if (roll && HandHas(h => ITy(h) == I_BAKED && ISub(h) == s && !IHas(h, F_ROLLED) && !IHas(h, F_BURNT))) hints.Add(("Feed the pizza into the ROLLER", S_ROLLER, R_COOK));
                    else if (ovenOn && ovenSauce == s) hints.Add((ovenT < BAKE ? "Baking... " + Mathf.CeilToInt(BAKE - ovenT) + "s" : "Take the pizza out of the OVEN", S_OVEN, R_COOK));
                    else if (HandHas(h => ITy(h) == I_RAW && ISub(h) == s)) hints.Add(("Put the pizza in the OVEN", S_OVEN, R_COOK));
                    else if (boardSt == 3 && boardSauce == s) hints.Add(("Click the OVEN to bake it", S_OVEN, R_COOK));
                    else if (boardSt == 3) hints.Add(("Wrong sauce: pick it up off the BOARD and TRASH it", S_BOARD, R_COOK));
                    else if (boardSt == 2) hints.Add((gunSauce == s ? "Click the SAUCE GUN" : "Press C until the gun says " + SAUCES[s].ToUpper() + ", then click the SAUCE GUN", S_SAUCE, R_COOK));
                    else if (boardSt == 1) hints.Add(("Click the BOARD to flatten the dough (" + boardFlat + "/4)", S_BOARD, R_COOK));
                    else if (HandHas(h => ITy(h) == I_DOUGH)) hints.Add(("Put the dough on the BOARD", S_BOARD, R_COOK));
                    else hints.Add(("Grab DOUGH", S_DOUGH, R_COOK));
                }
            }
            if (traySide == 0)
            {
                int sd = orderSide - 1;
                if (HandHas(h => ITy(h) == I_LADLE && ISub(h) == sd)) hints.Add(("Put the " + SideName(orderSide) + " on the TRAY", S_TRAY, R_COOK));
                else hints.Add(("Scoop " + SideName(orderSide).ToUpper() + " from the pot", sd == 0 ? S_BEANS : S_CORN, R_COOK));
            }
            if (trayDrink == 0)
            {
                if (HandHas(h => ITy(h) == I_SODA)) hints.Add(("Put the soda on the TRAY", S_TRAY, R_COOK));
                else if (ftSt == 2) hints.Add(("Take the soda from the FOUNTAIN", S_FOUNTAIN, R_COOK));
                else if (ftSt == 1) hints.Add(("Pouring...", S_FOUNTAIN, R_COOK));
                else if (HandHas(h => ITy(h) == I_CUP)) hints.Add(("Put the cup under the FOUNTAIN", S_FOUNTAIN, R_COOK));
                else hints.Add(("Grab a cup from CUPS", S_CUPS, R_COOK));
            }
            if (hints.Count == 0) return ("Everything's on the tray: ring the BELL!", S_BELL, R_COOK);
            int mine = rushRole[me];
            foreach (var x in hints) if (x.Item3 == mine) return x;
            return hints[0];
        }

        // (every frame on every machine) the kitchen's stations, the peekers, held items and sounds
        Transform rushRoot; readonly List<Renderer> rushHidden = new List<Renderer>();
        Transform boardDisc, ovenGlow, rollPiece, ftCup, trayMainTf, traySideTf, trayDrinkTf, peekCrank, peekSkitter; TextMesh mwDisplay, ticketText;
        readonly Transform[] heldTf = new Transform[MAXP]; Light peekLight;

        void RushVisuals(float dt)
        {
            bool on = (kitchenOn && (phase == Phase.Night || phase == Phase.End)) || phase == Phase.Day;   // by day: stock it
            if (!on) { if (rushRoot != null) RushTeardown(); return; }
            if (rushRoot == null) RushBuild();
            var p = players[me];
            p.rushPitch = lookPitch;
            // stations: labels light up when they're the next step / aimed at
            var next = RushCookNext();
            foreach (var s in rushSt)
            {
                if (s.label == null) continue;
                bool aim = rushSt.IndexOf(s) == rushAim, nx = s.id == next.station;
                s.label.color = aim ? new Color(1f, 0.85f, 0.3f) : nx ? new Color(0.5f, 1f, 0.55f) : new Color(0.85f, 0.85f, 0.85f);
                s.label.text = s.name + (nx ? "  ◄" : "");
            }
            // the board, the oven, the roller, the microwave, the fountain, the tray
            boardDisc.gameObject.SetActive(boardSt != 0);
            if (boardSt != 0)
            {
                float flat = boardSt == 1 ? 0.5f + 0.12f * boardFlat : 1f;
                boardDisc.localScale = new Vector3(0.3f * flat, boardSt == 1 ? 0.06f - 0.01f * boardFlat : 0.012f, 0.3f * flat);
                boardDisc.GetComponent<Renderer>().sharedMaterial = Mat(boardSt == 3 ? SAUCE_COLS[boardSauce] : new Color(0.93f, 0.84f, 0.62f));
            }
            ovenGlow.gameObject.SetActive(ovenOn);
            if (ovenOn) ovenGlow.GetComponent<Renderer>().sharedMaterial = Mat(ovenT > BURN ? new Color(0.9f, 0.15f, 0.1f) : ovenT >= BAKE ? new Color(0.4f, 1f, 0.4f) : new Color(1f, 0.55f, 0.15f), true);
            rollPiece.gameObject.SetActive(rollOn);
            ftCup.gameObject.SetActive(ftSt != 0);
            if (ftSt != 0) ftCup.GetComponent<Renderer>().sharedMaterial = Mat(ftSt == 2 ? new Color(0.35f, 0.15f, 0.08f) : new Color(0.9f, 0.9f, 0.95f));
            mwDisplay.text = mwSt == 1 ? "CODE?  " + (rushCodeIn + "___").Substring(0, 3) : mwSt == 2 ? "0:0" + Mathf.Max(0, Mathf.CeilToInt(MICRO - mwT)) : mwSt == 3 ? "DONE" : "--:--";
            trayMainTf.gameObject.SetActive(trayMain != 0); traySideTf.gameObject.SetActive(traySide != 0); trayDrinkTf.gameObject.SetActive(trayDrink != 0);
            if (trayMain != 0) trayMainTf.GetComponent<Renderer>().sharedMaterial = Mat(trayMain >= 7 && trayMain <= 8 ? new Color(0.75f, 0.55f, 0.3f) : trayMain == 9 ? new Color(0.15f, 0.1f, 0.08f) : SAUCE_COLS[(trayMain - 1) % 3]);
            if (traySide != 0) traySideTf.GetComponent<Renderer>().sharedMaterial = Mat(traySide == 1 ? new Color(0.48f, 0.29f, 0.16f) : new Color(0.9f, 0.75f, 0.2f));
            ticketText.text = orderOn ? "ORDER\n" + MainName(orderMain) + "\n+ " + SideName(orderSide) + "\n+ soda" : "...";
            // held items: in front of your camera, at the others' chests
            for (int i = 0; i < MAXP; i++)
            {
                var o = players[i]; int h = rushHand[i]; bool crate = supHand[i] != 0;
                bool show = o.active && (h != 0 || crate) && o.ko <= 0;
                heldTf[i].gameObject.SetActive(show);
                if (!show) continue;
                heldTf[i].GetComponent<Renderer>().sharedMaterial = Mat(crate ? new Color(0.62f, 0.48f, 0.3f) : ItemCol(h));
                heldTf[i].localScale = crate ? new Vector3(0.34f, 0.22f, 0.26f) : ITy(h) == I_RAW || ITy(h) == I_BAKED ? (IHas(h, F_ROLLED) ? new Vector3(0.09f, 0.09f, 0.26f) : new Vector3(0.28f, 0.02f, 0.28f)) : ITy(h) == I_LADLE ? new Vector3(0.08f, 0.08f, 0.08f) : new Vector3(0.12f, 0.12f, 0.12f);
                if (i == me) heldTf[i].SetPositionAndRotation(camTf.position + camTf.forward * 0.5f - camTf.up * 0.24f + camTf.right * 0.16f, Quaternion.Euler(0, camTf.eulerAngles.y, 0));
                else { var fw = Quaternion.Euler(0, o.yaw, 0) * Vector3.forward; heldTf[i].SetPositionAndRotation(o.pos + Vector3.up * 1.05f + fw * 0.38f, Quaternion.Euler(0, o.yaw, 0)); }
            }
            // the peekers slide out, glow, and slide back
            RushPeekVisual(peekCrank, peekSpot == 0 || peekSpot == 1 ? peekSpot : -1, dt);
            RushPeekVisual(peekSkitter, peekSpot == 2 ? 2 : -1, dt);
            peekLight.enabled = peekSpot >= 0;
            if (peekSpot >= 0) { peekLight.transform.position = PeekEye(peekSpot) + Vector3.up * 0.2f; peekLight.intensity = 1.2f + 0.6f * Mathf.Sin(Time.time * 9f); }
            RushSounds(p);
        }

        Color ItemCol(int h)
        {
            switch (ITy(h))
            {
                case I_DOUGH: return new Color(0.93f, 0.84f, 0.62f);
                case I_RAW: return Color.Lerp(SAUCE_COLS[ISub(h)], Color.white, 0.25f);
                case I_BAKED: return IHas(h, F_BURNT) ? new Color(0.12f, 0.08f, 0.06f) : IHas(h, F_ROLLED) ? new Color(0.85f, 0.65f, 0.35f) : SAUCE_COLS[ISub(h)] * 0.85f;
                case I_BOX: return ISub(h) == 0 ? new Color(0.23f, 0.42f, 0.6f) : new Color(0.42f, 0.35f, 0.16f);
                case I_MEAL: return new Color(0.75f, 0.55f, 0.3f);
                case I_LADLE: return ISub(h) == 0 ? new Color(0.48f, 0.29f, 0.16f) : new Color(0.9f, 0.75f, 0.2f);
                case I_CUP: return new Color(0.9f, 0.9f, 0.95f);
                case I_SODA: return new Color(0.35f, 0.15f, 0.08f);
            }
            return Color.white;
        }

        void RushPeekVisual(Transform t, int spot, float dt)
        {
            if (t == null) return;
            if (spot >= 0) { t.gameObject.SetActive(true); t.position = Vector3.Lerp(t.position, PeekShown(spot), Mathf.Min(1f, dt * 6f)); t.rotation = PeekRot(spot); t.name = "Peeker @" + spot; }
            else if (t.gameObject.activeSelf)
            {
                int was = t.name.EndsWith("2") ? 2 : t.name.EndsWith("1") ? 1 : 0;
                t.position = Vector3.Lerp(t.position, PeekHidden(was), Mathf.Min(1f, dt * 5f));
                if ((t.position - PeekHidden(was)).sqrMagnitude < 0.01f) t.gameObject.SetActive(false);
            }
        }

        Quaternion PeekRot(int s)
        {
            if (s == 2) return Quaternion.Euler(0, 0, 180f);   // hanging from the ceiling, upside down
            var to = V(13f, -22.5f) - PeekShown(s); to.y = 0;
            return Quaternion.LookRotation(to.normalized) * Quaternion.Euler(0, 0, s == 0 ? -12f : 12f);   // leaning round the door frame
        }

        int peekScareKo;
        void RushSounds(PlayerState p)
        {
            if (rushSayN[me] != rushSaySeen) { rushSaySeen = rushSayN[me]; rushSayShown = rushSay[me]; rushSayT = 2.6f; Beep(520f, 0.05f, 0.25f); }
            if (rushSayT > 0) rushSayT -= Time.deltaTime;
            if (rushTips < lastTips) lastTips = rushTips;   // a new night
            if (rushWrongs < lastWrongs) lastWrongs = rushWrongs;
            if (rushTips > lastTips) { lastTips = rushTips; if (cast != null && cast.rushBell != null) OneShotAt(camTf.position, cast.rushBell, 0.8f); else { Beep(880f, 0.12f, 0.4f); Beep(1320f, 0.2f, 0.35f, 0.12f); } }
            if (rushWrongs > lastWrongs) { lastWrongs = rushWrongs; Beep(120f, 0.4f, 0.5f); }
            if (peekSpot != lastPeek)
            {
                if (peekSpot >= 0) { if (cast != null && cast.rushKnock != null) OneShotAt(PeekEye(peekSpot), cast.rushKnock, 1f); else Beep(95f, 0.25f, 0.7f, 0f, PeekEye(peekSpot)); }
                lastPeek = peekSpot;
            }
            if (peekScareKo == 0 && p.ko > 0 && InKitchen(p.pos) && kitchenOn) { peekScareKo = 1; if (cast != null && cast.rushScare != null) OneShotAt(camTf.position, cast.rushScare, 1f); }   // got by a peeker
            if (p.ko <= 0) peekScareKo = 0;
        }

        // a short tone, made once and kept (stand-in sounds until you set your own in Cast and Props)
        readonly Dictionary<int, AudioClip> beeps = new Dictionary<int, AudioClip>();
        void Beep(float hz, float len, float vol, float delay = 0f, Vector3? at = null)
        {
            int key = Mathf.RoundToInt(hz) * 1000 + Mathf.RoundToInt(len * 100);
            if (!beeps.TryGetValue(key, out var clip))
            {
                int rate = 22050, n = Mathf.Max(1, (int)(rate * len));
                var d = new float[n];
                for (int i = 0; i < n; i++) { float t = i / (float)rate, env = 1f - i / (float)n; d[i] = (Mathf.Sin(2f * Mathf.PI * hz * t) > 0 ? 0.35f : -0.35f) * env * env; }
                clip = AudioClip.Create("beep" + key, n, 1, rate, false); clip.SetData(d, 0); beeps[key] = clip;
            }
            var src = OneShotAt(at ?? camTf.position, clip, vol);
            if (src != null && delay > 0) { src.Stop(); src.PlayDelayed(delay); }
            if (src != null && at == null) src.spatialBlend = 0f;
        }

        // ---- building the stations into the kitchen (local, on every machine) ----
        void RushBuild()
        {
            rushRoot = new GameObject("Kitchen (runtime)").transform; rushRoot.SetParent(transform, false);
            rushSt.Clear();
            const float TOP = RUSH_TOP;
            void St(RushDef d)
            {
                int id = d.id, role = R_COOK; string name = d.name; var size = d.size; var col = d.col;
                var at = RAt(d);
                var stand = RFloor(d) + Vector3.up * 1.4f;
                var s = new RushStation { id = id, name = name, role = role, at = at, size = size, col = col, stand = stand };
                var g = GameObject.CreatePrimitive(id == S_BEANS || id == S_CORN || id == S_CUPS || id == S_BELL ? PrimitiveType.Cylinder : PrimitiveType.Cube);
                Destroy(g.GetComponent<Collider>()); g.name = name;
                g.transform.SetParent(rushRoot, false); g.transform.position = at;
                var face = stand - at; face.y = 0;
                g.transform.rotation = Quaternion.LookRotation(-face.normalized);
                g.transform.localScale = g.GetComponent<MeshFilter>().sharedMesh.name.Contains("Cylinder") ? new Vector3(size.x, size.y / 2, size.z) : size;
                g.GetComponent<Renderer>().sharedMaterial = Mat(col);
                s.tf = g.transform;
                var lt = new GameObject("Label").transform; lt.SetParent(rushRoot, false);
                lt.position = at + Vector3.up * (size.y / 2 + 0.14f);
                lt.rotation = Quaternion.LookRotation(-face.normalized);
                var tm = lt.gameObject.AddComponent<TextMesh>();
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font != null) { tm.font = font; lt.GetComponent<MeshRenderer>().sharedMaterial = TextMat(font); }
                tm.text = name; tm.fontSize = 48; tm.characterSize = 0.0055f; tm.anchor = TextAnchor.LowerCenter; tm.color = new Color(0.85f, 0.85f, 0.85f);
                s.label = tm;
                rushSt.Add(s);
            }
            foreach (var d in RUSH_DEFS) St(d);   // (the table up top)

            Transform Piece(Transform par, PrimitiveType ty, Vector3 lp, Vector3 sc, Color c, bool glow = false)
            {
                var g = GameObject.CreatePrimitive(ty); Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(par, false); g.transform.localPosition = lp; g.transform.localScale = sc;
                g.GetComponent<Renderer>().sharedMaterial = Mat(c, glow);
                return g.transform;
            }
            RushStation Find(int id) => rushSt.Find(s => s.id == id);
            Transform Wp(int id, PrimitiveType ty, Vector3 offset, Vector3 sc, Color c, bool glow = false)
            {
                var s = Find(id); var g = GameObject.CreatePrimitive(ty); Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(rushRoot, false); g.transform.position = s.at + offset; g.transform.localScale = sc;
                g.GetComponent<Renderer>().sharedMaterial = Mat(c, glow);
                return g.transform;
            }
            boardDisc = Wp(S_BOARD, PrimitiveType.Cylinder, Vector3.up * 0.035f, new Vector3(0.3f, 0.02f, 0.3f), Color.white);
            var ov = Find(S_OVEN); var ovFace = (ov.stand - ov.at); ovFace.y = 0; ovFace.Normalize();
            ovenGlow = Wp(S_OVEN, PrimitiveType.Cube, ovFace * 0.255f, new Vector3(0.5f, 0.2f, 0.01f), Color.white, true);
            ovenGlow.rotation = Quaternion.LookRotation(-ovFace);
            rollPiece = Wp(S_ROLLER, PrimitiveType.Capsule, Vector3.up * 0.14f, new Vector3(0.08f, 0.14f, 0.08f), new Color(0.85f, 0.65f, 0.35f));
            rollPiece.rotation = Quaternion.LookRotation(ovFace) * Quaternion.Euler(0, 0, 90f);
            ftCup = Wp(S_FOUNTAIN, PrimitiveType.Cylinder, (Find(S_FOUNTAIN).stand - Find(S_FOUNTAIN).at).normalized * 0.16f + Vector3.down * 0.17f, new Vector3(0.09f, 0.07f, 0.09f), Color.white);
            ftCup.position = new Vector3(ftCup.position.x, TOP + 0.07f, ftCup.position.z);
            var mw = Find(S_MICRO); var mwFace = (mw.stand - mw.at); mwFace.y = 0; mwFace.Normalize();
            var md = new GameObject("Microwave display").transform; md.SetParent(rushRoot, false);
            md.position = mw.at + mwFace * 0.21f + Vector3.up * 0.05f; md.rotation = Quaternion.LookRotation(-mwFace);
            mwDisplay = md.gameObject.AddComponent<TextMesh>();
            var fnt = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (fnt != null) { mwDisplay.font = fnt; md.GetComponent<MeshRenderer>().sharedMaterial = TextMat(fnt); }
            mwDisplay.fontSize = 48; mwDisplay.characterSize = 0.004f; mwDisplay.anchor = TextAnchor.MiddleCenter; mwDisplay.color = new Color(0.4f, 1f, 0.5f);
            trayMainTf = Wp(S_TRAY, PrimitiveType.Cylinder, new Vector3(-0.12f, 0.025f, 0), new Vector3(0.22f, 0.012f, 0.22f), Color.white);
            traySideTf = Wp(S_TRAY, PrimitiveType.Cylinder, new Vector3(0.1f, 0.045f, 0.08f), new Vector3(0.1f, 0.035f, 0.1f), Color.white);
            trayDrinkTf = Wp(S_TRAY, PrimitiveType.Cylinder, new Vector3(0.15f, 0.08f, -0.08f), new Vector3(0.08f, 0.07f, 0.08f), new Color(0.35f, 0.15f, 0.08f));
            // the order ticket, big, on the ticket rail (north wall), facing into the kitchen
            var tk = new GameObject("Order ticket").transform; tk.SetParent(rushRoot, false);
            tk.position = V(12.6f, 1.75f, -17.68f); var tkFace = V(12.6f, -21f) - V(12.6f, -17.68f); tkFace.y = 0;
            tk.rotation = Quaternion.LookRotation(-tkFace.normalized);
            Piece(tk, PrimitiveType.Cube, new Vector3(0, -0.12f, 0.012f), new Vector3(0.62f, 0.5f, 0.01f), new Color(0.94f, 0.92f, 0.86f));
            var tkT = new GameObject("Ticket text").transform; tkT.SetParent(tk, false); tkT.localPosition = new Vector3(0, -0.12f, 0); tkT.localRotation = Quaternion.identity;
            ticketText = tkT.gameObject.AddComponent<TextMesh>();
            if (fnt != null) { ticketText.font = fnt; tkT.GetComponent<MeshRenderer>().sharedMaterial = TextMat(fnt); }
            ticketText.fontSize = 48; ticketText.characterSize = 0.0065f; ticketText.anchor = TextAnchor.MiddleCenter; ticketText.alignment = TextAlignment.Center; ticketText.color = new Color(0.12f, 0.1f, 0.1f);
            // the ceiling vent skitter drops out of
            Piece(rushRoot, PrimitiveType.Cube, Vector3.zero, new Vector3(0.6f, 0.02f, 0.6f), new Color(0.07f, 0.07f, 0.08f)).position = VR(2.5f, 2.985f, -29.2f);
            for (int k = 0; k < 4; k++) Piece(rushRoot, PrimitiveType.Cube, Vector3.zero, new Vector3(0.03f, 0.02f, 0.58f), new Color(0.55f, 0.57f, 0.6f)).position = VR(2.5f, 2.97f, -29.2f) + new Vector3(-0.21f + k * 0.14f, 0, 0);
            // held items
            for (int i = 0; i < MAXP; i++) heldTf[i] = Piece(rushRoot, PrimitiveType.Cube, Vector3.zero, Vector3.one * 0.12f, Color.white);
            // the peekers: your Cast models if you've set them (crank / skitter), stand-ins otherwise
            peekCrank = BuildPeeker("crank", new Color(0.9f, 0.75f, 0.15f), false);
            peekSkitter = BuildPeeker("skitter", new Color(0.55f, 0.5f, 0.45f), true);
            peekLight = new GameObject("Peeker glow").AddComponent<Light>(); peekLight.transform.SetParent(rushRoot, false);
            peekLight.type = LightType.Point; peekLight.color = new Color(1f, 0.12f, 0.08f); peekLight.range = 5f; peekLight.enabled = false;
            RushClearSpace();
        }

        Transform BuildPeeker(string id, Color col, bool small)
        {
            var root = new GameObject("Peeker " + id).transform; root.SetParent(rushRoot, false);
            var ch = cast != null ? cast.Get(id) : null;
            if (ch != null && ch.model != null)
            {
                var m = Instantiate(ch.model, root); m.transform.localPosition = ch.modelOffset; m.transform.localRotation = Quaternion.Euler(ch.modelRotation);
                m.transform.localScale = Vector3.one * (ch.modelScale <= 0 ? 1f : ch.modelScale);
                foreach (var c in m.GetComponentsInChildren<Collider>()) c.enabled = false;
            }
            else
            {
                var stand = new GameObject("Stand-in").transform; stand.SetParent(root, false);
                void P(PrimitiveType t, Vector3 lp, Vector3 s, Color c, bool glow = false)
                {
                    var g = GameObject.CreatePrimitive(t); Destroy(g.GetComponent<Collider>()); g.transform.SetParent(stand, false);
                    g.transform.localPosition = lp; g.transform.localScale = s; g.GetComponent<Renderer>().sharedMaterial = Mat(c, glow);
                }
                if (small)
                {
                    P(PrimitiveType.Sphere, new Vector3(0, -0.15f, 0), new Vector3(0.4f, 0.36f, 0.4f), col);
                    P(PrimitiveType.Sphere, new Vector3(0.09f, -0.2f, 0.17f), Vector3.one * 0.07f, new Color(1f, 0.2f, 0.15f), true);
                    P(PrimitiveType.Sphere, new Vector3(-0.09f, -0.2f, 0.17f), Vector3.one * 0.07f, new Color(1f, 0.2f, 0.15f), true);
                    P(PrimitiveType.Cube, new Vector3(0, -0.06f, 0.18f), new Vector3(0.18f, 0.04f, 0.06f), new Color(0.9f, 0.88f, 0.8f));   // teeth
                }
                else
                {
                    P(PrimitiveType.Capsule, new Vector3(0, 0.85f, 0), new Vector3(0.7f, 0.6f, 0.55f), col);
                    P(PrimitiveType.Sphere, new Vector3(0, 1.55f, 0.05f), new Vector3(0.55f, 0.5f, 0.5f), col);
                    P(PrimitiveType.Cube, new Vector3(0, 1.45f, 0.3f), new Vector3(0.26f, 0.08f, 0.2f), new Color(1f, 0.6f, 0.15f));   // beak
                    P(PrimitiveType.Sphere, new Vector3(0.11f, 1.62f, 0.25f), Vector3.one * 0.09f, Color.white, true);
                    P(PrimitiveType.Sphere, new Vector3(-0.11f, 1.62f, 0.25f), Vector3.one * 0.09f, Color.white, true);
                }
            }
            root.gameObject.SetActive(false);
            return root;
        }

        // hide small kitchen clutter (bottles, plates, the old sauce pot...) that would sit inside a station
        void RushClearSpace()
        {
            rushHidden.Clear();
            if (levelRoot == null) return;
            foreach (var r in levelRoot.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                var b = r.bounds;
                if (b.size.x > 1.0f || b.size.z > 1.0f || b.size.y > 1.2f) continue;   // counters, appliances and walls stay
                foreach (var s in rushSt)
                {
                    var sb = new Bounds(s.at, s.size + new Vector3(0.08f, 0, 0.08f));
                    if (!sb.Intersects(b)) continue;
                    if (b.max.y < sb.min.y + 0.03f) continue;   // it's under the station (the counter top)
                    r.enabled = false; rushHidden.Add(r); break;
                }
            }
        }

        void RushTeardown()
        {
            foreach (var r in rushHidden) if (r != null) r.enabled = true;
            rushHidden.Clear();
            Destroy(rushRoot.gameObject); rushRoot = null; rushSt.Clear();
            lastPeek = -1;
        }

        // ================= the HUD (from NMUI's DrawHud) =================
        // the role cards while they're up; otherwise your role, its NEXT line, and the kitchen's order when you're cooking
        bool DrawRolesHud(float w, float h)
        {
            MenuStyles();
            if (rolePick) { DrawRoleCards(w, h); return true; }
            var p = players[me];
            bool seatedCams = seatedBy == me && p.camsOpen;
            int r = rushRole[me];
            if (r >= 0 && r < ROLE_NAMES.Length) GUI.Label(new Rect(w - 280, 122, 260, 22), "YOU: " + ROLE_NAMES[r], Tint(small, Color.Lerp(ROLE_COLS[r], Color.white, 0.35f)).Right());
            DrawSupplies(w, h);   // your stock, the free roam's banner (NMSupplies.cs)
            if (InMinigame) return false;
            // a peeker in the kitchen: everyone hears about it, security sees where
            if (kitchenOn && peekSpot >= 0 && (r == R_SECURITY || InKitchen(p.pos)) && (int)(Time.time * 3) % 3 != 0)
                GUI.Label(new Rect(0, seatedCams ? h - 120 : 136, w, 28), "⚠ PEEKER at " + PEEK_WHERE[peekSpot] + (InKitchen(p.pos) ? ": stare it down!" : ": flash the KITCHEN camera (X)"), Tint(big, new Color(1f, 0.35f, 0.3f)));
            if (seatedCams) return false;
            string tip = ClassicNight ? "" : RoleTip();
            if (tip.Length > 0)
            {
                Fill(new Rect(w / 2 - 330, h - 66, 660, 30), new Color(0, 0, 0, 0.55f));
                GUI.Label(new Rect(w / 2 - 330, h - 66, 660, 30), "NEXT: " + tip, Tint(label, new Color(0.5f, 1f, 0.55f)).Center());
            }
            if (!kitchenOn || !(r == R_COOK || InKitchen(p.pos))) return false;
            // the order ticket (right side, under the doors)
            var box = new Rect(w - 300, 150, 284, 150);
            Fill(box, new Color(0.94f, 0.92f, 0.86f, 0.92f));
            var ink = new Color(0.12f, 0.1f, 0.1f); var ok = new Color(0.1f, 0.5f, 0.15f);
            GUI.Label(new Rect(box.x + 10, box.y + 4, 264, 22), orderOn ? "ORDER  ·  waiting " + Mathf.FloorToInt(rushOrderAge) + "s" : "ORDER  ·  next one soon", Tint(label, ink));
            if (orderOn)
            {
                GUI.Label(new Rect(box.x + 10, box.y + 30, 264, 22), (trayMain == orderMain ? "✓ " : "•  ") + "Main: " + MainName(orderMain), Tint(small, trayMain == orderMain ? ok : ink));
                GUI.Label(new Rect(box.x + 10, box.y + 52, 264, 22), (traySide == orderSide ? "✓ " : "•  ") + "Side: " + SideName(orderSide), Tint(small, traySide == orderSide ? ok : ink));
                GUI.Label(new Rect(box.x + 10, box.y + 74, 264, 22), (trayDrink != 0 ? "✓ " : "•  ") + "Drink: soda", Tint(small, trayDrink != 0 ? ok : ink));
            }
            GUI.Label(new Rect(box.x + 10, box.y + 100, 264, 22), "Tips $" + rushTips + (rushStreak > 1 ? "  ·  streak x" + rushStreak : "") + "  ·  sauce: " + SAUCES[gunSauce], Tint(small, new Color(0.35f, 0.3f, 0.3f)));
            GUI.Label(new Rect(box.x + 10, box.y + 122, 264, 22), "Holding: " + ItemName(rushHand[me]), Tint(small, new Color(0.35f, 0.3f, 0.3f)));
            if (rushSayT > 0 && rushSayShown.Length > 0) GUI.Label(new Rect(0, h * 0.62f + 32, w, 26), rushSayShown, Tint(label, new Color(1f, 0.85f, 0.4f)).Center());
            // a peeker: a red edge on its side of your view, and how close it is to giving up
            if (peekSpot >= 0 && InKitchen(p.pos))
            {
                var to = PeekEye(peekSpot) - camTf.position;
                float side = Vector3.Dot(camTf.right, to.normalized), up = Vector3.Dot(camTf.up, to.normalized), ahead = Vector3.Dot(camTf.forward, to.normalized);
                var red = new Color(1f, 0.1f, 0.05f, 0.35f + 0.25f * Mathf.Sin(Time.time * 10f));
                if (ahead < 0.85f)
                {
                    if (Mathf.Abs(side) > Mathf.Abs(up)) Fill(side > 0 ? new Rect(w - 26, 0, 26, h) : new Rect(0, 0, 26, h), red);
                    else Fill(up > 0 ? new Rect(0, 0, w, 22) : new Rect(0, h - 22, w, 22), red);
                }
                Fill(new Rect(w / 2 - 120, 168, 240, 8), new Color(0, 0, 0, 0.6f));
                Fill(new Rect(w / 2 - 120, 168, 240 * Mathf.Clamp01(peekProg), 8), new Color(0.5f, 1f, 0.55f));
            }
            return false;
        }

        void DrawRoleCards(float w, float h)
        {
            MenuStyles();
            Dim(0.55f);
            // the ribbon
            float rw = Mathf.Min(520, w - 40);
            var rib = new Rect(w / 2 - rw / 2, 30, rw, 56);
            Fill(new Rect(rib.x - 26, rib.y + 14, 40, 40), new Color(0.15f, 0.45f, 0.12f)); Fill(new Rect(rib.xMax - 14, rib.y + 14, 40, 40), new Color(0.15f, 0.45f, 0.12f));
            Fill(rib, new Color(0.3f, 0.68f, 0.18f)); Fill(new Rect(rib.x, rib.y, rib.width, 6), new Color(0.5f, 0.85f, 0.3f));
            GUI.Label(rib, "Choose Your Role", Tint(neon, Color.white).Center().Sized(30));
            // four cards (five solo: ALL JOBS is the classic night)
            int nc = Coop ? 4 : 5;
            float gap = 16, cw = Mathf.Min(220, (w - 60 - gap * (nc - 1)) / nc), ch = Mathf.Min(cw * 1.5f, h - 250), x0 = w / 2 - (cw * nc + gap * (nc - 1)) / 2, y0 = 110;
            for (int r = 0; r < nc; r++)
            {
                var card = new Rect(x0 + r * (cw + gap), y0, cw, ch);
                bool mine = rushRole[me] == r, hover = card.Contains(Event.current.mousePosition);
                var c = ROLE_COLS[r];
                if (mine || hover) Fill(new Rect(card.x - 5, card.y - 5, card.width + 10, card.height + 10), mine ? Color.white : new Color(1, 1, 1, 0.4f));
                Fill(card, c * 0.55f);
                for (int b = 0; b < 8; b++) Fill(new Rect(card.x, card.y + b * card.height / 8f, card.width, card.height / 8f + 1), Color.Lerp(c, c * 0.45f, b / 7f));   // a vertical gradient
                Fill(new Rect(card.x + 6, card.y + 6, card.width - 12, 3), new Color(1, 1, 1, 0.35f));
                // the role's picture
                var art = new Rect(card.x + 12, card.y + 16, card.width - 24, card.width - 24);
                Fill(art, new Color(1, 1, 1, 0.12f));
                RoleIcon(r, art);
                GUI.Label(new Rect(card.x, art.yMax + 6, card.width, 22), ROLE_TAGS[r], Tint(label, Color.white).Center());
                for (int l = 0; l < 3; l++) GUI.Label(new Rect(card.x + 8, art.yMax + 32 + l * 20, card.width - 16, 20), ROLE_LINES[r][l], Tint(small, new Color(1, 1, 1, l == 2 ? 0.7f : 0.92f)).Center());
                // who picked it
                string who = "";
                for (int i = 0; i < MAXP; i++) if (players[i].active && rushRole[i] == r) who += (who.Length > 0 ? ", " : "") + (i == me ? "you" : PName(i));
                if (who.Length > 0) GUI.Label(new Rect(card.x, card.yMax - 86, card.width, 22), who, Tint(small, new Color(1f, 0.95f, 0.6f)).Center());
                // the name plate
                var plate = new Rect(card.x + 14, card.yMax - 56, card.width - 28, 42);
                Fill(new Rect(plate.x, plate.y + 4, plate.width, plate.height), new Color(0, 0, 0, 0.35f));
                Fill(plate, Color.Lerp(c, Color.white, 0.25f)); Fill(new Rect(plate.x, plate.y, plate.width, 5), new Color(1, 1, 1, 0.5f));
                GUI.Label(plate, ROLE_NAMES[r], Tint(tapeText, new Color(0.15f, 0.1f, 0.08f)).Center().Sized(22));
                if (GUI.Button(card, "", GUIStyle.none)) RushSend(players[me], A_ROLE + r);
            }
            // start
            bool all = true; for (int i = 0; i < MAXP; i++) if (players[i].active && rushRole[i] < 0) all = false;
            float by = y0 + ch + 24;
            GUI.Label(new Rect(0, by - 4, w, 22), Coop ? "NIGHT " + night + "  ·  Each role has its own jobs. A role nobody picked (or whose guard is knocked out) is anyone's."
                : "NIGHT " + night + "  ·  Your checklist is your role's jobs. ALL JOBS is the classic night.", small.Center());
            if (isHost)
            {
                GUI.enabled = all;
                if (Tape(new Rect(w / 2 - 170, by + 22, 340, 56), "START THE NIGHT", -1.5f, true)) RolesBegin();
                GUI.enabled = true;
                if (!all) GUI.Label(new Rect(0, by + 84, w, 22), "Waiting for everyone to pick a role...", small.Center());
            }
            else GUI.Label(new Rect(0, by + 30, w, 26), all ? "Waiting for the host to start..." : "Pick a role!", label.Center());
        }

        void RoleIcon(int r, Rect a)
        {
            var g = new MgGfx(a);
            float W = Minigame.W, c = W / 2;
            float H = W * a.height / a.width, m = H / 2;
            switch (r)
            {
                case R_COOK:   // a pizza
                    g.Disc(c, m, 300, 300, new Color(0.85f, 0.6f, 0.3f)); g.Disc(c, m, 255, 255, new Color(0.95f, 0.8f, 0.35f));
                    foreach (var (dx, dy) in new[] { (-100f, -90f), (110f, -60f), (-40f, 110f), (130f, 120f), (0f, 0f) }) g.Disc(c + dx, m + dy, 55, 55, new Color(0.75f, 0.15f, 0.1f));
                    break;
                case R_SECURITY:   // a torch and its beam on a wide-open eye
                    g.Line(c - 330, m + 250, c - 150, m + 70, 110, new Color(0.15f, 0.15f, 0.18f));
                    g.Line(c - 170, m + 90, c - 120, m + 40, 150, new Color(0.3f, 0.3f, 0.35f));
                    g.Disc(c + 90, m - 90, 290, 170, new Color(1f, 0.95f, 0.6f, 0.35f));
                    g.Disc(c + 90, m - 90, 210, 120, Color.white); g.Disc(c + 90, m - 90, 95, 95, new Color(0.25f, 0.4f, 0.8f)); g.Disc(c + 90, m - 90, 45, 45, new Color(0.05f, 0.05f, 0.08f));
                    break;
                case R_MAINT:   // a wrench and a lightning bolt
                    g.Line(c - 280, m + 260, c + 120, m - 140, 90, new Color(0.7f, 0.72f, 0.76f));
                    g.Disc(c + 170, m - 190, 130, 130, new Color(0.7f, 0.72f, 0.76f)); g.Disc(c + 230, m - 250, 70, 70, new Color(1, 1, 1, 0.12f));
                    g.Line(c + 120, m + 20, c + 20, m + 170, 60, new Color(1f, 0.85f, 0.15f)); g.Line(c + 20, m + 170, c + 160, m + 150, 60, new Color(1f, 0.85f, 0.15f)); g.Line(c + 160, m + 150, c + 60, m + 320, 60, new Color(1f, 0.85f, 0.15f));
                    break;
                case R_JANITOR:   // a mop over a bucket and a puddle
                    g.Disc(c, m + 270, 340, 60, new Color(0.45f, 0.75f, 0.9f, 0.6f));
                    g.Box(c - 300, m + 20, 260, 240, new Color(0.95f, 0.8f, 0.15f)); g.Box(c - 320, m + 10, 300, 40, new Color(0.8f, 0.65f, 0.1f));
                    g.Line(c + 300, m - 330, c + 40, m + 180, 40, new Color(0.55f, 0.38f, 0.2f));
                    for (int k = 0; k < 5; k++) g.Line(c + 40, m + 180, c - 30 + k * 40, m + 290, 26, new Color(0.92f, 0.92f, 0.88f));
                    break;
                case R_ALL:   // a clipboard with a checklist
                    g.Box(c - 230, m - 300, 460, 600, new Color(0.6f, 0.45f, 0.28f)); g.Box(c - 190, m - 250, 380, 520, new Color(0.96f, 0.95f, 0.9f));
                    g.Box(c - 90, m - 330, 180, 70, new Color(0.7f, 0.72f, 0.76f));
                    for (int k = 0; k < 4; k++) { g.Box(c - 150, m - 180 + k * 115, 50, 50, new Color(0.3f, 0.3f, 0.32f)); g.Box(c - 70, m - 165 + k * 115, 210, 22, new Color(0.55f, 0.55f, 0.58f)); }
                    break;
            }
        }
    }

    static class NMRushStyle
    {
        public static GUIStyle Sized(this GUIStyle s, int size) => new GUIStyle(s) { fontSize = size };
    }
}
