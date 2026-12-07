using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // THE MAP'S EDITS: the props and decor, the task spots and the task settings, saved in one asset
    // (Assets/NightMaintenance/NMMap.asset, made by  Night Maintenance > Map Editor ). A rebuild never overwrites it.
    //  - Empty lists = the map as the code builds it. The editor "captures" the current props / spots into the asset
    //    the first time you edit them, and from then on the asset is the map.
    //  - In a build, the in-game MAP EDITOR saves to nm_map.json (Application.persistentDataPath), which is used instead.
    //    In co-op every computer needs the same map, so edit in Unity (it goes into the build) or share that file.
    [CreateAssetMenu(fileName = "NMMap", menuName = "Night Maintenance/Map Data")]
    public class NMMapData : ScriptableObject
    {
        [Header("Props and decor")]
        [Tooltip("On once the current props are captured: the list below is the whole set of props.")]
        public bool propsCaptured;
        public List<MapProp> props = new List<MapProp>();
        [Tooltip("Your own prop models (prefabs), for ADD PROP. A custom prop remembers its slot here.")]
        public List<GameObject> propPrefabs = new List<GameObject>();

        [Header("Task spots")]
        [Tooltip("On once the current task spots are captured: the list below is every spot.")]
        public bool spotsCaptured;
        public List<MapSpot> spots = new List<MapSpot>();

        [Header("Animatronics")]
        [Tooltip("On once the start spots and patrol points are captured.")]
        public bool botsCaptured;

        [Header("Faults")]
        [Tooltip("On once the fault panels are captured.")]
        public bool faultsCaptured;
        [Tooltip("(old) which of the six built-in faults can happen. The fault list below has its own on/off.")]
        public bool[] faultsOn = { true, true, true, true, true, true };
        [Tooltip("Every fault: the six built-in ones first, then yours. Empty = the built-in ones as they always were.")]
        public List<MapFault> faults = new List<MapFault>();
        [Tooltip("The first fault of the night comes after this many seconds (a random time between the two).")]
        public float faultFirstMin = 70f, faultFirstMax = 110f;
        [Tooltip("Seconds between faults on night 1 / night 6 (the nights between go in steps).")]
        public float faultGapNight1 = 260f, faultGapNight6 = 120f;
        [Tooltip("Most faults at once on nights 1-3 / nights 4-6.")]
        public int faultMaxEarly = 1, faultMaxLate = 2;

        [Header("Tasks (empty = the built-in mix)")]
        public List<MapTask> tasks = new List<MapTask>();
        [Tooltip("Most jobs on a classic (ALL JOBS) night's checklist.")]
        public int maxJobs = 8;
        [Tooltip("Kitchen orders on the COOK's checklist: this many on night 1...")]
        public int ordersBase = 3;
        [Tooltip("... plus this many more each night after.")]
        public int ordersPerNight = 1;
        [Range(0, 1)] public float burritoChance = 0.25f, nachosChance = 0.25f;

        public string ToJson() => JsonUtility.ToJson(this, true);
        public NMMapData Clone() { var c = CreateInstance<NMMapData>(); JsonUtility.FromJsonOverwrite(ToJson(), c); c.propPrefabs = new List<GameObject>(propPrefabs); c.name = name; return c; }
        // a stamp of everything the building is made from (the scene remembers the one it was built with)
        public string Stamp()
        {
            var pf = propPrefabs; propPrefabs = new List<GameObject>();   // (object ids aren't stable)
            string j = JsonUtility.ToJson(this); propPrefabs = pf;
            int h = 17; foreach (char ch in j) h = unchecked(h * 31 + ch);
            return h.ToString("x8") + ":" + j.Length + ":" + pf.Count;
        }
    }

    // one prop: a piece of decor (src 0), a piece of storage along a wall (src 1) or your own prefab (src 2)
    [System.Serializable]
    public class MapProp
    {
        public string kind;
        public int src;
        [Tooltip("Where it is now (Unity metres, on the floor).")] public Vector3 pos;
        [Tooltip("Turned this many degrees from how it was built.")] public float yaw;
        [Tooltip("Where it was built (decor / storage), the point it turns round.")] public Vector3 home;
        [Tooltip("Its footprint on the floor, unturned (x, z metres).")] public Vector2 foot;
        public bool blocks = true;
        // decor: the original piece (web numbers), so it's built exactly as before
        public float wx, wz, ww, wd, wry; public bool wraw;
        // storage: the piece's size and the way it faced its wall
        public Vector3 size; public float baseYaw;
        // your own prop: its slot in propPrefabs, and its size
        public int prefab = -1; public Vector3 scale = Vector3.one;
    }

    // one spot. group: spill (mop), bag (trash run), grime (scrub), table (bus / kitchen order), part (repair),
    // rack (a supply rack: index = which one), home (an animatronic's start spot: index = which one, rot.y = facing),
    // patrol (a place the animatronics wander to), fault (a fault's panel: index = the fault), fuse (a hall's lights
    // fuse box). s = where you stand, d = where the thing is, rot = which way it faces.
    [System.Serializable]
    public class MapSpot
    {
        public string group; public int index;
        public Vector3 s, d; public Vector3 rot;
    }

    // what a fault does while it's broken
    public enum FaultFx
    {
        Nothing,          // just a job to do (a warning, nothing else)
        JamWestDoor,      // the west door is stuck open
        JamEastDoor,      // the east door is stuck open
        JamBlind,         // the window blind is stuck up
        CamsWest,         // the west cameras go to static
        CamsEast,         // the east cameras go to static
        CamsAll,          // every camera goes to static
        PowerDrain,       // power drains faster (strength 0.2 = 20% faster)
        LightsOut,        // the room it's in goes dark
        LightsFlicker,    // the room it's in flickers
        SpoilKitchen,     // the kitchen's stock spoils: one goes every 'strength' seconds
    }
    // where it's fixed
    public enum FaultPlace { OwnPanel, AnyFuseBox, LeftMonitor, RightMonitor }

    // one fault
    [System.Serializable]
    public class MapFault
    {
        public string name = "New fault";
        public bool on = true;
        [Tooltip("How likely this one is, next to the others (2 = twice as likely as a 1).")] public float chance = 1f;
        [Tooltip("The message when it breaks (empty = 'FAULT · name · fix it at its panel').")] public string breakMsg = "";
        [Tooltip("The message when it's fixed (empty = 'Fixed · name').")] public string fixMsg = "";
        public FaultFx effect = FaultFx.Nothing;
        [Tooltip("Power drain: how much faster (0.2 = 20%). Spoil: seconds between spoiled stock.")] public float strength = 0.2f;
        [Tooltip("It fixes itself after this many seconds (0 = only when someone fixes it).")] public float autoFix;
        public FaultPlace place = FaultPlace.OwnPanel;
        [Tooltip("The task that fixes it (on a monitor it's always the camera relink).")] public MinigameKind fixWith = MinigameKind.Wiring;
        [Range(-0.05f, 1), Tooltip("How hard the fix is, 0 to 1 (below 0 = gets harder each night).")] public float difficulty = -0.05f;
        [Tooltip("A spare fuse fixes it on the spot (R at the panel).")] public bool fuseFixes = true;
        [Tooltip("Who fixes it on a role night.")] public FaultWho who = FaultWho.Maintenance;
        [Tooltip("Its panel's model: a slot in Your prop models (-1 = the grey fuse box).")] public int model = -1;
    }
    public enum FaultWho { Maintenance, Security, Anyone }
    // the tasks a fault can be fixed with (the ones that work on a wall panel)
    public enum MinigameKind { Wiring, Arcade, Mop, Scrub, Wash }

    // one kind of task on the night's checklist
    [System.Serializable]
    public class MapTask
    {
        public JobType type;
        [Tooltip("The name on the checklist (empty = the usual name).")] public string label = "";
        public bool on = true;
        [Range(0, 1), Tooltip("The chance it's on tonight's list at all.")] public float chance = 1f;
        [Tooltip("How many, when it's on (a random number from min to max).")] public int min = 1, max = 1;
        [Tooltip("Extra ones each night after night 1 (0.5 = one more every two nights).")] public float perNight;
    }
}
