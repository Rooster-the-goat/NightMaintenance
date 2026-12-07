using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // NIGHT RUSH: a co-op cooking mode in the pizzeria's own kitchen (ported from the Food Prep: Night Rush prototype).
    //  - Everyone picks a ROLE on the role cards and is stationed there. In co-op every role has its own jobs (only that
    //    guard can do them, unless nobody picked the role):
    //      COOK        every food station: orders, the tray, the bell
    //      SECURITY    stares down the peekers (twice as fast)
    //      MAINTENANCE kitchen gear breaks down (oven, microwave, roller, soda): the wiring task brings it back
    //      JANITOR     spills by the stations (they slow you down): the mop task; a full bin: the trash task
    //    Breakdowns, spills and the full bin are co-op only. Solo: you cook and keep watch.
    //  - Each order = MAIN + SIDE + DRINK on the tray, then ring the BELL. Three rushes (3, 4, 5 customers, +1 per extra
    //    guard), each against the clock. Fast service = bigger tips; a streak adds more. A wrong order costs 3 s.
    //  - Peekers: one at a time, crank leans in at the hall door or the freezer door, skitter drops from the ceiling
    //    vent. Keep your crosshair on it for a second to shoo it. Leave it too long and it gets the nearest guard
    //    (knocked out 8 s, a strike). Three strikes, or the clock running out, ends the rush.
    //  - Tips go into the team wallet at the end, and everyone gets tickets.
    // The host runs it; players send station clicks (cRush / rushAct / rushArg) like every other action.
    public partial class NMGame
    {
        // ---- roles ----
        public const int R_COOK = 0, R_SECURITY = 1, R_MAINT = 2, R_JANITOR = 3;
        static readonly string[] ROLE_NAMES = { "COOK", "SECURITY", "MAINTENANCE", "JANITOR" };
        static readonly string[] ROLE_TAGS = { "Every order", "Eyes on the doors", "Keep the gear running", "Keep the floor clean" };
        static readonly string[][] ROLE_LINES =
        {
            new[] { "Pizzas, meals, sides, drinks", "Build the tray, ring the bell", "Stationed: the cooking line" },
            new[] { "Stare down the peekers", "Doors and the ceiling vent (2x)", "Stationed: mid-kitchen" },
            new[] { "Gear breaks down mid-rush", "Rewire it: the wiring task", "Co-op only" },
            new[] { "Mop spills (they slow you)", "Bag the bin when it's full", "Co-op only" },
        };
        static readonly Color[] ROLE_COLS = { new Color(0.86f, 0.32f, 0.2f), new Color(0.2f, 0.38f, 0.78f), new Color(0.92f, 0.62f, 0.14f), new Color(0.2f, 0.62f, 0.4f) };

        // ---- stations ----
        const int S_TRASH = 0, S_BOX_B = 1, S_BOX_N = 2, S_DOUGH = 3, S_BOARD = 4, S_SAUCE = 5, S_OVEN = 6, S_ROLLER = 7, S_MICRO = 8,
                  S_BEANS = 9, S_CORN = 10, S_CUPS = 11, S_FOUNTAIN = 12, S_TRAY = 13, S_BELL = 14, S_COUNT = 15;
        const int A_SAUCE_CYCLE = 20, A_CODE = 21, A_ROLE = 100;
        static readonly string[] SAUCES = { "cheese", "guac", "hot" };
        static readonly Color[] SAUCE_COLS = { new Color(1f, 0.82f, 0.3f), new Color(0.45f, 0.75f, 0.25f), new Color(0.85f, 0.18f, 0.1f) };
        const float BAKE = 6f, BURN = 28f, ROLL = 3f, MICRO = 5f, POUR = 3f;
        static readonly int[] RUSH_CUST = { 3, 4, 5 };
        static readonly float[] RUSH_TIME = { 240f, 260f, 280f };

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

        // ---- co-op hazards: MAINTENANCE's breakdowns, JANITOR's spills and the bin ----
        static readonly int[] BREAKABLE = { S_OVEN, S_MICRO, S_ROLLER, S_FOUNTAIN };
        static readonly int[] SPILL_AT = { S_DOUGH, S_BOARD, S_ROLLER, S_MICRO, S_CUPS, S_TRAY, S_BEANS, S_CORN };
        static readonly Vector2[] SPILL_OFF = { new Vector2(0f, 0.2f), new Vector2(-0.45f, 0.35f), new Vector2(0.45f, 0.3f), new Vector2(0.1f, 0.7f) };
        const int BIN_FULL = 4;
        int rushBroken; byte rushBin;      // (sent) broken stations (bits by station id), dumps since the bin was bagged
        float rushBreakT, rushSpillT;      // (host only) the next breakdown / spill
        static Vector3 RushSpillAt(int st, int k) { var d = RDef(st); var o = SPILL_OFF[Mathf.Abs(k) % SPILL_OFF.Length]; return V(d.x + o.x, d.standZ + o.y); }
        bool Broken(int s) => s >= 0 && s < 32 && (rushBroken & (1 << s)) != 0;

        // a rush job's steps, from its station id alone (the same on every computer): the existing minigames
        List<JobStep> RushJobSteps(JobType ty, int[] pa)
        {
            var S = new List<JobStep>();
            int st = pa.Length > 0 ? pa[0] : 0;
            if (ty == JobType.RushFix)   // the wiring panel, propped in front of the broken machine
            {
                var d = RDef(st); var at = RAt(d); var fl = RFloor(d);
                var dir = fl - at; dir.y = 0; dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
                S.Add(Show(Station(MgKind.Wiring, fl, 1.6f), new Vector3(at.x, RUSH_TOP, at.z) + dir * (d.size.z / 2 + 0.12f)));
            }
            else if (ty == JobType.RushMop) S.Add(Station(MgKind.Mop, RushSpillAt(st, pa.Length > 1 ? pa[1] : 0), 1.6f));   // on the floor
            else { var d = RDef(S_TRASH); S.Add(Show(Station(MgKind.Trash, RFloor(d), 1.7f), V(d.x, 0f, d.z))); }   // bag the bin
            return S;
        }

        class RushStation
        {
            public int id, role; public string name; public Vector3 at, size, stand; public Color col;
            public Transform tf; public TextMesh label;
        }
        readonly List<RushStation> rushSt = new List<RushStation>();

        // ---- the host's state (sent to everyone) ----
        [System.NonSerialized] public byte rushStage;   // 0 picking roles, 1 playing, 2 between rushes, 3 over
        byte rushNum, rushResult, rushCust, rushStreak, rushStrikes, rushServed, rushShoos, rushWrongs;
        float rushTime, rushBetween, rushOrderAge, rushNextOrder; int rushTips;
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

        // ================= entering / leaving (host) =================
        public void PlaySoloRush()
        {
            isHost = true; online = false; me = 0;
            ResetPlayers();
            HostStartRush();
        }

        public void HostStartRush()
        {
            if (!isHost) return;
            nightId++;
            phase = Phase.Rush; result = 0; paused = false; overtime = false;
            doorL = doorR = blind = false; seatedBy = -1; power = 100; pings.Clear();
            jobs.Clear(); doneOrder.Clear();
            RushReset();   // (roles are kept, so RUSH AGAIN can start straight away) rushStage = 0;
            int k = 0;
            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i];
                p.ko = 0; p.inv = 0; p.work = -1; p.mgUid = -1; p.SyncApplied();
                if (p.active) { p.spawnPos = V(12.4f + (k % 2) * 0.8f, -23.2f - (k / 2) * 0.6f) + Vector3.up * 0.05f; k++; p.spawnN++; p.pos = p.spawnPos; }
            }
            foreach (var b in bots) { b.st = "home"; b.going = false; b.mv = 0; b.pos = homes[b.def.id].p; b.yaw = homes[b.def.id].yaw; }
            foreach (var j in junkers) { j.st = 0; j.t = float.MaxValue; }
            OnNightStartedLocal();
            Announce("NIGHT RUSH · pick your role!");
        }

        void RushReset()
        {
            rushNum = 0; rushResult = 0; rushCust = 0; rushStreak = rushStrikes = rushServed = rushShoos = rushWrongs = 0;
            rushTime = rushBetween = rushOrderAge = rushNextOrder = 0; rushTips = 0; rushPaid = false;
            orderMain = orderSide = 0; orderOn = false; trayMain = traySide = trayDrink = 0;
            boardSt = boardFlat = boardSauce = gunSauce = 0; ovenOn = rollOn = false; ovenT = rollT = 0; ovenSauce = rollSauce = 0;
            mwSt = mwKind = 0; mwCode = 0; mwT = 0; ftSt = 0; ftT = 0;
            peekSpot = -1; peekT = peekProg = 0; peekWait = 12f;
            rushBroken = 0; rushBin = 0; rushBreakT = 25f; rushSpillT = 20f;
            jobs.Clear(); doneOrder.Clear();
            for (int i = 0; i < MAXP; i++) { rushHand[i] = 0; players[i].ko = 0; players[i].mgUid = -1; }
        }

        // (host, from the role screen) everyone has a role: go
        void RushHostBegin()
        {
            if (!isHost || rushStage != 0) return;
            RushReset();
            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i]; if (!p.active) continue;
                int r = rushRole[i] < 0 ? R_COOK : rushRole[i];
                var ps = RoleSpot(r) + new Vector3(0.35f * (i % 2), 0, 0.3f * (i / 2)) + Vector3.up * 0.05f;
                p.spawnPos = ps; p.spawnN++; p.pos = ps;
            }
            rushStage = 1;
            RushRound(0);
        }

        // (host) back to the lobby / the menu
        void HostAfterRush()
        {
            if (!isHost) return;
            jobs.Clear(); doneOrder.Clear();
            phase = online ? Phase.Lobby : Phase.Menu;
            ShowMenuCamera();
        }

        Vector3 RoleSpot(int r) =>
            r == R_COOK ? V(11.6f, -24.55f) : r == R_SECURITY ? V(11.4f, -23.1f) : r == R_MAINT ? V(14.0f, -23.3f) : V(12.6f, -20.75f);

        void RushRound(int n)
        {
            rushNum = (byte)n;
            rushCust = (byte)(RUSH_CUST[n] + Mathf.Max(0, ActivePlayers() - 1));
            rushTime = RUSH_TIME[n];
            peekWait = Mathf.Max(peekWait, 10f); peekSpot = -1;
            NewOrder();
            Announce("RUSH " + (n + 1) + " · " + rushCust + " customers!");
        }

        void NewOrder()
        {
            int pool = rushNum == 0 ? 5 : 8;   // the first rush has no pizzaritos
            int pick = Random.Range(0, pool);
            orderMain = (byte)(rushNum == 0 ? (pick < 3 ? 1 + pick : 7 + (pick - 3)) : 1 + pick);
            orderSide = (byte)Random.Range(1, 3);
            orderOn = true; rushOrderAge = 0;
        }

        // ================= the host's step =================
        void RushStep(float dt)
        {
            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i]; if (!p.active) continue;
                if (p.cRush != p.aRush) { p.aRush = p.cRush; RushAct(i, p.rushAct, p.rushArg); }
                if (p.cMistake != p.aMistake) p.aMistake = p.cMistake;   // (nothing hunts mistakes in the kitchen)
                if (p.cMgDone != p.aMgDone) { p.aMgDone = p.cMgDone; HostStationDone(i, p.mgDoneUid, p.mgScore); }   // a rush job's minigame
                if (p.ko > 0) p.ko = Mathf.Max(0, p.ko - dt);
            }
            StationsHost();   // who's playing which rush job's minigame (NMStations.cs)
            if (rushStage == 2) { if ((rushBetween -= dt) <= 0) { rushStage = 1; RushRound(rushNum + 1); } return; }
            if (rushStage != 1) return;
            rushTime -= dt;
            if (orderOn) rushOrderAge += dt;
            else if (rushNextOrder > 0 && (rushNextOrder -= dt) <= 0) NewOrder();
            if (ovenOn && !Broken(S_OVEN)) ovenT += dt;   // a broken machine stops (and nothing burns)
            if (rollOn && !Broken(S_ROLLER)) rollT += dt;
            if (mwSt == 2 && !Broken(S_MICRO) && (mwT += dt) >= MICRO) mwSt = 3;
            if (ftSt == 1 && !Broken(S_FOUNTAIN) && (ftT += dt) >= POUR) ftSt = 2;
            RushPeekers(dt);
            RushHazards(dt);
            if (rushStage == 1 && rushTime <= 0) RushEnd(false, "The clock ran out.");
        }

        void RushSay(int i, string s) { rushSay[i] = s; rushSayN[i]++; }

        // ---- everyone has their own jobs (co-op): only that role's guard, unless nobody has it or they're knocked out ----
        bool RoleUp(int r) { for (int i = 0; i < MAXP; i++) if (players[i].active && players[i].ko <= 0 && rushRole[i] == r) return true; return false; }
        bool RushMayCook(int i) => !Coop || rushRole[i] == R_COOK || !RoleUp(R_COOK);
        bool RushMayShoo(int i) => !Coop || rushRole[i] == R_SECURITY || !RoleUp(R_SECURITY);
        static int RushJobRole(Job j) => j.ty == JobType.RushFix ? R_MAINT : R_JANITOR;
        public bool RushMayJob(int i, Job j) => j.ty < JobType.RushFix || !Coop || rushRole[i] == RushJobRole(j) || !RoleUp(RushJobRole(j));
        int CountJobs(JobType t) { int n = 0; foreach (var j in jobs) if (j.ty == t) n++; return n; }

        // (host, co-op only) gear breaks down, things get spilled
        void RushHazards(float dt)
        {
            if (!Coop) return;
            if ((rushBreakT -= dt) <= 0)
            {
                rushBreakT = Mathf.Max(14f, Random.Range(28f, 45f) - rushNum * 4f);
                var free = new List<int>();
                foreach (var s in BREAKABLE) if (!Broken(s)) free.Add(s);
                if (free.Count > 0 && CountJobs(JobType.RushFix) < 2)
                {
                    int s = free[Random.Range(0, free.Count)];
                    rushBroken |= 1 << s;
                    jobs.Add(MakeJob(JobType.RushFix, new[] { s }, true));
                    Announce("The " + RDef(s).name + " broke down! MAINTENANCE: rewire it");
                }
            }
            if ((rushSpillT -= dt) <= 0)
            {
                rushSpillT = Mathf.Max(12f, Random.Range(25f, 40f) - rushNum * 3f);
                if (CountJobs(JobType.RushMop) < 2)
                {
                    int s = SPILL_AT[Random.Range(0, SPILL_AT.Length)], k = Random.Range(0, SPILL_OFF.Length);
                    bool clash = false; foreach (var j in jobs) if (j.ty == JobType.RushMop && j.pa[0] == s) clash = true;
                    if (!clash)
                    {
                        jobs.Add(MakeJob(JobType.RushMop, new[] { s, k }, true));
                        Announce("Spill by the " + RDef(s).name + "! JANITOR: mop it up (it slows everyone down)");
                    }
                }
            }
        }

        // (host) something went in the bin
        void RushBinAdd()
        {
            if (!Coop || rushBin >= BIN_FULL) return;
            if (++rushBin >= BIN_FULL && CountJobs(JobType.RushBin) == 0)
            {
                jobs.Add(MakeJob(JobType.RushBin, new[] { (int)S_TRASH }, true));
                Announce("The bin is full! JANITOR: bag the trash");
            }
        }

        // (host, from HostStationDone) a rush job's minigame was finished
        void RushJobDone(Job j, int slot, int score)
        {
            jobs.Remove(j);
            int bonus = score >= 80 ? 3 : 2;
            rushTips += bonus;
            if (j.ty == JobType.RushFix) { rushBroken &= ~(1 << j.pa[0]); Announce(PName(slot) + " got the " + RDef(j.pa[0]).name + " running again · +$" + bonus); }
            else if (j.ty == JobType.RushMop) Announce(PName(slot) + " mopped up the spill · +$" + bonus);
            else { rushBin = 0; Announce(PName(slot) + " bagged the trash · +$" + bonus); }
        }

        void RushAct(int i, int act, int arg)
        {
            if (act >= A_ROLE && act < A_ROLE + 4)
            {
                if (rushStage != 0) return;
                int r = act - A_ROLE;
                for (int k = 0; k < MAXP; k++) if (k != i && players[k].active && rushRole[k] == r && Coop) { RushSay(i, ROLE_NAMES[r] + " is taken"); return; }
                rushRole[i] = (sbyte)r; return;
            }
            if (rushStage != 1 && rushStage != 2) return;
            var p = players[i]; if (p.ko > 0) return;
            if (!RushMayCook(i)) { RushSay(i, "That's the COOK's station."); return; }
            int bk = act == A_CODE ? S_MICRO : act;
            if (Broken(bk)) { RushSay(i, "The " + RDef(bk).name + " is broken: MAINTENANCE has to fix it."); return; }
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
                    if (Coop && rushBin >= BIN_FULL) { RushSay(i, "The bin is full: JANITOR has to bag it."); return; }
                    if (h != 0) { rushHand[i] = 0; RushSay(i, "Dumped."); RushBinAdd(); }
                    else if (trayMain != 0 || traySide != 0 || trayDrink != 0) { trayMain = traySide = trayDrink = 0; RushSay(i, "Tray dumped."); RushBinAdd(); }
                    return;
                case S_BOX_B: case S_BOX_N:
                    if (h != 0) { Full(); return; }
                    rushHand[i] = Item(I_BOX, act == S_BOX_B ? 0 : 1, 0, Random.Range(100, 1000)); RushSay(i, "Took a " + (act == S_BOX_B ? "burrito" : "nachos") + " box."); return;
                case S_DOUGH: if (h != 0) { Full(); return; } rushHand[i] = Item(I_DOUGH); return;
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
                    if (h == 0) rushHand[i] = Item(I_LADLE, act == S_BEANS ? 0 : 1);
                    else if (ITy(h) == I_LADLE) rushHand[i] = 0;
                    else Full();
                    return;
                case S_CUPS: if (h != 0) { Full(); return; } rushHand[i] = Item(I_CUP); return;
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
                int tip = 5 + Mathf.Max(0, Mathf.RoundToInt((45f - rushOrderAge) / 3f)) + rushStreak * 2;
                rushTips += tip; rushStreak++; rushServed++;
                trayMain = traySide = trayDrink = 0; orderOn = false;
                Announce("Order up! +$" + tip + " tip" + (rushStreak > 1 ? "  ·  streak x" + rushStreak : ""));
                if (rushCust > 0) rushCust--;
                if (rushCust == 0)
                {
                    if (rushNum >= 2) { RushEnd(true, "All three rushes served!"); return; }
                    rushStage = 2; rushBetween = 4.5f; peekSpot = -1;
                    Announce("RUSH " + (rushNum + 1) + " CLEARED · the peekers back off...");
                }
                else rushNextOrder = 1.2f;
            }
            else
            {
                rushTime -= 3f; rushStreak = 0; rushWrongs++;
                Announce("\"That's not my order!\" Dump the tray and remake it. -3 s");
            }
        }

        void RushEnd(bool won, string why)
        {
            rushStage = 3; rushResult = (byte)(won ? 1 : 2); peekSpot = -1;
            Announce((won ? "SHIFT COMPLETE · " : "RUSH OVER · ") + why);
            if (rushPaid) return;
            rushPaid = true;
            money += rushTips; SaveWallet();   // tips go into the team's wallet (NMDay.cs)
            for (int i = 0; i < MAXP; i++) if (players[i].active) players[i].tix += 3 + rushServed + rushTips / 10;
            if (rushTips > PlayerPrefs.GetInt("nm_rush_best", 0)) { PlayerPrefs.SetInt("nm_rush_best", rushTips); PlayerPrefs.Save(); }
        }

        // ---- the peekers: crank at the hall door / the freezer door, skitter at the ceiling vent ----
        Vector3 PeekShown(int s) => s == 0 ? VR(0.05f, 0, -33f) : s == 1 ? VR(5.25f, 0, -27.05f) : VR(2.5f, 2.62f, -29.2f);
        Vector3 PeekHidden(int s) => s == 0 ? VR(-0.7f, 0, -33f) : s == 1 ? VR(5.25f, 0, -26.3f) : VR(2.5f, 3.5f, -29.2f);
        Vector3 PeekEye(int s) => s == 2 ? PeekShown(2) + Vector3.up * 0.1f : PeekShown(s) + Vector3.up * 1.55f;
        static readonly string[] PEEK_WHERE = { "the hall door", "the freezer door", "the ceiling vent" };

        void RushPeekers(float dt)
        {
            if (peekSpot < 0)
            {
                if ((peekWait -= dt) > 0) return;
                peekSpot = (sbyte)Random.Range(0, 3); peekT = 0; peekProg = 0;
                return;
            }
            peekT += dt;
            var eye = PeekEye(peekSpot);
            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i]; if (!p.active || p.ko > 0 || !RushMayShoo(i)) continue;   // SECURITY's job (co-op)
                var from = p.pos + Vector3.up * 1.6f;
                var to = eye - from; if (to.magnitude > 15f) continue;
                var fwd = Quaternion.Euler(p.rushPitch, p.yaw, 0) * Vector3.forward;
                bool lookout = rushRole[i] == R_SECURITY;
                if (Vector3.Angle(fwd, to) < (lookout ? 14f : 10f)) peekProg += dt * (lookout ? 2f : 1f);
            }
            if (peekProg >= 1f)
            {
                rushShoos++;
                Announce("It slunk away from " + PEEK_WHERE[peekSpot] + ".");
                peekSpot = -1; peekWait = Random.Range(14f, 24f) - rushNum * 3f;
                return;
            }
            if (peekT >= 7f - rushNum)
            {
                // it gets the nearest guard
                int best = -1; float bd = float.MaxValue;
                for (int i = 0; i < MAXP; i++) { var p = players[i]; if (!p.active || p.ko > 0) continue; float d = (p.pos - eye).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
                string who = PeekName(peekSpot);
                peekSpot = -1; peekWait = Random.Range(12f, 20f) - rushNum * 2f;
                rushStrikes++;
                if (best >= 0) { players[best].ko = 8f; Announce(who + " got " + PName(best) + "!  Strike " + rushStrikes + " of 3"); }
                if (rushStrikes >= 3) RushEnd(false, who + " got the kitchen.");
            }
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
            w.Write(rushStage); w.Write(rushNum); w.Write(rushResult); w.Write(rushCust); w.Write(rushTime); w.Write(rushBetween);
            w.Write(rushTips); w.Write(rushStreak); w.Write(rushStrikes); w.Write(rushServed); w.Write(rushShoos); w.Write(rushWrongs);
            w.Write(orderMain); w.Write(orderSide); w.Write(orderOn); w.Write(rushOrderAge);
            w.Write(trayMain); w.Write(traySide); w.Write(trayDrink);
            w.Write(boardSt); w.Write(boardFlat); w.Write(boardSauce); w.Write(gunSauce);
            w.Write(ovenOn); w.Write(ovenT); w.Write(ovenSauce); w.Write(rollOn); w.Write(rollT); w.Write(rollSauce);
            w.Write(mwSt); w.Write(mwKind); w.Write(mwCode); w.Write(mwT); w.Write(ftSt); w.Write(ftT);
            w.Write(peekSpot); w.Write(peekT); w.Write(peekProg); w.Write(rushBroken); w.Write(rushBin);
            for (int i = 0; i < MAXP; i++) { w.Write(rushRole[i]); w.Write(rushHand[i]); w.Write(rushSayN[i]); w.Write(rushSay[i] ?? ""); }
        }

        void ReadRush(BinaryReader r)
        {
            rushStage = r.ReadByte(); rushNum = r.ReadByte(); rushResult = r.ReadByte(); rushCust = r.ReadByte(); rushTime = r.ReadSingle(); rushBetween = r.ReadSingle();
            rushTips = r.ReadInt32(); rushStreak = r.ReadByte(); rushStrikes = r.ReadByte(); rushServed = r.ReadByte(); rushShoos = r.ReadByte(); rushWrongs = r.ReadByte();
            orderMain = r.ReadByte(); orderSide = r.ReadByte(); orderOn = r.ReadBoolean(); rushOrderAge = r.ReadSingle();
            trayMain = r.ReadByte(); traySide = r.ReadByte(); trayDrink = r.ReadByte();
            boardSt = r.ReadByte(); boardFlat = r.ReadByte(); boardSauce = r.ReadByte(); gunSauce = r.ReadByte();
            ovenOn = r.ReadBoolean(); ovenT = r.ReadSingle(); ovenSauce = r.ReadByte(); rollOn = r.ReadBoolean(); rollT = r.ReadSingle(); rollSauce = r.ReadByte();
            mwSt = r.ReadByte(); mwKind = r.ReadByte(); mwCode = r.ReadInt16(); mwT = r.ReadSingle(); ftSt = r.ReadByte(); ftT = r.ReadSingle();
            peekSpot = r.ReadSByte(); peekT = r.ReadSingle(); peekProg = r.ReadSingle(); rushBroken = r.ReadInt32(); rushBin = r.ReadByte();
            for (int i = 0; i < MAXP; i++) { rushRole[i] = r.ReadSByte(); rushHand[i] = r.ReadInt32(); rushSayN[i] = r.ReadInt32(); rushSay[i] = r.ReadString(); }
        }

        // ================= local: aiming at stations, the keypad, sounds =================
        int rushAim = -1; string rushCodeIn = ""; int rushSaySeen; float rushSayT; string rushSayShown = "";
        int lastTips, lastWrongs, lastStrikes; sbyte lastPeek = -1; float lastKo; float rushScareT; int lastStage = -1;

        static readonly Key[] DIGITS = { Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
        static readonly Key[] NUMPAD = { Key.Numpad0, Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4, Key.Numpad5, Key.Numpad6, Key.Numpad7, Key.Numpad8, Key.Numpad9 };
        void RushSend(PlayerState p, int act, int arg = 0) { p.rushAct = (byte)act; p.rushArg = arg; p.cRush++; }

        bool RushNeedsMouse => phase == Phase.Rush && (rushStage == 0 || rushStage == 3);

        // (from Interact) aim at a station, click (or E) to use it
        void RushInteract(PlayerState p)
        {
            rushAim = -1;
            if ((rushStage != 1 && rushStage != 2) || p.ko > 0) return;
            bool cook = RushMayCook(me);
            if (cook && Pressed(Key.C)) RushSend(p, A_SAUCE_CYCLE);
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
            // a rush job close by (a broken machine, a spill, the full bin): E starts its minigame
            Job near = null; float nd = float.MaxValue;
            foreach (var j in jobs)
            {
                var s = j.Cur; if (j.ty < JobType.RushFix || s == null || s.k != StepKind.Station) continue;
                float d = (s.at - p.pos).magnitude; if (d <= s.r && d < nd) { nd = d; near = j; }
            }
            if (near != null)
            {
                bool may = RushMayJob(me, near);
                if (may && (rushAim < 0 || rushRole[me] != R_COOK))
                {
                    rushCodeIn = "";
                    if (near.lockBy >= 0 && near.lockBy != me) { prompt = PName(near.lockBy) + " is on it"; return; }
                    prompt = "E · " + JOB_NAMES[(int)near.ty] + "  (" + Minigame.Name(near.Cur.game) + ")";
                    if (Pressed(Key.E)) RequestStation(p, near);
                    return;
                }
                if (!may && rushAim < 0) { prompt = JOB_NAMES[(int)near.ty] + ": that's " + ROLE_NAMES[RushJobRole(near)] + "'s job"; return; }
            }
            if (rushAim < 0) { rushCodeIn = ""; return; }
            var st = rushSt[rushAim];
            if (!cook) { rushCodeIn = ""; prompt = st.name + ": the COOK's station"; return; }
            if (Broken(st.id)) { rushCodeIn = ""; prompt = st.name + " is broken: MAINTENANCE fixes it"; return; }
            if (st.id == S_MICRO && mwSt == 1)
            {
                for (int dgt = 0; dgt < 10; dgt++)
                    if (Pressed(DIGITS[dgt]) || Pressed(NUMPAD[dgt])) rushCodeIn += dgt;
                if (Pressed(Key.Backspace) && rushCodeIn.Length > 0) rushCodeIn = rushCodeIn.Substring(0, rushCodeIn.Length - 1);
                if (rushCodeIn.Length >= 3) { RushSend(p, A_CODE, int.Parse(rushCodeIn)); rushCodeIn = ""; }
                prompt = "Type the code " + mwCode + " :  " + (rushCodeIn + "___").Substring(0, 3);
                return;
            }
            rushCodeIn = "";
            prompt = "Click · " + st.name + RushHint(st.id, rushHand[me]);
            if (Clicked || Pressed(Key.E)) RushSend(p, st.id);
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

        // spills slow you down (NMPlayer's speed)
        public float RushSlow(Vector3 pos)
        {
            if (phase != Phase.Rush) return 1f;
            foreach (var j in jobs) if (j.ty == JobType.RushMop && j.Cur != null && (j.Cur.at - pos).sqrMagnitude < 1f) return 0.5f;
            return 1f;
        }

        // ---- the NEXT step: your role's own job in co-op, the order otherwise ----
        (string text, int station, int role) RushNext()
        {
            if (Coop && orderOn)
            {
                int mine = rushRole[me];
                if (mine == R_MAINT)
                {
                    foreach (var j in jobs) if (j.ty == JobType.RushFix) return ("Rewire the " + RDef(j.pa[0]).name + ": walk up and press E", j.pa[0], R_MAINT);
                    return ("All the gear is running. Watch for breakdowns", -1, R_MAINT);
                }
                if (mine == R_JANITOR)
                {
                    foreach (var j in jobs) if (j.ty == JobType.RushBin) return ("The bin is full: bag it at TRASH (E)", S_TRASH, R_JANITOR);
                    foreach (var j in jobs) if (j.ty == JobType.RushMop) return ("Mop the spill by the " + RDef(j.pa[0]).name + " (E)", j.pa[0], R_JANITOR);
                    return ("The floor's clean. Bin " + rushBin + "/" + BIN_FULL, -1, R_JANITOR);
                }
                if (mine == R_SECURITY)
                    return (peekSpot >= 0 ? "Stare it down at " + PEEK_WHERE[peekSpot] + "!" : "Watch the hall door, the freezer door and the ceiling vent", -1, R_SECURITY);
            }
            var c = RushCookNext();
            if (Broken(c.station)) return ("The " + RDef(c.station).name + " is broken: MAINTENANCE has to fix it", c.station, R_MAINT);
            if (c.station == S_TRASH && Coop && rushBin >= BIN_FULL) return ("The bin is full: JANITOR has to bag it", S_TRASH, R_JANITOR);
            return c;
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
            bool on = phase == Phase.Rush;
            if (!on) { if (rushRoot != null) RushTeardown(); return; }
            if (rushRoot == null) RushBuild();
            var p = players[me];
            p.rushPitch = lookPitch;
            // stations: labels light up when they're the next step / aimed at
            var next = RushNext();
            foreach (var s in rushSt)
            {
                if (s.label == null) continue;
                bool aim = rushSt.IndexOf(s) == rushAim, nx = s.id == next.station;
                bool bad = Broken(s.id) || (s.id == S_TRASH && Coop && rushBin >= BIN_FULL);
                s.label.color = bad ? new Color(1f, 0.3f, 0.25f) : aim ? new Color(1f, 0.85f, 0.3f) : nx ? new Color(0.5f, 1f, 0.55f) : new Color(0.85f, 0.85f, 0.85f);
                s.label.text = s.name + (bad ? (s.id == S_TRASH ? "  FULL!" : "  BROKEN!") : nx ? "  ◄" : "");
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
            ticketText.text = orderOn ? "ORDER\n" + MainName(orderMain) + "\n+ " + SideName(orderSide) + "\n+ soda" : rushStage == 3 ? "CLOSED" : "...";
            // held items: in front of your camera, at the others' chests
            for (int i = 0; i < MAXP; i++)
            {
                var o = players[i]; int h = rushHand[i];
                bool show = o.active && h != 0 && o.ko <= 0;
                heldTf[i].gameObject.SetActive(show);
                if (!show) continue;
                heldTf[i].GetComponent<Renderer>().sharedMaterial = Mat(ItemCol(h));
                heldTf[i].localScale = ITy(h) == I_RAW || ITy(h) == I_BAKED ? (IHas(h, F_ROLLED) ? new Vector3(0.09f, 0.09f, 0.26f) : new Vector3(0.28f, 0.02f, 0.28f)) : ITy(h) == I_LADLE ? new Vector3(0.08f, 0.08f, 0.08f) : new Vector3(0.12f, 0.12f, 0.12f);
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

        void RushSounds(PlayerState p)
        {
            if (rushSayN[me] != rushSaySeen) { rushSaySeen = rushSayN[me]; rushSayShown = rushSay[me]; rushSayT = 2.6f; Beep(520f, 0.05f, 0.25f); }
            if (rushSayT > 0) rushSayT -= Time.deltaTime;
            if (rushStage != lastStage) { if (rushStage == 1 && lastStage == 0) { lastTips = rushTips; lastWrongs = rushWrongs; lastStrikes = rushStrikes; } lastStage = rushStage; }
            if (rushTips > lastTips) { lastTips = rushTips; if (cast != null && cast.rushBell != null) OneShotAt(camTf.position, cast.rushBell, 0.8f); else { Beep(880f, 0.12f, 0.4f); Beep(1320f, 0.2f, 0.35f, 0.12f); } }
            if (rushWrongs > lastWrongs) { lastWrongs = rushWrongs; Beep(120f, 0.4f, 0.5f); }
            if (peekSpot != lastPeek)
            {
                if (peekSpot >= 0) { if (cast != null && cast.rushKnock != null) OneShotAt(PeekEye(peekSpot), cast.rushKnock, 1f); else Beep(95f, 0.25f, 0.7f, 0f, PeekEye(peekSpot)); }
                lastPeek = peekSpot;
            }
            if (rushStrikes > lastStrikes) lastStrikes = rushStrikes;
            if (p.ko > 0 && lastKo <= 0 && phase == Phase.Rush)   // it got me: a jumpscare
            {
                rushScareT = 1.2f;
                if (cast != null && cast.rushScare != null) OneShotAt(camTf.position, cast.rushScare, 1f); else { Beep(70f, 1f, 0.9f); Beep(900f, 0.8f, 0.35f); }
            }
            lastKo = p.ko;
            if (rushScareT > 0) rushScareT -= Time.deltaTime;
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
            rushRoot = new GameObject("Night Rush").transform; rushRoot.SetParent(transform, false);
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
            lastStage = -1; lastPeek = -1;
        }

        // ================= the HUD =================
        void DrawRushHud(float w, float h)
        {
            MenuStyles();
            var p = players[me];
            if (rushStage == 0) { DrawRoleCards(w, h); return; }
            // the order ticket, top left
            Fill(new Rect(14, 14, 300, 150), new Color(0.94f, 0.92f, 0.86f, 0.95f));
            var ink = new Color(0.12f, 0.1f, 0.1f);
            GUI.Label(new Rect(26, 18, 280, 24), orderOn ? "ORDER  ·  waiting " + Mathf.FloorToInt(rushOrderAge) + "s" : "ORDER", Tint(label, ink));
            if (orderOn)
            {
                GUI.Label(new Rect(26, 46, 280, 24), (trayMain == orderMain ? "✓ " : "•  ") + "Main: " + MainName(orderMain), Tint(label, trayMain == orderMain ? new Color(0.1f, 0.5f, 0.15f) : ink));
                GUI.Label(new Rect(26, 72, 280, 24), (traySide == orderSide ? "✓ " : "•  ") + "Side: " + SideName(orderSide), Tint(label, traySide == orderSide ? new Color(0.1f, 0.5f, 0.15f) : ink));
                GUI.Label(new Rect(26, 98, 280, 24), (trayDrink != 0 ? "✓ " : "•  ") + "Drink: soda", Tint(label, trayDrink != 0 ? new Color(0.1f, 0.5f, 0.15f) : ink));
                GUI.Label(new Rect(26, 128, 280, 24), "Sauce gun: " + SAUCES[gunSauce] + "  (C)", Tint(small, new Color(0.35f, 0.3f, 0.3f)));
            }
            // the rush, the clock, tips and strikes, top right
            GUI.Label(new Rect(w - 320, 12, 300, 32), "RUSH " + (rushNum + 1) + " / 3  ·  " + Mathf.Max(0, Mathf.CeilToInt(rushTime)) + "s", Tint(big, rushTime < 30 && (int)(Time.time * 3) % 2 == 0 ? new Color(1f, 0.4f, 0.35f) : Color.white).Right());
            GUI.Label(new Rect(w - 320, 44, 300, 22), rushCust + " customer" + (rushCust == 1 ? "" : "s") + " left  ·  tips $" + rushTips + (rushStreak > 1 ? "  ·  streak x" + rushStreak : ""), Tint(small, new Color(0.5f, 1f, 0.5f)).Right());
            string strikes = ""; for (int i = 0; i < 3; i++) strikes += i < rushStrikes ? "✖ " : "○ ";
            GUI.Label(new Rect(w - 320, 66, 300, 22), "Strikes  " + strikes + "  ·  you: " + (rushRole[me] >= 0 ? ROLE_NAMES[rushRole[me]] : "-"), Tint(small, new Color(1f, 0.6f, 0.5f)).Right());
            // what you're holding, and the next step
            GUI.Label(new Rect(0, h - 92, w, 24), "Holding: " + ItemName(rushHand[me]), small.Center());
            var nx = RushNext();
            bool mine = nx.role == rushRole[me] || !Coop;
            Fill(new Rect(w / 2 - 330, h - 66, 660, 34), new Color(0, 0, 0, 0.6f));
            GUI.Label(new Rect(w / 2 - 330, h - 66, 660, 34), (nx.role >= 0 ? "NEXT (" + ROLE_NAMES[nx.role] + "): " : "") + nx.text, Tint(label, mine ? new Color(0.5f, 1f, 0.55f) : new Color(0.75f, 0.75f, 0.75f)).Center());
            // a peeker: red edge on its side of your view, and how close it is to giving up
            if (peekSpot >= 0)
            {
                var to = PeekEye(peekSpot) - camTf.position;
                float side = Vector3.Dot(camTf.right, to.normalized), up = Vector3.Dot(camTf.up, to.normalized), ahead = Vector3.Dot(camTf.forward, to.normalized);
                float pulse = 0.35f + 0.25f * Mathf.Sin(Time.time * 10f);
                var red = new Color(1f, 0.1f, 0.05f, pulse);
                if (ahead < 0.85f)
                {
                    if (Mathf.Abs(side) > Mathf.Abs(up)) Fill(side > 0 ? new Rect(w - 26, 0, 26, h) : new Rect(0, 0, 26, h), red);
                    else Fill(up > 0 ? new Rect(0, 0, w, 22) : new Rect(0, h - 22, w, 22), red);
                }
                GUI.Label(new Rect(0, 120, w, 28), "⚠ Something at " + PEEK_WHERE[peekSpot] + "! Keep your crosshair on it", Tint(big, new Color(1f, 0.35f, 0.3f)));
                Fill(new Rect(w / 2 - 120, 152, 240, 8), new Color(0, 0, 0, 0.6f));
                Fill(new Rect(w / 2 - 120, 152, 240 * Mathf.Clamp01(peekProg), 8), new Color(0.5f, 1f, 0.55f));
            }
            if (rushStage == 2) GUI.Label(new Rect(0, h * 0.3f, w, 40), "RUSH CLEARED · next rush in " + Mathf.CeilToInt(rushBetween) + "s", Tint(title, new Color(0.5f, 1f, 0.55f)));
            if (rushSayT > 0 && rushSayShown.Length > 0) GUI.Label(new Rect(0, h * 0.62f + 32, w, 26), rushSayShown, Tint(label, new Color(1f, 0.85f, 0.4f)).Center());
            if (!InMinigame)
            {
                if (prompt.Length > 0) GUI.Label(new Rect(0, h * 0.62f, w, 30), prompt, big);
                GUI.Label(new Rect(w / 2 - 6, h / 2 - 14, 12, 26), "·", big);
            }
            if (p.ko > 0)
            {
                Fill(new Rect(0, 0, w, h), new Color(0.25f, 0, 0, 0.55f));
                GUI.Label(new Rect(0, h * 0.4f, w, 40), "KNOCKED OUT · " + Mathf.CeilToInt(p.ko) + "s", Tint(title, new Color(1f, 0.4f, 0.35f)));
            }
            if (rushScareT > 0) Fill(new Rect(0, 0, w, h), new Color(0.6f, 0f, 0f, rushScareT / 1.2f * 0.8f));
            if (!InMinigame) { DrawJobMarkers(); DrawNameTags(); }   // breakdowns, spills, the full bin (NMUI.cs)
            DrawMinigame();   // a rush job's minigame (NMStations.cs): ESC or right-click steps away from it
            if (rushStage == 3) DrawRushResults(w, h);
            else if (menuOpen)
            {
                Dim(0.6f);
                GUI.Label(new Rect(0, h / 2 - 110, w, 50), "PAUSED", title);
                if (GUI.Button(new Rect(w / 2 - 110, h / 2 - 40, 220, 42), "RESUME")) menuOpen = false;
                if (GUI.Button(new Rect(w / 2 - 110, h / 2 + 10, 220, 42), online ? "LEAVE THE GAME" : "QUIT TO MENU")) { menuOpen = false; if (online) Leave(); else { phase = Phase.Menu; ShowMenuCamera(); } }
                if (isHost && online && GUI.Button(new Rect(w / 2 - 110, h / 2 + 60, 220, 42), "BACK TO LOBBY")) { menuOpen = false; HostAfterRush(); }
            }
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
            // four cards
            float gap = 18, cw = Mathf.Min(230, (w - 60 - gap * 3) / 4f), ch = Mathf.Min(cw * 1.45f, h - 250), x0 = w / 2 - (cw * 4 + gap * 3) / 2, y0 = 110;
            for (int r = 0; r < 4; r++)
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
            GUI.Label(new Rect(0, by - 4, w, 22), Coop ? "Co-op: each role has its own jobs. A role nobody picked (or whose guard is knocked out) is anyone's."
                : "Solo: you're the cook and security. No breakdowns, spills or full bin.", small.Center());
            if (isHost)
            {
                GUI.enabled = all;
                if (Tape(new Rect(w / 2 - 170, by + 22, 340, 56), "START THE RUSH", -1.5f, true)) RushHostBegin();
                GUI.enabled = true;
                if (!all) GUI.Label(new Rect(0, by + 84, w, 22), "Waiting for everyone to pick a role...", small.Center());
            }
            else GUI.Label(new Rect(0, by + 30, w, 26), all ? "Waiting for the host to start..." : "Pick a role!", label.Center());
            if (Tape(new Rect(24, h - 70, 160, 46), "BACK", 1.2f)) { if (isHost) HostAfterRush(); else Leave(); }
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
            }
        }

        void DrawRushResults(float w, float h)
        {
            Dim(0.6f);
            bool won = rushResult == 1;
            GUI.Label(new Rect(0, h * 0.18f, w, 60), won ? "SHIFT COMPLETE" : "RUSH OVER", Tint(title, won ? new Color(0.4f, 0.9f, 0.5f) : new Color(1f, 0.4f, 0.35f)));
            GUI.Label(new Rect(0, h * 0.18f + 64, w, 26), "Served " + rushServed + "  ·  Tips $" + rushTips + "  ·  Shooed " + rushShoos + "  ·  Wrong orders " + rushWrongs, label.Center());
            GUI.Label(new Rect(0, h * 0.18f + 92, w, 26), "Tips went into the team wallet. Everyone got " + (3 + rushServed + rushTips / 10) + " tickets.  Best tips: $" + Mathf.Max(rushTips, PlayerPrefs.GetInt("nm_rush_best", 0)), Tint(small, new Color(1f, 0.81f, 0.25f)).Center());
            if (isHost)
            {
                if (Tape(new Rect(w / 2 - 300, h * 0.5f, 280, 56), "RUSH AGAIN", -1.5f, true)) HostStartRush();
                if (Tape(new Rect(w / 2 + 20, h * 0.5f, 280, 56), "BACK", 1.2f)) HostAfterRush();
            }
            else GUI.Label(new Rect(0, h * 0.5f, w, 30), "Waiting for the host...", label.Center());
        }
    }

    static class NMRushStyle
    {
        public static GUIStyle Sized(this GUIStyle s, int size) => new GUIStyle(s) { fontSize = size };
    }
}
