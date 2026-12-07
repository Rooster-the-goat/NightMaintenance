// Night Maintenance - Unity version (co-op nights, up to 4 players).
// Everything lives in the scene Assets/NightMaintenance/NightMaintenance.unity, built from this code by
// the editor script NMSceneBuilder (menu: Night Maintenance > Rebuild Scene).
//
//   NMGame.cs    - this file: shared state, the week and its save, the main loop
//   NMLevel.cs   - the pizzeria: the web version's rooms, doorways, hiding places, cameras, job spots; moving about
//   NMBuild.cs   - builds the rooms, furniture and lights
//   NMCast.cs    - the Inspector asset with your models, names, props and sounds (never touched by Rebuild Scene)
//   NMModels.cs  - the animatronics' stand-ins, and swapping in your models / props / sounds from NMCast
//   NMNav.cs     - the NavMesh the animatronics walk on
//   NMJobs.cs    - the night's checklist: mop, scrub, trash, bus tables, repairs, kitchen orders
//   NMBots.cs    - the animatronics (same behaviour as the web version) and the night table
//   NMThreats.cs - the window blind behind the desk and the generator junkers

//   NMSim.cs     - the night itself (host only) and the state / input messages
//   NMNet.cs     - networking: join code (Unity Multiplayer Services) or direct IP
//   NMPlayer.cs  - your controls, the guard chair and its tools, the other players' avatars
//   NMUI.cs      - menus, HUD, the TAB map, name tags and pings
using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    public enum Phase : byte { Menu = 0, Lobby = 1, Night = 2, End = 3, Day = 4 }   // (the roles and the kitchen are part of the Night, NMRush.cs)

    // one player as everybody sees them. Slot 0 is the host.
    public class PlayerState
    {
        public bool active;
        public string name = "";
        public int color;
        public Vector3 pos;
        public float yaw;
        public bool crouch, hidden, flashlight, camsOpen, mask, run;
        public float noise;              // how far away they can be heard right now (m)
        public float ko, inv;            // knocked out / just woke up (host decides)
        public int work = -1;            // job being worked on (held E) this frame
        public int spawnN; public Vector3 spawnPos;   // host moves a player (after a knock-out) by bumping spawnN
        // action counters: the owner bumps them, the host applies each change once
        public int cSeat, cStand, cDoorL, cDoorR, cAct, cPing, cTool, cBlind, cMgDone, cMistake;
        public int aSeat, aStand, aDoorL, aDoorR, aAct, aPing, aTool, aBlind, aMgDone, aMistake;
        // minigame stations: the station this guard wants / holds (job uid, -1 none), what they're playing (for body cams),
        // and the result of the one they just finished
        public int mgUid = -1; public byte mgKind, mgProg; public string mgStatus = "";
        public int mgDoneUid; public byte mgScore;
        public int actJob, actStep; public Vector3 pingPos; public byte toolKind; public int toolRoom;
        public Vector3 toolFrom, toolAim;   // a task tool: where it was used from, and what it was aimed at
        public float heard;
        public ulong clientId;
        // the guard's look, tickets earned this session (the host's count; each player banks their own), the time clock,
        // and the shop: a proposal / purchase (shopKind 0 upgrade, 1 supply; shopItem) and a vote on someone's proposal (NMShop.cs)
        public GuardLook look = new GuardLook();
        public int tix; public bool clocked;
        // hands on a hands-on task (so everyone sees the guard's arms line up with it): grip bits 1 on, 2 both hands, 4 pressing,
        // 8 screwdriver; the right/left hand targets, what the tool points at, and where the body stands (world) and faces
        // the office dog (NMDog.cs): petting it (and whether it got a treat), and changing its look from the wardrobe
        public int cVentDoor, aVentDoor, cSeal, aSeal;   // the vent door (seated) and sealing the office vent (NMVents.cs)
        public int cPet, aPet, cDog, aDog; public bool petTreat; public byte dogCoat, dogCollar; public string dogName = "";
        public byte grip; public Vector3 gripR, gripL, gripAim, gripBody; public float gripYaw;
        public int cShop, aShop, cVote, aVote, cClock, aClock, cFuse, aFuse; public byte shopItem, shopKind; public bool voteYes;
        public int cRush, aRush; public byte rushAct; public int rushArg; public float rushPitch;   // role picks and kitchen station clicks (NMRush.cs)
        public void SyncApplied() { aRush = cRush; aSeat = cSeat; aStand = cStand; aDoorL = cDoorL; aDoorR = cDoorR; aAct = cAct; aPing = cPing; aTool = cTool; aBlind = cBlind; aMgDone = cMgDone; aMistake = cMistake; aShop = cShop; aVote = cVote; aClock = cClock; aFuse = cFuse; aPet = cPet; aDog = cDog; aVentDoor = cVentDoor; aSeal = cSeal; }
    }

    public class Ping { public Vector3 pos; public int slot; public float t; }

    public partial class NMGame : MonoBehaviour
    {
        public static NMGame I;
        public const int MAXP = 4;
        public static readonly Color[] COLORS = { new Color(1f, 0.35f, 0.29f), new Color(1f, 0.81f, 0.25f), new Color(0.35f, 0.82f, 0.42f),
                                                  new Color(0.29f, 0.69f, 1f), new Color(0.75f, 0.48f, 1f), new Color(1f, 0.54f, 0.82f) };

        // ---- shared state (host is the truth, everyone else mirrors it) ----
        [System.NonSerialized] public Phase phase = Phase.Menu;
        [System.NonSerialized] public int night = 1, nightId;
        [System.NonSerialized] public float clock, power = 100f, flickT, lureCD, flickCD;
        [System.NonSerialized] public int flickRoom = -1;
        [System.NonSerialized] public bool doorL, doorR, paused, overtime;
        [System.NonSerialized] public int seatedBy = -1;
        [System.NonSerialized] public byte result;              // 0 playing, 1 won, 2 lost
        [System.NonSerialized] public string lastEvent = ""; [System.NonSerialized] public int eventN;
        public readonly PlayerState[] players = { new PlayerState(), new PlayerState(), new PlayerState(), new PlayerState() };
        public readonly List<Ping> pings = new List<Ping>();

        // ---- this window ----
        [System.NonSerialized] public bool isHost = true, online;
        [System.NonSerialized] public int me;
        [System.NonSerialized] public string myName = "Guard", status = "";
        [System.NonSerialized] public int myColor;
        // the host's week (shown in everyone's lobby)
        [System.NonSerialized] public int weekNight = 1; [System.NonSerialized] public bool weekDone;

        void Awake()
        {
            I = this;
            myName = PlayerPrefs.GetString("nm_name", "Guard");
            myColor = PlayerPrefs.GetInt("nm_color", 0) % COLORS.Length;
            LoadWeek();
            LoadWallet();
            LoadUpgrades();
            LoadMine();
            LoadDog();
            ApplyAtmosphere();
            ParseMap();
            if (levelRoot == null || cam == null || sceneVersion != SCENE_VERSION || MapChanged)
            {
                // the scene is missing or from an older version of these scripts (or the map was edited): rebuild it for this session
                if (levelRoot != null && MapChanged && sceneVersion == SCENE_VERSION) Debug.Log("Night Maintenance: the map was edited - building it for this session (Night Maintenance > Rebuild Scene saves it in the scene).");
                else if (levelRoot != null) Debug.LogWarning("Night Maintenance: the scene is out of date - use Night Maintenance > Rebuild Scene to save the new one.");
                for (int i = transform.childCount - 1; i >= 0; i--) Kill(transform.GetChild(i).gameObject);
                levelRoot = null; body = null; camTf = null; avatars.Clear();
                BuildGeometry(); BuildPlayerRig();
            }
            foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (c != cam) c.gameObject.SetActive(false);
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) l.gameObject.SetActive(false);
            EnsureNavMesh();
            MapPlayFromHere();   // (the map editor's PLAY FROM HERE, NMMapEdits.cs)
            CreateBots();
            CreateJunkers();
            AttachCastModels();
            SetupNetwork();
            ShowMenuCamera();
        }

        public const int SCENE_VERSION = 20;   // 6: the office TV · 7: the time clock · 8: fault panels · 9: corkboard / office vent · 10: the map editor · 11: editable faults · 12: the new look (NMLook.cs) · 13: detailed band and furniture · 14: shaped arcade cabinets · 15: kitchen detail · 16: door casings, window frame, vent louvres · 17: bunting, balloons, plants, bins, wet-floor signs, the plush · 18: pirate cove, party room, prizes, back rooms · 19: forearm joints for the band · 20: instruments clear of the belly
        [SerializeField] int sceneVersion;

        public void EditorBuild()
        {
            sceneVersion = SCENE_VERSION;
            ApplyAtmosphere();
            ParseMap();
            BuildGeometry();
            BuildPlayerRig();
            BuildNetworkObject();
        }

        public void EditorSetCast(NMCast c) { cast = c; }


        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        void Update()
        {
            float dt = Time.deltaTime;
            DevUpdate();
            if (playFrom != null && cam != null) MapPlayFromStart();   // (the map editor's PLAY FROM HERE, NMMapEdits.cs)
            if (mapEdit) { UpdateVisuals(dt); MapEditUpdate(dt); return; }   // the in-game map editor (NMMapEdit.cs)
            if (phase == Phase.Night || phase == Phase.Day) LocalPlayerUpdate(dt);

            if (isHost && phase == Phase.Night && !paused && result == 0) { if (rolePick || prepOn) RolesStep(dt); else SimStep(dt); }   // the role cards first (NMRush.cs)
            if (isHost && phase == Phase.Day && !paused) { DayStep(dt); RolesStep(dt); }   // (by day: restocking, NMSupplies.cs)
            if (isHost && phase == Phase.End && !rushPaid) RushPay();   // the kitchen's tips go into the wallet (NMRush.cs)
            if (isHost) DogStep(dt);   // the office dog (NMDog.cs)
            BankTickets();
            for (int i = pings.Count - 1; i >= 0; i--) { pings[i].t -= dt; if (pings[i].t <= 0) pings.RemoveAt(i); }
            NetTick(dt);
            UpdateVisuals(dt);
            UpdatePreview();
        }

        // ---- the week and its save (kept on every player's computer) ----
        void LoadWeek()
        {
            weekNight = Mathf.Clamp(PlayerPrefs.GetInt("nm_week_night", 1), 1, 6);
            weekDone = PlayerPrefs.GetInt("nm_week_done", 0) == 1;
        }

        public void SaveWin(int n)
        {
            int next = Mathf.Max(PlayerPrefs.GetInt("nm_week_night", 1), Mathf.Min(5, n + 1));
            PlayerPrefs.SetInt("nm_week_night", next);
            if (n >= 5) PlayerPrefs.SetInt("nm_week_done", 1);
            PlayerPrefs.Save();
            LoadWeek();
        }

        public void NewWeek()
        {
            PlayerPrefs.SetInt("nm_week_night", 1);
            PlayerPrefs.SetInt("nm_week_done", 0);
            PlayerPrefs.Save();
            LoadWeek();
        }

        // ---- night flow (host) ----
        public void HostStartNight(int n)
        {
            if (!isHost) return;
            night = Mathf.Clamp(n, 1, 6);
            nightId++;
            clock = 0; power = 100; doorL = doorR = blind = false; seatedBy = -1; result = 0; paused = false; overtime = false;
            flickT = 0; flickRoom = -1; lureCD = 0; flickCD = 0; flashCD = 0; pings.Clear();
            int k = 0;
            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i];
                p.ko = 0; p.inv = 0; p.work = -1; p.mgUid = -1; p.SyncApplied();
                if (p.active) { p.spawnPos = SpawnPoint(k++); p.spawnN++; p.pos = p.spawnPos; }
            }
            ShopNightStarts();   // tonight's supplies, everyone clocked out (NMShop.cs)
            FaultsNightStart();  // (NMFaults.cs)
            VentsNightStart();   // the vent crawlers (NMVents.cs)
            GenJobs();
            StartBots();
            StartJunkers();
            RolesNightStart();   // the role cards come up; START builds the checklist from the roles (NMRush.cs)
            phase = Phase.Night;
            OnNightStartedLocal();
        }

        public void HostAfterNight(bool next)
        {
            if (!isHost) return;
            if (next && result == 1 && night < 6) { HostStartDay(); return; }   // night won: the Day Shift comes next

            phase = online ? Phase.Lobby : Phase.Menu;
            ShowMenuCamera();
        }

        void OnNightStartedLocal()
        {
            ClearJobVisuals();
            CloseMinigame(false); mgCache.Clear();
            SpawnLocal();
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public void Announce(string s) { lastEvent = s; eventN++; }

        public int ActivePlayers() { int n = 0; foreach (var p in players) if (p.active) n++; return n; }
        public bool Coop => ActivePlayers() > 1;
        public float HourLen => NIGHTS[night].hour;

        public string ClockText()
        {
            int h = Mathf.Min(6, Mathf.FloorToInt(clock / HourLen));
            return (h == 0 ? 12 : h) + " AM";
        }

        public int FreeSlot() { for (int i = 1; i < MAXP; i++) if (!players[i].active) return i; return -1; }
    }
}
