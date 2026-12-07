using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NightMaintenance
{
    // THE MAP'S EDITS (NMMapData.cs) put into the building:
    //  - PROPS: once captured, the props come from the map data instead of PlaceDecor's own placing: each piece of
    //    decor / storage is built as before and then moved and turned (about the spot it was built on); your own
    //    prefabs are added too. Each blocks the floor (for the animatronics and the walls you bump into) with its
    //    turned footprint.
    //  - TASK SPOTS: once captured, the spills, trash bags, grime, tables, spare parts and the supply racks are the map
    //    data's.
    //  - TASKS: the night's checklist from the map data's task list (see GenRuleJobs), and the checklist's names.
    //  - PLAY FROM HERE (the Unity map editor): starts a solo night / day with you standing where the Scene view was.
    // The scene remembers the map it was built with (builtMapStamp); a different map is built when you press Play.
    public partial class NMGame
    {
        [SerializeField] NMMapData mapAsset;                          // Assets/NightMaintenance/NMMap.asset (the scene builder sets it)
        [SerializeField] string builtMapStamp = "";
        [SerializeField] List<Transform> propTfs = new List<Transform>();   // each prop's object, by its number
        [System.NonSerialized] public NMMapData map;                  // the map in use
        readonly List<int> customProps = new List<int>();

        public NMMapData MapAsset => mapAsset;
        public void EditorParse() { ParseMap(); }   // (the Unity map editor: the building's numbers, without building it)
        public void EditorSetMap(NMMapData d) { mapAsset = d; }
        public List<Transform> PropTfs => propTfs;
        bool MapChanged => map != null && builtMapStamp != MapStampNow;
        string MapStampNow => (map != null ? map.Stamp() : "") + LookStamp();   // (your surfaces too, NMLook.cs)
        public static string MapFile => Path.Combine(Application.persistentDataPath, "nm_map.json");

        // the asset, or (in a build) the in-game editor's saved file on top of it
        void MapLoad()
        {
            map = mapAsset != null ? mapAsset : (map != null ? map : ScriptableObject.CreateInstance<NMMapData>());
            if (Application.isEditor || !File.Exists(MapFile)) return;   // (in Unity, the in-game editor saves into the asset)
            try
            {
                var m = mapAsset != null ? mapAsset.Clone() : ScriptableObject.CreateInstance<NMMapData>();
                var pf = m.propPrefabs;
                JsonUtility.FromJsonOverwrite(File.ReadAllText(MapFile), m);
                m.propPrefabs = pf;   // (your prefabs always come from the asset)
                map = m;
            }
            catch (System.Exception e) { Debug.LogWarning("Night Maintenance: couldn't read " + MapFile + " (" + e.Message + ")"); }
        }

        // ================= props =================
        void RegisterProp(int i, Transform t)
        {
            if (i < 0) return;
            while (propTfs.Count <= i) propTfs.Add(null);
            propTfs[i] = t;
        }

        // a footprint turned by yaw: the box it covers on the floor (half sizes)
        static Vector2 TurnedHalf(Vector2 foot, float yaw)
        {
            float c = Mathf.Abs(Mathf.Cos(yaw * Mathf.Deg2Rad)), s = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad));
            return new Vector2(c * foot.x / 2 + s * foot.y / 2, s * foot.x / 2 + c * foot.y / 2);
        }

        // (from PlaceDecor) the captured props: decor, storage and your own, where the map data has them
        void PlaceMapProps()
        {
            for (int i = 0; i < map.props.Count; i++)
            {
                var p = map.props[i];
                if (p.blocks && p.foot.x > 0.01f && p.foot.y > 0.01f)
                {
                    var h = TurnedHalf(p.foot, p.yaw);   // (the footprint as it was built, turned by the edit)
                    obs.Add(new Obs { x0 = p.pos.x - h.x, x1 = p.pos.x + h.x, z0 = p.pos.z - h.y, z1 = p.pos.z + h.y });
                }
                if (p.src == 0) decor.Add(new Decor { kind = p.kind, x = p.wx, z = p.wz, w = p.ww, d = p.wd, ry = p.wry, raw = p.wraw, pi = i, home = p.home, at = p.pos, yawAdd = p.yaw, foot = p.foot });
                else if (p.src == 1) clutter.Add(new Clutter { kind = p.kind, c = p.pos, size = p.size, yaw = p.baseYaw + p.yaw, pi = i, foot = p.foot });
                else customProps.Add(i);
            }
        }

        // your own props (and a grey stand-in if its prefab slot is empty)
        void BuildCustomProps(Transform P)
        {
            if (customProps.Count == 0) return;
            var g = Group("Your props", Vector3.zero, P);
            foreach (int i in customProps)
            {
                var p = map.props[i];
                var pf = p.prefab >= 0 && p.prefab < map.propPrefabs.Count ? map.propPrefabs[p.prefab] : null;
                Transform t;
                if (pf != null) { t = Instantiate(pf, g).transform; t.name = pf.name; }
                else
                {
                    t = Group("Prop (empty slot " + p.prefab + ")", Vector3.zero, g);
                    var b = Box(Vector3.up * 0.5f, new Vector3(Mathf.Max(.3f, p.foot.x), 1f, Mathf.Max(.3f, p.foot.y)), new Color(.5f, .5f, .55f), false, t);
                    b.transform.localPosition = Vector3.up * 0.5f;
                }
                t.SetPositionAndRotation(p.pos, Quaternion.Euler(0, p.yaw, 0));
                t.localScale = p.scale;
                RegisterProp(i, t);
            }
        }

        // the floor box a prop's object covers now (for your own prop's footprint)
        public static Vector2 MeasureFoot(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) return new Vector2(.6f, .6f);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            return new Vector2(b.size.x, b.size.z);
        }

        // the props as the code places them -> the map data (the first edit does this)
        public void CaptureProps(NMMapData m)
        {
            m.props.Clear();
            foreach (var d in decor)
                m.props.Add(new MapProp { kind = d.kind, src = 0, pos = d.at, home = d.home, yaw = d.yawAdd, foot = d.foot, wx = d.x, wz = d.z, ww = d.w, wd = d.d, wry = d.ry, wraw = d.raw });
            foreach (var c in clutter)
                m.props.Add(new MapProp { kind = c.kind, src = 1, pos = c.c, home = c.c, foot = c.foot, size = c.size, baseYaw = c.yaw });
            m.propsCaptured = true;
        }

        // ================= spots: tasks, racks, animatronics, faults =================
        // groups 0-4 the task spots, 5 the supply racks, 6 the animatronics' start spots, 7 their patrol points,
        // 8 the fault panels (doors, office fan), 9 the hall lights' fuse boxes
        public static readonly string[] SPOT_GROUPS = { "spill", "bag", "grime", "table", "part", "rack", "home", "patrol", "fault", "fuse" };
        public static readonly string[] SPOT_NAMES = { "MOP (spill)", "TRASH RUN (bag)", "SCRUB (grime)", "BUS / ORDER (table)", "REPAIR (spare part)", "SUPPLY RACK",
                                                       "START SPOT", "PATROL POINT", "FAULT PANEL", "LIGHTS FUSE BOX" };
        public static readonly Color[] SPOT_COLS = { new Color(.3f, .7f, 1f), new Color(.4f, .9f, .4f), new Color(.75f, .55f, .3f), new Color(1f, .85f, .3f), new Color(1f, .5f, .2f), new Color(.85f, .45f, 1f),
                                                     new Color(1f, .3f, .3f), new Color(1f, .6f, .6f), new Color(1f, .2f, .6f), new Color(.6f, .9f, 1f) };
        public static readonly int[] TASK_GROUPS = { 0, 1, 2, 3, 4, 5 }, BOT_GROUPS = { 6, 7 }, FAULT_GROUPS = { 8, 9 };
        public static int GroupOf(MapSpot s) => Mathf.Max(0, System.Array.IndexOf(SPOT_GROUPS, s.group));
        public static string RackName(int i) => i >= 0 && i < SOURCES.Length ? SOURCES[i].name : "?";
        public static string BotId(int i) => i >= 0 && i < BOT_DEFS.Length ? BOT_DEFS[i].id : "?";
        public string FaultKindName(int k) => k >= 0 && k < FaultDefs.Count ? FaultDefs[k].name : "?";
        // the fault settings' choices, as the editors show them (in the enums' order, NMMapData.cs)
        public static readonly string[] FX_LABELS = { "Nothing (just a job to do)", "West door stuck open", "East door stuck open", "Window blind stuck up", "West cameras: static",
                                                      "East cameras: static", "Every camera: static", "Power drains faster", "Its room goes dark", "Its room's lights flicker", "Kitchen stock spoils" };
        public static readonly string[] PLACE_LABELS = { "Its own panel", "A hall fuse box", "The left side monitor", "The right side monitor" };
        public static readonly string[] FIX_LABELS = { "Wiring (screws, then wires)", "Arcade board", "Mop", "Scrub", "Wash" };
        public static readonly string[] WHO_LABELS = { "Maintenance", "Security", "Anyone" };
        // what a spot is called in the editors
        public string SpotLabel(MapSpot s)
        {
            switch (s.group)
            {
                case "rack": return "SUPPLY RACK · " + RackName(s.index);
                case "home": return "START SPOT · " + (s.index >= 0 && s.index < BOT_DEFS.Length ? DisplayName(BOT_DEFS[s.index]) : "?");
                case "patrol": int r = RoomAt(s.s); return "PATROL POINT" + (r >= 0 && r < rooms.Count ? " · " + rooms[r].name : "");
                case "fault": return "FAULT PANEL · " + FaultKindName(s.index) + (s.index >= 0 && s.index < FaultDefs.Count && FaultDefs[s.index].place != FaultPlace.OwnPanel ? " (not used: fixed elsewhere)" : "");
                case "fuse": int fr = RoomAt(s.s); return "LIGHTS FUSE BOX" + (fr >= 0 && fr < rooms.Count ? " · " + rooms[fr].name : "");
            }
            return SPOT_NAMES[GroupOf(s)];
        }
        // which can be removed / added (the racks, start spots and fault panels are fixed in number)
        // (a fault's own panel goes when the fault does: the FAULTS tab's remove)
        public static bool SpotRemovable(MapSpot s) => s.group != "rack" && s.group != "home" && s.group != "fault";
        // the point you grab: the rack / start spot / patrol point on the floor, the rest at the thing itself
        public static Vector3 SpotGrab(MapSpot s) => s.group == "rack" || s.group == "home" || s.group == "patrol" || s.group == "spill" || s.group == "bag" ? s.s : s.d;
        public static bool SpotHasStand(MapSpot s) => s.group == "grime" || s.group == "table" || s.group == "part" || s.group == "fault" || s.group == "fuse";

        void ReplaceGroups(NMMapData m, int[] groups) => m.spots.RemoveAll(x => System.Array.IndexOf(groups, GroupOf(x)) >= 0 && SPOT_GROUPS[GroupOf(x)] == x.group);

        public void CaptureSpots(NMMapData m)
        {
            ReplaceGroups(m, TASK_GROUPS);
            foreach (var p in spills) m.spots.Add(new MapSpot { group = "spill", s = p, d = p });
            foreach (var p in bags) m.spots.Add(new MapSpot { group = "bag", s = p, d = p });
            void Add(string g, List<Spot> l) { foreach (var sp in l) m.spots.Add(new MapSpot { group = g, s = sp.s, d = sp.d, rot = sp.rot.eulerAngles }); }
            Add("grime", grime); Add("table", tables); Add("part", parts);
            for (int i = 0; i < SOURCES.Length; i++) m.spots.Add(new MapSpot { group = "rack", index = i, s = SrcAt(i), d = SrcAt(i) });
            m.spotsCaptured = true;
        }

        public void CaptureBots(NMMapData m)
        {
            ReplaceGroups(m, BOT_GROUPS);
            for (int i = 0; i < BOT_DEFS.Length; i++)
                if (homes.TryGetValue(BOT_DEFS[i].id, out var h)) m.spots.Add(new MapSpot { group = "home", index = i, s = h.p, d = h.p, rot = new Vector3(0, h.yaw, 0) });
            foreach (var r in rooms) foreach (var p in r.pts) m.spots.Add(new MapSpot { group = "patrol", s = p, d = p });
            m.botsCaptured = true;
        }

        public void CaptureFaults(NMMapData m)
        {
            ReplaceGroups(m, FAULT_GROUPS);
            EnsureFaults(m);
            for (int k = 0; k < m.faults.Count && k < faultSpots.Length; k++)
                if (m.faults[k].place == FaultPlace.OwnPanel && faultSpots[k] != null) m.spots.Add(new MapSpot { group = "fault", index = k, s = faultSpots[k].s, d = faultSpots[k].d });
            foreach (var f in hallFuse) m.spots.Add(new MapSpot { group = "fuse", s = f.s, d = f.d });
            m.faultsCaptured = true;
        }

        // ---- the fault list (the editors) ----
        // the built-in six into the map data, if it hasn't got its own list yet (with the old on / off switches)
        public bool EnsureFaults(NMMapData m)
        {
            if (m.faults != null && m.faults.Count >= F_BUILTIN) return false;
            m.faults = DefaultFaults(m.faultsOn);
            return true;
        }
        public bool FaultHasPanel(NMMapData m, int k) { foreach (var s in m.spots) if (s.group == "fault" && s.index == k) return true; return false; }
        // a fault set to fix at its own panel, with no panel yet: one at p (back: the way you stand from it)
        public void EnsureFaultPanel(NMMapData m, int k, Vector3 p, Vector3 back)
        {
            if (k < 0 || k >= m.faults.Count || m.faults[k].place != FaultPlace.OwnPanel || FaultHasPanel(m, k)) return;
            var s = NewSpot(9, p, back); s.group = "fault"; s.index = k;
            m.spots.Add(s);
        }
        // a brand new fault of your own, its panel at p
        public int AddFault(NMMapData m, Vector3 p, Vector3 back)
        {
            EnsureFaults(m);
            m.faults.Add(new MapFault { name = "New fault " + (m.faults.Count - F_BUILTIN + 1) });
            int k = m.faults.Count - 1;
            EnsureFaultPanel(m, k, p, back);
            m.faultsCaptured = true;
            return k;
        }
        // one of yours gone (the built-in six can be switched off, not removed), with its panel
        public bool RemoveFault(NMMapData m, int k)
        {
            if (k < F_BUILTIN || k >= m.faults.Count) return false;
            m.faults.RemoveAt(k);
            m.spots.RemoveAll(s => s.group == "fault" && s.index == k);
            foreach (var s in m.spots) if (s.group == "fault" && s.index > k) s.index--;
            return true;
        }

        // everything not yet in the map data, copied in (nothing moves): the editors do this when they open
        public bool CaptureAll(NMMapData m)
        {
            bool any = false;
            if (!m.propsCaptured) { CaptureProps(m); any = true; }
            if (!m.spotsCaptured) { CaptureSpots(m); any = true; }
            if (!m.botsCaptured) { CaptureBots(m); any = true; }
            if (!m.faultsCaptured) { CaptureFaults(m); any = true; }
            if (EnsureFaults(m)) any = true;
            return any;
        }

        // (from ParseMap, after ParseJobSpots) the map data's task spots and racks instead
        void ApplyMapSpots()
        {
            rackMoved = new bool[SOURCES.Length]; rackAt = new Vector3[SOURCES.Length];
            if (map == null || !map.spotsCaptured) return;
            spills.Clear(); bags.Clear(); grime.Clear(); tables.Clear(); parts.Clear();
            foreach (var m in map.spots)
                switch (m.group)
                {
                    case "spill": spills.Add(m.s); break;
                    case "bag": bags.Add(m.s); break;
                    case "grime": grime.Add(new Spot { s = m.s, d = m.d, rot = Quaternion.Euler(m.rot) }); break;
                    case "table": tables.Add(new Spot { s = m.s, d = m.d, rot = Quaternion.Euler(m.rot) }); break;
                    case "part": parts.Add(new Spot { s = m.s, d = m.d, rot = Quaternion.Euler(m.rot) }); break;
                    case "rack": if (m.index >= 0 && m.index < SOURCES.Length) { rackMoved[m.index] = true; rackAt[m.index] = new Vector3(m.s.x, 0, m.s.z); } break;
                }
        }

        // (from ParseMap, after the homes) the animatronics' start spots
        void ApplyMapHomes()
        {
            if (map == null || !map.botsCaptured) return;
            foreach (var m in map.spots)
                if (m.group == "home" && m.index >= 0 && m.index < BOT_DEFS.Length) homes[BOT_DEFS[m.index].id] = (new Vector3(m.s.x, 0, m.s.z), m.rot.y);
        }

        // (from ParseMap, after the rooms' patrol points) the map data's patrol points, each in the room it stands in
        // (a room with none left: the animatronics don't wander into it)
        void ApplyMapPatrol()
        {
            if (map == null || !map.botsCaptured) return;
            foreach (var r in rooms) r.pts.Clear();
            foreach (var m in map.spots)
            {
                if (m.group != "patrol") continue;
                int ri = RoomAt(m.s); if (ri < 0 || rooms[ri].noBot) continue;
                rooms[ri].pts.Add(new Vector3(m.s.x, 0, m.s.z));
            }
        }

        // (from ParseMap, after ParseFaultSpots) the fault panels and the hall fuse boxes
        void ApplyFaultSpots()
        {
            if (map == null || !map.faultsCaptured) return;
            hallFuse.Clear(); hallFuseRoom.Clear();
            foreach (var m in map.spots)
            {
                if (m.group == "fault" && m.index >= 0 && m.index < faultSpots.Length) faultSpots[m.index] = new Spot { s = m.s, d = m.d };
                if (m.group == "fuse") { hallFuse.Add(new Spot { s = m.s, d = m.d }); hallFuseRoom.Add(RoomAt(m.s)); }
            }
        }

        // the fault panels again (after one was moved in an editor)
        public void RebuildFaultPanels()
        {
            if (levelRoot == null) return;
            var P = levelRoot.Find("Furniture"); if (P == null) return;
            var old = P.Find("Fault panels");
            if (old != null) { old.name = "Fault panels (old)"; old.gameObject.SetActive(false); Kill(old.gameObject); }
            hallFuse.Clear(); hallFuseRoom.Clear(); ParseFaultSpots(); ApplyFaultSpots();
            BuildFaultPanels(P);
            fuseBoxesTried = false; faultLampTried = false;
        }

        // fault settings (the map data's, or the built-in ones)
        float FaultFirst => map != null ? Random.Range(Mathf.Min(map.faultFirstMin, map.faultFirstMax), Mathf.Max(map.faultFirstMin, map.faultFirstMax)) : Random.Range(70f, 110f);
        float FaultGap(float k) => map != null ? Mathf.Lerp(map.faultGapNight1, map.faultGapNight6, k) : Mathf.Lerp(260f, 120f, k);
        int FaultMax => map != null ? (night >= 4 ? map.faultMaxLate : map.faultMaxEarly) : (night >= 4 ? 2 : 1);

        // ================= tasks =================
        // the built-in mix, as a task list (the map editor's starting point)
        public static List<MapTask> DefaultTasks() => new List<MapTask>
        {
            new MapTask { type = JobType.Mop, min = 1, max = 2 },
            new MapTask { type = JobType.Scrub, min = 0, max = 2 },
            new MapTask { type = JobType.Trash, min = 1, max = 2 },
            new MapTask { type = JobType.Bus, min = 1, max = 2 },
            new MapTask { type = JobType.Sort, chance = 0.5f },
            new MapTask { type = JobType.Repair, chance = 0.6f },
            new MapTask { type = JobType.Patch, chance = 0.45f },
            new MapTask { type = JobType.Arcade, chance = 0.5f },
            new MapTask { type = JobType.Kitchen, chance = 0.6f },
        };
        public static readonly JobType[] RULE_TYPES = { JobType.Mop, JobType.Scrub, JobType.Trash, JobType.Bus, JobType.Sort, JobType.Repair, JobType.Patch, JobType.Arcade, JobType.Kitchen };
        bool UseTaskRules => map != null && map.tasks.Count > 0;

        public string JobName(JobType ty)
        {
            if (map != null) foreach (var t in map.tasks) if (t.type == ty && !string.IsNullOrEmpty(t.label)) return t.label;
            return JOB_NAMES[(int)ty];
        }
        public static string DefaultJobName(JobType ty) => JOB_NAMES[(int)ty];

        static int TypeRole(JobType ty)
        {
            switch (ty)
            {
                case JobType.Mop: case JobType.Scrub: case JobType.Trash: case JobType.Bus: case JobType.Sort: return R_JANITOR;
                case JobType.Repair: case JobType.Arcade: case JobType.Patch: return R_MAINT;
                case JobType.Kitchen: return R_COOK;
            }
            return -1;
        }

        // the checklist from the task list. roles: the role night (only the picked roles' tasks; the COOK has orders
        // instead of kitchen tasks). Otherwise the classic night, at most maxJobs.
        void GenRuleJobs(bool roles)
        {
            var sp = Shuffled(spills.Count); var gr = Shuffled(grime.Count); var bg = Shuffled(bags.Count);
            var tb = Shuffled(tables.Count); var pt = Shuffled(parts.Count); var tk = Shuffled(tables.Count);
            int si = 0, gi = 0, bi = 0, ti = 0, pi = 0, ki = 0;
            foreach (var t in map.tasks)
            {
                if (!t.on || Random.value >= t.chance) continue;
                if (roles) { int r = TypeRole(t.type); if (r < 0 || r == R_COOK || !RoleIn(r)) continue; }
                int n = Random.Range(Mathf.Min(t.min, t.max), Mathf.Max(t.min, t.max) + 1) + Mathf.FloorToInt(t.perNight * Mathf.Max(0, night - 1));
                for (int k = 0; k < n; k++)
                    switch (t.type)
                    {
                        case JobType.Mop: if (si < sp.Count) jobs.Add(MakeJob(JobType.Mop, new[] { sp[si++] })); break;
                        case JobType.Scrub: if (gi < gr.Count) jobs.Add(MakeJob(JobType.Scrub, new[] { gr[gi++] })); break;
                        case JobType.Trash: if (bi < bg.Count) jobs.Add(MakeJob(JobType.Trash, new[] { bg[bi++] })); break;
                        case JobType.Bus: if (ti < tb.Count) jobs.Add(MakeJob(JobType.Bus, new[] { tb[ti++] })); break;
                        case JobType.Repair: if (pi + 3 <= pt.Count) { jobs.Add(MakeJob(JobType.Repair, new[] { pt[pi], pt[pi + 1], pt[pi + 2] })); pi += 3; } break;
                        case JobType.Kitchen: if (ki < tk.Count) jobs.Add(MakeJob(JobType.Kitchen, new[] { tk[ki++] })); break;
                        case JobType.Arcade: if (arcadeSpots.Count > 0) jobs.Add(MakeJob(JobType.Arcade, new[] { Random.Range(0, arcadeSpots.Count) })); break;
                        case JobType.Sort: jobs.Add(MakeJob(JobType.Sort, new[] { Random.Range(0, Mathf.Max(1, sortAts.Count)) })); break;
                        case JobType.Patch: jobs.Add(MakeJob(JobType.Patch, new[] { 0 })); break;
                    }
            }
            if (!roles && jobs.Count > Mathf.Max(1, map.maxJobs)) jobs.RemoveRange(Mathf.Max(1, map.maxJobs), jobs.Count - Mathf.Max(1, map.maxJobs));
        }

        int OrdersTonight => map != null ? Mathf.Max(1, map.ordersBase + map.ordersPerNight * Mathf.Max(0, night - 1)) : 2 + night;
        float BurritoChance => map != null ? map.burritoChance : 0.25f;
        float NachosChance => map != null ? map.nachosChance : 0.25f;

        // ================= play from here (the Unity map editor) =================
        [System.Serializable] public class PlayFrom { public Vector3 pos; public float yaw; public int mode, night = 1, role = -1; }
        public const string PLAY_FROM_KEY = "nm_play_from";
        PlayFrom playFrom;

        // (Awake) the Unity map editor left a note: start there
        void MapPlayFromHere()
        {
#if UNITY_EDITOR
            string j = UnityEditor.EditorPrefs.GetString(PLAY_FROM_KEY, "");
            if (j.Length == 0) return;
            UnityEditor.EditorPrefs.DeleteKey(PLAY_FROM_KEY);
            try { playFrom = JsonUtility.FromJson<PlayFrom>(j); } catch { playFrom = null; }
#endif
        }

        // (the first Update) a solo night (with the role picked, no free roam) or a day, standing where the Scene view was
        void MapPlayFromStart()
        {
            var pf = playFrom; playFrom = null;
            isHost = true; online = false; me = 0;
            ResetPlayers();
            if (pf.mode == 1) { night = Mathf.Clamp(pf.night, 1, 6) - 1; HostStartDay(); }
            else
            {
                HostStartNight(Mathf.Clamp(pf.night, 1, 6));
                if (pf.role >= 0 && pf.role <= R_ALL) { rushRole[me] = (sbyte)pf.role; RolesBegin(); prepOn = false; }
            }
            var p = players[me];
            p.spawnPos = pf.pos; p.spawnN++; p.pos = pf.pos;
            lookYaw = pf.yaw;
            Announce("PLAY FROM HERE · " + (pf.mode == 1 ? "Day Shift" : "Night " + Mathf.Clamp(pf.night, 1, 6)));
        }
    }
}
