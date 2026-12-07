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
        [Tooltip("Which faults can happen: west door, east door, west cameras, east cameras, office fan, hall lights.")]
        public bool[] faultsOn = { true, true, true, true, true, true };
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
