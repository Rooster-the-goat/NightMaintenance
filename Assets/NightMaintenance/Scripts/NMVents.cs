using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // The vents: a duct network in the ceilings. Grates in the big rooms feed a trunk duct over the main hall, and one
    // duct runs from there, through the void between the west and east halls, to the vent high on the office's front wall.
    //  - Two small animatronics live in the ducts (neutral ids "slink" and "skitter": name them and give them models in
    //    Cast and Props). They crawl junction to junction, now and then towards the office. You hear them in the ceiling.
    //  - At the office vent they wait a moment, then come through unless the VENT DOOR is shut (V in the guard chair,
    //    uses power like the doors) or the vent is SEALED (hold E under it in the office: 75 seconds, no power).
    //  - The seated guard has the VENT RADAR (bottom right): the duct map, and a hazard blip for each crawler that
    //    refreshes (and beeps) with each sweep.
    public partial class NMGame
    {
        public class VentDef { public string id, fallbackName; public Color col; public int home; public float speed; }
        public static readonly VentDef[] VENT_DEFS =
        {
            new VentDef { id = "slink",   fallbackName = "Slink",   col = new Color(0.55f, 0.35f, 0.7f), home = 11, speed = 0.75f },   // starts at the main stage's grate
            new VentDef { id = "skitter", fallbackName = "Skitter", col = new Color(0.85f, 0.45f, 0.15f), home = 12, speed = 1.05f },  // the parts room's grate
        };
        // per night: AI level (0 = not out) and from which hour (x the night's hour length)
        static readonly int[,] VENT_AI = { { 0, 0 }, { 0, 0 }, { 0, 0 }, { 4, 0 }, { 6, 0 }, { 9, 6 }, { 13, 12 } };
        static readonly float[,] VENT_WAKE = { { 0, 0 }, { 0, 0 }, { 0, 0 }, { 2, 0 }, { 1.5f, 0 }, { 1, 2 }, { 1, 1 } };

        public class VentNode { public Vector3 p, facing; public string name; public bool grate; public readonly List<int> links = new List<int>(); }
        public const float OFFICE_VENT_Y = 2.62f;   // above the calendar
        readonly Dictionary<int, int> ventHides = new Dictionary<int, int>();   // hide index -> vent node
        [System.NonSerialized] public readonly List<VentNode> vents = new List<VentNode>();
        public const int VENT_OFFICE = 0;

        public class Crawler
        {
            public VentDef def; public int ai; public float wake; public bool woke;
            public int node, next = -1, prev = -1; public float u, t, atk;
            public byte st;   // 0 waiting at a node, 1 crawling, 2 at the office vent, 3 heading home
            public Vector3 pos, shown;
            public Transform tf; public Renderer[] eyes; public AudioSource tell;
        }
        [System.NonSerialized] public readonly List<Crawler> crawlers = new List<Crawler>();
        [System.NonSerialized] public bool ventDoor; [System.NonSerialized] public float ventSealT;
        public const float VENT_SEAL_TIME = 75f;

        // ---- the network (level coordinates; the office vent is the one already on its front wall) ----
        void ParseVents()
        {
            vents.Clear();
            int N(Vector3 p, string name, bool grate = false) { vents.Add(new VentNode { p = p, name = name, grate = grate }); return vents.Count - 1; }
            var ov = faultSpots[F_FAN].d; ov.y = OFFICE_VENT_Y;
            N(ov, "OFFICE", true);                                   // 0
            N(VR(2.0f, 2.6f, -8f), "office duct");                   // 1  (through the void between the halls)
            N(VR(2.0f, 2.7f, -15.9f), "main hall");                  // 2
            N(VR(-13.8f, 2.7f, -15.9f), "main hall west");           // 3
            N(VR(-27f, 2.7f, -15.9f), "main hall far west");         // 4
            N(VR(12f, 2.7f, -15.9f), "main hall east");              // 5
            N(VR(-1.05f, 2.7f, -26f), "kitchen hall");               // 6
            N(VR(-10f, 2.7f, -37f), "north hall");                   // 7
            N(VR(12f, 2.7f, -37f), "north hall east");               // 8
            // the rooms' vents: low on a wall (the ducts drop down inside the walls). Guards can crawl in to hide.
            N(VR(7.5f, 0.35f, -35.45f), "KITCHEN", true);            // 9   north wall
            N(VR(-18.3f, 0.35f, -30f), "DINING", true);              // 10  west wall
            N(VR(-2.4f, 0.35f, -44f), "STAGE", true);                // 11  east wall (beside the stage, not behind it)
            N(VR(14f, 0.35f, -47.2f), "PARTS", true);                // 12  north wall
            N(VR(-27f, 0.35f, 1.2f), "PARTY", true);                 // 13  south wall
            N(VR(-41.5f, 0.35f, -5f), "ARCADE", true);               // 14  west wall
            N(VR(15f, 0.35f, -5.3f), "GENERATOR", true);             // 15  south wall
            void E(int a, int b) { vents[a].links.Add(b); vents[b].links.Add(a); }
            // each room vent is also a hiding place: crawl in and watch the room through the grate (a crawler passing through finds you)
            ventHides.Clear();
            for (int i = 1; i < vents.Count; i++)
            {
                if (!vents[i].grate) continue;
                var vp = vents[i].p; int room = RoomAt(new Vector3(vp.x, 0, vp.z));
                var c = room >= 0 ? rooms[room].center : vp; var f = c - vp; f.y = 0; f = f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward;
                vents[i].facing = f;
                var h = new Hide { kind = "vent", room = room, at = new Vector3(vp.x, 0, vp.z) + f * 0.75f, eye = vp - f * 0.2f + Vector3.up * 0.05f, look = vp + f * 4f + Vector3.up * 0.4f };
                hides.Add(h); ventHides[hides.Count - 1] = i;
            }
            E(0, 1); E(1, 2); E(2, 3); E(3, 4); E(2, 5); E(2, 6); E(6, 9); E(6, 10); E(10, 7); E(7, 11); E(7, 8); E(8, 12); E(4, 13); E(4, 14); E(5, 15);
        }

        // the next node on the shortest way from a to b (skipping the office vent while it's sealed)
        int VentHop(int a, int b)
        {
            if (a == b) return a;
            var prevOf = new int[vents.Count]; for (int i = 0; i < prevOf.Length; i++) prevOf[i] = -2;
            var q = new Queue<int>(); q.Enqueue(a); prevOf[a] = -1;
            while (q.Count > 0)
            {
                int n = q.Dequeue(); if (n == b) break;
                foreach (var m in vents[n].links)
                {
                    if (prevOf[m] != -2) continue;
                    if (m == VENT_OFFICE && ventSealT > 0) continue;
                    prevOf[m] = n; q.Enqueue(m);
                }
            }
            if (prevOf[b] == -2) return -1;
            int c = b; while (prevOf[c] != a) c = prevOf[c];
            return c;
        }

        string VentName(VentDef d)
        {
            var c = cast != null ? cast.Get(d.id) : null;
            return c != null && !string.IsNullOrWhiteSpace(c.displayName) ? c.displayName : d.fallbackName;
        }

        // ---- host ----
        void VentsNightStart()
        {
            if (vents.Count == 0) ParseVents();
            ventDoor = false; ventSealT = 0;
            if (crawlers.Count == 0) foreach (var d in VENT_DEFS) crawlers.Add(new Crawler { def = d });
            int n = Mathf.Clamp(night, 0, 6);
            for (int i = 0; i < crawlers.Count; i++)
            {
                var c = crawlers[i];
                c.ai = VENT_AI[n, i]; c.wake = Mathf.Max(30f, VENT_WAKE[n, i] * NIGHTS[Mathf.Max(1, n)].hour);
                c.woke = false; c.node = c.def.home; c.next = -1; c.prev = -1; c.u = 0; c.st = 0; c.t = 0;
                c.pos = c.shown = vents[c.node].p;
            }
        }

        void VentsUpdate(float dt)
        {
            if (vents.Count == 0) return;
            ventSealT = Mathf.Max(0, ventSealT - dt);
            float mul = Coop ? 1.2f : 1f;
            foreach (var c in crawlers)
            {
                if (c.ai <= 0 || result != 0) continue;
                if (clock < c.wake) continue;
                if (!c.woke) { c.woke = true; c.st = 0; c.t = Random.Range(1f, 5f); }
                if ((c.st == 0 || c.st == 2) || c.u < 0.05f) VentFindsHider(c, c.node);
                switch (c.st)
                {
                    case 0:   // resting at a junction (or its home grate), then picks a way
                        c.t -= dt;
                        if (c.t > 0) break;
                        {
                            int to;
                            var links = vents[c.node].links;
                            if (Random.value < 0.35f + c.ai * 0.04f) to = VentHop(c.node, VENT_OFFICE);
                            else { to = links[Random.Range(0, links.Count)]; if (to == c.prev && links.Count > 1) to = links[Random.Range(0, links.Count)]; }
                            if (to < 0 || (to == VENT_OFFICE && ventSealT > 0)) { c.t = Random.Range(2f, 4f); break; }
                            c.prev = c.node; c.next = to; c.u = 0; c.st = 1;
                        }
                        break;
                    case 1:
                    case 3:   // crawling along a duct
                        {
                            if (c.next == VENT_OFFICE && ventSealT > 0) { int back = c.node; c.node = c.next; c.next = back; c.u = 1 - c.u; c.st = 3; }   // it hit the seal: turn round
                            var a = vents[c.node].p; var b = vents[c.next].p;
                            float len = Mathf.Max(0.1f, (b - a).magnitude);
                            c.u += dt * c.def.speed * mul * (1 + c.ai * 0.02f) / len;
                            c.pos = Vector3.Lerp(a, b, Mathf.Clamp01(c.u));
                            if (c.u < 1) break;
                            c.prev = c.node; c.node = c.next; c.next = -1; c.u = 0; c.pos = vents[c.node].p;
                            if (c.node == VENT_OFFICE) { c.st = 2; c.atk = NIGHTS[Mathf.Max(1, night)].atk + Random.Range(0f, 2f); break; }
                            if (c.st == 3)
                            {
                                if (c.node == c.def.home) { c.st = 0; c.t = Random.Range(10f, 18f) - c.ai * 0.4f; break; }
                                int h = VentHop(c.node, c.def.home); if (h < 0) { c.st = 0; c.t = 3f; break; }
                                c.next = h;   // keep heading home
                                break;
                            }
                            c.st = 0; c.t = Random.Range(1.5f, 5f) - c.ai * 0.15f;
                            break;
                        }
                    case 2:   // at the office vent
                        c.atk -= dt;
                        if (ventSealT > 0) { VentRetreat(c); break; }
                        if (c.atk > 0) break;
                        if (ventDoor)
                        {
                            Announce(VentName(c.def) + " is scratching at the vent door!");
                            VentRetreat(c);
                            break;
                        }
                        bool any = false;
                        for (int i = 0; i < MAXP; i++) if (players[i].active && players[i].ko <= 0 && PlayerInOffice(i)) { VentKnockOut(i, VentName(c.def)); any = true; }
                        if (!any) Announce(VentName(c.def) + " crawled out of the office vent... and back in.");
                        VentRetreat(c);
                        break;
                }
            }
        }

        // a guard hiding in this vent: caught
        void VentFindsHider(Crawler c, int node)
        {
            if (node < 0 || !vents[node].grate) return;
            foreach (var kv in ventHides)
            {
                if (kv.Value != node) continue;
                var at = hides[kv.Key].at;
                for (int i = 0; i < MAXP; i++)
                {
                    var p = players[i];
                    if (!p.active || !p.hidden || p.ko > 0) continue;
                    if ((p.pos - at).magnitude < 0.4f) VentKnockOut(i, VentName(c.def));
                }
            }
        }

        void VentRetreat(Crawler c)
        {
            int h = VentHop(c.node, c.def.home);
            if (h < 0) { c.st = 0; c.t = 6f; return; }
            c.prev = c.node; c.next = h; c.u = 0; c.st = 3;
        }

        void VentKnockOut(int i, string who)
        {
            var p = players[i];
            if (p.ko > 0 || devNoBots) return;
            p.ko = KO_TIME; p.work = -1; p.camsOpen = false;
            if (seatedBy == i) seatedBy = -1;
            JobsOnKO(i);
            Announce((p.name.Length > 0 ? p.name : "A guard") + (p.hidden ? " was found hiding in a vent by " : " was grabbed through the vent by ") + who + "!");
        }

        // dev: one crawler straight to the duct outside the office
        void DevVentCrawler()
        {
            if (!isHost || phase != Phase.Night) return;
            if (vents.Count == 0) ParseVents();
            if (crawlers.Count == 0) VentsNightStart();
            var c = crawlers[0];
            if (c.ai <= 0) c.ai = 5;
            c.wake = 0; c.woke = true; c.prev = 2; c.node = 1; c.next = VENT_OFFICE; c.u = 0; c.st = 1;
            Announce("DEV: " + VentName(c.def) + " is in the office duct");
        }

        // ---- host: the guards' vent actions ----
        void HostVentActions(int i)
        {
            var p = players[i];
            if (p.cVentDoor != p.aVentDoor) { p.aVentDoor = p.cVentDoor; if (seatedBy == i && (ventDoor || power > 0)) { ventDoor = !ventDoor; } }
            if (p.cSeal != p.aSeal) { p.aSeal = p.cSeal; if (p.ko <= 0 && InOffice(p.pos)) { ventSealT = VENT_SEAL_TIME; Announce("The office vent is sealed for " + Mathf.RoundToInt(VENT_SEAL_TIME) + " seconds"); } }
        }

        void WriteVents(System.IO.BinaryWriter w)
        {
            w.Write(ventDoor); w.Write(ventSealT);
            w.Write((byte)crawlers.Count);
            foreach (var c in crawlers) { w.Write(c.ai > 0 && c.woke); w.Write(c.pos.x); w.Write(c.pos.y); w.Write(c.pos.z); w.Write(c.st); }
        }
        void ReadVents(System.IO.BinaryReader r)
        {
            ventDoor = r.ReadBoolean(); ventSealT = r.ReadSingle();
            int n = r.ReadByte();
            if (crawlers.Count == 0) foreach (var d in VENT_DEFS) crawlers.Add(new Crawler { def = d });
            for (int i = 0; i < n; i++)
            {
                bool on = r.ReadBoolean(); var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); byte st = r.ReadByte();
                if (i >= crawlers.Count) continue;
                var c = crawlers[i]; c.woke = on; c.ai = on ? 1 : 0; c.pos = p; c.st = st;
            }
        }

        // ---------------- this guard ----------------
        float sealHold;
        bool VentInteract(PlayerState p)
        {
            if (vents.Count == 0 || phase != Phase.Night) return false;
            var v = vents[VENT_OFFICE].p; var d = v - p.pos; d.y = 0;
            if (d.magnitude > 1.3f || !InOffice(p.pos)) { sealHold = 0; return false; }
            if (ventSealT > 0) { prompt = "The vent is sealed · " + Mathf.CeilToInt(ventSealT) + "s"; return true; }
            if (Held(Key.E))
            {
                sealHold += Time.deltaTime;
                prompt = "Sealing the vent... " + Mathf.RoundToInt(Mathf.Clamp01(sealHold / 3f) * 100) + "%";
                if (sealHold >= 3f) { sealHold = 0; p.cSeal++; ventSealT = VENT_SEAL_TIME; }
            }
            else { sealHold = 0; prompt = "Hold E · seal the office vent (75s)"; }
            return true;
        }

        // ---------------- what you see and hear ----------------
        Transform ventDoorTf, ventSealTf; bool ventGratesBuilt;
        void VentGrates()
        {
            ventGratesBuilt = true;
            var root = new GameObject("Vents (runtime)").transform; root.SetParent(transform, false);
            var frame = new Color(0.55f, 0.57f, 0.6f); var slat = new Color(0.18f, 0.18f, 0.2f); var dark = new Color(0.02f, 0.02f, 0.025f);
            void Bx(Transform par, Vector3 lp, Vector3 s, Color col) { var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.transform.SetParent(par, false); g.transform.localPosition = lp; g.transform.localScale = s; g.GetComponent<Renderer>().sharedMaterial = Mat(col); }
            for (int i = 1; i < vents.Count; i++)
            {
                var n = vents[i]; if (!n.grate) continue;
                var t = new GameObject("Vent: " + n.name).transform; t.SetParent(root, false);
                t.SetPositionAndRotation(n.p, Quaternion.LookRotation(n.facing));
                Bx(t, new Vector3(0, 0, -0.02f), new Vector3(0.74f, 0.52f, 0.02f), dark);          // the dark duct behind
                Bx(t, new Vector3(0, 0.24f, 0), new Vector3(0.78f, 0.04f, 0.04f), frame);          // the frame
                Bx(t, new Vector3(0, -0.24f, 0), new Vector3(0.78f, 0.04f, 0.04f), frame);
                Bx(t, new Vector3(-0.37f, 0, 0), new Vector3(0.04f, 0.52f, 0.04f), frame);
                Bx(t, new Vector3(0.37f, 0, 0), new Vector3(0.04f, 0.52f, 0.04f), frame);
                for (int k = 0; k < 5; k++) Bx(t, new Vector3(0, -0.16f + k * 0.08f, 0.005f), new Vector3(0.7f, 0.02f, 0.012f), slat);   // slats you can see through
            }
            // scenes built before the office vent moved up: lift it clear of the calendar
            Transform grp = null;
            foreach (var tr in levelRoot.GetComponentsInChildren<Transform>(true)) if (tr.name == "Fault panels") { grp = tr; break; }
            var ov = vents[VENT_OFFICE].p;
            if (grp != null) foreach (Transform ch in grp)
                {
                    var d = ch.position - new Vector3(ov.x, 2.25f, ov.z); d.y *= 2f;
                    if (Mathf.Abs(ch.position.y - 2.25f) < 0.2f && new Vector2(d.x, d.z).magnitude < 0.5f) ch.position += Vector3.up * (OFFICE_VENT_Y - 2.25f);
                }
        }

        void VentVisuals(float dt)
        {
            if (levelRoot == null) return;
            if (vents.Count == 0) ParseVents();
            if (!ventGratesBuilt) VentGrates();
            if (crawlers.Count == 0) foreach (var d in VENT_DEFS) crawlers.Add(new Crawler { def = d });
            var ov = vents[VENT_OFFICE].p;
            var into = (V(0, 0) - ov); into.y = 0; var rot = Quaternion.LookRotation(into.sqrMagnitude > 0.01f ? into.normalized : Vector3.forward);
            if (ventDoorTf == null)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.name = "Vent door";
                g.transform.SetParent(transform, false); g.transform.localScale = new Vector3(0.78f, 0.52f, 0.04f);
                g.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.3f, 0.31f, 0.34f));
                var st = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(st.GetComponent<Collider>()); st.transform.SetParent(g.transform, false);
                st.transform.localPosition = new Vector3(0, -0.4f, -0.6f); st.transform.localScale = new Vector3(1.02f, 0.12f, 0.5f);
                st.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.9f, 0.75f, 0.1f));
                ventDoorTf = g.transform;
                ventSealTf = new GameObject("Vent seal").transform; ventSealTf.SetParent(transform, false);
                for (int k = 0; k < 3; k++)
                {
                    var b = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(b.GetComponent<Collider>()); b.transform.SetParent(ventSealTf, false);
                    b.transform.localPosition = new Vector3(0, -0.14f + k * 0.14f, 0); b.transform.localRotation = Quaternion.Euler(0, 0, k == 1 ? -8f : 6f);
                    b.transform.localScale = new Vector3(0.85f, 0.1f, 0.03f);
                    b.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.75f, 0.75f, 0.7f));   // duct tape and boards
                }
            }
            var target = ov + rot * Vector3.forward * 0.06f + Vector3.up * (ventDoor ? 0f : 0.55f);
            ventDoorTf.rotation = rot;
            ventDoorTf.position = Vector3.Lerp(ventDoorTf.position == Vector3.zero ? target : ventDoorTf.position, target, Mathf.Min(1, dt * 10));
            ventSealTf.gameObject.SetActive(ventSealT > 0);
            ventSealTf.SetPositionAndRotation(ov + rot * Vector3.forward * 0.09f, rot);
            if (ventDoor != lastVentDoor) { lastVentDoor = ventDoor; if (cast != null) OneShotAt(ov, cast.ventDoor, 0.8f); }
            // the crawlers: heard in the ceiling, eyes behind the office grate when one is there
            foreach (var c in crawlers)
            {
                if (c.tf == null) BuildCrawler(c);
                c.shown = (c.shown - c.pos).magnitude > 4f ? c.pos : Vector3.Lerp(c.shown, c.pos, Mathf.Min(1, dt * 6));
                bool on = c.woke && c.ai > 0 && phase == Phase.Night;
                bool atVent = on && c.st == 2;
                c.tf.position = atVent ? ov - rot * Vector3.forward * 0.12f : c.shown;
                c.tf.rotation = atVent ? rot : Quaternion.identity;
                foreach (var e in c.eyes) if (e != null) e.enabled = atVent && !ventDoor;
                if (c.tell != null)
                {
                    if (on && !c.tell.isPlaying && c.tell.clip != null) c.tell.Play();
                    if (!on && c.tell.isPlaying) c.tell.Stop();
                    c.tell.volume = c.st == 1 || c.st == 3 ? 0.7f : 0.3f;
                }
            }
        }
        bool lastVentDoor;

        void BuildCrawler(Crawler c)
        {
            c.tf = new GameObject("Vent crawler " + c.def.id).transform; c.tf.SetParent(transform, false);
            var eyes = new List<Renderer>();
            foreach (var x in new[] { -0.07f, 0.07f })
            {
                var e = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(e.GetComponent<Collider>());
                e.transform.SetParent(c.tf, false); e.transform.localPosition = new Vector3(x, 0, 0); e.transform.localScale = Vector3.one * 0.05f;
                var r = e.GetComponent<Renderer>(); r.sharedMaterial = Mat(Color.Lerp(c.def.col, Color.white, 0.5f), true); r.enabled = false;
                eyes.Add(r);
            }
            c.eyes = eyes.ToArray();
            var ch = cast != null ? cast.Get(c.def.id) : null;
            c.tell = c.tf.gameObject.AddComponent<AudioSource>();
            c.tell.clip = ch != null ? ch.tell : null; c.tell.loop = true; c.tell.spatialBlend = 1f; c.tell.rolloffMode = AudioRolloffMode.Linear;
            c.tell.minDistance = 1.5f; c.tell.maxDistance = 12f; c.tell.playOnAwake = false;
        }

        // ---------------- the vent radar (the seated guard) ----------------
        float radarT; readonly Vector3[] blips = new Vector3[4]; readonly bool[] blipOn = new bool[4];
        void DrawVentRadar(float w, float h)
        {
            if (vents.Count == 0 || phase != Phase.Night) return;
            const float PERIOD = 1.6f;
            bool rp = Event.current.type == EventType.Repaint;   // (OnGUI runs more than once a frame)
            if (rp) radarT += Time.deltaTime;
            if (rp && radarT >= PERIOD)
            {
                radarT = 0;
                bool any = false; float nearest = 999f;
                for (int i = 0; i < crawlers.Count && i < blips.Length; i++)
                {
                    var c = crawlers[i]; blipOn[i] = c.woke && c.ai > 0; blips[i] = c.pos;
                    if (blipOn[i]) { any = true; nearest = Mathf.Min(nearest, (c.pos - vents[VENT_OFFICE].p).magnitude); }
                }
                if (any && cast != null && cast.ventBeep != null) AudioSource.PlayClipAtPoint(cast.ventBeep, camTf.position + camTf.forward * 0.3f, nearest < 10f ? 1f : 0.5f);
            }
            var box = new Rect(w - 336, h - 330, 320, 236);
            Fill(box, new Color(0.02f, 0.06f, 0.04f, 0.9f));
            GUI.Label(new Rect(box.x + 10, box.y + 4, 300, 20), "VENT RADAR", Tint(small, new Color(0.4f, 1f, 0.55f)));
            GUI.Label(new Rect(box.x + 10, box.y + 4, 300, 20), "V · vent door: " + (ventDoor ? "SHUT" : "open"), Tint(small, ventDoor ? new Color(1f, 0.8f, 0.3f) : new Color(0.7f, 0.85f, 0.75f)).Right());
            var area = new Rect(box.x + 10, box.y + 28, 300, 180);
            // fit the network into the box (the map's top is the far end of the building)
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var n in vents) { x0 = Mathf.Min(x0, n.p.x); x1 = Mathf.Max(x1, n.p.x); z0 = Mathf.Min(z0, n.p.z); z1 = Mathf.Max(z1, n.p.z); }
            var g = new MgGfx(area);
            Vector2 M(Vector3 p) => new Vector2(40 + (p.x - x0) / Mathf.Max(1, x1 - x0) * 920, 40 + (1 - (p.z - z0) / Mathf.Max(1, z1 - z0)) * 520);
            var lineC = new Color(0.2f, 0.6f, 0.35f);
            for (int a = 0; a < vents.Count; a++) foreach (var b in vents[a].links) if (b > a) { var pa = M(vents[a].p); var pb = M(vents[b].p); g.Line(pa.x, pa.y, pb.x, pb.y, 10, lineC); }
            foreach (var n in vents)
            {
                var q = M(n.p);
                if (n.grate) { g.Box(q.x - 14, q.y - 14, 28, 28, n.name == "OFFICE" ? (ventSealT > 0 ? new Color(0.6f, 0.8f, 1f) : ventDoor ? new Color(1f, 0.8f, 0.3f) : new Color(0.9f, 0.3f, 0.25f)) : new Color(0.3f, 0.75f, 0.45f)); g.Text(n.name, q.x, q.y + 34, 26, new Color(0.6f, 0.9f, 0.7f), TextAnchor.MiddleCenter, 300, 40); }
            }
            // the sweep line and the hazard blips (bright on the sweep, fading till the next)
            float fade = 1f - radarT / PERIOD;
            for (int i = 0; i < blips.Length; i++)
            {
                if (!blipOn[i]) continue;
                var q = M(blips[i]);
                g.Disc(q.x, q.y, 34 + 20 * fade, 34 + 20 * fade, new Color(1f, 0.85f, 0.1f, 0.25f * fade));
                g.Text("⚠", q.x, q.y, 52, new Color(1f, 0.85f, 0.1f, 0.35f + 0.65f * fade), TextAnchor.MiddleCenter, 120, 70);
            }
            float sx = 40 + radarT / PERIOD * 920;
            g.Line(sx, 20, sx, 580, 4, new Color(0.4f, 1f, 0.55f, 0.5f));
            if (ventSealT > 0) GUI.Label(new Rect(box.x + 10, box.yMax - 24, 300, 20), "Vent sealed · " + Mathf.CeilToInt(ventSealT) + "s", Tint(small, new Color(0.6f, 0.8f, 1f)));
        }
    }
}
