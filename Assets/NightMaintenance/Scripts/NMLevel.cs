using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // The pizzeria is the web version's building, room for room. All numbers below are the web game's own
    // (metres, x = east, z = south). Unity's z points the other way, so every web point goes through V() / R().
    public class Room
    {
        public string id, name; public float x0, x1, z0, z1, h; public bool noBot, outdoor; public Color wall, floor;
        public Vector3 center; public readonly List<Vector3> pts = new List<Vector3>();
        public bool Has(Vector3 p) => p.x >= x0 && p.x <= x1 && p.z >= z0 && p.z <= z1;
    }

    public class Door
    {
        public string id; public int a, b; public char ax; public float c, m, w; public bool noWall, lockable, arch; public char office;
        public Vector3 Pt => ax == 'x' ? new Vector3(c, 0, m) : new Vector3(m, 0, c);
    }

    public class Hide { public string kind; public int room; public Vector3 at, eye, look; }
    public struct Obs { public float x0, x1, z0, z1; }

    public partial class NMGame
    {
        [System.NonSerialized] public readonly List<Room> rooms = new List<Room>();
        [System.NonSerialized] public readonly List<Door> doors = new List<Door>();
        readonly List<Obs> obs = new List<Obs>();
        readonly List<Hide> hides = new List<Hide>();
        readonly List<(string name, int room, Vector3 eye, Vector3 target)> cams = new List<(string, int, Vector3, Vector3)>();
        readonly Dictionary<string, (Vector3 p, float yaw)> homes = new Dictionary<string, (Vector3, float)>();
        int officeRoom = -1;
        Door officeDoorL, officeDoorR, officeWindow;
        [System.NonSerialized] public Vector3 junkerSpawn, junkerVia, generatorFront, generatorPos, alcoveLurk;
        [System.NonSerialized] public Vector3 chairPos;

        // the scene objects (saved in the scene by the editor builder)
        [SerializeField] Transform levelRoot, doorLTf, doorRTf;
        [SerializeField] Light officeLight;
        [SerializeField] List<Light> roomLights = new List<Light>();
        [SerializeField] List<int> roomLightRoom = new List<int>();
        [SerializeField] List<bool> roomLightFlicker = new List<bool>();
        readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();

        // Bigger rooms: every web distance outside the office is stretched by MAP_SCALE. The office (and the strip of
        // the map in line with it) keeps its size, so its doors, window, desk and chair are exactly as before.
        // Positions and room / doorway / obstacle edges go through SX / SZ; furniture keeps its size unless it's a
        // box built with WB (its edges are stretched too, so counters, shelves and tables still line up with their spots).
        public const float MAP_SCALE = 1.5f;
        const float KEEP_X = 3f, KEEP_Z = 2.5f;   // the office's half width / half depth (web metres)
        static float SX(float x) => Mathf.Abs(x) <= KEEP_X ? x : Mathf.Sign(x) * (KEEP_X + (Mathf.Abs(x) - KEEP_X) * MAP_SCALE);
        static float SZ(float z) => Mathf.Abs(z) <= KEEP_Z ? z : Mathf.Sign(z) * (KEEP_Z + (Mathf.Abs(z) - KEEP_Z) * MAP_SCALE);
        static float SXw(float c, float w) => SX(c + w / 2) - SX(c - w / 2);   // a width centred on x = c, stretched
        static float SZw(float c, float w) => SZ(c + w / 2) - SZ(c - w / 2);

        // The new layout (your floor plan). Every room of the old building was picked up and set down whole, so its
        // furniture, task spots, hiding places and animatronic homes kept their places inside it: MOVED lists each old
        // room's rectangle (old web coordinates) and how far it moved, and V() applies it. (The old show stage went to
        // the MAIN STAGE room, the pirate platform to the ENCORE STAGE.) Rooms and doorways below are in new
        // coordinates, and so is everything built for the new rooms, inside a `raw = true` block (or with VR()).
        static readonly (float x0, float x1, float z0, float z1, float dx, float dz)[] MOVED =
        {
            (-8f, 8f, -35.2f, -30.9f, -10.35f, -12.75f),     // show stage      -> MAIN STAGE (top row, middle)
            (5.6f, 8.2f, -30.4f, -26.6f, -28.95f, -2.5f),    // pirate platform -> ENCORE STAGE
            (-8f, 8f, -35.2f, -17.48f, -10.35f, 0f),          // dining          -> DINING AREA (the party pit is new, at its north end)
            (-18.2f, -8f, -26f, -17.48f, 25.25f, -21.25f),    // parts & service -> top row, east
            (-18.2f, -8f, -35.2f, -26f, -10.35f, -12.75f),   // restrooms       -> top row, west
            (8f, 18.2f, -26f, -17.48f, -7.75f, -9.5f),        // kitchen         -> middle row, north of the freezer
            (8f, 18.2f, -35.2f, -26f, -49.55f, 20.75f),      // record arcade   -> bottom row, far west
            (-26.2f, -18f, -21.2f, -11.8f, 35.25f, 6.75f),   // generator room  -> bottom row, east of the office
            (18f, 26.2f, -21.2f, -11.8f, -0.75f, 6.75f),     // back alley      -> east of the generator room
        };
        static bool raw;   // true while building the new rooms (their numbers are already new)
        static Vector2 Mv(float x, float z)
        {
            if (!raw) foreach (var m in MOVED) if (x >= m.x0 && x <= m.x1 && z >= m.z0 && z <= m.z1) return new Vector2(x + m.dx, z + m.dz);
            return new Vector2(x, z);
        }
        static float MXw(float x, float z, float w) => SXw(Mv(x, z).x, w);
        // a Unity position placed for the old layout (e.g. one of your NMCast props) -> the same spot in the new layout
        public static Vector3 OldToNewLayout(Vector3 p)
        {
            float ux = p.x, uz = -p.z;
            float wx = Mathf.Abs(ux) <= KEEP_X ? ux : Mathf.Sign(ux) * (KEEP_X + (Mathf.Abs(ux) - KEEP_X) / MAP_SCALE);
            float wz = Mathf.Abs(uz) <= KEEP_Z ? uz : Mathf.Sign(uz) * (KEEP_Z + (Mathf.Abs(uz) - KEEP_Z) / MAP_SCALE);
            bool r0 = raw; raw = false; var m = Mv(wx, wz); raw = r0;
            return new Vector3(SX(m.x), p.y, -SZ(m.y));
        }   // a width, stretched where the thing now is
        static float MZw(float x, float z, float w) => SZw(Mv(x, z).y, w);

        // web -> Unity
        static Vector3 V(float x, float z) { var m = Mv(x, z); return new Vector3(SX(m.x), 0, -SZ(m.y)); }
        static Vector3 V(float x, float y, float z) { var m = Mv(x, z); return new Vector3(SX(m.x), y, -SZ(m.y)); }
        static Vector3 VR(float x, float z) => new Vector3(SX(x), 0, -SZ(z));          // new coordinates (never moved)
        static Vector3 VR(float x, float y, float z) => new Vector3(SX(x), y, -SZ(z));
        static float Yaw(float webRy) => 180f - webRy * Mathf.Rad2Deg;   // a web rotation (radians) as a Unity yaw

        // extra furniture for the bigger rooms (web coordinates): the party tables, booths along the dining room's
        // west wall, two more arcade cabinets and a claw machine, and boxes / bins in the corridor and halls
        static readonly Vector2[] PARTY_TABLES = { new Vector2(-4.5f, -21f), new Vector2(4.5f, -21f), new Vector2(-4.5f, -25.5f), new Vector2(4.5f, -25.5f), new Vector2(-1.5f, -28.6f) };
        static readonly float[] BOOTHS_Z = { -20.4f, -23.9f };   // booths at x = BOOTH_X
        const float BOOTH_X = -7.3f;
        // the new rooms' tables (new coordinates): the party room's four, the VIP lounge's booths (both walls)
        static readonly float[] PARTY_ROOM_X = { -26.7f, -23.2f }, PARTY_ROOM_Z = { -11.2f, -1.8f };
        static readonly float[] VIP_Z = { -20.2f, -23.8f };
        // the women's room: three stalls along the north wall (centres), partitions between, sinks on the east wall
        static readonly float[] RESTF_STALLS = { -22.2f, -20.65f, -19.1f }, RESTF_PARTS = { -22.95f, -21.4f, -19.85f };
        // the party pit at the dining area's north end (in front of the stage): an open carpeted area (no walls, just a
        // gold edge on the floor), two party tables inside
        const float PIT_X0 = -14.35f, PIT_X1 = -6.35f, PIT_Z0 = -35.45f, PIT_Z1 = -31.15f, PIT_TABLE_Z = -33.3f;
        static readonly float[] PIT_TABLES_X = { -12.35f, -8.35f };

        // Decor: furniture that fills the bigger rooms (web coordinates: centre x, z, footprint w x d, yaw for cabinets).
        // PlaceDecor() drops any piece that would come within DECOR_CLEAR of a task spot, a doorway, a hiding place, an
        // animatronic's start point or other furniture, so nothing here can block a task. What's kept is in `decor`.
        public struct Decor
        {
            public string kind; public float x, z, w, d, ry; public bool raw;
            public int pi; public Vector3 home, at; public float yawAdd; public Vector2 foot;   // the map editor's (NMMapEdits.cs): its prop number, where it was built / is now, turned by
        }
        static Decor Dc(string k, float x, float z, float w, float d, float ry = 0) => new Decor { kind = k, x = x, z = z, w = w, d = d, ry = ry };
        static Decor Dn(string k, float x, float z, float w, float d, float ry = 0) => new Decor { kind = k, x = x, z = z, w = w, d = d, ry = ry, raw = true };   // a new room's (new coordinates)
        public const float DECOR_CLEAR = 1.0f;   // metres (Unity) of free floor kept around every task spot
        static readonly Decor[] DECOR_SRC =
        {
            // the office's front corners
            Dc("filecab", -2.5f, -2.05f, .6f, .6f), Dc("watercooler", 2.5f, -2.1f, .45f, .45f),
            // dining room
            Dc("party", 0, -23.25f, 2.64f, 2.24f), Dc("cafe", -6.0f, -18.4f, 1.6f, 1.0f), Dc("ride", 3.6f, -29.4f, 1.0f, 1.0f),
            Dc("plant", -7.5f, -18.0f, .6f, .6f), Dc("plant", -3.2f, -30.6f, .6f, .6f), Dc("plant", 3.2f, -30.6f, .6f, .6f), Dc("bin", -0.5f, -17.9f, .5f, .5f),
            Dc("cafe", 6.9f, -21.0f, 1.0f, 1.6f),
            // record arcade
            Dc("cab", 11.0f, -30f, .84f, .84f, 0), Dc("cab", 12.4f, -30f, .84f, .84f, 0), Dc("claw", 15f, -29.2f, .96f, .96f),
            Dc("cab", 8.75f, -27.6f, .84f, .84f, Mathf.PI / 2), Dc("plant", 9.0f, -26.6f, .6f, .6f),
            // corridor and halls
            Dc("crate", -15.5f, -16.95f, .9f, .8f), Dc("crate", 10.8f, -16.95f, 1.0f, .8f), Dc("crate", 15.6f, -14.75f, .9f, .7f),
            Dc("bin", -12.0f, -14.7f, .6f, .6f), Dc("bin", -8.95f, -10.5f, .5f, .6f), Dc("bin", 8.95f, -4.5f, .5f, .5f), Dc("bin", -8.95f, -3.2f, .5f, .5f),
            Dc("crate", 8.85f, -12.0f, .7f, .7f), Dc("plant", -4.5f, -14.75f, .6f, .6f), Dc("plant", 4.5f, -14.75f, .6f, .6f),
            // kitchen, restrooms, generator room, alley
            Dc("rack", 9.0f, -18.1f, 1.6f, .5f), Dc("bin", 17.4f, -22.6f, .5f, .5f),
            Dc("bin", -9.0f, -26.6f, .5f, .5f),
            Dc("barrel", -25.4f, -20.4f, .6f, .6f), Dc("barrel", -25.4f, -19.5f, .6f, .6f), Dc("crate", -19.0f, -12.7f, .9f, .8f),
            Dc("pallet", 19.0f, -12.8f, 1.2f, 1.0f), Dc("crate", 25.3f, -15.5f, .9f, .9f), Dc("barrel", 25.4f, -17.0f, .6f, .6f),
            // ---- the new rooms (new coordinates) ----
            // ticket booth / main entrance: plants by the doors, a bin, a claw machine and a kiddie ride by the queue
            Dn("plant", -17.8f, .7f, .6f, .6f), Dn("plant", -9.8f, .7f, .6f, .6f), Dn("bin", -17.8f, -7.0f, .5f, .5f),
            Dn("claw", -10.0f, -8.2f, .96f, .96f), Dn("ride", -17.4f, -3.6f, 1.0f, 1.0f),
            // party room: plants in the corners by the south wall
            Dn("plant", -28.4f, .7f, .6f, .6f), Dn("plant", -21.5f, .7f, .6f, .6f),
            // record arcade's new south half: a claw machine and two more cabinets
            Dn("claw", -40.8f, -1.0f, .96f, .96f), Dn("plant", -32.1f, .7f, .6f, .6f),
            // encore stage: a few chairs facing the platform
            Dn("cafe", -26.5f, -29.0f, 1.6f, 1.0f), Dn("plant", -27.8f, -35.0f, .6f, .6f),
            // manager's office: filing cabinets, a water cooler
            Dn("filecab", 10.75f, -35.0f, .6f, .6f), Dn("filecab", 11.45f, -35.0f, .6f, .6f), Dn("watercooler", 16.8f, -27.0f, .45f, .45f),
            // VIP lounge: plants in the corners
            Dn("plant", 16.8f, -18.0f, .6f, .6f), Dn("plant", 10.7f, -18.0f, .6f, .6f),
            // main stage room: plants either side of the stage
            Dn("plant", -17.8f, -39.3f, .6f, .6f), Dn("plant", -2.9f, -39.3f, .6f, .6f),
            // dining area: cafe tables either side of the party pit
            Dn("cafe", -16.6f, -33.3f, 1.6f, 1.0f), Dn("cafe", -4.1f, -33.3f, 1.6f, 1.0f), Dn("cafe", -16.6f, -37.3f, 1.6f, 1.0f), Dn("cafe", -4.1f, -37.3f, 1.6f, 1.0f),
            // maintenance hatch: drums
            Dn("barrel", 16.7f, .7f, .6f, .6f), Dn("barrel", 16.7f, -.1f, .6f, .6f),
        };
        [System.NonSerialized] public readonly List<Decor> decor = new List<Decor>();

        // Cluttered rooms: storage that makes sense for the room, lined up along the walls (shelving and spare parts in
        // Parts & Service; fuel, cable and tools in the generator room; pallets, bins and junk in the alley). The middle of
        // each room stays open. A fixed seed means every computer builds the same room. Pieces keep CLUTTER_GAP from the
        // room's other furniture and the usual 1 m from task spots, doorways and hiding places.
        public struct Clutter { public string kind; public Vector3 c, size; public float yaw; public int pi; public Vector2 foot; }   // size.x = along the wall, size.z = depth
        // (room, what goes along its walls, extra space between pieces: the halls get slim pieces spaced out, so the
        //  walkway stays wide)
        static readonly (string room, string[] pieces, float space)[] CLUTTER_ROOMS =
        {
            ("parts", new[] { "shelving", "partbins", "costumes", "crates", "shelving", "heads" }, 0f),
            ("gen",   new[] { "barrels", "spools", "toolchest", "fuelcans", "pipes", "barrels" }, 0f),
            ("alley", new[] { "pallets", "cans", "crates", "cardboard", "chairs", "oldsign", "pallets" }, 0f),
            ("kitchen", new[] { "deckoven", "dishshelf", "boxshelf", "trashcan", "dishshelf", "sacks", "mopbucket" }, 0f),
            ("corr",  new[] { "vending", "bench", "chairs", "fountain", "janitorcart", "standee", "coatrack" }, 2.2f),
            ("wHall", new[] { "bench", "fountain", "standee", "janitorcart", "coatrack" }, 3.2f),
            ("eHall", new[] { "fountain", "bench", "coatrack", "standee", "janitorcart" }, 3.2f),
            ("nook",  new[] { "janitorcart", "chairs", "crates" }, 1.5f),
            // the new rooms and halls
            ("freezer", new[] { "boxshelf", "sacks", "boxshelf", "dishshelf", "crates" }, 0f),
            ("hatch", new[] { "pipes", "toolchest", "spools", "fuelcans" }, 0.4f),
            ("corr2w", new[] { "bench", "vending", "fountain", "standee" }, 2.2f),
            ("corr2e", new[] { "chairs", "janitorcart", "vending", "coatrack", "bench" }, 2.2f),
            ("vHall", new[] { "bench", "standee", "fountain", "coatrack" }, 3.2f),
            ("kHall", new[] { "janitorcart", "fountain", "standee" }, 3.2f),
            ("pHall", new[] { "standee", "bench", "coatrack" }, 3.2f),
            ("aHall", new[] { "fountain", "standee", "bench" }, 3.2f),
            ("booth", new[] { "bench", "standee", "coatrack", "fountain", "vending" }, 3.0f),
            ("sound", new[] { "spools", "toolchest" }, 2.0f),
        };
        static (float L, float D) PieceSize(string k)
        {
            switch (k)
            {
                case "shelving": return (1.8f, .6f); case "partbins": return (1.0f, .6f); case "costumes": return (1.6f, .55f);
                case "crates": return (1.1f, .85f); case "heads": return (1.2f, .55f);
                case "barrels": return (2.1f, .75f); case "spools": return (1.5f, .9f); case "toolchest": return (.9f, .55f);
                case "fuelcans": return (.9f, .4f); case "pipes": return (2.2f, .55f);
                case "pallets": return (1.25f, 1.05f); case "cans": return (2.0f, .65f); case "cardboard": return (1.3f, .8f);
                case "chairs": return (.6f, .6f); case "oldsign": return (1.6f, .3f);
                case "deckoven": return (1.6f, 1.05f); case "dishshelf": return (1.5f, .5f); case "boxshelf": return (1.2f, .55f);
                case "trashcan": return (.65f, .65f); case "sacks": return (1.0f, .6f); case "mopbucket": return (.6f, .5f);
                case "vending": return (1.0f, .8f); case "bench": return (1.4f, .45f); case "fountain": return (.55f, .4f);
                case "janitorcart": return (1.0f, .5f); case "standee": return (.6f, .25f); case "coatrack": return (.5f, .4f);
                default: return (1f, .6f);
            }
        }
        public const float CLUTTER_GAP = 0.95f;   // free floor kept between storage and the room's other furniture
        [System.NonSerialized] public readonly List<Clutter> clutter = new List<Clutter>();

        static float RectDist(Vector3 p, float x0, float x1, float z0, float z1)
        {
            float dx = Mathf.Max(x0 - p.x, 0, p.x - x1), dz = Mathf.Max(z0 - p.z, 0, p.z - z1);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // how close a piece of furniture comes to a doorway (the whole opening, however wide)
        static float DoorDist(Door d, float x0, float x1, float z0, float z1)
        {
            float a0 = d.m - d.w / 2, a1 = d.m + d.w / 2;
            float dx, dz;
            if (d.ax == 'z') { dx = Mathf.Max(a0 - x1, 0, x0 - a1); dz = Mathf.Max(d.c - z1, 0, z0 - d.c); }
            else { dz = Mathf.Max(a0 - z1, 0, z0 - a1); dx = Mathf.Max(d.c - x1, 0, x0 - d.c); }
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        void PlaceDecor()
        {
            decor.Clear(); clutter.Clear(); customProps.Clear();
            if (map != null && map.propsCaptured) { PlaceMapProps(); return; }   // the map editor's props instead (NMMapEdits.cs)
            var keep = new List<Vector3>(spills); keep.AddRange(bags);
            foreach (var l in new[] { grime, tables, parts, arcadeSpots }) foreach (var sp in l) { keep.Add(sp.s); keep.Add(sp.d); }
            foreach (var sp in new[] { dough, sauce, cheese }) { keep.Add(sp.s); keep.Add(sp.d); }
            keep.AddRange(new[] { binAt, sortAt, sortStand, sinkAt, benchAt, prepAt, ovenAt, chairPos, junkerSpawn, junkerVia, generatorFront, alcoveLurk,
                                  V(15, -25.6f), V(13, -21.8f), V(-13, -22.2f), WakePoint(), shopAt, clockAt, clockBox });   // (the 3D task panels too)
            keep.AddRange(sortAts); keep.AddRange(sortStands); keep.Add(soundDesk.s); keep.Add(soundDesk.d);
            foreach (var h in hides) keep.Add(h.at);
            for (int k = 0; k < 4; k++) keep.Add(SpawnPoint(k));
            foreach (var hm in homes.Values) keep.Add(hm.p);
            foreach (var d in DECOR_SRC)
            {
                var mc = d.raw ? new Vector2(d.x, d.z) : Mv(d.x, d.z);   // where it is now
                float x0 = SX(mc.x - d.w / 2), x1 = SX(mc.x + d.w / 2), z0 = -SZ(mc.y + d.d / 2), z1 = -SZ(mc.y - d.d / 2);
                bool ok = true;
                foreach (var p in keep) if (RectDist(p, x0, x1, z0, z1) < DECOR_CLEAR) { ok = false; break; }
                if (ok) foreach (var dr in doors) if (DoorDist(dr, x0, x1, z0, z1) < DECOR_CLEAR || RectDist(dr.Pt, x0, x1, z0, z1) < Mathf.Min(dr.w / 2, 1.5f) + DECOR_CLEAR) { ok = false; break; }
                if (ok) foreach (var o in obs) if (x0 < o.x1 + .3f && x1 > o.x0 - .3f && z0 < o.z1 + .3f && z1 > o.z0 - .3f) { ok = false; break; }
                if (!ok) continue;
                var dd = d; dd.pi = decor.Count; dd.home = dd.at = new Vector3((x0 + x1) / 2, 0, (z0 + z1) / 2); dd.foot = new Vector2(x1 - x0, z1 - z0);
                decor.Add(dd);
                obs.Add(new Obs { x0 = x0, x1 = x1, z0 = z0, z1 = z1 });
            }
            PlaceClutter(keep);
        }

        void PlaceClutter(List<Vector3> keep)
        {
            clutter.Clear();
            int fixedObs = obs.Count;   // furniture that was there before (needs a walkway round it)
            for (int q = 0; q < CLUTTER_ROOMS.Length; q++)
            {
                int ri = rooms.FindIndex(r => r.id == CLUTTER_ROOMS[q].room); if (ri < 0) continue;
                var R = rooms[ri]; var pieces = CLUTTER_ROOMS[q].pieces; float space = CLUTTER_ROOMS[q].space;
                var rng = new System.Random(7001 + q * 97); int next = 0;
                // the four walls: start corner, direction along the wall, inward normal, length, the yaw that turns +z inward
                var walls = new (Vector3 a, Vector3 along, Vector3 inw, float len, float yaw)[]
                {
                    (new Vector3(R.x0, 0, R.z0), Vector3.forward, Vector3.right, R.z1 - R.z0, 90f),
                    (new Vector3(R.x1, 0, R.z0), Vector3.forward, Vector3.left, R.z1 - R.z0, -90f),
                    (new Vector3(R.x0, 0, R.z0), Vector3.right, Vector3.forward, R.x1 - R.x0, 0f),
                    (new Vector3(R.x0, 0, R.z1), Vector3.right, Vector3.back, R.x1 - R.x0, 180f),
                };
                foreach (var w in walls)
                {
                    float t = 0.25f;
                    while (t < w.len - 0.25f)
                    {
                        string kind = pieces[next % pieces.Length];
                        var (L, D) = PieceSize(kind);
                        if (t + L > w.len - 0.15f) break;
                        var c = w.a + w.along * (t + L / 2) + w.inw * (0.08f + D / 2);
                        bool alongX = w.along == Vector3.right;
                        float hx = alongX ? L / 2 : D / 2, hz = alongX ? D / 2 : L / 2;
                        float x0 = c.x - hx, x1 = c.x + hx, z0 = c.z - hz, z1 = c.z + hz;
                        bool ok = true;
                        foreach (var p in keep) if (RectDist(p, x0, x1, z0, z1) < DECOR_CLEAR) { ok = false; break; }
                        if (ok) foreach (var dr in doors) if (DoorDist(dr, x0, x1, z0, z1) < DECOR_CLEAR + 0.3f || RectDist(dr.Pt, x0, x1, z0, z1) < Mathf.Min(dr.w / 2, 1.5f) + DECOR_CLEAR + 0.3f) { ok = false; break; }
                        if (ok)
                            for (int n = 0; n < obs.Count; n++)
                            {
                                var o = obs[n]; float m = n < fixedObs ? CLUTTER_GAP : 0.15f;
                                if (x0 < o.x1 + m && x1 > o.x0 - m && z0 < o.z1 + m && z1 > o.z0 - m) { ok = false; break; }
                            }
                        if (!ok) { t += 0.5f; continue; }   // slide along and try the same piece again
                        clutter.Add(new Clutter { kind = kind, c = c, size = new Vector3(L, 0, D), yaw = w.yaw, pi = decor.Count + clutter.Count, foot = new Vector2(x1 - x0, z1 - z0) });
                        obs.Add(new Obs { x0 = x0, x1 = x1, z0 = z0, z1 = z1 });
                        next++;
                        t += L + 0.2f + space + (float)rng.NextDouble() * (0.9f + space);   // a little space between pieces
                    }
                }
            }
        }

        // ---- the building's data ----
        void ParseMap()
        {
            MapLoad();   // the map editor's edits (NMMapEdits.cs)
            raw = false;
            rooms.Clear(); doors.Clear(); obs.Clear(); hides.Clear(); cams.Clear(); homes.Clear();
            void R(string id, string name, float x0, float x1, float z0, float z1, float h, string wc, string fc, bool noBot = false, bool outdoor = false)
            {
                var r = new Room { id = id, name = name, x0 = SX(x0), x1 = SX(x1), z0 = -SZ(z1), z1 = -SZ(z0), h = h, wall = Hex(wc), floor = Hex(fc), noBot = noBot, outdoor = outdoor };
                r.center = new Vector3((r.x0 + r.x1) / 2, 0, (r.z0 + r.z1) / 2);
                if (noBot) officeRoom = rooms.Count;
                rooms.Add(r);
            }
            // your floor plan. Top row: restrooms, main stage, parts & service. Middle row: encore stage over the sound
            // booth, the dining area (party pit at its north end), the kitchen over the freezer, the manager's office over
            // the VIP lounge. Bottom row: record arcade, party room, ticket booth / main entrance, the office, the
            // generator room over the maintenance hatch, and the back alley. A hall runs between each row and between
            // the rooms of a row. The office, its door stubs, halls, the service nook and back alcove are as before.
            R("office", "OFFICE", -3, 3, -2.5f, 2.5f, 3, "#3e3c44", "#4a4850", true);
            R("wStub", "WEST DOOR", -6.65f, -3, -1.25f, 1.25f, 3, "#3a3a42", "#45444a");
            R("wHall", "WEST HALL", -9.25f, -6.65f, -14.25f, 1.25f, 3, "#3a3a42", "#45444a");
            R("eStub", "EAST DOOR", 3, 6.65f, -1.25f, 1.25f, 3, "#3a3a42", "#45444a");
            R("eHall", "EAST HALL", 6.65f, 9.25f, -14.25f, 1.25f, 3, "#3a3a42", "#45444a");
            R("nook", "SERVICE NOOK", 3, 9.25f, 1.25f, 5, 3, "#3a3a42", "#45444a");
            R("alcove", "BACK ALCOVE", -3, 3, 2.5f, 5, 3, "#4a3e3a", "#3a3a3e");
            // halls
            R("corr", "MAIN HALL", -31.55f, 17.25f, -17.5f, -14.25f, 3, "#8a9a8e", "#9a9a9a");
            R("corr2w", "NORTH HALL WEST", -28.35f, -18.35f, -38.75f, -35.5f, 3, "#8a9a8e", "#9a9a9a");   // (the dining area meets the
            R("corr2e", "NORTH HALL EAST", -2.35f, 17.25f, -38.75f, -35.5f, 3, "#8a9a8e", "#9a9a9a");     //  main stage between them)
            R("vHall", "STAGE HALL", -20.95f, -18.35f, -35.5f, -17.5f, 3, "#3a3a42", "#45444a");
            R("kHall", "KITCHEN HALL", -2.35f, .25f, -35.5f, -17.5f, 3, "#3a3a42", "#45444a");
            R("pHall", "PARTY HALL", -20.95f, -18.35f, -14.25f, 1.25f, 3, "#3a3a42", "#45444a");
            R("aHall", "ARCADE HALL", -31.55f, -28.95f, -14.25f, 1.25f, 3, "#3a3a42", "#45444a");
            // top row
            R("rest", "MEN'S ROOM", -28.35f, -23.35f, -47.75f, -38.75f, 3, "#b8c8c0", "#e8e8e8");     // (the old restroom's stalls and sinks)
            R("restF", "WOMEN'S ROOM", -23.35f, -18.35f, -47.75f, -38.75f, 3, "#d0bcc4", "#ece6e8");
            R("stage", "MAIN STAGE", -18.35f, -2.35f, -47.75f, -38.75f, 4.5f, "#5a5070", "#3a2e40");
            R("parts", "PARTS & SERVICE", 7.25f, 17.25f, -47.25f, -38.75f, 3, "#6a6050", "#5a564e");
            // middle row
            R("encore", "ENCORE STAGE", -28.35f, -20.95f, -35.5f, -26.5f, 3.4f, "#4a3a5a", "#3a2a48");
            R("sound", "SOUND BOOTH", -28.35f, -20.95f, -26.5f, -17.5f, 3, "#2e2e36", "#3a3a40");
            R("dining", "DINING AREA", -18.35f, -2.35f, -38.75f, -17.5f, 4, "#5a5070", "#ffffff");
            R("kitchen", "KITCHEN", .25f, 10.25f, -35.5f, -27, 3, "#c8ccc4", "#dddddd");
            R("freezer", "FREEZER", .25f, 10.25f, -27, -17.5f, 3, "#d8e4ea", "#c8d0d4");
            R("manager", "MANAGER'S OFFICE", 10.25f, 17.25f, -35.5f, -26.5f, 3, "#5a4a3a", "#4a3a2c");
            R("vip", "VIP LOUNGE", 10.25f, 17.25f, -26.5f, -17.5f, 3.2f, "#4a1a2a", "#2a1218");
            // bottom row
            R("arcade", "RECORD ARCADE", -41.55f, -31.55f, -14.25f, 1.25f, 3.2f, "#3a2a4a", "#2a1d38");
            R("party", "PARTY ROOM", -28.95f, -20.95f, -14.25f, 1.25f, 3.2f, "#3a6a8a", "#5a4a6a");
            R("booth", "TICKET BOOTH", -18.35f, -9.25f, -14.25f, 1.25f, 3.6f, "#6a2a2a", "#4a2a2e");
            R("gen", "GENERATOR ROOM", 9.25f, 17.25f, -14.25f, -5.25f, 3.2f, "#5a5a50", "#5a5a5a");
            R("hatch", "MAINT. HATCH", 9.25f, 17.25f, -5.25f, 1.25f, 3, "#4a4a44", "#3e3e3a");
            R("alley", "BACK ALLEY", 17.25f, 25.25f, -14.25f, 1.25f, 4.5f, "#a86a5a", "#3a3a3e", false, true);

            int Id(string id) => rooms.FindIndex(x => x.id == id);
            Door D(string id, string a, string b, char ax, float c, float m, float w, bool noWall = false, bool lockable = false, char office = '\0')
            {
                var d = new Door { id = id, a = Id(a), b = Id(b), ax = ax, c = ax == 'z' ? -SZ(c) : SX(c), m = ax == 'x' ? -SZ(m) : SX(m), w = ax == 'x' ? SZw(m, w) : SXw(m, w), noWall = noWall, lockable = lockable, office = office };
                doors.Add(d); return d;
            }
            // doorways: ax 'z' = in a wall running along x at z = c; ax 'x' = in a wall running along z at x = c; m = centre along the wall
            const bool OPEN = true, LOCK = true;   // (OPEN: a hall's open end, no door frame)
            D("wh", "wHall", "corr", 'z', -14.25f, -7.95f, 2.6f, OPEN); D("eh", "eHall", "corr", 'z', -14.25f, 7.95f, 2.6f, OPEN);
            officeDoorL = D("oL", "office", "wStub", 'x', -3, 0, 1.4f, true, false, 'L');
            officeDoorR = D("oR", "office", "eStub", 'x', 3, 0, 1.4f, true, false, 'R');
            D("sL", "wStub", "wHall", 'x', -6.65f, 0, 2.5f, true); D("sR", "eStub", "eHall", 'x', 6.65f, 0, 2.5f, true);
            D("en", "eHall", "nook", 'z', 1.25f, 7.95f, 2.4f, true); D("na", "nook", "alcove", 'x', 3, 3.75f, 2.0f);
            officeWindow = D("win", "office", "alcove", 'z', 2.5f, 0, 1.8f, false, false, 'W');   // never passable: glass + the blind
            // halls' open ends
            D("vh1", "vHall", "corr", 'z', -17.5f, -19.65f, 2.6f, OPEN); D("vh2", "vHall", "corr2w", 'z', -35.5f, -19.65f, 2.6f, OPEN);
            D("kh1", "kHall", "corr", 'z', -17.5f, -1.05f, 2.6f, OPEN); D("kh2", "kHall", "corr2e", 'z', -35.5f, -1.05f, 2.6f, OPEN);
            D("ph", "pHall", "corr", 'z', -14.25f, -19.65f, 2.6f, OPEN); D("ah", "aHall", "corr", 'z', -14.25f, -30.25f, 2.6f, OPEN);
            // top row
            D("rs", "rest", "corr2w", 'z', -38.75f, -25.85f, 1.6f, false, LOCK); D("rf", "restF", "corr2w", 'z', -38.75f, -22.4f, 1.6f, false, LOCK);
            D("sd", "stage", "dining", 'z', -38.75f, -10.35f, 16.0f, OPEN);   // no wall at all: the main stage and the dining area are one open space
            D("pt", "parts", "corr2e", 'z', -38.75f, 12.25f, 1.6f, false, LOCK);
            // middle row
            D("ec", "encore", "corr2w", 'z', -35.5f, -24.65f, 1.6f, false, LOCK); D("es", "encore", "sound", 'z', -26.5f, -24.65f, 1.6f, false, LOCK);
            D("sc", "sound", "corr", 'z', -17.5f, -24.65f, 1.6f, false, LOCK); D("sv", "sound", "vHall", 'x', -20.95f, -22f, 1.6f, false, LOCK);
            D("d1", "corr", "dining", 'z', -17.5f, -14.35f, 1.8f, false, LOCK);
            // the north hall runs on through the dining area's north end: an archway at either end
            D("nw", "corr2w", "dining", 'x', -18.35f, -37.125f, 2.6f).arch = true; D("ne", "corr2e", "dining", 'x', -2.35f, -37.125f, 2.6f).arch = true; D("d2", "corr", "dining", 'z', -17.5f, -5.85f, 1.8f, false, LOCK);
            D("dv", "dining", "vHall", 'x', -18.35f, -30f, 1.6f, false, LOCK); D("dk", "dining", "kHall", 'x', -2.35f, -30f, 1.6f, false, LOCK);
            D("kk", "kitchen", "kHall", 'x', .25f, -33f, 1.6f, false, LOCK); D("kf", "kitchen", "freezer", 'z', -27f, 5.25f, 1.6f, false, LOCK);
            D("fc", "freezer", "corr", 'z', -17.5f, 4.0f, 1.6f, false, LOCK);
            D("mc", "manager", "corr2e", 'z', -35.5f, 13.75f, 1.6f, false, LOCK); D("mv", "manager", "vip", 'z', -26.5f, 13.75f, 1.6f, false, LOCK);
            D("vc", "vip", "corr", 'z', -17.5f, 13.75f, 1.6f, false, LOCK);
            // bottom row
            D("bc1", "booth", "corr", 'z', -14.25f, -16.85f, 1.6f, false, LOCK); D("bc2", "booth", "corr", 'z', -14.25f, -10.75f, 1.6f, false, LOCK);
            D("bw", "booth", "wHall", 'x', -9.25f, -4.5f, 1.6f, false, LOCK);
            D("pp", "party", "pHall", 'x', -20.95f, -6f, 1.6f, false, LOCK); D("pa", "party", "aHall", 'x', -28.95f, -6f, 1.6f, false, LOCK);
            D("aa", "arcade", "aHall", 'x', -31.55f, -2f, 1.6f, false, LOCK);
            D("ge", "gen", "eHall", 'x', 9.25f, -9.5f, 1.6f, false, LOCK); D("ga", "gen", "alley", 'x', 17.25f, -9.15f, 1.6f, false, LOCK);
            D("gh", "gen", "hatch", 'z', -5.25f, 13.25f, 1.6f, false, LOCK); D("ha", "hatch", "alley", 'x', 17.25f, -2f, 1.6f, false, LOCK);

            // furniture the animatronics have to walk around (web coordinates)
            void O(float x0, float x1, float z0, float z1)   // (moved with the room its middle is in)
            {
                var c = Mv((x0 + x1) / 2, (z0 + z1) / 2); float dx = c.x - (x0 + x1) / 2, dz = c.y - (z0 + z1) / 2;
                obs.Add(new Obs { x0 = SX(x0 + dx), x1 = SX(x1 + dx), z0 = -SZ(z1 + dz), z1 = -SZ(z0 + dz) });
            }
            foreach (var x in new[] { -8.6f, 8.6f }) O(x - .42f, x + .42f, -17.5f, -16.8f);
            foreach (var t in PARTY_TABLES) O(t.x - 1.32f, t.x + 1.32f, t.y - 1.12f, t.y + 1.12f);
            foreach (var bz in BOOTHS_Z) O(-8, BOOTH_X + .55f, bz - 1.25f, bz + 1.25f);
            O(5.85f, 8, -29.85f, -27.15f);
            O(-18, -17.15f, -25.1f, -18.9f); O(-14.25f, -11.75f, -22.8f, -21.6f);
            foreach (var x in new[] { -16.4f, -9.6f }) O(x - .42f, x + .42f, -18.15f, -17.5f);
            O(-9.75f, -8.65f, -25.75f, -24.65f);
            for (int i = 0; i < 4; i++) O(-17.63f + i * 1.55f, -17.57f + i * 1.55f, -35, -33.4f);
            O(-18, -17.15f, -31, -28);
            O(8.1f, 17.9f, -26, -25.15f); O(11.35f, 14.65f, -22.4f, -21.2f); O(17.0f, 18, -20.1f, -18.7f); O(16.05f, 17.15f, -25.95f, -24.85f);
            O(17, 18, -29.45f, -27.1f); O(17, 18, -33.5f, -31.15f); O(9.1f, 12.9f, -35, -34); O(13.9f, 16.5f, -35, -33.9f);
            O(-23.85f, -20.15f, -19.25f, -17.55f); O(-26, -25.3f, -13.82f, -12.98f);
            O(21.9f, 24.5f, -20.5f, -19.3f);
            O(-.35f, .35f, 1.05f, 1.75f);            // the guard chair
            O(-1.55f, 1.55f, -0.25f, 0.75f);          // the office desk
            // the new rooms' furniture (new coordinates)
            raw = true;
            O(-15.35f, -12.25f, -14.25f, -12.15f);    // ticket booth: the ticket counter and its booth
            O(-16.3f, -12.3f, -10.45f, -10.35f); O(-15.4f, -11.4f, -8.85f, -8.75f);   // the queue's rope lines
            foreach (var tz in PARTY_ROOM_Z) foreach (var tx in PARTY_ROOM_X) O(tx - 1.32f, tx + 1.32f, tz - 1.12f, tz + 1.12f);   // party room tables
            O(-28.35f, -27.0f, -23.4f, -20.6f);       // sound booth: the mixing desk
            O(-28.35f, -27.7f, -26.4f, -24.9f); O(-27.6f, -26.4f, -18.9f, -18.3f);   // an amp rack, a speaker stack (a gap behind it)
            foreach (var bz in VIP_Z) { O(10.25f, 11.5f, bz - 1.25f, bz + 1.25f); O(16.0f, 17.25f, bz - 1.25f, bz + 1.25f); }   // VIP booths
            O(15.6f, 16.9f, -32.0f, -30.0f);          // manager's desk
            O(10.25f, 10.95f, -31.42f, -30.58f);      // manager's locker
            O(9.05f, 10.25f, -23.1f, -20.9f);         // freezer: the stock-sorting table
            O(12.45f, 14.05f, -2.3f, -.7f);           // maintenance hatch: the hatch's rim
            O(-25.75f, -24.15f, -14.25f, -13.2f);     // party room: the cake table
            O(16.35f, 17.25f, -35.4f, -34.5f);        // manager's safe
            foreach (var px in RESTF_PARTS) O(px - .03f, px + .03f, -47.75f, -46.15f);   // women's room: stall partitions
            O(-19.2f, -18.35f, -43.75f, -40.75f);     // and the sink counter
            O(-39.05f, -36.75f, .15f, 1.25f);         // the arcade's two new cabinets (south wall)
            // the party pit's tables
            foreach (var tx in PIT_TABLES_X) O(tx - 1.32f, tx + 1.32f, PIT_TABLE_Z - 1.12f, PIT_TABLE_Z + 1.12f);
            raw = false;

            // hiding places: where you stand, where your eyes are inside, what you look at
            void Hd(string kind, string room, float ax, float az, float ex, float ey, float ez, float lx, float ly, float lz)
            {
                var e = Mv(ex, ez); float dx = e.x - ex, dz = e.y - ez;   // (all three move with the room your eyes are in)
                hides.Add(new Hide { kind = kind, room = Id(room), at = VR(ax + dx, az + dz), eye = VR(ex + dx, ey, ez + dz), look = VR(lx + dx, ly, lz + dz) });
            }
            foreach (var x in new[] { -8.6f, 8.6f }) Hd("locker", "corr", x, -16.35f, x, 1.55f, -17.2f, x, 1.45f, -14);
            Hd("curtain", "stage", -6.6f, -30.6f, -6.75f, 1.5f, -31.4f, -2, 1.2f, -24);   // (beside the main stage now)
            foreach (var x in new[] { -16.4f, -9.6f }) Hd("locker", "parts", x, -18.7f, x, 1.55f, -17.9f, x, 1.45f, -22);
            for (int i = 0; i < 3; i++) { float x = -16.85f + i * 1.55f; Hd("stall", "rest", x, -32.8f, x, 1.5f, -34.3f, x, 1.3f, -29); }
            raw = true;   // the women's room's stalls (a mirror of the men's)
            foreach (var x in RESTF_STALLS) Hd("stall", "restF", x, -45.55f, x, 1.5f, -47.05f, x, 1.3f, -41.75f);
            raw = false;
            Hd("pantry", "kitchen", 16.4f, -19.4f, 17.4f, 1.55f, -19.4f, 12, 1.3f, -19.4f);
            Hd("gap between cabinets", "arcade", 16.5f, -30.3f, 17.55f, 1.4f, -30.3f, 12, 1.2f, -30.3f);
            Hd("locker", "gen", -24.8f, -13.4f, -25.65f, 1.55f, -13.4f, -21, 1.4f, -13.4f);
            raw = true;
            Hd("locker", "manager", 11.45f, -31f, 10.6f, 1.55f, -31f, 14, 1.4f, -31f);
            Hd("behind the speaker stack", "sound", -27.95f, -19.6f, -27.95f, 1.45f, -18.0f, -24, 1.2f, -22);
            raw = false;

            // security cameras
            void C(string name, string room, float ex, float ey, float ez, float tx, float ty, float tz) => cams.Add((name, Id(room), VR(ex, ey, ez), VR(tx, ty, tz)));
            raw = true;   // (cameras: new coordinates)
            C("MAIN STAGE", "stage", -2.8f, 3.9f, -39.2f, -10.35f, 1.3f, -45.5f); C("DINING AREA", "dining", -2.9f, 3.7f, -17.9f, -12.35f, .6f, -28);
            C("PARTY PIT", "dining", -17.8f, 3.6f, -27f, -10.35f, .4f, -34f);
            C("ENCORE STAGE", "encore", -27.9f, 3.0f, -26.9f, -22, 1.0f, -31); C("SOUND BOOTH", "sound", -21.4f, 2.7f, -17.9f, -27, .8f, -22);
            C("MAIN HALL WEST", "corr", -31.1f, 2.7f, -14.6f, -12, .8f, -16.6f); C("MAIN HALL EAST", "corr", 16.8f, 2.7f, -14.6f, -2, .8f, -16.6f);
            C("NORTH HALL WEST", "corr2w", -27.9f, 2.7f, -35.9f, -19, .8f, -37.4f); C("NORTH HALL EAST", "corr2e", 16.8f, 2.7f, -35.9f, -1, .8f, -37.4f);
            C("STAGE HALL", "vHall", -19.65f, 2.75f, -35.1f, -19.65f, .8f, -18f); C("KITCHEN HALL", "kHall", -1.05f, 2.75f, -17.9f, -1.05f, .8f, -35f);
            C("WEST HALL", "wHall", -7.9f, 2.75f, -13.9f, -7.9f, .8f, -2); C("EAST HALL", "eHall", 7.9f, 2.75f, -13.9f, 7.9f, .8f, -2);
            C("PARTS & SERVICE", "parts", 7.7f, 2.7f, -39.2f, 12.25f, .6f, -45); // (no cameras in the restrooms)
            C("KITCHEN", "kitchen", .7f, 2.7f, -27.4f, 6, .6f, -33); C("FREEZER", "freezer", .7f, 2.7f, -26.6f, 8, .6f, -20);
            C("MANAGER'S OFFICE", "manager", 10.7f, 2.7f, -26.9f, 15, .6f, -33); C("VIP LOUNGE", "vip", 16.8f, 2.9f, -26.1f, 12, .6f, -19);
            C("RECORD ARCADE", "arcade", -41.1f, 2.9f, .8f, -34, .8f, -10); C("PARTY ROOM", "party", -21.4f, 2.9f, .8f, -26, .6f, -9);
            C("TICKET BOOTH", "booth", -9.7f, 3.3f, .8f, -14.5f, .8f, -10); C("GENERATOR ROOM", "gen", 9.7f, 2.9f, -5.7f, 13.25f, .6f, -12.5f);
            C("MAINT. HATCH", "hatch", 16.8f, 2.7f, .8f, 12, .4f, -3); C("BACK ALLEY", "alley", 24.8f, 4.0f, .8f, 21, .6f, -12);
            C("SERVICE NOOK", "nook", 9.0f, 2.7f, 1.5f, 3.2f, .8f, 3.8f);
            raw = false;
            // number them like reading the map: the top row first, west to east (by each camera's room)
            cams.Sort((camA, camB) =>
            {
                var ca = rooms[camA.room].center; var cb = rooms[camB.room].center;
                int rowA = Mathf.RoundToInt(ca.z / 14f), rowB = Mathf.RoundToInt(cb.z / 14f);
                return rowA != rowB ? rowB.CompareTo(rowA) : ca.x != cb.x ? ca.x.CompareTo(cb.x) : camA.eye.x.CompareTo(camB.eye.x);
            });

            // where each animatronic starts (web: frHomes)
            void Hm(string id, float x, float z, float ry) => homes[id] = (V(x, z), Yaw(ry));
            Hm("mopsy", 0, -33.1f, 0); Hm("thump", -2.4f, -32.8f, .15f); Hm("crank", 2.4f, -32.8f, -.15f); Hm("drip", 6.95f, -28.5f, -Mathf.PI / 2);
            Hm("rattle", 12.6f, -23.1f, Mathf.PI); Hm("honk", 12.6f, -31, .7f); Hm("hum", -16.3f, -25.1f, .8f);
            ApplyMapHomes();   // moved in the map editor (NMMapEdits.cs)

            // planned change 3: generator junkers. They gather in the restrooms, cross Parts & Service and the
            // corridor (all on camera), and settle in front of the generator.
            // (now: from the restrooms, down the kitchen hall and the main hall, into the generator room)
            junkerSpawn = VR(-25.85f, -42.5f); junkerVia = VR(-1.05f, -24f); generatorFront = V(-22, -16.4f); generatorPos = V(-22, 1.2f, -18.4f);
            alcoveLurk = V(0, 3.4f);

            chairPos = V(0, 1.38f);
            ParseJobSpots();
            ApplyMapSpots();     // the map editor's task spots (NMMapEdits.cs)
            ParseFaultSpots();   // NMFaults.cs
            ApplyFaultSpots();   // moved in the map editor (NMMapEdits.cs)
            ParseVents();        // the duct network (NMVents.cs)
            PlaceDecor();   // after the spots, so decor keeps clear of them
            // patrol points: each room's centre and four inset corners, where an animatronic fits
            foreach (var r in rooms)
            {
                r.pts.Clear();
                if (r.noBot) continue;
                float ix = Mathf.Min(1.4f, (r.x1 - r.x0) / 4), iz = Mathf.Min(1.4f, (r.z1 - r.z0) / 4);
                var c = new List<Vector3> { r.center };
                foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                        c.Add(new Vector3(r.center.x + sx * ((r.x1 - r.x0) / 2 - ix), 0, r.center.z + sz * ((r.z1 - r.z0) / 2 - iz)));
                foreach (var p in c) if (Free(p.x, p.z, .5f, true)) r.pts.Add(p);
                if (r.pts.Count == 0) r.pts.Add(r.center);
            }
            ApplyMapPatrol();   // the map editor's patrol points (NMMapEdits.cs)
        }

        // ---- moving about (the web version's rules) ----
        bool DoorOpen(Door d) => d.office == 'L' ? !doorL : d.office == 'R' ? !doorR : d.office == 'W' ? false : true;


        // inside a room (shrunk by the body radius) or inside an open doorway
        public bool In(float x, float z, float r, bool bot)
        {
            foreach (var R in rooms) { if (bot && R.noBot) continue; if (x > R.x0 + r && x < R.x1 - r && z > R.z0 + r && z < R.z1 - r) return true; }
            foreach (var d in doors)
            {
                if (!DoorOpen(d) || (bot && d.office != '\0')) continue;
                float h = d.w / 2 - r; if (h <= 0) continue;
                if (d.ax == 'x') { if (Mathf.Abs(x - d.c) < r + .25f && Mathf.Abs(z - d.m) < h) return true; }
                else if (Mathf.Abs(z - d.c) < r + .25f && Mathf.Abs(x - d.m) < h) return true;
            }
            return false;
        }

        public bool Free(float x, float z, float r, bool bot)
        {
            if (!In(x, z, r, bot)) return false;
            foreach (var o in obs) if (x > o.x0 - r && x < o.x1 + r && z > o.z0 - r && z < o.z1 + r) return false;
            return true;
        }

        public bool LineOfSight(Vector3 a, Vector3 b)
        {
            float dx = b.x - a.x, dz = b.z - a.z; int n = Mathf.CeilToInt(Mathf.Sqrt(dx * dx + dz * dz) / .25f);
            for (int i = 1; i < n; i++) { float t = i / (float)n; if (!In(a.x + dx * t, a.z + dz * t, 0, false)) return false; }
            return true;
        }

        public int RoomAt(Vector3 p)
        {
            for (int i = 0; i < rooms.Count; i++) if (rooms[i].Has(p)) return i;
            int best = -1; float bd = 9f;
            for (int i = 0; i < rooms.Count; i++)
            {
                var R = rooms[i];
                float dx = Mathf.Max(R.x0 - p.x, 0, p.x - R.x1), dz = Mathf.Max(R.z0 - p.z, 0, p.z - R.z1), d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }
        public bool InOffice(Vector3 p) => RoomAt(p) == officeRoom;

        public Vector3 RandomPointIn(Room R) => R.pts.Count == 0 ? R.center : R.pts[Random.Range(0, R.pts.Count)] + new Vector3(Random.Range(-.3f, .3f), 0, Random.Range(-.3f, .3f));

        // raised floors: the show stage and the pirate platform
        public float FloorY(Vector3 p)
        {
            if (p.x > SX(-16.35f) && p.x < SX(-4.35f) && p.z > -SZ(-43.75f)) return .6f;                          // the main stage
            if (p.x > SX(-23.05f) && p.x < SX(-20.95f) && p.z > -SZ(-29.7f) && p.z < -SZ(-32.3f)) return .5f;     // the encore platform
            return 0;
        }

        public Vector3 SpawnPoint(int k) => k < 2 ? V(k == 0 ? 1.9f : -1.9f, 1.45f) + Vector3.up * 0.05f : V(k == 2 ? 1.0f : -1.0f, 2.1f) + Vector3.up * 0.05f;
        // the Day Shift starts at the main entrance (just inside the glass doors, round the doormat)
        public Vector3 EntrancePoint(int k) => VR(k % 2 == 0 ? -14.4f : -13.2f, k < 2 ? -0.9f : -1.7f) + Vector3.up * 0.05f;
        public Vector3 WakePoint() => V(-11.4f, -20.6f);
        public Vector3 OfficeDoorPos(bool left) => left ? officeDoorL.Pt : officeDoorR.Pt;
        public Vector3 WindowPos => officeWindow.Pt;

        public int CamCount => cams.Count;
        public string CamName(int i) => cams[Mathf.Clamp(i, 0, cams.Count - 1)].name;
        public int CamRoom(int i) => cams[Mathf.Clamp(i, 0, cams.Count - 1)].room;

        // ---- where the jobs are (the web version's spots) ----
        public class Spot { public Vector3 s, d; public Quaternion rot = Quaternion.identity; }   // s = where you stand, d = where the thing is shown
        readonly List<Vector3> spills = new List<Vector3>(), bags = new List<Vector3>();
        readonly List<Spot> grime = new List<Spot>(), tables = new List<Spot>(), parts = new List<Spot>(), arcadeSpots = new List<Spot>();
        Vector3 binAt, sinkAt, benchAt, prepAt, ovenAt, sortAt, sortStand;
        Spot dough, sauce, cheese;
        // sorting stations: [0] the recycling by the dumpster, [1] the freezer's stock table. The sound booth's mixing
        // desk (its wiring task). The shop computer on the ticket counter (you stand at shopAt).
        readonly List<Vector3> sortAts = new List<Vector3>(), sortStands = new List<Vector3>();
        Spot soundDesk = new Spot();
        [System.NonSerialized] public Vector3 shopAt, shopScreen;
        [System.NonSerialized] public Vector3 clockAt, clockBox;   // the time clock on the booth's east wall: clock in to start the night

        void ParseJobSpots()
        {
            spills.Clear(); bags.Clear(); grime.Clear(); tables.Clear(); parts.Clear(); arcadeSpots.Clear();
            // the arcade cabinets along the east wall (you stand in front of the screen)
            // (the cabinets keep their size, so the spots are measured from the cabinet, not stretched)
            foreach (var z in new[] { -27.6f, -29.0f, -31.6f, -33.0f }) arcadeSpots.Add(new Spot { s = V(17.5f, z) + new Vector3(-1.0f, 0, 0), d = V(17.5f, 1.25f, z) + new Vector3(-0.4f, 0, 0) });

            float[] SP = { -11, -16, 10, -15.8f, -1, -20.2f, 2.2f, -28.4f, -4.8f, -28.8f, 10.6f, -19.6f, 15.2f, -23.8f, -11.2f, -28.2f, -14.6f, -30.6f, 11, -28.6f, -11, -20.4f, -7.9f, -8, 7.9f, -9.2f, -20.8f, -14.2f, 21, -14.8f, 0, -15.9f };
            for (int i = 0; i < SP.Length; i += 2) spills.Add(V(SP[i], SP[i + 1]));
            float[] BG = { -11.5f, -25.2f, 16.8f, -26.9f, -9, -34.2f, .5f, -14.8f, -20.2f, -20.4f, 9, -33.6f, -17.3f, -26.6f, 7.2f, -17.9f };
            for (int i = 0; i < BG.Length; i += 2) bags.Add(V(BG[i], BG[i + 1]));
            binAt = V(23.2f, -18.9f); sortAt = V(20.5f, -20.6f); sortStand = V(20.5f, -19.3f);   // sorting: against the alley's end wall, left of the dumpster
            sinkAt = V(15, -24.7f); benchAt = V(-13, -21.15f); prepAt = V(13, -20.8f); ovenAt = V(10.6f, -24.7f);
            Spot Sp(float sx, float sz, float dx, float dy, float dz) => new Spot { s = V(sx, sz), d = V(dx, dy, dz) };
            tables.Add(Sp(-4.5f, -19.5f, -4.5f, .8f, -20.7f)); tables.Add(Sp(4.5f, -19.5f, 4.5f, .8f, -20.7f));
            tables.Add(Sp(-4.5f, -24f, -4.5f, .8f, -25.2f)); tables.Add(Sp(4.5f, -24f, 4.5f, .8f, -25.2f));
            tables.Add(Sp(-1.5f, -27.1f, -1.5f, .8f, -28.3f));
            foreach (var bz in BOOTHS_Z) tables.Add(Sp(BOOTH_X + 1.25f, bz, BOOTH_X + .2f, .78f, bz));
            // spare parts: all in Parts & Service (the shelves along the west wall, the crate, the floor by the shelves)
            parts.Add(Sp(-16.6f, -20, -17.5f, 1.4f, -20)); parts.Add(Sp(-16.6f, -23.6f, -17.5f, .68f, -23.6f));
            parts.Add(Sp(-16.6f, -21.2f, -17.5f, .66f, -21.2f)); parts.Add(Sp(-16.6f, -22.9f, -17.5f, 1.4f, -22.9f));
            parts.Add(Sp(-9.2f, -24.2f, -9.2f, 1.03f, -25.15f)); parts.Add(Sp(-15, -24.6f, -15, .02f, -25.3f));
            dough = Sp(9.2f, -24.7f, 9.2f, 1.1f, -25.4f); sauce = Sp(12.3f, -24.7f, 12.3f, 1.18f, -25.4f); cheese = Sp(16.6f, -24.25f, 16.6f, 1.05f, -24.7f);
            // grime: the decal (p), the way its wall faces (r, radians; none = on the floor); you stand .85 m out from it
            void Gr(float px, float py, float pz, float? r)
            {
                var g = new Spot { d = V(px, py, pz) };
                if (r == null) { g.s = V(px, pz + .9f); g.rot = Quaternion.identity; }
                else
                {
                    float nx = Mathf.Sin(r.Value), nz = Mathf.Cos(r.Value);
                    g.s = V(px + nx * .85f, pz + nz * .85f);
                    g.rot = Quaternion.FromToRotation(Vector3.up, new Vector3(nx, 0, -nz));
                }
                grime.Add(g);
            }
            const float PI = Mathf.PI;
            Gr(-3, .62f, -32.6f, null); Gr(3.5f, .62f, -33.3f, null); Gr(-17.93f, 1.1f, -27.6f, PI / 2); Gr(-10.2f, 1.1f, -26.07f, PI); Gr(-7.93f, 1.1f, -27.2f, PI / 2);
            Gr(7.93f, 1.1f, -25.6f, -PI / 2); Gr(6, 1.1f, -17.43f, 0); Gr(-12, 1.1f, -14.32f, PI); Gr(-8.07f, 1.1f, -21, -PI / 2); Gr(-24, 1.1f, -20.93f, 0);

            // ---- the new rooms' spots (new coordinates) ----
            raw = true;
            // party room: sticky cake and juice on the near (south) half of each table
            foreach (var tz in PARTY_ROOM_Z) foreach (var tx in PARTY_ROOM_X)
            {
                const float side = 1;   // (the near half: the plates and hats are on the far half)
                grime.Add(new Spot { d = VR(tx, .8f, tz + side * .25f), s = VR(tx, tz + side * 1.45f) });
            }
            // the party pit: spilt drinks round the tables, and its two tables to bus
            spills.Add(VR(-10.35f, -33.9f)); spills.Add(VR(-13.65f, -31.8f)); spills.Add(VR(-7.05f, -34.8f));
            foreach (var tx in PIT_TABLES_X) tables.Add(Sp(tx, PIT_TABLE_Z + 1.5f, tx, .8f, PIT_TABLE_Z + .3f));
            // VIP lounge booths (both walls): another place to bus
            foreach (var bz in VIP_Z) { tables.Add(Sp(11.95f, bz, 10.95f, .78f, bz)); tables.Add(Sp(15.55f, bz, 16.55f, .78f, bz)); }
            // two more cabinets on the arcade's south wall (facing north)
            foreach (var x in new[] { -38.6f, -37.2f }) arcadeSpots.Add(new Spot { s = VR(x, .6f) + new Vector3(0, 0, 1.0f), d = VR(x, 1.25f, .6f) + new Vector3(0, 0, 0.4f) });
            // sorting: the alley's recycling station and the freezer's stock table
            sortAts.Clear(); sortStands.Clear();
            raw = false; sortAts.Add(sortAt); sortStands.Add(sortStand); raw = true;
            sortAts.Add(VR(9.65f, -22f)); sortStands.Add(VR(8.35f, -22f));
            // the sound booth's mixing desk (west wall); the shop computer on the ticket counter
            soundDesk = Sp(-26.35f, -22f, -27.6f, 1.0f, -22f);
            shopAt = VR(-13.8f, -11.35f); shopScreen = VR(-13.8f, 1.35f, -12.5f);
            clockAt = VR(-10.4f, -7.5f); clockBox = new Vector3(SX(-9.25f) - 0.19f, 1.35f, -SZ(-7.5f));   // just off the wall
            raw = false;
        }

        public void CamPose(int i, out Vector3 from, out Quaternion rot)
        {
            var c = cams[Mathf.Clamp(i, 0, cams.Count - 1)];
            from = c.eye; rot = Quaternion.LookRotation(c.target - c.eye);
        }
    }
}
