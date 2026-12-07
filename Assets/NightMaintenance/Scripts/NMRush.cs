using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // ROLES and THE KITCHEN: part of every Night Shift (this used to be the separate NIGHT RUSH mode).
    //  - Every night starts on the "Choose Your Role" cards (the clock waits). In co-op everyone has their own jobs:
    //      COOK        the kitchen: tickets come in all night. Each one is made at the PIZZA STATION (the hands-on pizza
    //                  minigame, now with the ticket's extras: roll it into a pizzarito, scoop a side, pour a soda),
    //                  for tips. Serving tonight's orders is on the checklist. Every order leaves dirty dishes: wash
    //                  them at the sink (the Wash minigame), or the pizza station runs out of clean plates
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
            new[] { "Tickets come in all night", "Pizza, burritos, nachos, soda", "Wash the dishes too" },
            new[] { "The guard chair is yours", "Cams, doors, lure, flash", "Keep the batteries topped up" },
            new[] { "Faults, repairs, the arcade", "Tonight: a broken animatronic", "Haul it to Parts & Service" },
            new[] { "Mop, scrub, trash, recycling", "Bus the tables", "Diners leave dirty tables" },
            new[] { "You do every job", "No kitchen orders", "Solo only" },
        };
        static readonly Color[] ROLE_COLS = { new Color(0.86f, 0.32f, 0.2f), new Color(0.2f, 0.38f, 0.78f), new Color(0.92f, 0.62f, 0.14f), new Color(0.2f, 0.62f, 0.4f), new Color(0.45f, 0.45f, 0.5f) };

        // ---- the kitchen's tickets: a pizza (cheese / pepperoni / sausage), maybe rolled into a pizzarito, a side, a soda ----
        const int A_ROLE = 100, A_STOCK = 24;
        static readonly string[] PIZZA_KINDS = { "cheese", "pepperoni", "sausage" };
        static readonly string[] SIDES = { "", "beans", "corn" };
        const int DISH_WASH = 2, DISH_FULL = 5;   // a wash job from 2 dirty orders; 5 = no clean plates
        // the dish: a pizza, a BURRITO (a tortilla, beans or corn in it, microwaved, rolled up) or NACHOS (chips, cheese,
        // microwaved, beans or corn on top). A burrito tips $4 more, nachos $2 (they're more work)
        const int DISH_PIZZA = 0, DISH_BURRITO = 1, DISH_NACHOS = 2;
        static readonly int[] DISH_TIP = { 0, 4, 2 };
        static string OrderName(int kind, bool roll, int side, bool drink, int dish = DISH_PIZZA) =>
            (dish == DISH_BURRITO ? SIDES[Mathf.Clamp(side, 1, 2)] + " burrito" : dish == DISH_NACHOS ? "nachos with " + SIDES[Mathf.Clamp(side, 1, 2)]
             : PIZZA_KINDS[Mathf.Clamp(kind, 0, 2)] + (roll ? " pizzarito" : " pizza") + (side > 0 ? " + " + SIDES[side] : "")) + (drink ? " + soda" : "");
        string CurOrder => OrderName(orderKind, orderRoll, orderSide, orderDrink, orderDish);
        int[] CurOrderPa => new[] { (int)orderKind, orderRoll ? 1 : 0, (int)orderSide, orderDrink ? 1 : 0, (int)orderDish };

        // ---- the roles' own jobs (NMJobs.cs builds their steps through here) ----
        static readonly Vector3 ROBOT_SPOT = new Vector3(0.9f, 0f, 0.6f);   // where the broken animatronic is propped, from the bench
        List<JobStep> RoleJobSteps(JobType ty, int[] pa)
        {
            var S = new List<JobStep>();
            switch (ty)
            {
                case JobType.Serve:   // one step per order (the host ticks them off as the cook serves): never worked by hand
                    {
                        int n = Mathf.Clamp(pa.Length > 0 ? pa[0] : 3, 1, 20);
                        for (int k = 0; k < n; k++) S.Add(new JobStep { k = StepKind.Wait, at = prepAt, lab = "serve an order", r = 0f });
                        return S;
                    }
                case JobType.Cook: S.Add(Show(Station(MgKind.Pizza, prepAt), V(13, .98f, -21.8f))); return S;       // the pizza station (the ticket rides in pa)
                case JobType.Dishes: S.Add(Show(Station(MgKind.Wash, sinkAt), V(15, .98f, -25.6f))); return S;      // the sink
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

        // ---- the host's state (sent to everyone) ----
        [System.NonSerialized] public bool rolePick;   // the role cards are up (the night's clock waits)
        [System.NonSerialized] public bool kitchenOn;  // somebody is the COOK tonight: tickets and peekers
        sbyte brokenBot = -1;                          // tonight's broken animatronic (MAINTENANCE), -1 none
        byte rushStreak, rushServed, rushShoos, dishes;
        float rushOrderAge, rushNextOrder; int rushTips;
        bool orderOn; byte orderKind, orderSide, orderDish; bool orderRoll, orderDrink;
        sbyte peekSpot = -1; float peekT, peekProg, peekWait;
        readonly sbyte[] rushRole = { -1, -1, -1, -1 };
        readonly int[] rushSayN = new int[MAXP];
        readonly string[] rushSay = { "", "", "", "" };
        bool rushPaid;

        // ================= the night's start (host) =================
        // (from HostStartNight) the role cards come up; the clock waits until the host starts
        void RolesNightStart()
        {
            rolePick = true; prepOn = false; kitchenOn = false; brokenBot = -1; rushPaid = false;
            rushTips = 0; rushStreak = rushServed = rushShoos = 0; dishes = 0;
            rushOrderAge = 0; rushNextOrder = 8f; orderOn = false;
            peekSpot = -1; peekT = peekProg = 0; peekWait = 30f;
            for (int i = 0; i < MAXP; i++)
            {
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
            if (r == R_COOK) return prepAt + new Vector3(0, 0, 0.6f) + off;
            if (r == R_MAINT) return benchAt + new Vector3(0, 0, -0.9f) + off;
            return SpawnPoint(k);   // SECURITY and JANITOR start in the office
        }

        // tonight's checklist, from the roles that were picked
        void GenRoleJobs()
        {
            jobs.Clear(); doneOrder.Clear();
            if (UseTaskRules) GenRuleJobs(true);   // the map editor's task list (NMMapEdits.cs)
            else if (RoleIn(R_JANITOR))
            {
                var sp = Shuffled(spills.Count); var gr = Shuffled(grime.Count); var bg = Shuffled(bags.Count); var tb = Shuffled(tables.Count);
                int nm = Random.Range(1, 3), ns = Random.Range(0, 3), nt = Random.Range(1, 3), nb = Random.Range(1, 3);
                for (int i = 0; i < nm && i < sp.Count; i++) jobs.Add(MakeJob(JobType.Mop, new[] { sp[i] }));
                for (int i = 0; i < ns && i < gr.Count; i++) jobs.Add(MakeJob(JobType.Scrub, new[] { gr[i] }));
                for (int i = 0; i < nt && i < bg.Count; i++) jobs.Add(MakeJob(JobType.Trash, new[] { bg[i] }));
                for (int i = 0; i < nb && i < tb.Count; i++) jobs.Add(MakeJob(JobType.Bus, new[] { tb[i] }));
                if (Random.value < 0.5f) jobs.Add(MakeJob(JobType.Sort, new[] { Random.Range(0, Mathf.Max(1, sortAts.Count)) }));
            }
            if (RoleIn(R_MAINT) && brokenBot >= 0) jobs.Add(MakeJob(JobType.RobotFix, new[] { (int)brokenBot }));
            if (RoleIn(R_MAINT) && !UseTaskRules)
            {
                var pt = Shuffled(parts.Count);
                if (Random.value < 0.6f && pt.Count >= 3) jobs.Add(MakeJob(JobType.Repair, new[] { pt[0], pt[1], pt[2] }));
                if (Random.value < 0.5f) jobs.Add(MakeJob(JobType.Patch, new[] { 0 }));
                if (Random.value < 0.5f && arcadeSpots.Count > 0) jobs.Add(MakeJob(JobType.Arcade, new[] { Random.Range(0, arcadeSpots.Count) }));
            }
            if (RoleIn(R_COOK)) jobs.Add(MakeJob(JobType.Serve, new[] { OrdersTonight }));   // night 1: 3 orders ... night 6: 8 (the map editor can change it)
        }

        // (host) a new ticket: one Cook job at the pizza station carries it (pa: kind, roll, side, drink)
        void NewOrder()
        {
            float d = Random.value;   // half pizzas, a quarter burritos, a quarter nachos (the map editor can change it)
            orderDish = (byte)(d < BurritoChance ? DISH_BURRITO : d < BurritoChance + NachosChance ? DISH_NACHOS : DISH_PIZZA);
            orderKind = (byte)Random.Range(0, 3);
            orderRoll = orderDish == DISH_PIZZA && night >= 2 && Random.value < 0.35f;   // pizzaritos from night 2
            orderSide = (byte)(orderDish == DISH_PIZZA ? Random.Range(0, 3) : Random.Range(1, 3));   // a burrito / nachos always has beans or corn
            orderDrink = Random.value < 0.5f;
            orderOn = true; rushOrderAge = 0;
            var cj = MakeJob(JobType.Cook, CurOrderPa); cj.extra = true;   // (the checklist counts Serve)
            jobs.Add(cj);
            Announce("New ticket: " + CurOrder);
        }

        // (host, from HostStationDone) the pizza station's minigame was finished: the order's served
        void CookDone(Job j, int slot, int score)
        {
            jobs.Remove(j);
            int tip = 4 + DISH_TIP[Mathf.Clamp(Dish(j.pa), 0, 2)] + Mathf.Max(0, Mathf.RoundToInt((70f - rushOrderAge) / 5f)) + rushStreak * 2 + score / 20;
            if (score >= 60) rushStreak++; else rushStreak = 0;
            rushTips += tip; rushServed++;
            orderOn = false; rushNextOrder = Random.Range(6f, 12f);
            Announce("Order up! " + score + "% · +$" + tip + " tip" + (rushStreak > 1 ? "  ·  streak x" + rushStreak : ""));
            dishes = (byte)Mathf.Min(255, dishes + 1);
            if (dishes >= DISH_WASH && CountJobs(JobType.Dishes) == 0) AddDishes();
            OrderServed();
        }

        // (host) the dishes are washed
        void DishesDone(Job j, int slot)
        {
            jobs.Remove(j); dishes = 0; rushTips += 2;
            Announce(PName(slot) + " washed the dishes · +$2");
        }
        void AddDishes() { var dj = MakeJob(JobType.Dishes, new[] { 0 }); dj.extra = true; jobs.Add(dj); }
        int CountJobs(JobType t) { int n = 0; foreach (var j in jobs) if (j.ty == t) n++; return n; }

        // ================= the host's step (from SimStep, and while the role cards are up / by day) =================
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
        int JobRole(Job j)
        {
            switch (j.ty)
            {
                case JobType.Mop: case JobType.Scrub: case JobType.Trash: case JobType.Bus: case JobType.Sort: return R_JANITOR;
                case JobType.Repair: case JobType.Arcade: case JobType.Patch: case JobType.RobotFix: return R_MAINT;
                case JobType.Fault: return j.pa[0] == F_CAMS_W || j.pa[0] == F_CAMS_E ? R_SECURITY : R_MAINT;   // the cameras are fixed from the chair
                case JobType.Kitchen: case JobType.Serve: case JobType.Cook: case JobType.Dishes: return R_COOK;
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
            SupplyAct(i, act, arg);   // taking stock, stocking the kitchen, ready (NMSupplies.cs)
        }

        // ---- the peekers: crank at the hall door / the freezer door, skitter at the ceiling vent ----
        Vector3 PeekShown(int s) => s == 0 ? VR(0.05f, 0, -33f) : s == 1 ? VR(5.25f, 0, -27.05f) : VR(2.5f, 2.62f, -29.2f);
        Vector3 PeekHidden(int s) => s == 0 ? VR(-0.7f, 0, -33f) : s == 1 ? VR(5.25f, 0, -26.3f) : VR(2.5f, 3.5f, -29.2f);
        Vector3 PeekEye(int s) => s == 2 ? PeekShown(2) + Vector3.up * 0.1f : PeekShown(s) + Vector3.up * 1.55f;
        static readonly string[] PEEK_WHERE = { "the hall door", "the freezer door", "the ceiling vent" };
        int KitchenRoom => RoomAt(prepAt);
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
                else { rushStreak = 0; dishes = (byte)Mathf.Min(255, dishes + 2); Announce(who + " trashed the empty kitchen! More dishes..."); if (dishes >= DISH_WASH && CountJobs(JobType.Dishes) == 0) AddDishes(); }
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
            w.Write(rushTips); w.Write(rushStreak); w.Write(rushServed); w.Write(rushShoos); w.Write(dishes);
            w.Write(orderOn); w.Write(orderKind); w.Write(orderSide); w.Write(orderDish); w.Write(orderRoll); w.Write(orderDrink); w.Write(rushOrderAge);
            w.Write(peekSpot); w.Write(peekT); w.Write(peekProg);
            for (int i = 0; i < MAXP; i++) { w.Write(rushRole[i]); w.Write(rushSayN[i]); w.Write(rushSay[i] ?? ""); }
        }

        void ReadRush(BinaryReader r)
        {
            rolePick = r.ReadBoolean(); kitchenOn = r.ReadBoolean(); brokenBot = r.ReadSByte();
            prepOn = r.ReadBoolean(); var sk = r.ReadBytes(stock.Length); System.Array.Copy(sk, stock, sk.Length); for (int i = 0; i < MAXP; i++) { supHand[i] = r.ReadByte(); prepReady[i] = r.ReadBoolean(); }
            rushTips = r.ReadInt32(); rushStreak = r.ReadByte(); rushServed = r.ReadByte(); rushShoos = r.ReadByte(); dishes = r.ReadByte();
            orderOn = r.ReadBoolean(); orderKind = r.ReadByte(); orderSide = r.ReadByte(); orderDish = r.ReadByte(); orderRoll = r.ReadBoolean(); orderDrink = r.ReadBoolean(); rushOrderAge = r.ReadSingle();
            peekSpot = r.ReadSByte(); peekT = r.ReadSingle(); peekProg = r.ReadSingle();
            for (int i = 0; i < MAXP; i++) { rushRole[i] = r.ReadSByte(); rushSayN[i] = r.ReadInt32(); rushSay[i] = r.ReadString(); }
        }

        // ================= local =================
        int rushSaySeen; float rushSayT; string rushSayShown = ""; int lastTips; sbyte lastPeek = -1;
        static readonly Key[] DIGITS = { Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
        void RushSend(PlayerState p, int act, int arg = 0) { p.rushAct = (byte)act; p.rushArg = arg; p.cRush++; }
        bool RushNeedsMouse => phase == Phase.Night && rolePick;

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
                    if (supHand[me] != 0) return "Take the crate to the PIZZA STATION (E)";
                    if (dishes >= DISH_FULL) return "No clean plates! Wash the dishes at the SINK";
                    if (!orderOn) return dishes >= DISH_WASH ? "Wash the dishes at the SINK before the next ticket" : "The next ticket's coming...";
                    { var shortOf = CookShort(CurOrderPa); if (shortOf != null) return shortOf.Replace("restock at", "grab a crate at"); }
                    return "Make the " + CurOrder + " at the PIZZA STATION (E)";
                case R_SECURITY:
                    if (power < 30f && stock[K_BATT] == 0) return (power <= 0 ? "LIGHTS OUT! " : "Power's low: ") + "grab batteries at the BATTERY SHELF (service nook)";
                    if (power < 30f) return (power <= 0 ? "LIGHTS OUT! " : "Power's low: ") + "sit in the guard chair and press B to plug in a battery";
                    return peekSpot >= 0 ? "Peeker in the kitchen! Cameras: KITCHEN, then X to flash it" : "Guard chair: cameras, doors and the blind. Keep the others safe";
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

        // (every frame on every machine) the ticket on the rail, the peekers, carried crates and sounds
        Transform rushRoot; Transform peekCrank, peekSkitter; TextMesh ticketText;
        readonly Transform[] heldTf = new Transform[MAXP]; Light peekLight;

        void RushVisuals(float dt)
        {
            bool on = (kitchenOn && (phase == Phase.Night || phase == Phase.End)) || phase == Phase.Day;   // by day: carrying crates in
            if (!on) { if (rushRoot != null) RushTeardown(); return; }
            if (rushRoot == null) RushBuild();
            var p = players[me];
            p.rushPitch = lookPitch;
            ticketText.text = phase == Phase.Day ? "" : orderOn ? "TICKET\n" + CurOrder.Replace(" + ", "\n+ ") : "...";
            // carried crates: in front of your camera, at the others' chests
            for (int i = 0; i < MAXP; i++)
            {
                var o = players[i];
                bool show = o.active && supHand[i] != 0 && o.ko <= 0;
                heldTf[i].gameObject.SetActive(show);
                if (!show) continue;
                if (i == me) heldTf[i].SetPositionAndRotation(camTf.position + camTf.forward * 0.55f - camTf.up * 0.3f, Quaternion.Euler(0, camTf.eulerAngles.y, 0));
                else { var fw = Quaternion.Euler(0, o.yaw, 0) * Vector3.forward; heldTf[i].SetPositionAndRotation(o.pos + Vector3.up * 1.05f + fw * 0.4f, Quaternion.Euler(0, o.yaw, 0)); }
            }
            // the peekers slide out, glow, and slide back
            RushPeekVisual(peekCrank, peekSpot == 0 || peekSpot == 1 ? peekSpot : -1, dt);
            RushPeekVisual(peekSkitter, peekSpot == 2 ? 2 : -1, dt);
            peekLight.enabled = peekSpot >= 0;
            if (peekSpot >= 0) { peekLight.transform.position = PeekEye(peekSpot) + Vector3.up * 0.2f; peekLight.intensity = 1.2f + 0.6f * Mathf.Sin(Time.time * 9f); }
            RushSounds(p);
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
            if (rushTips > lastTips) { lastTips = rushTips; if (cast != null && cast.rushBell != null) OneShotAt(camTf.position, cast.rushBell, 0.8f); else { Beep(880f, 0.12f, 0.4f); Beep(1320f, 0.2f, 0.35f, 0.12f); } }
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

        // ---- the ticket rail, the ceiling vent, the crates and the peekers (local, on every machine) ----
        void RushBuild()
        {
            rushRoot = new GameObject("Kitchen (runtime)").transform; rushRoot.SetParent(transform, false);
            Transform Piece(Transform par, PrimitiveType ty, Vector3 lp, Vector3 sc, Color c, bool glow = false)
            {
                var g = GameObject.CreatePrimitive(ty); Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(par, false); g.transform.localPosition = lp; g.transform.localScale = sc;
                g.GetComponent<Renderer>().sharedMaterial = Mat(c, glow);
                return g.transform;
            }
            var fnt = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // the ticket, big, on the ticket rail (north wall), facing into the kitchen
            var tk = new GameObject("Ticket").transform; tk.SetParent(rushRoot, false);
            tk.position = V(12.6f, 1.75f, -17.68f); var tkFace = V(12.6f, -21f) - V(12.6f, -17.68f); tkFace.y = 0;
            tk.rotation = Quaternion.LookRotation(-tkFace.normalized);
            Piece(tk, PrimitiveType.Cube, new Vector3(0, -0.12f, 0.012f), new Vector3(0.62f, 0.55f, 0.01f), new Color(0.94f, 0.92f, 0.86f));
            var tkT = new GameObject("Ticket text").transform; tkT.SetParent(tk, false); tkT.localPosition = new Vector3(0, -0.12f, 0); tkT.localRotation = Quaternion.identity;
            ticketText = tkT.gameObject.AddComponent<TextMesh>();
            if (fnt != null) { ticketText.font = fnt; tkT.GetComponent<MeshRenderer>().sharedMaterial = TextMat(fnt); }
            ticketText.fontSize = 48; ticketText.characterSize = 0.0062f; ticketText.anchor = TextAnchor.MiddleCenter; ticketText.alignment = TextAlignment.Center; ticketText.color = new Color(0.12f, 0.1f, 0.1f);
            // the ceiling vent skitter drops out of
            Piece(rushRoot, PrimitiveType.Cube, Vector3.zero, new Vector3(0.6f, 0.02f, 0.6f), new Color(0.07f, 0.07f, 0.08f)).position = VR(2.5f, 2.985f, -29.2f);
            for (int k = 0; k < 4; k++) Piece(rushRoot, PrimitiveType.Cube, Vector3.zero, new Vector3(0.03f, 0.02f, 0.58f), new Color(0.55f, 0.57f, 0.6f)).position = VR(2.5f, 2.97f, -29.2f) + new Vector3(-0.21f + k * 0.14f, 0, 0);
            // carried crates
            for (int i = 0; i < MAXP; i++) heldTf[i] = Piece(rushRoot, PrimitiveType.Cube, Vector3.zero, new Vector3(0.34f, 0.22f, 0.26f), new Color(0.62f, 0.48f, 0.3f));
            // the peekers: your Cast models if you've set them (crank / skitter), stand-ins otherwise
            peekCrank = BuildPeeker("crank", new Color(0.9f, 0.75f, 0.15f), false);
            peekSkitter = BuildPeeker("skitter", new Color(0.55f, 0.5f, 0.45f), true);
            peekLight = new GameObject("Peeker glow").AddComponent<Light>(); peekLight.transform.SetParent(rushRoot, false);
            peekLight.type = LightType.Point; peekLight.color = new Color(1f, 0.12f, 0.08f); peekLight.range = 5f; peekLight.enabled = false;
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

        void RushTeardown()
        {
            Destroy(rushRoot.gameObject); rushRoot = null;
            lastPeek = -1;
        }

        // ================= the HUD (from NMUI's DrawHud) =================
        // the role cards while they're up; otherwise your role, its NEXT line, your stock, and the ticket when you cook
        bool DrawRolesHud(float w, float h)
        {
            MenuStyles();
            if (rolePick) { DrawRoleCards(w, h); return true; }
            var p = players[me];
            bool seatedCams = seatedBy == me && p.camsOpen;
            int r = rushRole[me];
            if (r >= 0 && r < ROLE_NAMES.Length) GUI.Label(new Rect(w - 280, 122, 260, 22), "YOU: " + ROLE_NAMES[r], Tint(small, Color.Lerp(ROLE_COLS[r], Color.white, 0.35f)).Right());
            DrawSupplies(w, h);   // your stock, the free roam's banner (NMSupplies.cs)
            // a peeker in the kitchen: security sees where, the cook sees it coming
            if (kitchenOn && peekSpot >= 0 && (r == R_SECURITY || InKitchen(p.pos)) && (int)(Time.time * 3) % 3 != 0)
                GUI.Label(new Rect(0, seatedCams ? h - 120 : 136, w, 28), "⚠ PEEKER at " + PEEK_WHERE[peekSpot] + (InKitchen(p.pos) ? (InMinigame ? ": step away (ESC) and stare it down!" : ": stare it down!") : ": flash the KITCHEN camera (X)"), Tint(big, new Color(1f, 0.35f, 0.3f)));
            if (seatedCams || InMinigame) return false;
            string tip = ClassicNight ? "" : RoleTip();
            if (tip.Length > 0)
            {
                Fill(new Rect(w / 2 - 330, h - 66, 660, 30), new Color(0, 0, 0, 0.55f));
                GUI.Label(new Rect(w / 2 - 330, h - 66, 660, 30), "NEXT: " + tip, Tint(label, new Color(0.5f, 1f, 0.55f)).Center());
            }
            if (rushSayT > 0 && rushSayShown.Length > 0) GUI.Label(new Rect(0, h * 0.62f + 32, w, 26), rushSayShown, Tint(label, new Color(1f, 0.85f, 0.4f)).Center());
            if (!kitchenOn || !(r == R_COOK || InKitchen(p.pos))) return false;
            // the ticket (right side, under the doors)
            var box = new Rect(w - 300, 168, 284, 104);
            Fill(box, new Color(0.94f, 0.92f, 0.86f, 0.92f));
            var ink = new Color(0.12f, 0.1f, 0.1f);
            GUI.Label(new Rect(box.x + 10, box.y + 4, 264, 22), orderOn ? "TICKET  ·  waiting " + Mathf.FloorToInt(rushOrderAge) + "s" : "TICKET  ·  next one soon", Tint(label, ink));
            if (orderOn) GUI.Label(new Rect(box.x + 10, box.y + 28, 264, 22), CurOrder, Tint(small, ink));
            GUI.Label(new Rect(box.x + 10, box.y + 52, 264, 22), "Tips $" + rushTips + (rushStreak > 1 ? "  ·  streak x" + rushStreak : "") + "  ·  served " + rushServed, Tint(small, new Color(0.35f, 0.3f, 0.3f)));
            GUI.Label(new Rect(box.x + 10, box.y + 76, 264, 22), "Dirty dishes: " + dishes + (dishes >= DISH_FULL ? "  ·  NO CLEAN PLATES" : "  (" + DISH_FULL + " = no plates)"), Tint(small, dishes >= DISH_FULL ? new Color(0.8f, 0.15f, 0.1f) : new Color(0.35f, 0.3f, 0.3f)));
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
