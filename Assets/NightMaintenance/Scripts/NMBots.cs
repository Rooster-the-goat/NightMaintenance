using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace NightMaintenance
{
    public class BotDef
    {
        public string id; public Color col; public char side; public float walk, run; public bool sprint, ignoresMask;
        public bool bothDoors;   // picks the west or east door at random each trip (planned change 1)
        public bool window;      // goes for the office window behind the desk instead of a door (planned change 2)
    }

    public class NightDef
    {
        public Dictionary<string, int> ai; public Dictionary<string, float> wake; public float atk, hour, drain;
        public int junkers; public float junkerWake;   // planned change 3: generator junkers
    }

    public class BotState
    {
        public BotDef def; public int index;
        public int ai; public float wake; public bool woke;
        public Vector3 pos, shownPos; public float yaw, shownYaw, mv;
        public string st = "home";            // home wait patrol invest chase search lurk bang
        public NavMeshAgent ag; public bool going; public float repath;
        public float t, atk, bangT, offCD, lost, stall, tired, sprT;
        public int tk = -1; public Vector3 last; public bool repl, arr;
        public char side;                     // 'L' west door, 'R' east door, 'W' the window
        public Transform tf; public Transform[] parts; public Renderer[] eyes; public float walkT, stuck, mvS;   // mvS: smoothed speed for the walk animation
        // the band (NMBand.cs): forearms, the instrument and its playing pose, props that stay on stage, how slung / how much playing
        public Transform foreL, foreR, instr, mic; public Transform[] stageOnly; public Vector3 instrPos; public Quaternion instrRot; public float instrScale = 1f, sling, bandW; public int poleL, poleR; public bool rigged, keytar;
        public Animator anim; public AudioSource tell, steps; public float tellVol, stepVol; public string shownSt = "";
        // task ambushes (NMTaskTools.cs): the guard it's hunting at a task, how long it leaves guards at tasks alone,
        // whether a teammate's flashlight has already bought time this hunt, and how long it's been held by a lantern
        public int hunt = -1; public float calm, stareT, rush; public bool helped;   // rush: running to a thrown plate
        public bool Active => ai > 0;
    }

    public partial class NMGame
    {
        // The cast: neutral ids (names and models come from NMCast) and the web version's speeds.
        public static readonly BotDef[] BOT_DEFS =
        {
            new BotDef { id = "mopsy",  col = new Color(0.45f, 0.28f, 0.15f), side = 'L', walk = 0.95f, run = 2.1f, bothDoors = true },
            new BotDef { id = "thump",  col = new Color(0.42f, 0.32f, 0.78f), side = 'L', walk = 1.15f, run = 2.35f },
            new BotDef { id = "crank",  col = new Color(0.9f, 0.75f, 0.15f),  side = 'R', walk = 1.35f, run = 2.5f },
            new BotDef { id = "drip",   col = new Color(0.75f, 0.25f, 0.13f), side = 'L', walk = 1.2f,  run = 4.6f, sprint = true },
            new BotDef { id = "rattle", col = new Color(0.25f, 0.55f, 0.3f),  side = 'R', walk = 1.3f,  run = 2.6f },
            new BotDef { id = "honk",   col = new Color(0.85f, 0.85f, 0.9f),  side = 'W', walk = 1.2f,  run = 2.5f, window = true },
            new BotDef { id = "hum",    col = new Color(0.12f, 0.12f, 0.13f), side = 'L', walk = 0.85f, run = 1.8f, ignoresMask = true },
        };

        static Dictionary<string, int> AI(params (string, int)[] a) { var d = new Dictionary<string, int>(); foreach (var x in a) d[x.Item1] = x.Item2; return d; }
        static Dictionary<string, float> WK(params (string, float)[] a) { var d = new Dictionary<string, float>(); foreach (var x in a) d[x.Item1] = x.Item2; return d; }

        // The week: who is active (AI level), from which hour, how fast they attack the office.
        public static readonly NightDef[] NIGHTS =
        {
            null,
            new NightDef { ai = AI(("thump", 3), ("crank", 2)), wake = WK(("thump", 1), ("crank", 2)), atk = 9f, hour = 70f, drain = 1.0f },
            new NightDef { ai = AI(("thump", 5), ("crank", 4), ("drip", 2)), wake = WK(("drip", 2)), atk = 8f, hour = 73f, drain = 1.08f },
            new NightDef { ai = AI(("thump", 7), ("crank", 6), ("drip", 6), ("rattle", 4)), wake = WK(("drip", 1), ("rattle", 2)), atk = 7f, hour = 76f, drain = 1.16f },
            new NightDef { ai = AI(("thump", 9), ("crank", 9), ("drip", 8), ("rattle", 7), ("honk", 5)), wake = WK(("rattle", 1), ("honk", 2)), atk = 6.2f, hour = 78f, drain = 1.24f },
            new NightDef { ai = AI(("thump", 12), ("crank", 12), ("drip", 11), ("rattle", 10), ("honk", 9), ("mopsy", 8)), wake = WK(("honk", 1), ("mopsy", 2)), atk = 5.6f, hour = 81f, drain = 1.32f, junkers = 1, junkerWake = 2 },
            new NightDef { ai = AI(("thump", 16), ("crank", 17), ("drip", 15), ("rattle", 14), ("honk", 14), ("mopsy", 15), ("hum", 13)), wake = WK(("mopsy", 1), ("hum", 2)), atk = 4.8f, hour = 84f, drain = 1.4f, junkers = 2, junkerWake = 1 },
        };

        [System.NonSerialized] public readonly List<BotState> bots = new List<BotState>();
        // made on first use: Unity doesn't allow a NavMeshPath to be created in a field initializer
        NavMeshPath navPathCache;
        NavMeshPath navPath => navPathCache ??= new NavMeshPath();


        // ---- brains (runtime), hooked up to the bodies in the scene ----
        void CreateBots()
        {
            bots.Clear();
            int k = 0;
            foreach (var d in BOT_DEFS)
            {
                if (!homes.ContainsKey(d.id)) continue;
                if (k >= botTfs.Count || botTfs[k] == null) break;
                var b = new BotState { def = d, index = bots.Count, tf = botTfs[k], side = d.side };
                b.parts = new Transform[PARTS_PER_BOT];
                for (int i = 0; i < PARTS_PER_BOT; i++) b.parts[i] = botParts.Count > k * PARTS_PER_BOT + i ? botParts[k * PARTS_PER_BOT + i] : null;
                b.eyes = new[] { botEyes.Count > k * 2 ? botEyes[k * 2] : null, botEyes.Count > k * 2 + 1 ? botEyes[k * 2 + 1] : null };
                b.pos = b.shownPos = homes[d.id].p; b.yaw = b.shownYaw = homes[d.id].yaw;
                b.ag = MakeAgent(b.tf.gameObject, b.pos);
                bots.Add(b);
                k++;
            }
        }

        // NavMesh agents only plan and simulate; the game moves the bodies itself (so clients can mirror the host)
        NavMeshAgent MakeAgent(GameObject go, Vector3 at)
        {
            var ag = go.GetComponent<NavMeshAgent>();
            if (ag == null) ag = go.AddComponent<NavMeshAgent>();
            ag.updatePosition = false; ag.updateRotation = false; ag.autoBraking = true;
            ag.radius = 0.3f; ag.height = 1.9f; ag.acceleration = 30f; ag.angularSpeed = 720f; ag.stoppingDistance = 0.1f;
            ag.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            if (NavMesh.SamplePosition(at, out var hit, 2f, NavMesh.AllAreas)) ag.Warp(hit.position);
            return ag;
        }

        static void WarpAgent(NavMeshAgent ag, Vector3 p)
        {
            if (ag == null) return;
            if (NavMesh.SamplePosition(p, out var hit, 2f, NavMesh.AllAreas)) ag.Warp(hit.position);
            if (ag.isOnNavMesh) ag.ResetPath();
        }

        void StartBots()
        {
            taskProps.Clear();
            var N = NIGHTS[night];
            foreach (var b in bots)
            {
                b.ai = N.ai.TryGetValue(b.def.id, out var a) ? a : 0;
                float wh = N.wake.TryGetValue(b.def.id, out var w) ? w : 0f;
                b.wake = Mathf.Max(25f, wh * N.hour);
                b.woke = false; b.st = "home"; b.going = false; b.t = 0; b.offCD = 20; b.stall = 0; b.tired = 0; b.sprT = 0; b.tk = -1; b.mv = 0; b.bangT = 0; b.side = b.def.side; b.stuck = 0; b.hunt = -1; b.calm = 0; b.stareT = 0; b.helped = false; b.rush = 0;
                b.pos = homes[b.def.id].p; b.yaw = homes[b.def.id].yaw;
                WarpAgent(b.ag, b.pos);
            }
        }

        // ---- the animatronic, step by step (host only) ----
        bool PlayerInOffice(int i) => seatedBy == i || InOffice(players[i].pos);
        bool AnyoneInOffice() { for (int i = 0; i < MAXP; i++) if (players[i].active && players[i].ko <= 0 && PlayerInOffice(i)) return true; return false; }

        // plan a NavMesh route; false if there's no complete one
        bool NavTo(BotState b, Vector3 to)
        {
            var ag = b.ag;
            if (ag == null || !ag.isOnNavMesh) return false;
            if (!NavMesh.SamplePosition(to, out var hit, 1.5f, NavMesh.AllAreas)) return false;
            if (!ag.CalculatePath(hit.position, navPath) || navPath.status != NavMeshPathStatus.PathComplete) return false;
            ag.SetPath(navPath); b.going = true;
            return true;
        }

        void Go(BotState b, Vector3 to, string st)
        {
            if (!NavTo(b, to)) { Patrol(b); return; }
            b.st = st; b.lost = 0;
        }

        // only one animatronic fits in a doorway (or at the window) at a time
        bool SideTaken(char side, BotState except)
        {
            foreach (var o in bots) if (o != except && o.Active && (o.st == "lurk" || o.st == "bang") && o.side == side) return true;
            return false;
        }

        Vector3 LurkPoint(char side) => side == 'W' ? alcoveLurk : V(side == 'L' ? -3.85f : 3.85f, 0);

        // head for the office: its own door, a random door (bothDoors), or the window (window)
        bool GoOffice(BotState b, char prefer)
        {
            char side = b.def.window ? 'W' : prefer;
            if (b.def.bothDoors) side = Random.value < 0.5f ? 'L' : 'R';
            if (SideTaken(side, b))
            {
                if (!b.def.bothDoors || b.def.window) return false;
                side = side == 'L' ? 'R' : 'L';
                if (SideTaken(side, b)) return false;
            }
            if (!NavTo(b, LurkPoint(side))) return false;
            b.st = "lurk"; b.side = side; b.atk = NIGHTS[night].atk + Random.Range(-0.5f, 1.5f); b.arr = false;
            return true;
        }

        void Patrol(BotState b)
        {
            bool occ = AnyoneInOffice();
            if (b.offCD <= 0 && Random.value < 0.1f + b.ai * 0.02f + (occ ? 0.18f : 0f) && GoOffice(b, b.def.side)) return;
            var choices = rooms.FindAll(x => !x.noBot && x.pts.Count > 0);
            var R = choices[Random.Range(0, choices.Count)];
            if (!NavTo(b, RandomPointIn(R))) { b.st = "wait"; b.t = 1.5f; return; }
            b.st = "patrol"; b.lost = 0;
        }

        // follow the NavMesh route; true when it's finished
        bool Step(BotState b, float spd, float dt)
        {
            var ag = b.ag;
            if (!b.going || ag == null || !ag.isOnNavMesh) { b.mv = 0; return true; }
            ag.speed = spd;
            var o = b.pos;
            var np = ag.nextPosition;
            b.pos = new Vector3(np.x, 0, np.z);
            float mv = new Vector2(b.pos.x - o.x, b.pos.z - o.z).magnitude;
            b.mv = mv / Mathf.Max(dt, 1e-3f);
            if (mv > 1e-4f) b.yaw = Mathf.Atan2(b.pos.x - o.x, b.pos.z - o.z) * Mathf.Rad2Deg;
            if (!ag.pathPending && ag.remainingDistance <= 0.25f) { b.going = false; ag.ResetPath(); b.mv = 0; return true; }
            if (mv < spd * dt * .25f)
            {
                b.stuck += dt;
                if (b.stuck > 1.5f)   // wedged against something (or another animatronic)
                {
                    b.stuck = 0; b.going = false; ag.ResetPath();
                    if (b.st == "chase") { b.st = "search"; b.t = 2f; }
                    else if (b.st != "lurk") Patrol(b);
                    else return true;
                }
            }
            else b.stuck = 0;
            return false;
        }

        void BotsUpdate(float dt)
        {
            float mul = Coop ? 1.2f : 1f;   // co-op is about 20% harder
            TaskThreatsHost(dt);              // task ambushes and teammates' help (NMTaskTools.cs)
            foreach (var b in bots)
            {
                if (!b.Active || result != 0) continue;
                if (clock < b.wake) { b.st = "home"; b.mv = 0; continue; }
                if (!b.woke) { b.woke = true; b.st = "wait"; b.t = Random.Range(0.5f, 4f); }
                b.offCD = Mathf.Max(0, b.offCD - dt);
                if (b.stall > 0) { b.stall -= dt; b.mv = 0; if (b.ag != null && b.ag.isOnNavMesh) b.ag.isStopped = true; continue; }
                if (b.ag != null && b.ag.isOnNavMesh) b.ag.isStopped = false;
                if (b.st == "bang") { b.mv = 0; b.bangT -= dt; if (b.bangT <= 0) { b.bangT = 0; b.offCD = 22; Patrol(b); } continue; }

                // senses: the nearest player it can see (cone + line of sight), or anyone it can hear
                int tgt = -1; float td = 99f;
                var fwd = Quaternion.Euler(0, b.yaw, 0) * Vector3.forward;
                for (int i = 0; i < MAXP; i++)
                {
                    var r = players[i];
                    if (!r.active || r.ko > 0 || r.hidden || PlayerInOffice(i) || (b.def.ignoresMask && r.mask)) continue;
                    if (IgnoresWorker(b, i)) continue;   // a guard at a task is only hunted by that task's animatronic
                    var to = r.pos - b.pos; to.y = 0;
                    float d = to.magnitude;
                    float range = ((r.crouch && !r.run) ? 4.5f : 7.5f) + b.ai * 0.2f + (r.flashlight ? 4f : 0f);
                    if (d < range && d < td)
                    {
                        float c = Vector3.Dot(fwd, to / Mathf.Max(d, 0.01f));
                        if ((d < 1.8f || c > 0.42f) && LineOfSight(b.pos, r.pos)) { tgt = i; td = d; }
                    }
                    if (tgt < 0 && r.noise > 0 && d < r.noise * (1 + b.ai * 0.02f) && b.st != "chase" && b.st != "lurk" && b.st != "invest") Go(b, r.pos, "invest");
                }
                if (b.hunt >= 0)
                {
                    if (!HuntOk(b)) b.hunt = -1;
                    else { tgt = b.hunt; td = (players[tgt].pos - b.pos).magnitude; }   // it knows where you're working
                }
                if (tgt >= 0)
                {
                    if (b.st != "chase") { b.st = "chase"; b.sprT = b.def.sprint ? 3f : 0f; b.repath = 0; }
                    b.tk = tgt; b.last = players[tgt].pos; b.lost = 0; b.repl = false;
                    b.repath -= dt;
                    if (b.repath <= 0) { b.repath = 0.25f; if (!NavTo(b, b.last)) { b.st = "search"; b.t = 2f; continue; } }
                }
                float spd = b.def.walk;
                if (b.st == "chase")
                {
                    var r = b.tk >= 0 ? players[b.tk] : null;
                    if (r != null && r.active && r.ko <= 0 && PlayerInOffice(b.tk))
                    {
                        if (!GoOffice(b, r.pos.x < 0 ? 'L' : 'R')) { b.st = "search"; b.t = 2f; b.going = false; }
                        continue;
                    }
                    if (tgt < 0)
                    {
                        b.lost += dt;
                        if (b.lost > 0.35f && !b.repl) { b.repl = true; NavTo(b, b.last); }
                        if (b.lost > 6f) { b.st = "search"; b.t = 2f; b.going = false; continue; }
                    }
                    if (b.def.sprint) { b.sprT -= dt; if (b.sprT <= 0) { b.tired = 2.5f; b.sprT = 3f + b.ai * 0.08f; } }
                    spd = b.tired > 0 ? b.def.walk : b.def.run;
                    if (r != null && r.active && r.ko <= 0 && !r.hidden && r.inv <= 0 && !IgnoresWorker(b, b.tk))
                    {
                        var to = r.pos - b.pos; to.y = 0;
                        if (to.magnitude < 0.85f) { KnockOut(b.tk, b); continue; }
                    }
                }
                b.tired = Mathf.Max(0, b.tired - dt);
                spd *= mul * (1 + b.ai * 0.015f);
                if (b.hunt >= 0) spd = b.def.walk;   // a hunter at a task only ever walks: no lunge, no sprint, no night-6 speed-up
                if (b.rush > 0) { b.rush -= dt; if (b.st == "invest") spd = b.def.run * mul; else b.rush = 0; }   // dashing off to a smashed plate
                if (b.st == "lurk")
                {
                    if (Step(b, spd, dt))
                    {
                        if (!b.arr && SideTaken(b.side, b)) { b.offCD = 8; Patrol(b); continue; }   // someone got there first
                        b.arr = true; b.yaw = b.side == 'L' ? 90f : b.side == 'R' ? -90f : 0f; b.atk -= dt;
                        if (b.atk <= 0) OfficeAttack(b);
                    }
                    continue;
                }
                if (b.st == "wait" || b.st == "search")
                {
                    b.mv = 0; b.t -= dt;
                    if (b.st == "search") b.yaw += Mathf.Sin(Time.time * 2.2f) * dt * 75f;
                    if (b.t <= 0) Patrol(b);
                    continue;
                }
                if (b.st == "home") { Patrol(b); continue; }
                if (Step(b, spd, dt))
                {
                    if (b.st == "patrol") { b.st = "wait"; b.t = Random.Range(1.5f, 4.5f); }
                    else { b.st = "search"; b.t = Random.Range(2f, 3.5f); }
                }
            }
        }

        // the attack timer ran out at a door or the window: a shut door / closed blind sends it away, otherwise everyone in the office is caught
        void OfficeAttack(BotState b)
        {
            bool shut = b.side == 'L' ? doorL : b.side == 'R' ? doorR : blind;
            if (shut)
            {
                b.st = "bang"; b.bangT = 0.95f;
                Announce(DisplayName(b.def) + (b.side == 'W' ? " is tapping on the window!" : " is banging on the " + (b.side == 'L' ? "west" : "east") + " door!"));
                return;
            }
            bool any = false;
            for (int i = 0; i < MAXP; i++) if (players[i].active && players[i].ko <= 0 && PlayerInOffice(i)) { KnockOut(i, b); any = true; }
            b.offCD = any ? 20 : 12; Patrol(b);
        }

        // ---- the guard chair's camera tools (host applies them) ----
        void Lure(int room)
        {
            if (room < 0 || room >= rooms.Count || lureCD > 0) return;   // (the lure still works with the power out)
            lureCD = 8 * ToolCdMul; power = Mathf.Max(0, power - 1.5f);
            var at = rooms[room].center;
            foreach (var b in bots)
                if (b.Active && b.woke && b.st != "chase" && b.st != "lurk" && b.st != "bang" && (b.pos - at).magnitude < 18f) Go(b, RandomPointIn(rooms[room]), "invest");
            Announce("Audio lure played in the " + rooms[room].name);
        }

        void Flick(int room)
        {
            if (room < 0 || room >= rooms.Count || flickCD > 0 || power <= 0) return;
            flickCD = 6 * ToolCdMul; power = Mathf.Max(0, power - 1f); flickRoom = room; flickT = 2f;
            foreach (var b in bots) if (b.Active && RoomAt(b.pos) == room && b.st != "lurk") b.stall = 4f;
        }
    }
}
