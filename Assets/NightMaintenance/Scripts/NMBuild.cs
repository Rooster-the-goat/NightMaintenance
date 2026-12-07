using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // Builds the pizzeria's scene objects: the web version's rooms, furniture and lights (web coordinates, through V()),
    // the animatronics' stand-ins and the NavMesh. Your own models, props and sounds come from NMCast at play time.
    public partial class NMGame
    {
        static readonly Color DARK = new Color(0.1f, 0.1f, 0.11f), METAL = new Color(0.45f, 0.46f, 0.5f), STEEL = new Color(0.6f, 0.62f, 0.66f);
        [SerializeField] List<Collider> obsColliders = new List<Collider>();

        void ApplyAtmosphere()
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.05f, 0.05f, 0.065f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.035f;
            RenderSettings.fogColor = new Color(0.01f, 0.01f, 0.015f);
        }

        // ---- materials ----
        Material NewMat(bool glow)
        {
            bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            var sh = srp ? Shader.Find(glow ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit") : null;
            if (sh == null) sh = Shader.Find(glow ? "Unlit/Color" : "Standard");
            return new Material(sh);
        }

        Material SaveMat(Material m, string file)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                const string dir = "Assets/NightMaintenance/Materials";
                if (!UnityEditor.AssetDatabase.IsValidFolder(dir)) UnityEditor.AssetDatabase.CreateFolder("Assets/NightMaintenance", "Materials");
                string path = dir + "/" + file + ".mat";
                var existing = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
                if (existing != null) { existing.CopyPropertiesFromMaterial(m); existing.shader = m.shader; return existing; }
                UnityEditor.AssetDatabase.CreateAsset(m, path);
            }
#endif
            return m;
        }

        Material Mat(Color c, bool glow = false)
        {
            if (!glow) return SurfMat(SurfOf(c), c);   // textured: wood, metal or a light grime, by its colour (NMLook.cs)
            var key = glow ? new Color(c.r, c.g, c.b, 0.5f) : new Color(c.r, c.g, c.b, 1f);
            if (mats.TryGetValue(key, out var m) && m != null) return m;
            m = NewMat(glow);
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (!glow && m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.2f);
            m = SaveMat(m, (glow ? "Glow_" : "Mat_") + ColorUtility.ToHtmlStringRGB(c));
            mats[key] = m;
            return m;
        }

        // the dining room's black and white floor
        Material CheckerMat(float w, float d)
        {
            Texture2D t = null;
#if UNITY_EDITOR
            if (!Application.isPlaying) t = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/NightMaintenance/Materials/Checker.asset");
#endif
            if (t == null)
            {
                t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, name = "Checker" };
                var a = new Color(0.92f, 0.9f, 0.86f); var b = new Color(0.08f, 0.08f, 0.09f);
                t.SetPixels(new[] { a, b, b, a }); t.Apply();
#if UNITY_EDITOR
                if (!Application.isPlaying) { Mat(Color.white); UnityEditor.AssetDatabase.CreateAsset(t, "Assets/NightMaintenance/Materials/Checker.asset"); }
#endif
            }
            var m = NewMat(false);
            m.mainTexture = t; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
            m.mainTextureScale = new Vector2(w / 2, d / 2);
            if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", new Vector2(w / 2, d / 2));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.45f);
            return SaveMat(m, "Checker_" + w + "x" + d);
        }

        // the kitchen's worn red and black quarry tiles (half-metre squares)
        Material KitchenTileMat(float w, float d)
        {
            Texture2D t = null;
#if UNITY_EDITOR
            if (!Application.isPlaying) t = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/NightMaintenance/Materials/KitchenTile.asset");
#endif
            if (t == null)
            {
                t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, name = "KitchenTile" };
                var a = new Color(0.36f, 0.12f, 0.1f); var b = new Color(0.07f, 0.06f, 0.06f);
                t.SetPixels(new[] { a, b, b, a }); t.Apply();
#if UNITY_EDITOR
                if (!Application.isPlaying) { Mat(Color.white); UnityEditor.AssetDatabase.CreateAsset(t, "Assets/NightMaintenance/Materials/KitchenTile.asset"); }
#endif
            }
            var m = NewMat(false);
            m.mainTexture = t; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
            m.mainTextureScale = new Vector2(w, d);
            if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", new Vector2(w, d));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.3f);
            return SaveMat(m, "KitchenTile_" + w + "x" + d);
        }

        // ---- building blocks (Unity coordinates) ----
        GameObject Box(Vector3 pos, Vector3 size, Color col, bool collider = false, Transform parent = null, PrimitiveType type = PrimitiveType.Cube, bool glow = false, float yaw = 0)
        {
            var g = GameObject.CreatePrimitive(type);
            g.transform.SetParent(parent != null ? parent : levelRoot, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            g.transform.localScale = size;
            var rd = g.GetComponent<Renderer>();
            rd.sharedMaterial = Mat(col, glow);
            if (glow) rd.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (!collider) Kill(g.GetComponent<Collider>());
            if (type == PrimitiveType.Cube && !glow && Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > 1.0f) g.GetComponent<MeshFilter>().sharedMesh = WorldCube(size);   // big ones: the texture tiles at its real size (NMLook.cs)
            return g;
        }

        Transform Group(string name, Vector3 pos, Transform parent = null, float yaw = 0)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent != null ? parent : levelRoot, false);
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(0, yaw, 0);
            return t;
        }

        // the web version's shapes, in web coordinates: a box, a cylinder, a sphere (sizes are full sizes)
        GameObject WB(Transform par, string col, float x, float y, float z, float sx, float sy, float sz, bool collider = false) =>
            Box(V(x, y, z), new Vector3(MXw(x, z, sx), sy, MZw(x, z, sz)), Hex(col), collider, par);   // stretched with the rooms (NMLevel MAP_SCALE)
        GameObject WC(Transform par, string col, float x, float y, float z, float sx, float sy, float sz) =>
            Box(V(x, y, z), new Vector3(sx, sy * 0.5f, sz), Hex(col), false, par, PrimitiveType.Cylinder);
        GameObject WS(Transform par, string col, float x, float y, float z, float sx, float sy, float sz, bool glow = false) =>
            Box(V(x, y, z), new Vector3(sx, sy, sz), Hex(col), false, par, PrimitiveType.Sphere, glow);

        static Color Hex(string h) { if (h.Length == 4) h = "#" + h[1] + h[1] + h[2] + h[2] + h[3] + h[3]; ColorUtility.TryParseHtmlString(h, out var c); return c; }

        // ---- the whole pizzeria ----
        void BuildGeometry()
        {
            raw = false;
            if (levelRoot != null) Kill(levelRoot.gameObject);
            roomLights.Clear(); roomLightRoom.Clear(); roomLightFlicker.Clear(); botTfs.Clear(); botEyes.Clear(); botParts.Clear(); obsColliders.Clear(); junkerTfs.Clear();
            mats.Clear(); LookReset();   // (NMLook.cs)
            propTfs.Clear(); builtMapStamp = MapStampNow;   // (NMMapEdits.cs)
            levelRoot = new GameObject("Pizzeria").transform;
            levelRoot.SetParent(transform, false);
            var walls = Group("Rooms", Vector3.zero);
            var P = Group("Furniture", Vector3.zero);
            foreach (var R in rooms) BuildRoom(walls, R);
            // a floor under everything, in case
            float fx0 = 0, fx1 = 0, fz0 = 0, fz1 = 0;
            foreach (var R in rooms) { fx0 = Mathf.Min(fx0, R.x0); fx1 = Mathf.Max(fx1, R.x1); fz0 = Mathf.Min(fz0, R.z0); fz1 = Mathf.Max(fz1, R.z1); }
            var safety = Box(new Vector3((fx0 + fx1) / 2, -0.3f, (fz0 + fz1) / 2), new Vector3(fx1 - fx0 + 20, 0.2f, fz1 - fz0 + 20), new Color(0.05f, 0.05f, 0.05f), true, walls);
            safety.name = "Safety floor";
            safety.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;

            BuildOfficeRoom(P);
            BuildFaultPanels(P);   // NMFaults.cs
            BuildFurniture(P);
            BuildRoomSigns(Group("Room signs", Vector3.zero, P));
            BuildLights();
            BuildBlockers();
            BuildBotModels();
            BuildNavSurface();
        }

        // invisible blockers where the web version has obstacles, so you walk around the same furniture the animatronics do
        // (again after the in-game map editor saves, NMMapEdit.cs)
        void BuildBlockers()
        {
            var old = levelRoot.Find("Blockers");
            if (old != null) { old.gameObject.SetActive(false); Kill(old.gameObject); }   // (off at once, so a new NavMesh doesn't see it)
            obsColliders.Clear();
            var blockers = Group("Blockers", Vector3.zero);
            foreach (var o in obs)
            {
                var g = new GameObject("Blocker");
                g.transform.SetParent(blockers, false);
                g.transform.position = new Vector3((o.x0 + o.x1) / 2, 1.1f, (o.z0 + o.z1) / 2);
                var bc = g.AddComponent<BoxCollider>(); bc.size = new Vector3(o.x1 - o.x0, 2.2f, o.z1 - o.z0);
                obsColliders.Add(bc);
            }
        }

        // floor, ceiling, and walls with gaps for the doorways (the web version's frBuildRoom)
        void BuildRoom(Transform par, Room R)
        {
            var g = Group(R.name, Vector3.zero, par);
            float w = R.x1 - R.x0, d = R.z1 - R.z0, h = R.h;
            var floor = Box(new Vector3(R.center.x, -0.05f, R.center.z), new Vector3(w, 0.1f, d), R.floor, true, g);
            Skin(floor, FloorSurf(R), R.floor);   // (NMLook.cs)
            var ceil = Box(new Vector3(R.center.x, h + 0.05f, R.center.z), new Vector3(w, 0.1f, d), R.outdoor ? new Color(0.02f, 0.02f, 0.04f) : new Color(0.33f, 0.33f, 0.34f), false, g);
            if (!R.outdoor) Skin(ceil, Surf.Ceiling, new Color(0.42f, 0.42f, 0.43f));
            int ri = rooms.IndexOf(R);
            // each wall: along x at z = z0 / z1, or along z at x = x0 / x1; inw = which way is inside
            foreach (var (ax, c, a0, a1, inw) in new[] { ('z', R.z0, R.x0, R.x1, 1), ('z', R.z1, R.x0, R.x1, -1), ('x', R.x0, R.z0, R.z1, 1), ('x', R.x1, R.z0, R.z1, -1) })
            {
                var ds = doors.FindAll(q => q.ax == ax && Mathf.Abs(q.c - c) < .01f && (q.a == ri || q.b == ri));
                ds.Sort((p, q) => p.m.CompareTo(q.m));
                var segs = new List<(float, float)>(); float s = a0;
                foreach (var q in ds) { segs.Add((s, q.m - q.w / 2)); s = q.m + q.w / 2; }
                segs.Add((s, a1));
                float wc = c + inw * .05f;
                // trim on this room's face of the wall: along the wall at cAl, height cY, cLen long, cH tall, cD deep (out from the face)
                float fc = c + inw * .1f;
                void Casing(float cAl, float cY, float cLen, float cH, float cD, Color cCol)
                {
                    if (ax == 'z') Box(new Vector3(cAl, cY, fc + inw * cD / 2), new Vector3(cLen, cH, cD), cCol, false, g);
                    else Box(new Vector3(fc + inw * cD / 2, cY, cAl), new Vector3(cD, cH, cLen), cCol, false, g);
                }
                var trimCol = Color.Lerp(R.wall, new Color(.12f, .11f, .1f), .55f); trimCol.a = 1;
                foreach (var (s0, s1) in segs)
                {
                    float L = s1 - s0; if (L <= .01f) continue; float m = (s0 + s1) / 2;
                    if (ax == 'z') Box(new Vector3(m, h / 2, wc), new Vector3(L, h, .1f), R.wall, true, g);
                    else Box(new Vector3(wc, h / 2, m), new Vector3(.1f, h, L), R.wall, true, g);
                    if (IsHall(R)) DressHallWall(g, R, ax, c + inw * .1f, inw, s0, s1, ri);
                }
                foreach (var q in ds)
                {
                    if (q.office == 'W')
                    {
                        // a window, not a doorway: sill, header, and (on the office side) glass you can't walk through
                        const float sill = 0.95f, head = 2.15f;
                        if (ax == 'z')
                        {
                            Box(new Vector3(q.m, sill / 2, wc), new Vector3(q.w, sill, .1f), R.wall, true, g);
                            Box(new Vector3(q.m, head + (h - head) / 2, wc), new Vector3(q.w, h - head, .1f), R.wall, true, g);
                        }
                        else
                        {
                            Box(new Vector3(wc, sill / 2, q.m), new Vector3(.1f, sill, q.w), R.wall, true, g);
                            Box(new Vector3(wc, head + (h - head) / 2, q.m), new Vector3(.1f, h - head, q.w), R.wall, true, g);
                        }
                        // its frame on this side: a casing round the opening and a sill ledge you could rest a coffee on
                        var winCol = new Color(.32f, .33f, .36f);
                        Casing(q.m, head + .04f, q.w + .16f, .08f, .03f, winCol);
                        foreach (int sg in new[] { -1, 1 }) Casing(q.m + sg * (q.w / 2 + .04f), (sill + head) / 2, .08f, head - sill + .16f, .03f, winCol);
                        Casing(q.m, sill - .015f, q.w + .2f, .03f, .14f, winCol);
                        if (ri == q.a)
                        {
                            // a mullion down the middle of the glass, and a rubber seal round it
                            Box(ax == 'z' ? new Vector3(q.m, (sill + head) / 2, q.c) : new Vector3(q.c, (sill + head) / 2, q.m),
                                ax == 'z' ? new Vector3(.04f, head - sill, .07f) : new Vector3(.07f, head - sill, .04f), winCol, false, g);
                            foreach (float sy in new[] { sill + .01f, head - .01f })
                                Box(ax == 'z' ? new Vector3(q.m, sy, q.c) : new Vector3(q.c, sy, q.m), ax == 'z' ? new Vector3(q.w, .02f, .06f) : new Vector3(.06f, .02f, q.w), new Color(.08f, .08f, .09f), false, g);
                            var glass = Box(ax == 'z' ? new Vector3(q.m, (sill + head) / 2, q.c) : new Vector3(q.c, (sill + head) / 2, q.m),
                                            ax == 'z' ? new Vector3(q.w, head - sill, .04f) : new Vector3(.04f, head - sill, q.w), new Color(0.25f, 0.32f, 0.36f), true, g);
                            glass.name = "Window glass";
                        }
                        continue;
                    }
                    float top = h - 2.3f;
                    if (q.office != '\0') top = 0;   // the office doors fill their doorway
                    else if (q.noWall) continue;
                    if (top > .01f)
                    {
                        if (ax == 'z') Box(new Vector3(q.m, 2.3f + top / 2, wc), new Vector3(q.w, top, .1f), R.wall, true, g);
                        else Box(new Vector3(wc, 2.3f + top / 2, q.m), new Vector3(.1f, top, q.w), R.wall, true, g);
                    }
                    if (q.arch)   // round the doorway's top corners into an arch (a quarter circle each side, filled in steps)
                    {
                        const float spring = 1.75f, run = .9f; const int N = 10;
                        foreach (int sg in new[] { -1, 1 })
                            for (int i = 0; i < N; i++)
                            {
                                float sm = (i + .5f) * run / N, u = 1 - sm / run;
                                float yb = 2.3f - (2.3f - spring) * (1 - Mathf.Sqrt(Mathf.Max(0, 1 - u * u)));
                                float pm2 = q.m + sg * (q.w / 2 - sm), hh = 2.3f - yb;
                                if (ax == 'z') Box(new Vector3(pm2, yb + hh / 2, wc), new Vector3(run / N + .01f, hh, .12f), R.wall, false, g);
                                else Box(new Vector3(wc, yb + hh / 2, pm2), new Vector3(.12f, hh, run / N + .01f), R.wall, false, g);
                            }
                        continue;   // (no square door posts on an arch)
                    }
                    foreach (int sg in new[] { -1, 1 })
                    {
                        float pm = q.m + sg * q.w / 2;
                        if (ax == 'z') Box(new Vector3(pm, 1.15f, wc), new Vector3(.08f, 2.3f, .16f), new Color(0.16f, 0.15f, 0.13f), false, g);
                        else Box(new Vector3(wc, 1.15f, pm), new Vector3(.16f, 2.3f, .08f), new Color(0.16f, 0.15f, 0.13f), false, g);
                        // a moulded casing round the opening on this side, a plinth block at its foot and a scuffed kick guard
                        Casing(pm + sg * .06f, 1.18f, .12f, 2.36f, .025f, trimCol);
                        Casing(pm + sg * .06f, .1f, .14f, .2f, .035f, Color.Lerp(trimCol, Color.black, .3f));
                        Casing(pm + sg * .005f, .45f, .03f, .9f, .04f, new Color(.62f, .64f, .67f));
                    }
                    if (q.office == '\0') Casing(q.m, 2.36f, q.w + .24f, .1f, .03f, trimCol);   // the head casing (the office doors run to the ceiling)
                    if (ri == q.a)   // a steel threshold strip, once per doorway
                        Box(ax == 'z' ? new Vector3(q.m, .005f, q.c) : new Vector3(q.c, .005f, q.m), ax == 'z' ? new Vector3(q.w, .012f, .22f) : new Vector3(.22f, .012f, q.w), new Color(.55f, .56f, .58f), false, g);
                }
            }
            // the walls: their surface (plaster, tiles, brick, concrete), tiling by the metre (NMLook.cs)
            var wallMat = Mat(R.wall); var ws = WallSurf(R);
            foreach (var rd in g.GetComponentsInChildren<MeshRenderer>()) if (rd.sharedMaterial == wallMat) Skin(rd.gameObject, ws, R.wall);
        }

        static Surf FloorSurf(Room R)
        {
            switch (R.id)
            {
                case "dining": return Surf.Checker;
                case "kitchen": return Surf.Quarry;
                case "stage": case "encore": return Surf.Stage;
                case "party": case "arcade": case "booth": case "vip": case "sound": return Surf.Carpet;
                case "rest": case "restF": case "freezer": return Surf.WallTile;
                case "gen": case "hatch": case "alley": case "parts": return Surf.Concrete;
            }
            return Surf.Floor;
        }
        static Surf WallSurf(Room R)
        {
            switch (R.id)
            {
                case "rest": case "restF": case "kitchen": case "freezer": return Surf.WallTile;
                case "alley": return Surf.Brick;
                case "gen": case "hatch": case "parts": return Surf.Concrete;
            }
            return Surf.Plaster;
        }

        static bool IsHall(Room R) => R.id == "wHall" || R.id == "eHall" || R.id == "corr" || R.id == "wStub" || R.id == "eStub" || R.id == "nook"
                                       || R.id == "corr2w" || R.id == "corr2e" || R.id == "vHall" || R.id == "kHall" || R.id == "pHall" || R.id == "aHall";

        // halls: a two-tone wainscot with a stripe, kids' drawings taped up in clusters, wall lamps, and a pipe run
        // along the ceiling. All flat on the wall, so the walkway stays as wide as it was.
        void DressHallWall(Transform g, Room R, char ax, float face, int inw, float s0, float s1, int ri)
        {
            float L = s1 - s0, m = (s0 + s1) / 2, h = R.h;
            Vector3 P(float along, float y, float out_) => ax == 'z' ? new Vector3(along, y, face + inw * out_) : new Vector3(face + inw * out_, y, along);
            Vector3 S(float len, float hgt, float thick) => ax == 'z' ? new Vector3(len, hgt, thick) : new Vector3(thick, hgt, len);
            var dark = Color.Lerp(R.wall, Color.black, 0.45f);
            Box(P(m, .5f, .01f), S(L, 1f, .02f), dark, false, g);                                   // wainscot
            Box(P(m, 1.04f, .02f), S(L, .08f, .03f), new Color(0.55f, 0.1f, 0.12f), false, g);   // stripe
            Box(P(m, .05f, .03f), S(L, .1f, .04f), new Color(0.12f, 0.1f, 0.09f), false, g);     // skirting
            var rng = new System.Random(ri * 131 + (ax == 'z' ? 7 : 3) + Mathf.RoundToInt(face * 10) + Mathf.RoundToInt(s0 * 10));
            float F() => (float)rng.NextDouble();
            Color[] paper = { new Color(.95f, .93f, .85f), new Color(.95f, .85f, .9f), new Color(.85f, .92f, .98f), new Color(.98f, .95f, .75f) };
            Color[] crayon = { new Color(.9f, .2f, .2f), new Color(.2f, .5f, .9f), new Color(.2f, .7f, .3f), new Color(.95f, .7f, .1f), new Color(.6f, .3f, .8f) };
            for (float a = s0 + 0.8f; a < s1 - 0.8f; a += 2.2f + F() * 1.2f)
            {
                if (F() < 0.3f) continue;
                int k = 2 + rng.Next(4);
                for (int i = 0; i < k; i++)
                {
                    float x = a + (i - k / 2f) * .34f + (F() - .5f) * .08f, y = 1.35f + (F() - .5f) * .35f + (i % 2) * .1f;
                    float pw = .24f + F() * .06f, ph = .3f + F() * .06f, tilt = (F() - .5f) * 14f;
                    var pg = Box(P(x, y, .012f), S(pw, ph, .004f), paper[rng.Next(paper.Length)], false, g);
                    pg.transform.localRotation = ax == 'z' ? Quaternion.Euler(0, 0, tilt) : Quaternion.Euler(tilt, 0, 0);
                    var dr = Box(Vector3.zero, Vector3.one, crayon[rng.Next(crayon.Length)], false, pg.transform, F() < .5f ? PrimitiveType.Sphere : PrimitiveType.Cube);
                    dr.transform.localPosition = new Vector3(0, (F() - .5f) * .2f, 0); dr.transform.localScale = ax == 'z' ? new Vector3(.5f, .45f, 1.2f) : new Vector3(1.2f, .45f, .5f);
                }
            }
            for (float a = s0 + 1.5f; a < s1 - 1f; a += 4.2f)   // wall lamps (just glowing shades: the hall lights do the lighting)
            {
                Box(P(a, 2.2f, .04f), S(.12f, .06f, .08f), new Color(0.2f, 0.2f, 0.22f), false, g);
                Box(P(a, 2.3f, .1f), S(.2f, .16f, .12f), new Color(1f, 0.8f, 0.55f), false, g, PrimitiveType.Cube, true);
            }
            if (inw > 0 && L > 2f)   // a pipe and a conduit run along one wall, up by the ceiling
            {
                var pipe = Box(P(m, h - .22f, .14f), new Vector3(.1f, L / 2, .1f), new Color(0.35f, 0.37f, 0.4f), false, g, PrimitiveType.Cylinder);
                pipe.transform.localRotation = ax == 'z' ? Quaternion.Euler(0, 0, 90) : Quaternion.Euler(90, 0, 0);
                var cond = Box(P(m, h - .4f, .06f), new Vector3(.04f, L / 2, .04f), new Color(0.6f, 0.6f, 0.55f), false, g, PrimitiveType.Cylinder);
                cond.transform.localRotation = pipe.transform.localRotation;
            }
        }

        // the office's lived-in bits: desk clutter, the front wall's corkboard / clock / calendar, posters and drawings,
        // a fuse box, a jacket on a hook, a ceiling lamp and fan, cables. Nothing on the floor where you walk.
        void DressOffice(Transform o)
        {
            // desk: keyboard, papers, clipboard, a phone, a desk fan, a soda can, a small plush of our mascot, cables
            // (the middle of the desk is the camera map: NMTv.cs)
            WB(o, "#f0ece0", .62f, .79f, .52f, .26f, .03f, .22f); WB(o, "#e8e4d4", .64f, .82f, .5f, .26f, .02f, .22f);
            WB(o, "#6a4a2a", -.64f, .785f, .55f, .24f, .015f, .32f); WB(o, "#f0ece0", -.64f, .795f, .56f, .2f, .005f, .26f);
            WB(o, "#2a2a2e", 1.3f, .82f, .45f, .22f, .08f, .18f); WB(o, "#1a1a1e", 1.3f, .89f, .42f, .24f, .05f, .07f);   // phone
            WC(o, "#3a3a3e", -1.45f, .79f, -.1f, .14f, .03f, .14f); WC(o, "#3a3a3e", -1.45f, .95f, -.1f, .03f, .3f, .03f);
            var fan = Box(V(-1.45f, 1.12f, -.1f), new Vector3(.32f, .02f, .32f), Hex("#9a9ea4"), false, o, PrimitiveType.Cylinder);
            fan.transform.localRotation = Quaternion.Euler(80, 20, 0);
            WC(o, "#c8281e", .95f, .83f, .55f, .07f, .12f, .07f);   // soda can
            WS(o, "#c88a3a", 1.42f, .88f, .05f, .2f, .22f, .18f); WS(o, "#c88a3a", 1.42f, 1.02f, .05f, .15f, .14f, .14f);   // plush body + head
            WS(o, "#111", 1.39f, 1.04f, .12f, .03f, .03f, .02f); WS(o, "#111", 1.45f, 1.04f, .12f, .03f, .03f, .02f);
            WS(o, "#e8c890", 1.42f, 1.0f, .11f, .07f, .05f, .04f); WS(o, "#3a1a10", 1.42f, 1.015f, .13f, .025f, .02f, .015f);   // its muzzle and nose
            foreach (float px in new[] { 1.39f, 1.45f }) { WS(o, "#c88a3a", px, 1.15f, .05f, .045f, .14f, .04f); WS(o, "#f0a0b8", px, 1.15f, .07f, .025f, .1f, .01f); }   // floppy ears
            foreach (float px in new[] { 1.33f, 1.51f }) WS(o, "#c88a3a", px, .9f, .07f, .06f, .1f, .06f);   // arms
            foreach (float px in new[] { 1.37f, 1.47f }) WS(o, "#c88a3a", px, .79f, .11f, .07f, .05f, .08f);   // feet
            StarShape(o, V(1.42f, .88f, .145f), .035f, NEON[0], true);   // a little star on its tummy
            for (int i = -1; i <= 1; i++) WB(o, "#111", i * .9f, .772f, -.2f, .04f, .01f, .1f);   // cables off the back
            WB(o, "#111", 0, .4f, -.24f, 1.9f, .02f, .02f);

            // front wall (behind the monitors): corkboard with notes, a clock, a calendar, and kids' drawings
            const float FW = -2.38f;
            WB(o, "#8a6a4a", 0, 1.95f, FW, 1.5f, .9f, .03f); WB(o, "#5a3a2a", 0, 1.95f, FW - .006f, 1.58f, .98f, .02f);   // the frame sits just behind the cork (they used to share a face and flicker)
            string[] notes = { "#f8f0a0", "#f8c8d8", "#c8e8f8", "#f0f0f0", "#c8f0c0" };
            for (int i = 0; i < 9; i++) WB(o, notes[i % 5], -.55f + (i % 4) * .37f + (i / 4) * .05f, 2.2f - (i / 4) * .27f, FW + .02f, .22f, .2f, .005f);
            var clk = Box(V(-1.9f, 2.35f, FW + .02f), new Vector3(.36f, .02f, .36f), Hex("#f0f0ea"), false, o, PrimitiveType.Cylinder); clk.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var rim = Box(V(-1.9f, 2.35f, FW + .01f), new Vector3(.4f, .015f, .4f), Hex("#1a1a1a"), false, o, PrimitiveType.Cylinder); rim.transform.localRotation = Quaternion.Euler(90, 0, 0);
            Box(V(-1.9f, 2.39f, FW + .04f), new Vector3(.015f, .1f, .005f), Hex("#111"), false, o);
            Box(V(-1.87f, 2.35f, FW + .04f), new Vector3(.08f, .012f, .005f), Hex("#111"), false, o);
            WB(o, "#f0ece0", 1.85f, 1.9f, FW, .42f, .55f, .01f); WB(o, "#c8281e", 1.85f, 2.12f, FW + .005f, .42f, .1f, .01f);
            for (int r = 0; r < 4; r++) for (int c = 0; c < 5; c++) WB(o, "#bdb8a8", 1.69f + c * .08f, 1.98f - r * .08f, FW + .007f, .05f, .05f, .003f);
            string[] crayon = { "#e84a3a", "#3a7ae8", "#3ab84a", "#f0b020", "#a04ad8" };
            for (int i = 0; i < 4; i++)
            {
                float x = (i < 2 ? -1.2f : 1.0f) + (i % 2) * .32f;
                WB(o, i % 2 == 0 ? "#f4f0e4" : "#f0e4ec", x, 1.45f + (i % 2) * .08f, FW, .26f, .32f, .004f);
                WS(o, crayon[i], x, 1.45f + (i % 2) * .08f, FW + .006f, .14f, .12f, .005f);
            }

            // side walls (clear of the doorways and the door buttons): posters; a fuse box on the west wall
            WB(o, "#3a2a5a", -2.88f, 1.8f, -1.6f, .02f, .8f, .55f); WS(o, "#e8c840", -2.87f, 1.9f, -1.6f, .01f, .3f, .3f);
            WB(o, "#5a2a2a", 2.88f, 1.8f, -1.6f, .02f, .8f, .55f); WB(o, "#f0e0c0", 2.87f, 1.65f, -1.6f, .01f, .12f, .4f);
            WB(o, "#4a4e54", -2.85f, 1.75f, 1.85f, .1f, .55f, .4f); WB(o, "#3a3e44", -2.79f, 1.75f, 1.85f, .02f, .5f, .35f);
            WB(o, "#e8c020", -2.78f, 1.95f, 1.85f, .01f, .08f, .2f);
            // back wall (either side of the window): a staff jacket on a hook, a framed "employee of the month"
            WB(o, "#2a2a2e", -2.0f, 1.75f, 2.38f, .06f, .04f, .06f); WS(o, "#2a3a6a", -2.0f, 1.45f, 2.33f, .4f, .65f, .16f);
            WB(o, "#2a2018", 2.1f, 1.8f, 2.39f, .5f, .6f, .02f); WB(o, "#d8d0b8", 2.1f, 1.8f, 2.37f, .4f, .5f, .01f); WS(o, "#c89a6a", 2.1f, 1.85f, 2.36f, .16f, .2f, .01f);

            // ceiling: a lamp shade on a cable over the desk, and a slow old fan (still, for now)
            WB(o, "#111", 0, 2.96f, .5f, .02f, .08f, .02f);
            WC(o, "#2a3a2a", 0, 2.89f, .5f, .55f, .1f, .55f);   // (above the office light, so it doesn't shade the desk)
            WC(o, "#4a3a2a", 0, 2.92f, 1.4f, .08f, .16f, .08f);
            for (int b = 0; b < 4; b++)
            {
                var bl = Box(V(0, 2.84f, 1.4f), new Vector3(.9f, .01f, .12f), Hex("#5a4a3a"), false, o);
                bl.transform.localRotation = Quaternion.Euler(0, b * 45f + 10f, 0);
            }
        }

        // the guard's office: desk, monitors, the chair, and the two security doors
        // the fault panels: a grey fuse box at each door passage and in each hall, the office fan's control box and vent,
        // and the warning lamp on the desk (NMFaults.cs). The hands-on task builds its own open panel over the box.
        void BuildFaultPanels(Transform P)
        {
            var g = Group("Fault panels", Vector3.zero, P);
            // a panel: your model (a slot in Your prop models; its pivot at the box's middle, its front facing +Z, out into the room),
            // or the grey fuse box with its hazard sticker
            void FuseBox(Spot sp, string label, int model)
            {
                if (sp == null) return;
                var to = sp.s - sp.d; to.y = 0;
                float yaw = to.sqrMagnitude > 1e-4f ? Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg : 0;
                var t = Group(label, sp.d, g, yaw);
                var pf = map != null && model >= 0 && model < map.propPrefabs.Count ? map.propPrefabs[model] : null;
                if (pf != null)
                {
                    var mt = Instantiate(pf, t).transform; mt.name = pf.name;
                    mt.localPosition = Vector3.up * 0.3f; mt.localRotation = Quaternion.identity;
                    return;
                }
                Box(Vector3.up * 0.3f, new Vector3(0.36f, 0.46f, 0.1f), new Color(.42f, .45f, .43f), false, t);
                Box(new Vector3(0, 0.48f, 0.055f), new Vector3(0.05f, 0.05f, 0.01f), new Color(1f, .8f, .2f), false, t, PrimitiveType.Cube, true);   // a hazard sticker
            }
            var defs = FaultDefs;
            for (int i = 0; i < defs.Count && i < faultSpots.Length; i++)
                if (defs[i].place == FaultPlace.OwnPanel) FuseBox(faultSpots[i], "Fault panel " + i, defs[i].model);
            int hallModel = -1;   // the hall fuse boxes look like the first fuse-box fault's model
            foreach (var f in defs) if (f.place == FaultPlace.AnyFuseBox) { hallModel = f.model; break; }
            for (int i = 0; i < hallFuse.Count; i++) FuseBox(hallFuse[i], "Fuse box (hall lights " + (i + 1) + ")", hallModel);
            // the office's vent, high on the front wall above the fan's box
            var v = faultSpots[F_FAN].d; v.y = OFFICE_VENT_Y;   // up above the calendar
            Box(v, new Vector3(0.7f, 0.45f, 0.06f), new Color(.6f, .62f, .64f), false, g);
            Box(v + new Vector3(0, 0, -.028f), new Vector3(.62f, .37f, .01f), new Color(.03f, .03f, .035f), false, g);   // the dark duct behind
            for (int k = 0; k < 5; k++) Box(v + new Vector3(0, -0.16f + k * 0.08f, -0.035f), new Vector3(0.62f, 0.025f, 0.05f), new Color(.2f, .2f, .22f), false, g).transform.localRotation = Quaternion.Euler(35, 0, 0);   // angled louvres
            foreach (int sx in new[] { -1, 1 }) foreach (int sy in new[] { -1, 1 }) Box(v + new Vector3(sx * .31f, sy * .19f, -.032f), new Vector3(.025f, .006f, .025f), new Color(.8f, .8f, .82f), false, g, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(90, 0, 0);   // screws
            // the warning lamp on the desk, left of the camera map
            var lamp = Box(V(-1.0f, 0.8f, 0.62f), new Vector3(0.07f, 0.06f, 0.07f), new Color(.25f, .06f, .05f), false, g, PrimitiveType.Sphere);
            lamp.name = "Fault lamp";
            Box(V(-1.0f, 0.775f, 0.62f), new Vector3(0.09f, 0.02f, 0.09f), new Color(.15f, .15f, .16f), false, g, PrimitiveType.Cylinder);
        }

        void BuildOfficeRoom(Transform P)
        {
            var o = Group("Office", Vector3.zero, P);
            WB(o, "#4a3a2c", 0, .74f, .25f, 3.1f, .06f, 1f); WB(o, "#2a2019", 0, .36f, .7f, 3.0f, .72f, .06f);
            WB(o, "#2a2019", 0, .7f, .25f, 3.12f, .03f, 1.02f);   // the desk's edge trim
            foreach (int s in new[] { -1, 1 }) WB(o, "#33261c", s * 1.5f, .36f, .25f, .06f, .72f, .96f);   // side panels
            for (int dr = 0; dr < 3; dr++)   // a stack of drawers on the right of the front panel, with pull handles
            {
                WB(o, "#3a2c20", 1.05f, .58f - dr * .22f, .735f, .6f, .19f, .01f);
                Box(V(1.05f, .6f - dr * .22f, .75f), new Vector3(.16f, .025f, .02f), new Color(.75f, .75f, .78f), false, o);
            }
            for (int i = -1; i <= 1; i++)
            {
                MonitorCasing(o, i);   // a CRT casing round each screen (NMLook.cs)
                var scr = Box(V(i * .9f, 1.05f, .11f), new Vector3(.66f, .42f, .01f), new Color(0.15f, 0.45f, 0.3f), false, o, PrimitiveType.Cube, true);
                if (i == 0) scr.name = "TV screen";   // the one in front of the chair shows a camera live (NMTv.cs)
                else { scr.GetComponent<Renderer>().sharedMaterial = PicMat(PIC_MONITOR, Color.white, true); scr.GetComponent<MeshFilter>().sharedMesh = Cube01; }   // the side ones idle on the system screen
            }
            WC(o, "#8a2a2a", -1.35f, .83f, .45f, .1f, .14f, .1f);   // a mug
            DressOffice(o);
            // the guard chair
            var C = Group("Guard chair", V(0, 1.38f), o);
            var fab = Hex("#2a2a30"); var frame = Hex("#141416"); var chrome = new Color(.7f, .72f, .75f);
            Box(new Vector3(0, .48f, 0), new Vector3(.55f, .08f, .5f), fab, false, C);
            Box(new Vector3(0, .53f, .02f), new Vector3(.5f, .05f, .44f), Hex("#33333b"), false, C, PrimitiveType.Sphere);   // the seat cushion
            Box(new Vector3(0, .82f, -.24f), new Vector3(.55f, .6f, .07f), fab, false, C);   // the back is behind you (you face the desk)
            Box(new Vector3(0, .78f, -.2f), new Vector3(.45f, .2f, .04f), Hex("#33333b"), false, C, PrimitiveType.Sphere);   // lumbar pad
            Box(new Vector3(0, 1.2f, -.25f), new Vector3(.34f, .16f, .07f), fab, false, C);   // headrest
            foreach (int s in new[] { -1, 1 }) Box(new Vector3(s * .08f, 1.08f, -.25f), new Vector3(.025f, .12f, .025f), chrome, false, C);
            Box(new Vector3(0, .5f, -.2f), new Vector3(.06f, .08f, .1f), frame, false, C);   // the back's spine
            foreach (int s in new[] { -1, 1 })   // armrests
            {
                Box(new Vector3(s * .3f, .6f, 0), new Vector3(.04f, .2f, .04f), frame, false, C);
                Box(new Vector3(s * .3f, .71f, .02f), new Vector3(.07f, .04f, .3f), Hex("#1e1e22"), false, C);
            }
            Box(new Vector3(0, .24f, 0), new Vector3(.06f, .22f, .06f), chrome, false, C, PrimitiveType.Cylinder);   // the gas lift
            Box(new Vector3(0, .12f, 0), new Vector3(.1f, .06f, .1f), frame, false, C, PrimitiveType.Cylinder);
            Box(new Vector3(.12f, .42f, .05f), new Vector3(.12f, .015f, .015f), frame, false, C);   // the height lever
            for (int a = 0; a < 5; a++)   // the five-star base, a caster on each foot
            {
                var leg = Group("Base leg", new Vector3(0, .07f, 0), C, a * 72f);
                Box(new Vector3(0, 0, .16f), new Vector3(.05f, .035f, .32f), frame, false, leg);
                Box(new Vector3(0, -.03f, .31f), new Vector3(.05f, .05f, .05f), Hex("#0a0a0a"), false, leg, PrimitiveType.Sphere);
            }
            // the security doors: a steel slab that drops into each office doorway
            foreach (var d in new[] { officeDoorL, officeDoorR })
            {
                var g = Box(new Vector3(d.c, 1.5f, d.m), new Vector3(.14f, 3f, d.w + .1f), new Color(0.42f, 0.43f, 0.47f), true, o);
                g.name = d.office == 'L' ? "West door" : "East door";
                var stripe = Box(Vector3.zero, Vector3.one, new Color(0.9f, 0.75f, 0.1f), false, g.transform);
                stripe.transform.localPosition = new Vector3(0, -.3f, 0); stripe.transform.localScale = new Vector3(1.1f, .04f, 1f);
                // (the slab is scaled, and in play it's split into two halves that meet in the middle (NMPlayer DoorHalves),
                //  so its trim is in its own 0..1 units and reads right on either half; the stripe stays its first child)
                void DoorTrim(Transform on, Vector3 at, Vector3 size, Color col) { var tr = Box(Vector3.zero, Vector3.one, col, false, on); tr.transform.localPosition = at; tr.transform.localScale = size; }
                for (int h = 0; h < 6; h++) DoorTrim(stripe.transform, new Vector3(0, 0, -.42f + h * .17f), new Vector3(1.04f, 1.02f, .06f), new Color(.08f, .08f, .08f));   // black chevrons on the hazard stripe
                DoorTrim(g.transform, new Vector3(0, .1f, 0), new Vector3(1.12f, .45f, .8f), new Color(.36f, .37f, .41f));   // a raised panel
                foreach (float ry in new[] { .4f, -.2f }) DoorTrim(g.transform, new Vector3(0, ry, 0), new Vector3(1.2f, .012f, 1.01f), new Color(.3f, .3f, .33f));   // ribs
                foreach (float rx in new[] { -.45f, .45f }) for (int rv = 0; rv < 5; rv++) DoorTrim(g.transform, new Vector3(0, -.36f + rv * .18f, rx), new Vector3(1.18f, .01f, .03f), new Color(.6f, .62f, .66f));   // rivets down each edge
                float bx = d.c + (d.office == 'L' ? .12f : -.12f), bs = d.office == 'L' ? 1 : -1;
                Box(new Vector3(bx, 1.3f, d.m - d.w / 2 - .3f), new Vector3(.04f, .3f, .2f), new Color(0.15f, 0.15f, 0.17f), false, o);
                Box(new Vector3(bx + bs * .025f, 1.36f, d.m - d.w / 2 - .3f), new Vector3(.02f, .07f, .07f), new Color(.8f, .15f, .12f), false, o, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(0, 0, 90);   // door button
                Box(new Vector3(bx + bs * .025f, 1.22f, d.m - d.w / 2 - .3f), new Vector3(.02f, .06f, .06f), new Color(.85f, .8f, .7f), false, o, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(0, 0, 90);   // light button
            }
            // the window blind (behind the chair): a slatted panel that drops over the glass
            var wp = officeWindow.Pt;
            var bl = Box(new Vector3(wp.x, 2.35f, wp.z + .12f), new Vector3(officeWindow.w + .1f, .15f, .03f), new Color(0.62f, 0.6f, 0.52f), false, o);
            bl.name = "Window blind"; blindTf = bl.transform;
            Box(new Vector3(wp.x + officeWindow.w / 2 + .3f, 1.3f, wp.z + .08f), new Vector3(.2f, .3f, .04f), new Color(0.15f, 0.15f, 0.17f), false, o);   // blind switch
        }

        Transform Locker(Transform par, float x, float z, float ry)
        {
            var L = Group("Locker", V(x, z), par, Yaw(ry));
            Box(new Vector3(0, 1.05f, 0), new Vector3(.8f, 2.1f, .6f), Hex("#4a5866"), false, L);
            Box(new Vector3(0, 1.05f, .305f), new Vector3(.74f, 2.0f, .02f), Hex("#56687a"), false, L);
            for (int i = 0; i < 6; i++) Box(new Vector3(0, 1.5f + i * .05f, .32f), new Vector3(.5f, .018f, .01f), Hex("#1a1e24"), false, L);
            for (int i = 0; i < 4; i++) Box(new Vector3(0, .25f + i * .05f, .32f), new Vector3(.5f, .018f, .01f), Hex("#1a1e24"), false, L);   // low vents
            var steel = new Color(.72f, .74f, .78f);
            Box(new Vector3(.27f, 1.05f, .33f), new Vector3(.05f, .2f, .03f), steel, false, L);   // the lift handle
            Box(new Vector3(.27f, .9f, .345f), new Vector3(.06f, .07f, .02f), new Color(.85f, .7f, .2f), false, L);   // a brass padlock
            Box(new Vector3(.27f, .95f, .345f), new Vector3(.04f, .04f, .01f), new Color(.85f, .7f, .2f), false, L, PrimitiveType.Sphere);
            Box(new Vector3(0, 1.9f, .32f), new Vector3(.2f, .08f, .01f), new Color(.9f, .88f, .8f), false, L);   // its number plate
            foreach (float hy in new[] { .35f, 1.75f }) Box(new Vector3(-.37f, hy, .31f), new Vector3(.025f, .12f, .03f), steel, false, L, PrimitiveType.Cylinder);   // hinges
            Box(new Vector3(0, 2.12f, .02f), new Vector3(.84f, .04f, .64f), Hex("#3e4a56"), false, L);   // the top lip
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) Box(new Vector3(sx * .35f, -.02f, sz * .25f), new Vector3(.05f, .04f, .05f), Hex("#222"), false, L);   // feet
            return L;
        }

        void BuildFurniture(Transform P)
        {
            // ---- back corridor
            var co = Group("Back corridor", Vector3.zero, P);
            foreach (var x in new[] { -8.6f, 8.6f }) Locker(co, x, -17.12f, 0);   // doors facing into the corridor
            foreach (var (pz, a0, a1) in new[] { (-14.5f, -31.55f, 17.25f), (-38.5f, -28.35f, -18.35f), (-38.5f, -2.35f, 17.25f) })   // a pipe along each long hall
                Box(new Vector3((SX(a0) + SX(a1)) / 2, 2.78f, -SZ(pz)), new Vector3(.16f, (SX(a1) - SX(a0)) / 2, .16f), Hex("#3b3f45"), false, co, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(0, 0, 90);
            Box(VR(-31.49f, 2.65f, -15.9f), new Vector3(.05f, .25f, .5f), new Color(0.2f, 0.9f, 0.35f), false, co, PrimitiveType.Cube, true);   // EXIT
            // ---- dining hall & show stage
            var dn = Group("Dining & stage", Vector3.zero, P);
            var stage = WB(dn, "#6b4a2e", 0, .3f, -33, 12, .6f, 4, true); stage.name = "Stage";
            WB(dn, "#22140c", 0, .3f, -30.99f, 12, .6f, .04f);
            for (int i = 0; i < 20; i++) WC(dn, i % 2 == 1 ? "#5e1018" : "#7a1822", -5.7f + i * .6f, 2.3f, -34.7f, MXw(-5.7f + i * .6f, -34.7f, .42f), 3.4f, .3f);   // (stretched so the curtain stays closed)
            WB(dn, "#7a1a26", 0, 3.8f, -34.4f, 13, .5f, .5f);
            Box(V(0, 3.15f, -34.3f), new Vector3(5, 1.25f, .02f), new Color(1f, 0.8f, 0.25f), false, dn, PrimitiveType.Cube, true);   // banner
            for (int i = 0; i < 5; i++) WS(dn, "#e8d070", -4 + i * 2, 2.6f + Mathf.Sin(i) * .3f, -34.4f, .25f, .25f, .05f, true);
            var cols = PARTY_COLS; int k = 0;
            foreach (var tv in PARTY_TABLES) PartyTable(dn, tv.x, tv.y, k++);
            foreach (var bz in BOOTHS_Z)   // booths along the west wall: a table between two high-backed benches
            {
                var bt = Group("Booth", Vector3.zero, dn);
                WB(bt, "#d8d4ca", BOOTH_X, .74f, bz, 1.1f, .06f, .9f); WB(bt, "#555", BOOTH_X, .37f, bz, .1f, .74f, .1f);
                WB(bt, "#b8b4aa", BOOTH_X, .7f, bz, 1.12f, .025f, .92f);   // the table's chrome-ish edge
                WC(bt, "#444", BOOTH_X, .02f, bz, .5f, .04f, .5f);          // its foot
                foreach (int s in new[] { -1, 1 })
                {
                    WB(bt, "#7a1822", BOOTH_X, .45f, bz + s * .8f, 1.1f, .12f, .45f);
                    WB(bt, "#4a0c14", BOOTH_X, .2f, bz + s * .8f, 1.06f, .38f, .4f);    // the bench's base
                    WB(bt, "#5e1018", BOOTH_X, .85f, bz + s * 1.05f, 1.1f, .8f, .12f);
                    WB(bt, "#d8b050", BOOTH_X, 1.26f, bz + s * 1.05f, 1.12f, .04f, .14f);   // a gold cap on the back
                    for (int tu = 0; tu < 4; tu++)   // tufted rolls on the back's front
                        WB(bt, "#6e1420", BOOTH_X - .39f + tu * .26f, .88f, bz + s * .98f, .22f, .62f, .04f);
                }
                Box(V(BOOTH_X - .25f, .86f, bz), new Vector3(.1f, .22f, .1f), Hex("#db3"), false, bt, PrimitiveType.Cylinder);   // mustard
                WB(bt, "#c8c8cc", BOOTH_X + .3f, .84f, bz, .1f, .14f, .14f);                                                  // napkin holder
                WB(bt, "#ffffff", BOOTH_X + .3f, .85f, bz, .08f, .12f, .1f);
                Box(V(BOOTH_X - .35f, .9f, bz), new Vector3(.1f, .25f, .1f), Hex("#c33"), false, bt, PrimitiveType.Cylinder);   // ketchup
            }
            // bunting: a sagging string with triangle pennants hanging off it (NMLook.cs Pennant)
            for (int i = 0; i < 27; i++)
            {
                float bu = i / 26f, bx = -7 + bu * 13.9f, by = 3.6f - Mathf.Sin(bu * Mathf.PI) * .4f;
                var pa = V(bx, by, -18.3f);
                if (i < 26) { float nu = (i + 1) / 26f; Rope(pa, V(-7 + nu * 13.9f, 3.6f - Mathf.Sin(nu * Mathf.PI) * .4f, -18.3f), .006f, Hex("#e8e4d8"), dn); }
                Pennant(pa, .32f, .4f, Hex(cols[i % 6]), dn);
            }
            // balloons: each one shiny, with a knot and a curly string down to a weight on the floor
            var weight = V(-6.4f, .04f, -18.1f);
            Box(weight, new Vector3(.12f, .08f, .12f), Hex("#d8b050"), false, dn, PrimitiveType.Cylinder);
            for (int i = 0; i < 5; i++)
            {
                var bp = V(-7 + i * .3f, 2.3f + (i % 2) * .3f, -18.2f);
                WS(dn, cols[i], -7 + i * .3f, 2.3f + (i % 2) * .3f, -18.2f, .4f, .48f, .4f);
                Box(bp + new Vector3(-.06f, .1f, -.12f), new Vector3(.08f, .1f, .04f), new Color(.9f, .9f, .9f), false, dn, PrimitiveType.Sphere, true);   // a highlight
                Box(bp + Vector3.down * .25f, new Vector3(.05f, .04f, .05f), Hex(cols[i]), false, dn, PrimitiveType.Sphere);   // the knot
                Rope(bp + Vector3.down * .27f, weight + Vector3.up * .05f, .004f, Hex("#e8e4d8"), dn);
            }
            // the pirate platform (east wall)
            var fx = WB(dn, "#6b4a2e", 6.95f, .25f, -28.5f, 2.1f, .5f, 2.6f, true); fx.name = "Pirate platform";
            foreach (var z in new[] { -27.15f, -29.85f }) WC(dn, "#4a1a66", 6.1f, 1.6f, z, .5f, 3.2f, .3f);
            Box(V(7.93f, 3.0f, -28.5f), new Vector3(.02f, .5f, 2.4f), new Color(0.75f, 0.3f, 0.9f), false, dn, PrimitiveType.Cube, true);   // PIRATE COVE sign
            WC(dn, "#5e1018", -6.8f, 1.9f, -31.2f, MXw(-6.8f, -31.2f, .6f), 3.8f, MZw(-6.8f, -31.2f, .5f));   // the curtain you can hide behind
            DressPirateCove(dn);   // planks, a rope rail, a ship's wheel, a treasure chest, a barrel, an anchor, curtain folds
            BuildRockStage(dn);   // the band's gear, the lighting truss and the neon (NMLook.cs)
            BuildDecor(P);   // the extra furniture and wall art for the bigger rooms
            BuildClutter(P); // and the storage piled up in Parts & Service, the generator room and the alley
            BuildCustomProps(P);   // your own props, placed in the map editor (NMMapEdits.cs)
            // ---- parts & service
            var pt = Group("Parts & service", Vector3.zero, P);
            for (int r = 0; r < 3; r++)
            {
                float y = .6f + r * .75f;
                WB(pt, "#4a3a26", -17.55f, y, -22, .7f, .05f, 6);
                for (int i = 0; i < 7; i++)
                {
                    float z = -24.6f + i * .85f;
                    if ((i + r) % 3 == 0) { WS(pt, "#26262c", -17.5f, y + .22f, z, .34f, .32f, .3f); WS(pt, "#e8e4d8", -17.32f, y + .26f, z - .07f, .04f, .09f, .08f); WS(pt, "#e8e4d8", -17.32f, y + .26f, z + .07f, .04f, .09f, .08f); }
                    else if ((i + r) % 3 == 1) WB(pt, "#5a4a32", -17.5f, y + .18f, z, .4f, .32f, .5f);
                    else WC(pt, "#777", -17.5f, y + .12f, z, .28f, .22f, .28f);
                }
            }
            foreach (var z in new[] { -25f, -19f }) WB(pt, "#4a3a26", -17.55f, 1.2f, z, .7f, 2.4f, .08f);
            WB(pt, "#4a3a2c", -13, .88f, -22.2f, 2.4f, .06f, 1.1f); WB(pt, "#2a2019", -13, .44f, -22.2f, 2.3f, .86f, 1);   // workbench
            WS(pt, "#26262c", -13.3f, 1.12f, -22.2f, .36f, .33f, .32f);
            foreach (var x in new[] { -16.4f, -9.6f }) Locker(pt, x, -17.85f, Mathf.PI);
            WB(pt, "#6b4f2c", -9.2f, .5f, -25.2f, 1, 1, 1);
            DressPartsRoom(pt);
            // ---- restrooms: three stalls along the north wall
            var rs = Group("Restrooms", Vector3.zero, P);
            for (int i = 0; i < 4; i++) WB(rs, "#5a7a8a", -17.6f + i * 1.55f, 1, -34.2f, .05f, 2, 1.6f);
            for (int i = 0; i < 3; i++)
            {
                float x = -16.85f + i * 1.55f;
                WC(rs, "#eee", x, .22f, -34.5f, .4f, .44f, .5f); WB(rs, "#eee", x, .55f, -34.85f, .4f, .4f, .15f); WB(rs, "#6a8a9a", x - .55f, 1, -33.4f, .4f, 1.8f, .04f);
            }
            WB(rs, "#d8d8d0", -17.6f, .85f, -29.5f, .8f, .1f, 3);
            foreach (var z in new[] { -30.5f, -29.5f, -28.5f }) WC(rs, "#fff", -17.55f, .82f, z, .5f, .12f, .4f);
            WB(rs, "#b8c4cc", -17.93f, 1.65f, -29.5f, .02f, 1, 3);   // mirror
            // ---- kitchen
            var kt = Group("Kitchen", Vector3.zero, P);
            WB(kt, "#6a7078", 13, .45f, -25.6f, 9.6f, .9f, .8f); WB(kt, "#8a9098", 13, .92f, -25.6f, 9.7f, .05f, .85f);
            WB(kt, "#222", 10.5f, .95f, -25.6f, 1.4f, .04f, .7f); WB(kt, "#4a4f55", 16.6f, 1, -25.4f, 1.1f, 2, 1.1f);
            WB(kt, "#6a7078", 13, .45f, -21.8f, 3.2f, .9f, 1.1f); WB(kt, "#8a9098", 13, .92f, -21.8f, 3.3f, .05f, 1.2f);
            // a pot rack hanging high over the far half of the prep island (clear of the pizza station's view):
            // two rails on chains, pans hanging off hooks
            foreach (float rz in new[] { -21.95f, -22.3f })
            {
                WB(kt, "#5a5e64", 13, 2.75f, rz, 3.0f, .04f, .04f);
                foreach (float cx in new[] { 11.6f, 14.4f }) WB(kt, "#3a3a3f", cx, 2.88f, rz, .02f, .25f, .02f);
            }
            for (int i = 0; i < 6; i++)
            {
                float px = 11.7f + i * .52f, pz = i % 2 == 0 ? -21.95f : -22.3f, r = .26f + (i % 3) * .05f;
                var pan = Box(V(px, 2.62f - r * .65f, pz), new Vector3(r * 1.3f, .012f, r * 1.3f), Hex(i % 3 == 1 ? "#7a7a80" : "#2a2a2e"), false, kt, PrimitiveType.Cylinder);
                pan.transform.localRotation = Quaternion.Euler(90, 0, 0);
                Box(V(px, 2.68f, pz), new Vector3(.03f, .14f, .02f), Hex("#1a1a1a"), false, kt);   // handle up to the hook
            }
            // the prep island's ends (the middle is the pizza station): plates, pans, bottles, a pizza box
            for (int i = 0; i < 4; i++) WC(kt, "#eeeeea", 11.65f, .97f + i * .03f, -21.55f, .3f, .02f, .3f);
            WC(kt, "#eeeeea", 11.75f, .97f, -22.05f, .26f, .02f, .26f); WC(kt, "#dcdcd6", 11.75f, 1.0f, -22.05f, .2f, .05f, .2f);
            WC(kt, "#1e1e22", 14.35f, .98f, -21.6f, .34f, .06f, .34f); WB(kt, "#111", 14.35f, .99f, -21.35f, .04f, .03f, .25f);   // a pan
            foreach (var (bx, bz, col) in new[] { (14.55f, -22.1f, "#c8281e"), (14.4f, -22.15f, "#e8c020"), (14.25f, -22.1f, "#e8e4d8") })
                WC(kt, col, bx, 1.05f, bz, .07f, .2f, .07f);   // squeeze bottles
            WB(kt, "#e6e0d4", 14.4f, 1.0f, -21.9f, .02f, .04f, .02f);
            var pbox = WB(kt, "#e6e0d4", 11.6f, .99f, -22.1f, .42f, .05f, .42f); pbox.name = "Pizza box";
            Box(V(11.6f, 1.02f, -22.1f), new Vector3(.18f, .005f, .18f), new Color(0.75f, 0.15f, 0.12f), false, kt);   // our own logo square
            // the steel range hood over the cooking line
            WB(kt, "#7a8088", 13, 2.55f, -25.55f, 9.7f, .5f, .95f); WB(kt, "#5a6068", 13, 2.28f, -25.1f, 9.7f, .06f, .06f);
            WB(kt, "#5a6068", 13, 2.95f, -25.75f, 1.2f, .3f, .5f);   // the duct
            // a ticket rail and paper orders on the north wall
            WB(kt, "#7a8088", 11.0f, 1.65f, -17.6f, 1.6f, .04f, .06f);
            for (int i = 0; i < 4; i++) WB(kt, "#f0ece0", 10.45f + i * .38f, 1.52f, -17.66f, .14f, .22f, .01f);
            WB(kt, "#5a4a3a", 17.5f, 1.1f, -19.4f, .9f, 2.2f, 1.3f); WB(kt, "#4a3a2a", 17.04f, 1.1f, -19.4f, .02f, 2.0f, 1.1f);   // pantry
            WB(kt, "#cfc7b0", 9.2f, .98f, -25.6f, .7f, .12f, .5f); WS(kt, "#e8d8b0", 9.2f, 1.05f, -25.6f, .5f, .12f, .34f);         // dough
            WC(kt, "#555", 12.3f, 1.06f, -25.6f, .36f, .22f, .36f); WC(kt, "#a2221a", 12.3f, 1.15f, -25.6f, .32f, .02f, .32f);     // sauce
            WB(kt, "#b8bcc2", 15, .93f, -25.6f, 1.0f, .06f, .6f); WB(kt, "#6a7a88", 15, .94f, -25.6f, .84f, .05f, .44f);           // sink
            Box(V(10.5f, .99f, -25.6f), new Vector3(.55f, .04f, .4f), new Color(1f, 0.45f, 0.1f), false, kt, PrimitiveType.Sphere, true);   // oven glow
            foreach (var (x, c) in new[] { (9.2f, "#e8d8b0"), (12.3f, "#c33"), (15f, "#8ab"), (16.6f, "#fd6"), (10.5f, "#f83") })
                Box(V(x, 2.0f, -25.94f), new Vector3(.9f, .24f, .02f), Hex(c), false, kt, PrimitiveType.Cube, true);   // station signs
            DressKitchen(kt);   // steel fronts, the oven, a fryer, the tap, the cheese fridge, the mixer, the hood's filters
            // ---- record arcade
            var ar = Group("Record arcade", Vector3.zero, P);
            void Cab(float x, float z, float ry, int i) => Cabinet(ar, x, z, ry, i);
            int ci = 0; foreach (var z in new[] { -27.6f, -29.0f, -31.6f, -33.0f }) Cab(17.5f, z, -Mathf.PI / 2, ci++);
            ci = 1; foreach (var x in new[] { 9.6f, 11.0f, 12.4f }) Cab(x, -34.5f, 0, ci++);
            WB(ar, "#3a2a1a", 15.2f, .5f, -34.4f, 2.4f, 1, .8f); Box(V(15.2f, 1.1f, -34.4f), new Vector3(MXw(15.2f, -34.4f, 2.3f), .2f, MZw(15.2f, -34.4f, .7f)), Hex("#8ac"), false, ar);   // prize counter
            DressPrizeCounter(ar);
            // ---- generator room
            var gn = Group("Generator room", Vector3.zero, P);
            WB(gn, "#3a4a3a", -22, .8f, -18.4f, 3.6f, 1.6f, 1.6f); WB(gn, "#2a3a2a", -22, 1.65f, -18.4f, 3.4f, .1f, 1.4f);
            for (int i = 0; i < 5; i++) WB(gn, "#1a1a1a", -23.4f + i * .7f, 1, -17.59f, .4f, .8f, .02f);
            foreach (var x in new[] { -23.2f, -20.8f }) WC(gn, "#555", x, 2.3f, -18.4f, .25f, 1.2f, .25f);
            WS(gn, "#ff8a20", -22, 1.85f, -17.6f, .08f, .08f, .08f, true);
            Box(V(-22, 2.3f, -20.94f), new Vector3(1.8f, .45f, .02f), new Color(1f, 0.85f, 0.3f), false, gn, PrimitiveType.Cube, true);   // DANGER sign
            Locker(gn, -25.6f, -13.4f, Mathf.PI / 2);
            DressGenerator(gn);
            // ---- back alley
            var al = Group("Back alley", Vector3.zero, P);
            WB(al, "#2f5a3a", 23.2f, .65f, -19.9f, 2.4f, 1.3f, 1.1f); WB(al, "#24442c", 23.2f, 1.32f, -19.9f, 2.5f, .06f, 1.2f);   // dumpster
            for (int i = 0; i < 4; i++) WS(al, "#151515", 25.1f - i * .35f, .25f, -20.4f + (i % 2) * .2f, .45f, .5f, .4f);
            WC(al, "#333", 25.2f, 2.2f, -12.6f, .08f, 4.4f, .08f); WS(al, "#ffd8a0", 24.9f, 4.3f, -12.6f, .16f, .16f, .16f, true);
            DressAlley(al);
            raw = true;
            BuildNewRooms(P);
            raw = false;
        }

        // a name sign over every doorway, on both sides: from each room you read the name of the room the doorway leads to
        void BuildRoomSigns(Transform par)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            foreach (var d in doors)
            {
                if (d.office != '\0') continue;
                foreach (var (from, to) in new[] { (d.a, d.b), (d.b, d.a) })
                {
                    var F = rooms[from]; var T = rooms[to];
                    // the side of the wall you're on (in room F), and the way the wall faces you
                    Vector3 n = d.ax == 'z' ? new Vector3(0, 0, Mathf.Sign(F.center.z - d.c)) : new Vector3(Mathf.Sign(F.center.x - d.c), 0, 0);
                    float y = Mathf.Min(F.h, T.h) - .42f; if (y < 2.5f) y = 2.5f;
                    string label = T.name;
                    float w = .12f * label.Length + .3f;
                    var s = Group("Sign: " + label, d.Pt + n * .16f + Vector3.up * y, par);
                    s.rotation = Quaternion.LookRotation(-n);   // (text faces back out of the wall, towards you)
                    Box(Vector3.zero, new Vector3(w, .3f, .04f), new Color(0.1f, 0.09f, 0.08f), false, s);
                    Box(new Vector3(0, 0, -.021f), new Vector3(w - .06f, .24f, .005f), new Color(0.55f, 0.12f, 0.1f), false, s);
                    if (font == null) continue;
                    var t = new GameObject("Text").transform; t.SetParent(s, false); t.localPosition = new Vector3(0, 0, -.03f);
                    var tm = t.gameObject.AddComponent<TextMesh>();
                    tm.text = label; tm.font = font; tm.fontSize = 64; tm.characterSize = .032f;
                    tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = new Color(1f, .93f, .78f);
                    t.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                }
            }
        }

        // the rooms your floor plan added (new coordinates; called with raw = true)
        void BuildNewRooms(Transform P)
        {
            var cube = PrimitiveType.Cube;
            // ---- ticket booth / main entrance
            var bo = Group("Ticket booth", Vector3.zero, P);
            // the ticket counter: a red booth built into the north wall, gold-topped, a glowing header over the window
            WB(bo, "#8a1a1a", -13.8f, .55f, -12.45f, 3.0f, 1.1f, .6f); WB(bo, "#c8a040", -13.8f, 1.12f, -12.45f, 3.1f, .05f, .7f);
            foreach (var x in new[] { -15.3f, -12.3f }) WB(bo, "#6a1414", x, 1.4f, -13.2f, .1f, 2.8f, 2.1f);
            WB(bo, "#6a1414", -13.8f, 2.75f, -12.3f, 3.1f, .5f, .2f);
            Box(VR(-13.8f, 2.75f, -12.18f), new Vector3(SXw(-13.8f, 2.4f), .3f, .02f), new Color(1f, .82f, .3f), false, bo, cube, true);   // TICKETS
            WB(bo, "#2a1a1a", -13.8f, 1.4f, -14.15f, 3.0f, 2.8f, .05f);
            WB(bo, "#3a2a1a", -14.8f, .9f, -13.7f, .6f, .05f, .5f); WB(bo, "#d8c8a0", -14.8f, .95f, -13.7f, .3f, .05f, .2f);   // a shelf of ticket rolls
            // the shop computer: a beige monitor and keyboard on the counter, its screen facing the hall
            WB(bo, "#cfc8b0", -13.8f, 1.38f, -12.55f, .5f, .4f, .4f);
            Box(VR(-13.8f, 1.38f, -12.33f), new Vector3(.55f, .3f, .01f), new Color(.3f, 1f, .5f), false, bo, cube, true);
            WB(bo, "#cfc8b0", -13.8f, 1.16f, -12.25f, .45f, .03f, .16f);
            // the time clock on the east wall: a grey box with a glowing clock face, a card rack beside it (NMShop.cs)
            Box(clockBox, new Vector3(.16f, .42f, .34f), new Color(.55f, .56f, .58f), false, bo);
            Box(clockBox + new Vector3(-.085f, .08f, 0), new Vector3(.01f, .16f, .22f), new Color(1f, .85f, .4f), false, bo, cube, true);
            Box(clockBox + new Vector3(-.085f, -.12f, 0), new Vector3(.02f, .04f, .14f), new Color(.15f, .15f, .16f), false, bo);
            Box(clockBox + new Vector3(-.03f, 0, .42f), new Vector3(.06f, .5f, .3f), new Color(.4f, .3f, .2f), false, bo);
            for (int card = 0; card < 4; card++) Box(clockBox + new Vector3(-.065f, .18f - card * .12f, .42f), new Vector3(.01f, .1f, .07f), new Color(.92f, .9f, .82f), false, bo);
            // the queue: brass posts and red ropes
            foreach (var (z, x0, x1) in new[] { (-10.4f, -16.3f, -12.3f), (-8.8f, -15.4f, -11.4f) })
            {
                for (float x = x0; x <= x1 + .01f; x += 2f) { WC(bo, "#c8a040", x, .5f, z, .08f, 1.0f, .08f); WS(bo, "#d8b050", x, 1.02f, z, .12f, .12f, .12f); }
                WB(bo, "#9a1a1a", (x0 + x1) / 2, .85f, z, x1 - x0, .05f, .05f);
            }
            // the main entrance: glass double doors (locked at night), push bars, a lit sign over them
            WB(bo, "#8a8a90", -13.8f, 1.2f, 1.17f, 2.8f, 2.4f, .04f);
            foreach (var x in new[] { -14.45f, -13.15f }) { WB(bo, "#14202c", x, 1.15f, 1.14f, 1.15f, 2.15f, .03f); WB(bo, "#b8b8c0", x, 1.05f, 1.1f, .8f, .05f, .05f); }
            Box(VR(-13.8f, 2.75f, 1.15f), new Vector3(SXw(-13.8f, 2.4f), .35f, .02f), new Color(1f, .35f, .25f), false, bo, cube, true);   // MAIN ENTRANCE
            WB(bo, "#5a1a1e", -13.8f, .01f, -.2f, 2.4f, .02f, 1.6f);   // a doormat
            // ---- party room
            var pr = Group("Party room", Vector3.zero, P);
            int k = 0; foreach (var tz in PARTY_ROOM_Z) foreach (var tx in PARTY_ROOM_X) PartyTable(pr, tx, tz, k++);
            WB(pr, "#e8e0d0", -24.95f, .45f, -13.72f, 1.6f, .9f, .9f);   // the cake table
            WC(pr, "#f0d8e0", -24.95f, 1.05f, -13.72f, .5f, .3f, .5f); WC(pr, "#e84a7a", -24.95f, 1.24f, -13.72f, .4f, .1f, .4f);
            for (int i = 0; i < 4; i++) WC(pr, "#fff8d0", -25.1f + i * .1f, 1.36f, -13.72f, .02f, .14f, .02f);
            for (int i = 0; i < 5; i++) WB(pr, PARTY_COLS[i % 6], -26.2f + (i % 3) * .3f, .15f + (i / 3) * .3f, -13.9f, .3f, .3f, .3f);   // presents
            for (int i = 0; i < 6; i++) WS(pr, PARTY_COLS[i % 6], -28.4f + (i % 2) * .3f, 2.2f + i * .15f, -13.8f + (i / 2) * .2f, .4f, .48f, .4f);
            DressPartyRoom(pr);   // pennant bunting, balloon strings, the cake's icing and flames, ribbons on the presents
            // ---- record arcade's south half: two more cabinets
            var an = Group("Record arcade (south)", Vector3.zero, P);
            int ci = 2; foreach (var x in new[] { -38.6f, -37.2f }) Cabinet(an, x, .6f, Mathf.PI, ci++);
            // ---- sound booth: the mixing desk, monitors, an amp rack, a speaker stack, foam on the walls
            var sb = Group("Sound booth", Vector3.zero, P);
            WB(sb, "#1e1e24", -27.67f, .45f, -22f, 1.3f, .9f, 2.8f); WB(sb, "#2a2a30", -27.6f, .93f, -22f, 1.2f, .06f, 2.6f);
            for (int i = 0; i < 12; i++)
            {
                float z = -23.1f + i * .2f;
                WB(sb, "#111", -27.45f, .97f, z, .5f, .02f, .03f);
                Box(VR(-27.45f + (i * 37 % 5) * .08f - .16f, .99f, z), new Vector3(.06f, .03f, .05f), Hex(i % 4 == 0 ? "#ff4a3a" : "#8ad8ff"), false, sb, cube, true);   // faders
            }
            foreach (var z in new[] { -23.6f, -20.4f }) { WB(sb, "#151518", -28.0f, 1.22f, z, .4f, .5f, .35f); WC(sb, "#333", -27.79f, 1.22f, z, .2f, .02f, .2f); }
            WB(sb, "#141418", -28.03f, 1.0f, -25.65f, .65f, 2.0f, 1.5f);
            for (int i = 0; i < 6; i++) Box(VR(-27.7f, .4f + i * .3f, -25.65f), new Vector3(.02f, .04f, SZw(-25.65f, 1.2f)), Hex(i % 2 == 0 ? "#3aff6a" : "#ffb03a"), false, sb, cube, true);
            WB(sb, "#151518", -27.0f, .9f, -18.6f, 1.2f, 1.8f, .6f);
            foreach (var y in new[] { .55f, 1.3f }) WC(sb, "#2a2a2e", -27.0f, y, -18.92f, .5f, .04f, .5f);
            foreach (var x in new[] { -27.4f, -22.3f }) WB(sb, "#2a2a34", x, 1.8f, -26.44f, 1.4f, 1.2f, .06f);   // acoustic foam
            WB(sb, "#2a2a34", -20.99f, 1.8f, -19.6f, .06f, 1.2f, 1.4f);
            WC(sb, "#333", -23.4f, .8f, -20.2f, .04f, 1.6f, .04f); WS(sb, "#222", -23.4f, 1.62f, -20.2f, .1f, .14f, .1f);   // a mic on a stand
            // ---- encore stage: stars over the platform
            var en = Group("Encore stage", Vector3.zero, P);
            BuildRockEncore(en);   // (NMLook.cs)
            for (int i = 0; i < 6; i++) WS(en, "#ffe070", -21.05f, 2.2f + (i % 2) * .5f, -32.0f + i * .5f, .05f, .2f, .2f, true);
            WB(en, "#2a1a3a", -24.6f, 3.3f, -35.44f, 6.0f, .2f, .06f);
            // ---- party pit (north end of the dining area): a carpeted area, two party tables, a mirror ball, two speakers
            var mp = Group("Party pit", Vector3.zero, P);
            float pcx = (PIT_X0 + PIT_X1) / 2, pcz = (PIT_Z0 + PIT_Z1) / 2, pw = PIT_X1 - PIT_X0, pd = PIT_Z1 - PIT_Z0;
            Skin(Box(VR(pcx, .004f, pcz), new Vector3(SXw(pcx, pw), .008f, SZw(pcz, pd)), Hex("#2a1e4a"), false, mp), Surf.Carpet, Color.white);   // the rock-star carpet (NMLook.cs)
            for (int i = 0; i < 40; i++)   // confetti in the carpet
                Box(VR(PIT_X0 + .3f + (i * 37 % 76) / 10f, .009f, PIT_Z0 + .3f + (i * 53 % 37) / 10f), new Vector3(.12f, .004f, .12f), Hex(PARTY_COLS[i % 6]), false, mp, PrimitiveType.Cylinder);
            // (no walls: a gold edge on the floor marks it)
            foreach (var pz in new[] { PIT_Z0, PIT_Z1 }) WB(mp, "#d8b020", pcx, .01f, pz, pw, .012f, .1f);
            foreach (var px in new[] { PIT_X0, PIT_X1 }) WB(mp, "#d8b020", px, .01f, pcz, .1f, .012f, pd);
            int pk = 3; foreach (var tx in PIT_TABLES_X) PartyTable(mp, tx, PIT_TABLE_Z, pk++);
            WC(mp, "#222", pcx, 3.6f, pcz, .02f, .8f, .02f); WS(mp, "#d8d8e8", pcx, 3.1f, pcz, .5f, .5f, .5f, true);
            foreach (var x in new[] { -17.9f, -2.8f }) { WB(mp, "#151518", x, .9f, -35.0f, .7f, 1.8f, .7f); WC(mp, "#2a2a2e", x, 1.2f, -34.63f, .4f, .04f, .4f); }
            // ---- freezer: the stock-sorting table, the cooling unit, frost
            var fz = Group("Freezer", Vector3.zero, P);
            WB(fz, "#a8b0b8", 9.65f, .45f, -22f, 1.2f, .9f, 2.2f); WB(fz, "#c8d0d8", 9.65f, .92f, -22f, 1.25f, .04f, 2.25f);
            WB(fz, "#6a7a8a", 9.65f, 1.1f, -22.7f, .5f, .3f, .4f); WB(fz, "#8a6a4a", 9.65f, 1.1f, -21.3f, .5f, .3f, .4f); WB(fz, "#d8d0c0", 9.65f, 1.08f, -22.0f, .4f, .25f, .35f);
            WB(fz, "#c8d0d8", 5.25f, 2.75f, -26.6f, 2.2f, .4f, .6f);
            for (int i = 0; i < 6; i++) WB(fz, "#3a4048", 4.4f + i * .34f, 2.75f, -26.28f, .2f, .3f, .02f);
            for (int i = 0; i < 8; i++) WB(fz, "#e8f4ff", 4.2f + i * .3f, 1.15f, -26.95f, .25f, 2.3f, .02f);   // the plastic strip curtain at the kitchen door
            // ---- manager's office: desk, chair, monitor, papers, a safe, a locker
            var mg = Group("Manager's office", Vector3.zero, P);
            WB(mg, "#5a3a22", 16.25f, .75f, -31f, 1.3f, .08f, 2.0f);
            foreach (var z in new[] { -31.9f, -30.1f }) WB(mg, "#4a2a18", 16.25f, .37f, z, 1.2f, .74f, .06f);
            WB(mg, "#2a2a2e", 16.95f, .45f, -31f, .45f, .08f, .45f); WB(mg, "#2a2a2e", 17.15f, .75f, -31f, .06f, .6f, .45f);
            WB(mg, "#cfc8b0", 16.55f, 1.0f, -31f, .3f, .4f, .5f); Box(VR(16.39f, 1.0f, -31f), new Vector3(.01f, .3f, .38f), new Color(.3f, .6f, 1f), false, mg, cube, true);
            WB(mg, "#f0ece0", 16.0f, .8f, -31.5f, .3f, .02f, .4f); WB(mg, "#f0ece0", 16.05f, .82f, -30.4f, .25f, .02f, .35f);
            WB(mg, "#3a3a40", 16.8f, .45f, -34.95f, .9f, .9f, .9f); WC(mg, "#c8c8c8", 16.33f, .55f, -34.95f, .12f, .02f, .12f);   // the safe
            Locker(mg, 10.65f, -31f, Mathf.PI / 2);
            // ---- VIP lounge: velvet booths on both walls, gold-edged tables, lamps, a mirror-ball chandelier
            var vp = Group("VIP lounge", Vector3.zero, P);
            foreach (var bz in VIP_Z)
                foreach (var (tx, wx) in new[] { (10.95f, 10.25f), (16.55f, 17.25f) })
                {
                    var bt = Group("VIP booth", Vector3.zero, vp);
                    WB(bt, "#1a1a1a", tx, .74f, bz, 1.1f, .06f, .9f); WB(bt, "#c8a040", tx, .71f, bz, 1.14f, .02f, .94f); WB(bt, "#333", tx, .37f, bz, .1f, .74f, .1f);
                    foreach (int sd in new[] { -1, 1 }) { WB(bt, "#6a1030", tx, .45f, bz + sd * .8f, 1.1f, .12f, .45f); WB(bt, "#4a0a22", tx, .85f, bz + sd * 1.05f, 1.1f, .8f, .12f); }
                    WB(bt, "#4a0a22", wx + (wx < 13 ? .06f : -.06f), 1.25f, bz, .1f, 1.4f, 2.3f);
                    Box(VR(tx, 2.6f, bz), new Vector3(.35f, .1f, .35f), new Color(1f, .7f, .45f), false, bt, PrimitiveType.Sphere, true);
                }
            WS(vp, "#e8d8ff", 13.75f, 2.8f, -22f, .45f, .45f, .45f, true);
            // ---- women's room: three stalls on the north wall, sinks and a mirror on the east wall (the men's, mirrored)
            var rf = Group("Women's room", Vector3.zero, P);
            foreach (var px in RESTF_PARTS) WB(rf, "#8a6a7a", px, 1, -46.95f, .05f, 2, 1.6f);
            foreach (var x in RESTF_STALLS)
            {
                WC(rf, "#eee", x, .22f, -47.25f, .4f, .44f, .5f); WB(rf, "#eee", x, .55f, -47.6f, .4f, .4f, .15f);   // toilet, cistern
                WB(rf, "#9a7a8a", x + .55f, 1, -46.15f, .4f, 1.8f, .04f);   // stall door (ajar)
            }
            WB(rf, "#d8d8d0", -18.75f, .85f, -42.25f, .8f, .1f, 3);
            foreach (var z in new[] { -43.25f, -42.25f, -41.25f }) WC(rf, "#fff", -18.8f, .82f, z, .5f, .12f, .4f);
            WB(rf, "#b8c4cc", -18.42f, 1.65f, -42.25f, .02f, 1, 3);   // mirror
            WC(rf, "#d8d0c8", -18.8f, .45f, -39.3f, .4f, .9f, .4f);   // a sanitary bin
            // ---- maintenance hatch: a steel hatch in the floor, hazard stripes, pipes overhead
            var hc = Group("Maintenance hatch", Vector3.zero, P);
            WC(hc, "#4a4a4e", 13.25f, .08f, -1.5f, 1.6f, .16f, 1.6f); WC(hc, "#3a3a3e", 13.25f, .17f, -1.5f, 1.35f, .04f, 1.35f);
            WC(hc, "#8a2a1a", 13.25f, .24f, -1.5f, .6f, .06f, .6f); WC(hc, "#3a3a3e", 13.25f, .26f, -1.5f, .45f, .06f, .45f);
            for (int i = 0; i < 8; i++) WB(hc, i % 2 == 0 ? "#d8b020" : "#1a1a1a", 12.2f + i * .3f, .005f, -2.65f, .3f, .01f, .2f);
            for (int i = 0; i < 8; i++) WB(hc, i % 2 == 0 ? "#d8b020" : "#1a1a1a", 12.2f + i * .3f, .005f, -.35f, .3f, .01f, .2f);
            foreach (var z in new[] { -4.9f, -4.5f }) WB(hc, "#5a5a5e", 13.25f, 2.65f, z, 8f, .14f, .14f);
            WB(hc, "#6a4a2a", 13.25f, 2.55f, .9f, 8f, .1f, .1f);
            for (int sp = 0; sp < 4; sp++) WB(hc, "#2a2a2e", 13.25f, .3f, -1.5f, .62f, .03f, .05f).transform.localRotation = Quaternion.Euler(0, sp * 45, 0);   // the hand wheel's spokes
            for (int bo = 0; bo < 12; bo++) { float ba = bo * Mathf.PI / 6; Box(V(13.25f + Mathf.Sin(ba) * .72f, .17f, -1.5f + Mathf.Cos(ba) * .72f), new Vector3(.05f, .03f, .05f), new Color(.6f, .6f, .62f), false, hc, PrimitiveType.Cylinder); }   // bolts round the rim
        }

        static readonly string[] PARTY_COLS = { "#d43", "#3a6", "#36c", "#db3", "#a4c", "#3cc" };

        // a party table: top, leg, plates, party hats, six chairs, and a lamp hanging over it
        void PartyTable(Transform par, float tx, float tz, int k)
        {
            var t = Group("Party table", Vector3.zero, par);
            WB(t, "#d8d4ca", tx, .75f, tz, 2.6f, .08f, 1.2f); WB(t, "#555", tx, .37f, tz, .12f, .74f, .12f);
            WB(t, "#b8b4aa", tx, .705f, tz, 2.62f, .03f, 1.22f);   // the table's edge banding
            foreach (int s in new[] { -1, 1 })   // two trestle legs with foot bars
            {
                WB(t, "#555", tx + s * .95f, .37f, tz, .08f, .72f, .08f);
                WB(t, "#444", tx + s * .95f, .03f, tz, .1f, .06f, .9f);
            }
            WB(t, "#444", tx, .2f, tz, 1.9f, .05f, .05f);   // and a stretcher between them
            for (int p = 0; p < 4; p++)
            {
                float px = tx - .9f + p * .6f;
                // (plates and hats on the far half only: the near half is where the busing task builds its tub and dishes)
                WC(t, "#f4f4f4", px, .8f, tz - .3f, .28f, .02f, .28f);
                Box(V(px, .98f, tz - .5f), new Vector3(.14f, .15f, .14f), Hex(PARTY_COLS[(k + p) % 6]), false, t, PrimitiveType.Capsule);   // party hat
            }
            // six chairs, three a side, each facing the table (its back on the far side)
            foreach (int s in new[] { -1, 1 }) for (int c = 0; c < 3; c++) PartyChair(t, tx - .8f + c * .8f, tz + s * .9f, s > 0 ? 0 : 180, Hex(PARTY_COLS[(k + c + (s > 0 ? 3 : 0)) % 6]));
            Box(V(tx, 3.55f, tz), new Vector3(.02f, .45f, .02f), Hex("#222"), false, t, PrimitiveType.Cylinder);
            Box(V(tx, 3.1f, tz), new Vector3(.5f, .12f, .5f), new Color(1f, .85f, .55f), false, t, PrimitiveType.Sphere, true);   // pendant lamp
        }

        // a party chair: chrome legs, a coloured moulded seat and back. Its front faces local +Z.
        void PartyChair(Transform par, float x, float z, float yaw, Color seat)
        {
            var ch = Group("Chair", V(x, z), par, yaw);
            var chrome = new Color(.72f, .74f, .78f);
            Box(new Vector3(0, .45f, 0), new Vector3(.44f, .05f, .42f), seat, false, ch);
            Box(new Vector3(0, .47f, .01f), new Vector3(.4f, .03f, .38f), Color.Lerp(seat, Color.white, .15f), false, ch, PrimitiveType.Sphere);   // the seat's dished top
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                Box(new Vector3(sx * .18f, .21f, sz * .17f), new Vector3(.03f, .21f, .03f), chrome, false, ch, PrimitiveType.Cylinder);
            foreach (int sx in new[] { -1, 1 }) Box(new Vector3(sx * .18f, .65f, -.2f), new Vector3(.03f, .2f, .03f), chrome, false, ch, PrimitiveType.Cylinder);   // the back's uprights
            var back = Box(new Vector3(0, .78f, -.21f), new Vector3(.42f, .26f, .04f), seat, false, ch); back.transform.localRotation = Quaternion.Euler(-8, 0, 0);
            Box(new Vector3(0, .1f, 0), new Vector3(.36f, .02f, .02f), chrome, false, ch);   // a foot rail
        }

        // the kitchen's detail (old-layout web coordinates, like the rest of the kitchen). The cooking line runs along the
        // south wall (its front faces north, at z -25.2); the stations (dough 9.2, oven 10.5, sauce 12.3, sink 15,
        // cheese 16.6) and the pizza station in the middle of the prep island stay clear.
        void DressKitchen(Transform kt)
        {
            var steel = new Color(.72f, .74f, .78f); var dark = Hex("#2a2c30");
            const float FRONT = -25.195f;
            // the cooking line's cupboard doors, handles and kick plate
            foreach (float dx in new[] { 8.6f, 9.2f, 11.5f, 12.1f, 12.7f, 13.3f, 13.9f, 14.5f, 15.1f, 15.7f, 17.45f })
            {
                WB(kt, "#7e848c", dx, .47f, FRONT, .55f, .7f, .01f);
                Box(V(dx, .74f, FRONT + .02f), new Vector3(.3f, .025f, .025f), steel, false, kt);
            }
            WB(kt, "#22242a", 13, .05f, FRONT + .01f, 9.6f, .1f, .01f);
            WB(kt, "#9aa0a8", 13, 1.2f, -25.98f, 9.6f, .5f, .02f);   // a steel splashback up the wall
            // the oven under the hob: a dark door with a glowing window, a bar handle and four knobs
            WB(kt, "#34373c", 10.5f, .47f, FRONT, 1.15f, .75f, .012f);
            Box(V(10.5f, .46f, FRONT + .012f), new Vector3(1.0f, .28f, .01f), new Color(1f, .45f, .12f), false, kt, PrimitiveType.Cube, true);
            Box(V(10.5f, .72f, FRONT + .035f), new Vector3(1.2f, .03f, .03f), steel, false, kt);
            for (int kn = 0; kn < 4; kn++) Box(V(10.05f + kn * .3f, .86f, FRONT + .02f), new Vector3(.06f, .015f, .06f), Hex("#111"), false, kt, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(90, 0, 0);
            for (int g = 0; g < 2; g++)   // burner grates on the hob, either side of the glow
                foreach (float gz in new[] { -25.75f, -25.45f }) Box(V(10.0f + g * 1.0f, .975f, gz), new Vector3(.3f, .01f, .3f), Hex("#0d0d0f"), false, kt, PrimitiveType.Cylinder);
            // a twin-basket fryer between the sauce and the sink
            Box(V(13.6f, 1.0f, -25.65f), new Vector3(.6f, .12f, .55f), steel, false, kt);
            Box(V(13.6f, 1.06f, -25.65f), new Vector3(.5f, .01f, .45f), Hex("#9a6a18"), false, kt);   // the oil
            Box(V(13.6f, 1.25f, -25.9f), new Vector3(.6f, .4f, .03f), steel, false, kt);
            foreach (float fx in new[] { -.13f, .13f })
            {
                Box(V(13.6f + fx, 1.12f, -25.65f), new Vector3(.22f, .1f, .32f), Hex("#3a3a3e"), false, kt);   // a basket
                Box(V(13.6f + fx, 1.16f, -25.32f), new Vector3(.03f, .03f, .3f), Hex("#111"), false, kt);       // its handle
            }
            // the sink's gooseneck tap, two handles, a divider and a drying rack of plates
            Box(V(15f, 1.12f, -25.85f), new Vector3(.04f, .17f, .04f), steel, false, kt, PrimitiveType.Cylinder);
            Box(V(15f, 1.3f, -25.77f), new Vector3(.035f, .1f, .035f), steel, false, kt, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(90, 0, 0);
            Box(V(15f, 1.26f, -25.69f), new Vector3(.035f, .05f, .035f), steel, false, kt, PrimitiveType.Cylinder);
            foreach (float tx in new[] { -.13f, .13f }) Box(V(15f + tx, 1.0f, -25.85f), new Vector3(.06f, .06f, .06f), tx < 0 ? new Color(.85f, .2f, .2f) : new Color(.2f, .4f, .9f), false, kt, PrimitiveType.Sphere);
            Box(V(15f, .96f, -25.6f), new Vector3(.02f, .06f, .6f), steel, false, kt);
            Box(V(15.75f, .97f, -25.65f), new Vector3(.32f, .02f, .4f), Hex("#5a6068"), false, kt);
            for (int pl = 0; pl < 5; pl++) Box(V(15.62f + pl * .065f, 1.08f, -25.65f), new Vector3(.24f, .006f, .24f), new Color(.95f, .95f, .93f), false, kt, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(0, 0, 90);
            // the cheese fridge: two steel doors with long handles, a vent grille and a temperature readout
            foreach (int sd in new[] { -1, 1 })
            {
                WB(kt, "#a2a8b0", 16.6f + sd * .27f, 1.0f, -24.84f, .52f, 1.6f, .01f);
                Box(V(16.6f + sd * .06f, 1.1f, -24.81f), new Vector3(.03f, .3f, .03f), steel, false, kt, PrimitiveType.Cylinder);
            }
            WB(kt, "#22242a", 16.6f, 1.9f, -24.84f, 1.0f, .14f, .01f);
            for (int vg = 0; vg < 3; vg++) WB(kt, "#5a6068", 16.6f, 1.86f + vg * .04f, -24.835f, .9f, .012f, .01f);
            Box(V(16.95f, 1.9f, -24.83f), new Vector3(.1f, .05f, .01f), new Color(.3f, 1f, .5f), false, kt, PrimitiveType.Cube, true);
            // a stand mixer at the dough end
            Box(V(8.6f, 1.0f, -25.75f), new Vector3(.22f, .1f, .34f), Hex("#c8282e"), false, kt);
            Box(V(8.6f, 1.22f, -25.88f), new Vector3(.13f, .36f, .13f), Hex("#c8282e"), false, kt);
            Box(V(8.6f, 1.42f, -25.75f), new Vector3(.15f, .15f, .36f), Hex("#c8282e"), false, kt, PrimitiveType.Capsule).transform.localRotation = Quaternion.Euler(90, 0, 0);
            Box(V(8.6f, 1.1f, -25.66f), new Vector3(.24f, .08f, .24f), steel, false, kt, PrimitiveType.Cylinder);
            // the hood: filter panels on its face and a lit strip underneath
            for (int fp = 0; fp < 6; fp++)
            {
                float hx = 9.0f + fp * 1.6f;
                WB(kt, "#5a6068", hx, 2.55f, -25.07f, 1.4f, .32f, .01f);
                for (int sl = 0; sl < 4; sl++) WB(kt, "#3a3f45", hx, 2.45f + sl * .065f, -25.065f, 1.3f, .015f, .01f);
            }
            Box(V(13f, 2.29f, -25.45f), new Vector3(MXw(13f, -25.45f, 9f), .02f, .06f), new Color(1f, .95f, .85f), false, kt, PrimitiveType.Cube, true);
            // the prep island: drawers and cupboards on both long sides
            foreach (int sd in new[] { -1, 1 })
                for (int dw = 0; dw < 4; dw++)
                {
                    float ix = 11.95f + dw * .7f, iz = -21.8f + sd * .555f;
                    WB(kt, "#7e848c", ix, .72f, iz, .6f, .2f, .01f);
                    WB(kt, "#7e848c", ix, .33f, iz, .6f, .5f, .01f);
                    Box(V(ix, .72f, iz + sd * .02f), new Vector3(.22f, .02f, .02f), steel, false, kt);
                    Box(V(ix, .52f, iz + sd * .02f), new Vector3(.22f, .02f, .02f), steel, false, kt);
                }
            // the pantry door's handle and name plate
            Box(V(17.02f, 1.1f, -19.0f), new Vector3(.03f, .3f, .03f), steel, false, kt, PrimitiveType.Cylinder);
            Box(V(17.02f, 1.85f, -19.4f), new Vector3(.01f, .1f, .35f), new Color(.9f, .88f, .8f), false, kt);
        }

        // ---- the pirate cove (old-layout web coordinates; the platform's front faces west, into the dining area) ----
        void DressPirateCove(Transform dn)
        {
            var wood = Hex("#5a3c22"); var dark = Hex("#2a1a0c"); var gold = new Color(1f, .8f, .3f); var rope = Hex("#c8a870");
            for (int i = 0; i < 8; i++) WB(dn, "#2a1a0c", 6.95f, .505f, -29.7f + i * .34f, 2.08f, .01f, .02f);   // the deck's plank lines
            float[] pz = { -29.65f, -28.95f, -28.05f, -27.35f };
            for (int i = 0; i < pz.Length; i++)   // a rope rail along the front edge, sagging between posts
            {
                WC(dn, "#4a3018", 5.98f, .8f, pz[i], .08f, .6f, .08f); WS(dn, "#4a3018", 5.98f, 1.12f, pz[i], .1f, .08f, .1f);
                if (i < pz.Length - 1)
                {
                    float mz = (pz[i] + pz[i + 1]) / 2;
                    Rope(V(5.98f, 1.06f, pz[i]), V(5.98f, .96f, mz), .012f, rope, dn); Rope(V(5.98f, .96f, mz), V(5.98f, 1.06f, pz[i + 1]), .012f, rope, dn);
                }
            }
            // a ship's wheel on a post, facing the room
            var w = Group("Ship's wheel", V(7.3f, .5f, -29.35f), dn, -90f);
            Box(new Vector3(0, .35f, 0), new Vector3(.1f, .7f, .1f), dark, false, w);
            var wh = Group("Wheel", new Vector3(0, .95f, .08f), w);
            Box(Vector3.zero, new Vector3(.12f, .04f, .12f), wood, false, wh, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(90, 0, 0);
            for (int s = 0; s < 8; s++)
            {
                var sp = Box(Vector3.zero, new Vector3(.03f, .84f, .03f), wood, false, wh); sp.transform.localRotation = Quaternion.Euler(0, 0, s * 22.5f);
                float a = s * 45 * Mathf.Deg2Rad;
                var hd = Box(new Vector3(Mathf.Sin(a) * .47f, Mathf.Cos(a) * .47f, 0), new Vector3(.04f, .06f, .04f), wood, false, wh, PrimitiveType.Capsule); hd.transform.localRotation = Quaternion.Euler(0, 0, -s * 45);   // handles
            }
            for (int s = 0; s < 16; s++)   // the rim
            {
                float a = (s + .5f) * 22.5f * Mathf.Deg2Rad;
                var rm = Box(new Vector3(Mathf.Sin(a) * .33f, Mathf.Cos(a) * .33f, 0), new Vector3(.13f, .05f, .05f), wood, false, wh); rm.transform.localRotation = Quaternion.Euler(0, 0, -(s + .5f) * 22.5f + 90);
            }
            // a treasure chest, lid propped open, gold spilling out
            var ch = Group("Treasure chest", V(7.45f, .5f, -27.55f), dn, -90f);
            Box(new Vector3(0, .17f, 0), new Vector3(.62f, .34f, .4f), wood, false, ch);
            var lid = Group("Lid", new Vector3(0, .34f, -.2f), ch); lid.localRotation = Quaternion.Euler(-60, 0, 0);
            Box(new Vector3(0, 0, .2f), new Vector3(.4f, .31f, .4f), wood, false, lid, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(0, 0, 90);
            foreach (float bx in new[] { -.22f, .22f }) Box(new Vector3(bx, .17f, 0), new Vector3(.04f, .35f, .41f), new Color(.8f, .64f, .24f), false, ch);   // brass bands
            Box(new Vector3(0, .26f, .205f), new Vector3(.07f, .09f, .02f), gold, false, ch);   // the lock
            for (int c = 0; c < 9; c++) Box(new Vector3(-.22f + (c % 5) * .11f, .35f + (c / 5) * .03f, -.05f + (c % 3) * .07f), new Vector3(.12f, .05f, .12f), gold, false, ch, PrimitiveType.Sphere, c % 4 == 0);   // a heap of coins
            for (int c = 0; c < 6; c++) Box(new Vector3(.36f + (c % 3) * .07f, .01f, .1f + c * .04f), new Vector3(.05f, .008f, .05f), gold, false, ch, PrimitiveType.Cylinder);   // and a few spilt on the deck
            // a barrel with iron hoops, and an anchor on the wall
            WC(dn, "#6a4628", 7.6f, .9f, -28.45f, .5f, .8f, .5f);
            foreach (float hy in new[] { .62f, .9f, 1.18f }) WC(dn, "#2a2a2a", 7.6f, hy, -28.45f, .52f, .04f, .52f);
            var an = Group("Anchor", V(7.96f, 1.9f, -27.6f), dn, -90f);
            Box(new Vector3(0, 0, 0), new Vector3(.07f, .8f, .04f), Hex("#3a3e44"), false, an);
            Box(new Vector3(0, .33f, 0), new Vector3(.4f, .06f, .04f), Hex("#3a3e44"), false, an);
            Box(new Vector3(0, .46f, 0), new Vector3(.14f, .14f, .03f), Hex("#3a3e44"), false, an, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(90, 0, 0);
            foreach (int sd in new[] { -1, 1 }) { var arm = Box(new Vector3(sd * .17f, -.33f, 0), new Vector3(.06f, .36f, .04f), Hex("#3a3e44"), false, an); arm.transform.localRotation = Quaternion.Euler(0, 0, sd * 55); }
            // the curtains: deep folds, gold tie-backs, a valance with a fringe; and a frame round the sign
            foreach (float cz in new[] { -27.15f, -29.85f })
            {
                for (int f = 0; f < 4; f++) WC(dn, "#3a1050", 6.1f + ((f % 2) * 2 - 1) * .08f, 1.6f, cz - .12f + f * .08f, .1f, 3.2f, .1f);
                WC(dn, "#e8c040", 6.1f, 1.2f, cz, .56f, .06f, .36f);
            }
            WB(dn, "#4a1a66", 6.1f, 3.3f, -28.5f, .3f, .35f, 3.2f);
            for (int f = 0; f < 24; f++) WB(dn, "#e8c040", 6.0f, 3.08f, -30.05f + f * .13f, .02f, .1f, .02f);
            Box(V(7.95f, 3.0f, -28.5f), new Vector3(.03f, .62f, MZw(7.95f, -28.5f, 2.52f)), dark, false, dn);
        }

        // ---- the arcade's prize counter: a shelf of plush prizes behind it, a ticket dispenser, a lit sign ----
        void DressPrizeCounter(Transform ar)
        {
            WB(ar, "#2a1a10", 15.2f, 1.55f, -34.85f, 2.4f, .04f, .3f); WB(ar, "#2a1a10", 15.2f, 2.05f, -34.85f, 2.4f, .04f, .3f);
            for (int i = 0; i < 12; i++)
            {
                float px = 14.15f + (i % 6) * .42f, py = i < 6 ? 1.68f : 2.18f;
                WS(ar, PARTY_COLS[(i * 5) % 6], px, py, -34.85f, .2f, .24f, .18f); WS(ar, PARTY_COLS[(i * 5) % 6], px, py + .17f, -34.85f, .15f, .14f, .14f);   // a little plush
                WS(ar, "#111", px - .03f, py + .19f, -34.78f, .02f, .02f, .01f); WS(ar, "#111", px + .03f, py + .19f, -34.78f, .02f, .02f, .01f);
            }
            WB(ar, "#c8281e", 14.15f, 1.3f, -34.4f, .2f, .2f, .2f); WB(ar, "#f0e0a0", 14.15f, 1.22f, -34.29f, .1f, .03f, .02f);   // the ticket dispenser
            Box(V(15.2f, 2.5f, -34.9f), new Vector3(1.2f, .3f, .03f), new Color(1f, .85f, .2f), false, ar, PrimitiveType.Cube, true);   // PRIZES
        }

        // ---- Parts & Service: uprights and lips on the shelving, the workbench's vice, tools and lamp ----
        void DressPartsRoom(Transform pt)
        {
            WB(pt, "#4a3a26", -17.55f, 1.2f, -22f, .7f, 2.4f, .08f);   // a middle upright
            for (int r = 0; r < 3; r++) WB(pt, "#d8b020", -17.2f, .63f + r * .75f, -22f, .02f, .04f, 6f);   // yellow shelf edges
            for (int i = 0; i < 9; i++) WB(pt, "#f0ece0", -17.19f, .58f + (i % 3) * .75f, -24.6f + (i / 3) * 2.2f, .01f, .04f, .14f);   // bin labels
            var steel = new Color(.6f, .62f, .66f);
            Box(V(-12.0f, 1.0f, -21.75f), new Vector3(.18f, .12f, .12f), Hex("#2a4a8a"), false, pt);   // a vice on the bench's corner
            Box(V(-12.0f, 1.08f, -21.68f), new Vector3(.2f, .04f, .03f), steel, false, pt);
            Box(V(-12.0f, 1.0f, -21.6f), new Vector3(.015f, .015f, .22f), steel, false, pt, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(0, 90, 90);
            Box(V(-13.9f, .93f, -22.0f), new Vector3(.25f, .02f, .05f), steel, false, pt);   // a spanner
            Box(V(-13.6f, .93f, -21.9f), new Vector3(.03f, .03f, .22f), Hex("#d82020"), false, pt);   // a screwdriver
            Box(V(-13.6f, .93f, -21.75f), new Vector3(.01f, .01f, .1f), steel, false, pt);
            Box(V(-12.6f, .94f, -22.5f), new Vector3(.04f, .04f, .3f), Hex("#6a4a2a"), false, pt);   // a hammer
            Box(V(-12.6f, .95f, -22.65f), new Vector3(.12f, .05f, .05f), steel, false, pt);
            // an angled work lamp
            Box(V(-14.0f, .93f, -22.55f), new Vector3(.14f, .02f, .14f), Hex("#1a1a1a"), false, pt, PrimitiveType.Cylinder);
            Rope(V(-14.0f, .94f, -22.55f), V(-13.85f, 1.35f, -22.5f), .012f, Hex("#1a1a1a"), pt);
            Rope(V(-13.85f, 1.35f, -22.5f), V(-13.55f, 1.4f, -22.35f), .012f, Hex("#1a1a1a"), pt);
            Box(V(-13.5f, 1.33f, -22.32f), new Vector3(.14f, .1f, .14f), Hex("#1a1a1a"), false, pt, PrimitiveType.Sphere);
            Box(V(-13.5f, 1.28f, -22.32f), new Vector3(.1f, .02f, .1f), new Color(1f, .9f, .7f), false, pt, PrimitiveType.Cylinder, true);
        }

        // ---- the generator: a skid frame, cooling fins, a control panel with gauges, an exhaust, a fuel tank, cables ----
        void DressGenerator(Transform gn)
        {
            var frame = Hex("#2a2a2c"); var steel = new Color(.55f, .57f, .6f);
            WB(gn, "#2a2a2c", -22, .04f, -18.4f, 3.8f, .08f, 1.75f);   // the skid
            foreach (int sd in new[] { -1, 1 }) for (int f = 0; f < 10; f++) WB(gn, "#2e3e2e", -22 + sd * 1.81f, .4f + f * .1f, -18.4f, .03f, .04f, 1.3f);   // cooling fins on both ends
            WB(gn, "#1e1e22", -23.3f, 1.1f, -17.58f, .7f, .5f, .03f);   // the control panel
            for (int gg = 0; gg < 3; gg++)
            {
                WC(gn, "#e8e4d8", -23.5f + gg * .2f, 1.2f, -17.56f, .12f, .01f, .12f).transform.localRotation = Quaternion.Euler(90, 0, 0);
                Box(V(-23.5f + gg * .2f, 1.2f, -17.55f), new Vector3(.005f, .045f, .004f), Hex("#c81e1e"), false, gn).transform.localRotation = Quaternion.Euler(0, 0, -30 + gg * 35);
            }
            for (int l = 0; l < 3; l++) Box(V(-23.5f + l * .2f, .98f, -17.56f), new Vector3(.04f, .04f, .02f), l == 0 ? new Color(.2f, 1f, .3f) : l == 1 ? new Color(1f, .7f, .1f) : new Color(1f, .2f, .15f), false, gn, PrimitiveType.Sphere, true);
            Box(V(-22.95f, 1.05f, -17.55f), new Vector3(.08f, .08f, .04f), Hex("#c81e1e"), false, gn, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(90, 0, 0);   // the big red stop button
            WC(gn, "#3a3a3a", -21.0f, 1.95f, -18.9f, .18f, .5f, .18f); WC(gn, "#2a2a2a", -21.0f, 2.22f, -18.9f, .22f, .06f, .22f);   // the exhaust stack
            // the day tank: a cylinder on its side, on two cradles, a fuel line to the generator
            var tk = Box(V(-24.9f, .55f, -18.4f), new Vector3(.7f, .6f, .7f), Hex("#8a1a1a"), false, gn, PrimitiveType.Cylinder); tk.transform.localRotation = Quaternion.Euler(90, 0, 0);
            foreach (float cz in new[] { -18.85f, -17.95f }) WB(gn, "#2a2a2c", -24.9f, .14f, cz, .6f, .28f, .08f);
            Rope(V(-24.9f, .9f, -18.4f), V(-23.82f, .7f, -18.4f), .015f, Hex("#111"), gn);
            // heavy cables off the back, up into the ceiling
            for (int c = 0; c < 3; c++) Rope(V(-21.4f + c * .2f, 1.7f, -19.2f), V(-21.4f + c * .2f, 2.9f, -19.6f), .025f, Hex("#151515"), gn);
            // hazard stripes on the floor round it
            for (int s = 0; s < 16; s++) WB(gn, s % 2 == 0 ? "#d8b020" : "#1a1a1a", -24.1f + s * .28f, .005f, -17.35f, .28f, .01f, .12f);
            Box(V(-20.0f, .35f, -17.5f), new Vector3(.16f, .5f, .16f), Hex("#c81e1e"), false, gn, PrimitiveType.Capsule);   // a fire extinguisher
            Box(V(-20.0f, .65f, -17.5f), new Vector3(.06f, .05f, .1f), Hex("#1a1a1a"), false, gn);
        }

        // ---- the back alley: a proper dumpster, tied bags, puddles, a drainpipe, a pallet ----
        void DressAlley(Transform al)
        {
            var green = Hex("#2f5a3a");
            foreach (int sd in new[] { -1, 1 })
            {
                var lid = WB(al, "#1e3a26", 23.2f + sd * .6f, 1.4f, -19.9f, 1.15f, .05f, 1.2f); lid.transform.localRotation = Quaternion.Euler(sd * 4, 0, 0);   // two lids, not quite shut
                WB(al, "#24442c", 23.2f + sd * 1.25f, .9f, -19.9f, .08f, .12f, .5f);   // the lifting pockets
            }
            WB(al, "#5a3a20", 23.2f, .35f, -20.46f, 2.2f, .4f, .01f);   // rust streaks
            foreach (float wx in new[] { 22.2f, 24.2f }) foreach (float wz in new[] { -20.3f, -19.5f }) Box(V(wx, .07f, wz), new Vector3(.14f, .07f, .14f), Hex("#111"), false, al, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(90, 0, 0);
            for (int i = 0; i < 4; i++) WC(al, "#151515", 25.1f - i * .35f, .5f, -20.4f + (i % 2) * .2f, .08f, .12f, .08f);   // the bags' tied necks
            foreach (var (px, pz, r) in new[] { (22.4f, -17.5f, .9f), (24.6f, -15.2f, .6f), (23.6f, -13.4f, 1.1f) })
                Box(V(px, .006f, pz), new Vector3(r, .004f, r * .7f), new Color(.08f, .09f, .1f), false, al, PrimitiveType.Cylinder);   // puddles
            WC(al, "#3a3e44", 25.3f, 2.0f, -17.0f, .1f, 4f, .1f); WC(al, "#3a3e44", 25.3f, .1f, -16.85f, .14f, .1f, .3f);   // a drainpipe by the lamp post
            for (int b = 0; b < 3; b++) WB(al, "#8a6a40", 24.2f, .05f + b * .09f, -16.0f, 1.0f, .03f, 1.2f);   // a pallet
            for (int b = 0; b < 3; b++) WB(al, "#7a5a34", 23.8f + b * .4f, .03f, -16.0f, .08f, .06f, 1.2f);
        }

        // ---- the party room: pennant bunting, strings on the balloons, icing and lit candles, ribbons on the presents (new coordinates, raw) ----
        void DressPartyRoom(Transform pr)
        {
            for (int i = 0; i < 27; i++)
            {
                float bu = i / 26f, bx = -28.5f + bu * 7.15f, by = 2.9f - Mathf.Sin(bu * Mathf.PI) * .35f;
                var pa = VR(bx, by, -14.0f);
                if (i < 26) { float nu = (i + 1) / 26f; Rope(pa, VR(-28.5f + nu * 7.15f, 2.9f - Mathf.Sin(nu * Mathf.PI) * .35f, -14.0f), .006f, Hex("#e8e4d8"), pr); }
                Pennant(pa, .3f, .38f, Hex(PARTY_COLS[i % 6]), pr);
            }
            var weight = VR(-28.25f, .04f, -13.5f);
            Box(weight, new Vector3(.12f, .04f, .12f), Hex("#d8b050"), false, pr, PrimitiveType.Cylinder);
            for (int i = 0; i < 6; i++) Rope(VR(-28.4f + (i % 2) * .3f, 2.2f + i * .15f - .25f, -13.8f + (i / 2) * .2f), weight + Vector3.up * .05f, .004f, Hex("#e8e4d8"), pr);
            for (int d = 0; d < 10; d++) { float da = d * Mathf.PI / 5; WC(pr, "#fff0f6", -24.95f + Mathf.Sin(da) * .24f, 1.12f, -13.72f + Mathf.Cos(da) * .24f, .06f, .12f, .06f); }   // icing drips
            for (int i = 0; i < 4; i++) WS(pr, "#ffb040", -25.1f + i * .1f, 1.46f, -13.72f, .03f, .05f, .03f, true);   // the candles' flames
            for (int i = 0; i < 5; i++)
            {
                float gx = -26.2f + (i % 3) * .3f, gy = .15f + (i / 3) * .3f;
                WB(pr, "#f8f4e8", gx, gy, -13.9f, .31f, .31f, .05f); WB(pr, "#f8f4e8", gx, gy, -13.9f, .05f, .31f, .31f);   // ribbons
                WS(pr, "#f8f4e8", gx, gy + .17f, -13.9f, .12f, .06f, .08f);   // a bow
            }
        }

        // wall art (posters, menus, neon): web x, y, z, which wall ('x' = a wall along z, facing +/-x), width, height, colour
        static readonly (float x, float y, float z, char ax, float w, float h, string col, bool glow)[] WALL_ART =
        {
            (-7.95f, 2.4f, -19.2f, 'x', 1.0f, 1.3f, "#c84a3a", false), (-7.95f, 2.4f, -22.4f, 'x', 1.0f, 1.3f, "#3a7ac8", false), (-7.95f, 2.4f, -25.4f, 'x', 1.0f, 1.3f, "#d8b83a", false),
            (7.95f, 2.4f, -19.6f, 'x', 1.0f, 1.3f, "#4ab86a", false), (7.95f, 2.4f, -21.6f, 'x', 1.0f, 1.3f, "#a84ac8", false),
            (-6.0f, 2.6f, -17.55f, 'z', 1.6f, .7f, "#ff5aa0", true), (0, 2.6f, -17.55f, 'z', 2.0f, .8f, "#5ad8ff", true),
            (9.8f, 2.4f, -26.05f, 'z', 1.2f, .9f, "#ff4ad0", true), (16.2f, 2.4f, -26.05f, 'z', 1.2f, .9f, "#4affb0", true), (12.4f, 2.6f, -34.95f, 'z', 2.0f, .6f, "#ffd84a", true),
            (-9.2f, 2.0f, -6.0f, 'x', .8f, 1.0f, "#8a6a4a", false), (-9.2f, 2.0f, -11.8f, 'x', .8f, 1.0f, "#4a6a8a", false),
            (9.2f, 2.0f, -7.5f, 'x', .8f, 1.0f, "#8a4a4a", false), (9.2f, 2.0f, -10.8f, 'x', .8f, 1.0f, "#4a8a5a", false),
            (-16.0f, 2.2f, -17.45f, 'z', 1.0f, .7f, "#b8a070", false), (16.0f, 2.2f, -17.45f, 'z', 1.0f, .7f, "#70a0b8", false), (-1.0f, 2.2f, -14.3f, 'z', 1.4f, .8f, "#c8c0a0", false),
            (-8.05f, 1.7f, -31.5f, 'x', .4f, .5f, "#d8d8d8", false), (-10.5f, 2.0f, -25.95f, 'z', .9f, .6f, "#6a8a9a", false),
            (-25.95f, 2.0f, -16.5f, 'x', 1.2f, .8f, "#e8c840", false),
            (16.4f, 2.0f, -17.6f, 'z', .7f, .9f, "#d8d0b8", false), (17.95f, 2.0f, -21.0f, 'x', .6f, .8f, "#e8e0c8", false), (8.05f, 2.0f, -20.2f, 'x', .7f, .5f, "#c8b890", false), (25.95f, 2.4f, -18.0f, 'x', 1.6f, 1.0f, "#6a5a8a", false),
        };

        void BuildDecor(Transform P)
        {
            var root = Group("Decor", Vector3.zero, P);
            int n = 0;
            foreach (var d0 in decor)
            {
                n++;
                var g = Group(d0.kind, Vector3.zero, root);   // each piece in its own group, so the map editor can move it (NMMapEdits.cs)
                // each piece is built where its room now is (so a piece's parts never split between two rooms)
                raw = false; var d = d0; var mc = d0.raw ? new Vector2(d0.x, d0.z) : Mv(d0.x, d0.z); d.x = mc.x; d.z = mc.y; raw = true;
                switch (d.kind)
                {
                    case "party": PartyTable(g, d.x, d.z, n); break;
                    case "cafe":
                        WC(g, "#e8e0d0", d.x, .74f, d.z, .9f, .04f, .9f); WC(g, "#555", d.x, .37f, d.z, .08f, .74f, .08f);
                        foreach (int s in new[] { -1, 1 })   // two chairs, along the long side of the footprint
                            if (d.w >= d.d) { WB(g, "#3a4a8a", d.x + s * .6f, .45f, d.z, .4f, .06f, .4f); WB(g, "#3a4a8a", d.x + s * .78f, .7f, d.z, .05f, .5f, .4f); }
                            else { WB(g, "#3a4a8a", d.x, .45f, d.z + s * .6f, .4f, .06f, .4f); WB(g, "#3a4a8a", d.x, .7f, d.z + s * .78f, .4f, .5f, .05f); }
                        WC(g, "#c33", d.x - .15f, .82f, d.z, .1f, .16f, .1f);
                        break;
                    case "ride":
                        WB(g, "#444", d.x, .15f, d.z, d.w, .3f, d.d);
                        WS(g, "#e84a3a", d.x, .75f, d.z, .55f, .9f, .55f); WS(g, "#f8f0c0", d.x, 1.15f, d.z + .2f, .3f, .3f, .2f);
                        WS(g, "#ffd84a", d.x, 1.4f, d.z, .15f, .15f, .15f, true);
                        break;
                    case "plant":
                        WC(g, "#8a4a2a", d.x, .25f, d.z, .45f, .5f, .45f);
                        WS(g, "#2f7a3a", d.x, .85f, d.z, .75f, .8f, .75f); WS(g, "#3a9a4a", d.x + .1f, 1.25f, d.z, .45f, .5f, .45f);
                        WC(g, "#9a5a34", d.x, .5f, d.z, .5f, .06f, .5f); WC(g, "#2a1a10", d.x, .52f, d.z, .42f, .02f, .42f);   // the pot's rim and the soil
                        for (int lf = 0; lf < 9; lf++)   // long leaves arching out
                        {
                            var leaf = Box(V(d.x, .95f + (lf % 3) * .12f, d.z), new Vector3(.1f, .55f, .03f), Hex(lf % 2 == 0 ? "#2f7a3a" : "#4aa858"), false, g, PrimitiveType.Sphere);
                            leaf.transform.localRotation = Quaternion.Euler(35 + (lf % 3) * 12, lf * 40 + n * 13, 0);
                        }
                        break;
                    case "bin":
                        WC(g, "#3a4a3a", d.x, .4f, d.z, d.w * .9f, .8f, d.d * .9f); WC(g, "#2a3a2a", d.x, .82f, d.z, d.w, .05f, d.d);
                        WC(g, "#111", d.x, .855f, d.z, d.w * .86f, .02f, d.d * .86f);   // the bin bag's lip
                        WS(g, "#2a3a2a", d.x, .87f, d.z, d.w * .95f, .18f, d.d * .95f);   // a domed lid with a swing flap
                        WB(g, "#1a1a1a", d.x, .9f, d.z + d.d * .3f, d.w * .4f, .1f, .02f);
                        for (int rb = 0; rb < 6; rb++) { float ra = rb * Mathf.PI / 3; WB(g, "#324232", d.x + Mathf.Sin(ra) * d.w * .45f, .4f, d.z + Mathf.Cos(ra) * d.d * .45f, .03f, .76f, .03f); }   // ribs
                        break;
                    case "crate":
                        {
                            WB(g, "#7a5a32", d.x, d.w * .4f, d.z, d.w, d.w * .8f, d.d);
                            var top = WB(g, "#8a6a3a", d.x, d.w * .8f + d.w * .3f, d.z, d.w * .75f, d.w * .6f, d.d * .75f);
                            top.transform.localRotation = Quaternion.Euler(0, 12 + n * 17, 0);
                            break;
                        }
                    case "cab": Cabinet(g, d.x, d.z, d.ry, n); break;
                    case "filecab":    // a dented four-drawer filing cabinet, a box of old tapes on top
                        WB(g, "#5a6068", d.x, .65f, d.z, d.w, 1.3f, d.d);
                        for (int i = 0; i < 4; i++) { WB(g, "#4a5058", d.x, .18f + i * .31f, d.z + d.d / 2, d.w * .9f, .27f, .01f); WB(g, "#9a9ea4", d.x, .27f + i * .31f, d.z + d.d / 2 + .01f, .14f, .03f, .02f); }
                        WB(g, "#8a6a3a", d.x, 1.42f, d.z, .45f, .24f, .35f);
                        for (int i = 0; i < 4; i++) WB(g, "#1a1a1e", d.x - .15f + i * .1f, 1.58f, d.z, .07f, .12f, .2f);
                        break;
                    case "watercooler":
                        WB(g, "#d8d8d0", d.x, .5f, d.z, d.w, 1f, d.d);
                        WC(g, "#8ac8e8", d.x, 1.25f, d.z, .3f, .5f, .3f); WC(g, "#6aa8d8", d.x, 1.52f, d.z, .1f, .06f, .1f);
                        WB(g, "#2a6ac8", d.x - .08f, .82f, d.z + d.d / 2, .04f, .06f, .03f); WB(g, "#c82a2a", d.x + .08f, .82f, d.z + d.d / 2, .04f, .06f, .03f);
                        WC(g, "#f0f0f0", d.x + .2f, 1.05f, d.z + .1f, .06f, .1f, .06f);   // a paper cup
                        break;
                    case "claw":
                        WB(g, "#c8326a", d.x, .45f, d.z, .9f, .9f, .9f); WB(g, "#c8326a", d.x, 2.05f, d.z, .9f, .1f, .9f);
                        Box(V(d.x, 1.45f, d.z), new Vector3(MXw(d.x, d.z, .84f), 1.1f, MZw(d.x, d.z, .84f)), new Color(0.35f, 0.6f, 0.75f), false, g, PrimitiveType.Cube, true);
                        for (int i = 0; i < 6; i++) WS(g, PARTY_COLS[i % 6], d.x - .25f + (i % 3) * .25f, 1.0f, d.z - .15f + (i / 3) * .3f, .2f, .2f, .2f);
                        break;
                    case "barrel":
                        WC(g, n % 2 == 0 ? "#4a6a8a" : "#8a3a2a", d.x, .45f, d.z, d.w, .9f, d.d); WC(g, "#222", d.x, .91f, d.z, d.w * .95f, .02f, d.d * .95f);
                        break;
                    case "pallet":
                        WB(g, "#9a7a4a", d.x, .07f, d.z, d.w, .14f, d.d);
                        WB(g, "#7a5a32", d.x - .2f, .45f, d.z, .6f, .6f, .6f); WB(g, "#6a6a6a", d.x + .35f, .3f, d.z + .1f, .4f, .3f, .5f);
                        break;
                    case "rack":
                        for (int r = 0; r < 3; r++)
                        {
                            WB(g, "#8a9098", d.x, .4f + r * .6f, d.z, d.w, .04f, d.d);
                            for (int b = 0; b < 3; b++) WB(g, b % 2 == 0 ? "#b8a070" : "#d8d8d0", d.x - d.w / 3 + b * d.w / 3, .55f + r * .6f, d.z, .35f, .26f, .35f);
                        }
                        foreach (int s in new[] { -1, 1 }) WB(g, "#5a6068", d.x + s * (d.w / 2 - .03f), .9f, d.z, .05f, 1.8f, d.d);
                        break;
                }
                var turn = Quaternion.Euler(0, d0.yawAdd, 0);   // moved / turned in the map editor: about the spot it was built on
                g.SetPositionAndRotation(d0.at - turn * d0.home, turn);
                RegisterProp(d0.pi, g);
            }
            raw = false;
            foreach (var a in WALL_ART) Art(root, V(a.x, a.y, a.z), a.ax, a.w, a.h, a.col, a.glow);
            foreach (var a in NEW_ART) Art(root, VR(a.x, a.y, a.z), a.ax, a.w, a.h, a.col, a.glow);
        }

        // the new rooms' wall art (new coordinates; same fields as WALL_ART)
        static readonly (float x, float y, float z, char ax, float w, float h, string col, bool glow)[] NEW_ART =
        {
            (-18.3f, 2.2f, -6.5f, 'x', 1.0f, 1.3f, "#c84a3a", false), (-18.3f, 2.2f, -2.0f, 'x', 1.0f, 1.3f, "#3a7ac8", false),     // ticket booth
            (-9.3f, 2.2f, -9.0f, 'x', 1.0f, 1.3f, "#d8b83a", false), (-17.0f, 2.6f, -14.2f, 'z', 1.2f, .5f, "#ff5aa0", true),
            (-28.9f, 2.2f, -10.0f, 'x', .9f, 1.1f, "#4ab86a", false), (-21.0f, 2.2f, -10.0f, 'x', .9f, 1.1f, "#a84ac8", false),     // party room
            (-24.95f, 2.6f, -14.2f, 'z', 2.2f, .6f, "#ffd84a", true),
            (-41.5f, 2.4f, -2.5f, 'x', 1.2f, .8f, "#ff4ad0", true), (-36.5f, 2.6f, 1.2f, 'z', 2.0f, .6f, "#4affb0", true),          // arcade
            (-21.0f, 2.2f, -33.5f, 'x', .9f, 1.1f, "#6a3a8a", false), (-28.3f, 2.2f, -30.5f, 'x', .9f, 1.1f, "#8a3a6a", false),     // encore
            (10.3f, 2.0f, -33.5f, 'x', .7f, .9f, "#d8d0b8", false), (17.2f, 2.1f, -29.0f, 'x', .8f, .6f, "#e8e0c8", false),       // manager
            (10.3f, 2.2f, -22.0f, 'x', .9f, 1.1f, "#c8a040", false), (17.2f, 2.2f, -22.0f, 'x', .9f, 1.1f, "#c8a040", false),     // VIP
            (11.6f, 2.6f, -17.55f, 'z', 1.4f, .5f, "#ff6a9a", true),
            (-26.0f, 2.6f, -17.55f, 'z', .8f, .3f, "#ff3a2a", true),                                                                  // sound booth: ON AIR
            (9.3f, 2.0f, -2.0f, 'x', .9f, .6f, "#e8c840", false), (5.25f, 2.0f, -17.55f, 'z', .9f, .5f, "#a8d8ff", false),          // hatch, freezer
        };

        // a poster / sign: snapped onto the nearest wall of the room it's in, standing just off the wall's inner face
        void Art(Transform g, Vector3 at, char ax, float aw, float ah, string col, bool glow)
        {
            {
                var a = (w: aw, h: ah, col, glow, ax);
                int ri = RoomAt(at); if (ri < 0) return;
                var R = rooms[ri];
                Vector3 inward;
                if (a.ax == 'x') { bool w0 = Mathf.Abs(at.x - R.x0) < Mathf.Abs(at.x - R.x1); at.x = w0 ? R.x0 : R.x1; inward = new Vector3(w0 ? 1 : -1, 0, 0); }
                else { bool w0 = Mathf.Abs(at.z - R.z0) < Mathf.Abs(at.z - R.z1); at.z = w0 ? R.z0 : R.z1; inward = new Vector3(0, 0, w0 ? 1 : -1); }
                var size = a.ax == 'x' ? new Vector3(.03f, a.h, a.w) : new Vector3(a.w, a.h, .03f);
                var frame = a.ax == 'x' ? new Vector3(.02f, a.h + .1f, a.w + .1f) : new Vector3(a.w + .1f, a.h + .1f, .02f);
                if (!a.glow) Box(at + inward * .115f, frame, Hex("#1a1612"), false, g);
                if (a.glow) Box(at + inward * .135f, size, Hex(a.col), false, g, PrimitiveType.Cube, true);
                else PicBox(at + inward * .135f, size, PIC_POSTER + PosterOf(a.col, at), Hex(a.col), false, g);   // a rock poster in that colour (NMLook.cs)
            }
        }

        // the cluttered rooms' storage (Unity coordinates, from NMLevel.PlaceClutter). Each piece is built in its own frame:
        // x along the wall (-L/2..L/2), z out from the wall (-D/2 = against the wall, +D/2 = the front), y up.
        void BuildClutter(Transform P)
        {
            var g = Group("Storage", Vector3.zero, P);
            int n = 0;
            foreach (var c in clutter)
            {
                n++;
                var t = Group(c.kind, c.c, g, c.yaw);
                RegisterProp(c.pi, t);
                float L = c.size.x, D = c.size.z;
                GameObject B(float x, float y, float z, float sx, float sy, float sz, string col, PrimitiveType pt = PrimitiveType.Cube, bool glow = false) =>
                    Box(new Vector3(x, y, z), new Vector3(sx, sy, sz), Hex(col), false, t, pt, glow);
                switch (c.kind)
                {
                    case "shelving":   // a steel shelving unit with boxes and spare parts
                        foreach (float sx in new[] { -L / 2 + .03f, L / 2 - .03f }) foreach (float sz in new[] { -D / 2 + .03f, D / 2 - .03f }) B(sx, 1f, sz, .04f, 2f, .04f, "#6a7078");
                        for (int r = 0; r < 4; r++)
                        {
                            float y = .15f + r * .58f;
                            B(0, y, 0, L, .03f, D, "#8a9098");
                            for (int i = 0; i < 3; i++)
                            {
                                float x = -L / 3 + i * L / 3; int v = (n + r * 3 + i) % 4;
                                if (v == 0) B(x, y + .17f, 0, L * .26f, .32f, D * .8f, "#b8a070");
                                else if (v == 1) { B(x, y + .14f, 0, .26f, .26f, .26f, "#26262c", PrimitiveType.Sphere); B(x + .05f, y + .18f, D * .3f, .05f, .05f, .05f, "#e8e4d8", PrimitiveType.Sphere); B(x - .05f, y + .18f, D * .3f, .05f, .05f, .05f, "#e8e4d8", PrimitiveType.Sphere); }
                                else if (v == 2) B(x, y + .1f, 0, .2f, .1f, .2f, "#777", PrimitiveType.Cylinder);
                            }
                        }
                        break;
                    case "partbins":   // stacked plastic bins with arms and legs sticking out
                        for (int i = 0; i < 3; i++)
                        {
                            B(0, .2f + i * .4f, 0, L * .95f - i * .06f, .38f, D * .95f, i % 2 == 0 ? "#3a5a8a" : "#4a6a9a");
                            B(-L * .2f + i * .15f, .42f + i * .4f, D * .2f, .1f, .35f, .1f, "#7a6a5a", PrimitiveType.Capsule).transform.localRotation = Quaternion.Euler(0, 0, 60 - i * 40);
                        }
                        break;
                    case "costumes":   // a clothes rail of spare costume suits
                        foreach (float sx in new[] { -L / 2 + .05f, L / 2 - .05f }) B(sx, .8f, 0, .04f, .8f, .04f, "#555", PrimitiveType.Cylinder);
                        B(0, 1.6f, 0, .03f, L / 2, .03f, "#555", PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(0, 0, 90);
                        for (int i = 0; i < 5; i++)
                        {
                            string col = new[] { "#6a4a2e", "#5a4a8a", "#c8a030", "#a04a2a", "#3a7a4a" }[(n + i) % 5];
                            B(-L / 2 + .25f + i * (L - .5f) / 4, 1.0f, 0, .4f, .55f, .3f, col, PrimitiveType.Capsule);
                        }
                        break;
                    case "heads":   // a low bench of spare animatronic heads, eyes dark
                        B(0, .35f, 0, L, .7f, D, "#4a3a2c");
                        for (int i = 0; i < 3; i++)
                        {
                            float x = -L / 3 + i * L / 3;
                            B(x, .92f, 0, .38f, .36f, .36f, new[] { "#6a4a2e", "#5a4a8a", "#c8a030" }[(n + i) % 3], PrimitiveType.Sphere);
                            B(x - .07f, .97f, .17f, .06f, .06f, .03f, "#111", PrimitiveType.Sphere); B(x + .07f, .97f, .17f, .06f, .06f, .03f, "#111", PrimitiveType.Sphere);
                        }
                        break;
                    case "crates":
                        B(-L * .2f, .35f, 0, L * .55f, .7f, D * .9f, "#7a5a32"); B(L * .28f, .3f, 0, L * .42f, .6f, D * .8f, "#8a6a3a");
                        B(-L * .18f, .9f, 0, L * .45f, .4f, D * .7f, "#9a7a4a").transform.localRotation = Quaternion.Euler(0, 8, 0);
                        break;
                    case "barrels":    // a row of fuel drums
                        for (int i = 0; i < 3; i++)
                        {
                            float x = -L / 3 + i * L / 3;
                            B(x, .45f, 0, .62f, .45f, .62f, i == 1 ? "#8a3a2a" : "#4a6a8a", PrimitiveType.Cylinder); B(x, .91f, 0, .6f, .01f, .6f, "#222", PrimitiveType.Cylinder);
                        }
                        break;
                    case "spools":     // cable drums on their sides
                        foreach (float x in new[] { -L / 4, L / 4 })
                        {
                            var sp = B(x, .4f, 0, .8f, .3f, .8f, "#7a5a32", PrimitiveType.Cylinder); sp.transform.localRotation = Quaternion.Euler(0, 0, 90);
                            var core = B(x, .4f, 0, .55f, .32f, .55f, "#222", PrimitiveType.Cylinder); core.transform.localRotation = Quaternion.Euler(0, 0, 90);
                        }
                        break;
                    case "toolchest":  // a red rolling tool chest
                        B(0, .5f, 0, L, 1f, D, "#a82a22");
                        for (int i = 0; i < 5; i++) B(0, .15f + i * .18f, D / 2 + .005f, L * .9f, .01f, .01f, "#333");
                        B(0, 1.02f, 0, L * .6f, .04f, D * .6f, "#555");
                        break;
                    case "fuelcans":
                        for (int i = 0; i < 3; i++) B(-L / 3 + i * L / 3, .25f, 0, .22f, .5f, .3f, i == 1 ? "#2a6a3a" : "#c83a2a");
                        break;
                    case "pipes":      // spare pipes lying on a low rack
                        B(-L / 2 + .1f, .2f, 0, .06f, .4f, D, "#555"); B(L / 2 - .1f, .2f, 0, .06f, .4f, D, "#555");
                        for (int i = 0; i < 5; i++) B(0, .45f + (i % 2) * .1f, -D / 2 + .08f + i * (D - .16f) / 4, .09f, L / 2, .09f, "#7a7a80", PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(0, 0, 90);
                        break;
                    case "pallets":    // a stack of empty pallets
                        for (int i = 0; i < 3 + n % 3; i++) B(0, .07f + i * .15f, 0, L, .13f, D, i % 2 == 0 ? "#9a7a4a" : "#8a6a3a").transform.localRotation = Quaternion.Euler(0, (i * 7) % 5, 0);
                        break;
                    case "cans":       // a row of wheelie bins
                        for (int i = 0; i < 3; i++)
                        {
                            float x = -L / 3 + i * L / 3;
                            B(x, .5f, 0, .55f, 1f, .6f, new[] { "#2a4a2a", "#2a3a5a", "#4a4a4a" }[i]); B(x, 1.02f, 0, .58f, .04f, .64f, "#1a1a1a");
                        }
                        break;
                    case "cardboard":  // a bale of flattened boxes
                        B(0, .4f, 0, L, .8f, D, "#a08a5a"); B(0, .4f, D / 2 + .01f, L * .9f, .02f, .02f, "#333"); B(0, .82f, 0, L * .7f, .04f, D * .6f, "#b8a070");
                        break;
                    case "chairs":     // a stack of dining chairs
                        for (int i = 0; i < 4; i++) { B(0, .45f + i * .12f, 0, .42f, .05f, .42f, "#3a4a8a"); }
                        B(0, .9f, -D / 2 + .05f, .42f, .7f, .04f, "#3a4a8a");
                        break;
                    case "deckoven":   // a stainless double-deck pizza oven, its door slots glowing
                        B(0, .3f, 0, L, .6f, D, "#4a4e54");
                        for (int i = 0; i < 2; i++)
                        {
                            float y = .95f + i * .55f;
                            B(0, y, 0, L, .52f, D, "#8a9098");
                            B(0, y, D / 2 + .005f, L * .8f, .08f, .01f, "#ff8a30", PrimitiveType.Cube, true);
                            B(0, y + .14f, D / 2 + .03f, L * .6f, .03f, .03f, "#2a2a2e");   // handle
                        }
                        B(0, 1.85f, 0, L * .9f, .12f, D * .9f, "#6a7078");
                        B(-L * .3f, 1.98f, 0, .4f, .12f, .4f, "#e6e0d4"); B(-L * .3f, 2.04f, 0, .38f, .04f, .38f, "#d8d0c0");   // boxes on top
                        break;
                    case "dishshelf":  // steel shelves of plates, bowls and cups
                        foreach (float sx in new[] { -L / 2 + .03f, L / 2 - .03f }) foreach (float sz in new[] { -D / 2 + .03f, D / 2 - .03f }) B(sx, 1f, sz, .04f, 2f, .04f, "#6a7078");
                        for (int r = 0; r < 4; r++)
                        {
                            float y = .15f + r * .55f;
                            B(0, y, 0, L, .025f, D, "#8a9098");
                            for (int i = 0; i < 4; i++)
                            {
                                float x = -L * .375f + i * L * .25f; int v = (n + r + i) % 3;
                                if (v == 0) for (int k = 0; k < 5; k++) B(x, y + .03f + k * .025f, 0, .28f, .01f, .28f, "#eeeeea", PrimitiveType.Cylinder);
                                else if (v == 1) for (int k = 0; k < 3; k++) B(x, y + .06f + k * .06f, 0, .2f - k * .02f, .03f, .2f - k * .02f, "#dcdcd6", PrimitiveType.Sphere);
                                else for (int k = 0; k < 3; k++) B(x - .07f + k * .07f, y + .07f, 0, .07f, .06f, .07f, "#c8d8e8", PrimitiveType.Cylinder);
                            }
                        }
                        break;
                    case "boxshelf":   // flat pizza boxes stacked up on a steel shelf
                        foreach (float sx in new[] { -L / 2 + .03f, L / 2 - .03f }) B(sx, .9f, 0, .04f, 1.8f, D, "#6a7078");
                        for (int r = 0; r < 3; r++)
                        {
                            float y = .15f + r * .6f;
                            B(0, y, 0, L, .025f, D, "#8a9098");
                            for (int k = 0; k < 4 + (n + r) % 4; k++) B(((k * 7) % 3 - 1) * .02f, y + .04f + k * .05f, 0, L * .8f, .045f, D * .85f, k % 2 == 0 ? "#e6e0d4" : "#dcd4c4");
                        }
                        break;
                    case "trashcan":   // a kitchen bin overflowing with crushed cans
                        B(0, .45f, 0, L * .9f, .45f, D * .9f, "#3a3e44", PrimitiveType.Cylinder);
                        for (int i = 0; i < 7; i++) B(((i * 5) % 5 - 2) * .07f, .93f + (i % 3) * .04f, ((i * 3) % 5 - 2) * .06f, .09f, .05f, .09f, i % 3 == 0 ? "#c8281e" : "#b8bcc2", PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(70, i * 40, 0);
                        break;
                    case "sacks":      // flour sacks on a pallet
                        B(0, .06f, 0, L, .12f, D, "#9a7a4a");
                        for (int i = 0; i < 3; i++) B(-L / 3 + i * L / 3, .32f + (i % 2) * .04f, 0, L * .3f, .4f, D * .8f, "#e8e0cc", PrimitiveType.Capsule).transform.localRotation = Quaternion.Euler(90, 0, 0);
                        break;
                    case "mopbucket":  // a yellow mop bucket, mop leaning in it
                        B(0, .22f, 0, L * .8f, .22f, D * .8f, "#e0b820", PrimitiveType.Cylinder);
                        B(0, .95f, 0, .03f, .7f, .03f, "#8a6a4a", PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(8, 0, 10);
                        B(0, .45f, 0, L * .82f, .02f, D * .82f, "#c8a018", PrimitiveType.Cylinder);   // the rim
                        B(0, .4f, 0, L * .7f, .04f, D * .7f, "#5a7a8a", PrimitiveType.Cylinder);     // grey water
                        B(L * .18f, .55f, 0, L * .35f, .2f, D * .5f, "#888c92");                          // the wringer
                        B(L * .18f, .72f, 0, .03f, .3f, .03f, "#888c92", PrimitiveType.Cylinder);
                        foreach (int wx in new[] { -1, 1 }) foreach (int wz in new[] { -1, 1 }) B(wx * L * .33f, .03f, wz * D * .33f, .06f, .06f, .06f, "#222", PrimitiveType.Sphere);   // casters
                        // and a yellow wet-floor sign beside it: an A-frame with a black stripe on each face
                        foreach (int sf in new[] { -1, 1 })
                        {
                            var sg2 = B(L * .9f, .32f, sf * .07f, .3f, .62f, .015f, "#f0c820"); sg2.transform.localRotation = Quaternion.Euler(sf * -12, 0, 0);
                            var st2 = B(0, .12f, sf * .6f, .8f, .08f, 1, "#1a1a1a"); st2.transform.SetParent(sg2.transform, false);
                            var ic = B(0, -.1f, sf * .6f, .3f, .25f, 1, "#1a1a1a", PrimitiveType.Sphere); ic.transform.SetParent(sg2.transform, false);
                        }
                        break;
                    case "vending":    // a snack machine, its glass lit
                        B(0, .95f, 0, L, 1.9f, D, "#7a1a22");
                        B(-L * .12f, 1.15f, D / 2 + .005f, L * .62f, 1.2f, .01f, "#a8d8e8", PrimitiveType.Cube, true);
                        for (int r = 0; r < 4; r++) for (int i = 0; i < 4; i++) B(-L * .38f + i * L * .17f, .7f + r * .3f, D / 2 + .015f, .1f, .14f, .02f, PARTY_COLS[(r + i + n) % 6]);
                        B(L * .36f, 1.2f, D / 2 + .01f, .14f, .5f, .02f, "#222");
                        break;
                    case "bench":      // a waiting bench
                        B(0, .45f, 0, L, .06f, D, "#6a4a2e"); B(0, .75f, -D / 2 + .04f, L, .5f, .05f, "#6a4a2e");
                        foreach (float sx in new[] { -L / 2 + .1f, L / 2 - .1f }) B(sx, .22f, 0, .05f, .44f, D * .9f, "#2a2a2e");
                        break;
                    case "fountain":   // a wall drinking fountain
                        B(0, .85f, -D / 2 + .15f, L, .25f, .3f, "#b8bcc2"); B(0, .5f, -D / 2 + .08f, .12f, .6f, .12f, "#7a7e84", PrimitiveType.Cylinder);
                        B(0, .99f, -D / 2 + .2f, .12f, .02f, .12f, "#4a4e54", PrimitiveType.Cylinder);
                        break;
                    case "janitorcart": // a janitor's cart: bins, a bag, a bucket and a mop
                        B(0, .5f, 0, L * .8f, .05f, D, "#e0b820"); B(0, .15f, 0, L * .8f, .05f, D, "#e0b820");
                        foreach (float sx in new[] { -L * .4f, L * .4f }) B(sx, .5f, 0, .04f, 1f, D, "#c8a018");
                        B(-L * .2f, .35f, 0, L * .35f, .35f, D * .8f, "#2a4a8a"); B(L * .2f, .8f, 0, L * .3f, .5f, D * .8f, "#1a1a1a");
                        B(L * .45f, .2f, 0, .3f, .2f, .3f, "#e0b820", PrimitiveType.Cylinder);
                        B(L * .45f, 1.0f, -.05f, .03f, .7f, .03f, "#8a6a4a", PrimitiveType.Cylinder);
                        break;
                    case "standee":    // a cardboard cut-out of a cheerful (our own) mascot, a bit battered
                        var st = B(0, .85f, 0, L, 1.5f, .02f, "#d8a040"); st.transform.localRotation = Quaternion.Euler(-4, 0, 3);
                        B(0, 1.25f, .02f, L * .6f, L * .6f, .02f, "#f0d8b0", PrimitiveType.Sphere); B(0, .2f, -.08f, .05f, .4f, .2f, "#8a7a5a");
                        B(-.08f, 1.3f, .04f, .06f, .06f, .01f, "#111", PrimitiveType.Sphere); B(.08f, 1.3f, .04f, .06f, .06f, .01f, "#111", PrimitiveType.Sphere);
                        break;
                    case "coatrack":   // a coat stand with a staff jacket and a cap
                        B(0, .9f, 0, .04f, .9f, .04f, "#3a2a1a", PrimitiveType.Cylinder); B(0, .03f, 0, .4f, .03f, .4f, "#3a2a1a", PrimitiveType.Cylinder);
                        B(.1f, 1.35f, 0, .3f, .5f, .2f, "#2a3a6a", PrimitiveType.Capsule); B(-.08f, 1.78f, 0, .2f, .06f, .2f, "#8a1a22", PrimitiveType.Cylinder);
                        break;
                    case "oldsign":    // an old sign leaning on the wall
                        var sg = B(0, .7f, 0, L, 1.3f, .06f, "#3a2a4a"); sg.transform.localRotation = Quaternion.Euler(-12, 0, 0);
                        var lt = Box(new Vector3(0, .1f, .04f), new Vector3(.8f, .25f, .02f), new Color(1f, 0.55f, 0.2f), false, sg.transform, PrimitiveType.Cube, true); lt.transform.localScale = new Vector3(.8f, .2f, .5f);
                        break;
                }
            }
        }

        // the web version's lights (and one per hallway, which the web game borrows from its office scene)
        void BuildLights()
        {
            void L(string room, float x, float y, float z, string col, float range, float k, bool flicker = false, bool shadows = false)
            {
                int ri = rooms.FindIndex(r => r.id == room);
                roomLights.Add(MakeLight(V(x, y, z), Hex(col), k * 0.9f, room == "office" ? range : range * MAP_SCALE, shadows));   // bigger rooms need longer reach
                roomLightRoom.Add(ri); roomLightFlicker.Add(flicker);
            }
            foreach (var x in new[] { -12f, 0f, 12f }) L("corr", x, 2.8f, -15.9f, "#c8d0c0", 9, 1.5f);
            L("dining", -4, 3.8f, -22, "#ffd2a0", 12, 1.7f, false, true); L("dining", 4, 3.8f, -22, "#ffd2a0", 12, 1.7f, false, true); L("dining", 0, 3.8f, -30, "#ffb0c0", 11, 1.8f, false, true);
            L("parts", -13, 2.8f, -21.5f, "#e0b070", 9, 1.8f); L("rest", -16.85f, 2.8f, -30.5f, "#d8f0ff", 8, 1.5f, true); L("kitchen", 13, 2.8f, -21.5f, "#b8c8e0", 8, 1.15f, true);   // dim, cold and flickery
            L("arcade", 13, 3, -30.5f, "#a080d0", 9, 1.9f); L("arcade", 16.2f, 1.4f, -30.3f, "#3ac0c0", 3.5f, 1.2f); L("gen", -22, 3, -15.5f, "#ffc080", 9, 1.6f, true);
            L("alley", 24.9f, 4.2f, -12.8f, "#ffb070", 11, 1.6f);
            L("wHall", -7.95f, 2.8f, -6, "#b8c0d0", 9, 1.1f, true); L("eHall", 7.95f, 2.8f, -6, "#b8c0d0", 9, 1.1f, true);
            L("nook", 6.5f, 2.8f, 3.2f, "#b8c0d0", 7, 0.9f, true); L("alcove", 0, 2.8f, 4.2f, "#ffb070", 6, 0.8f, true);
            // the new layout's rooms (new coordinates)
            raw = true;
            foreach (var x in new[] { -26f }) L("corr", x, 2.8f, -15.9f, "#c8d0c0", 9, 1.5f);
            L("corr2w", -23.35f, 2.8f, -37.1f, "#c8d0c0", 9, 1.4f); foreach (var x in new[] { 3f, 12f }) L("corr2e", x, 2.8f, -37.1f, "#c8d0c0", 9, 1.4f);
            L("vHall", -19.65f, 2.8f, -26.5f, "#b8c0d0", 9, 1.1f, true); L("kHall", -1.05f, 2.8f, -26.5f, "#b8c0d0", 9, 1.1f, true);
            L("pHall", -19.65f, 2.8f, -6.5f, "#b8c0d0", 9, 1.1f, true); L("aHall", -30.25f, 2.8f, -6.5f, "#b8c0d0", 9, 1.1f, true);
            L("dining", -10.35f, 3.8f, -33.2f, "#c070ff", 9, 1.6f);   // the party pit's purple wash
            L("encore", -24.6f, 3.2f, -31f, "#b080e0", 9, 1.5f); L("sound", -24.6f, 2.8f, -22f, "#ffb070", 8, 1.1f, true);
            L("freezer", 5.25f, 2.8f, -22.2f, "#a8d8ff", 9, 1.3f, true); L("manager", 13.75f, 2.8f, -31f, "#ffd8a0", 8, 1.3f);
            L("vip", 13.75f, 3.0f, -22f, "#ff6a9a", 9, 1.4f);
            L("arcade", -36.5f, 3f, -2.5f, "#a080d0", 9, 1.7f); L("party", -24.95f, 3f, -10.5f, "#ffe0b0", 9, 1.6f); L("party", -24.95f, 3f, -2.5f, "#ffe0b0", 9, 1.4f);
            L("booth", -13.8f, 3.4f, -9.5f, "#ffd2a0", 10, 1.7f, false, true); L("booth", -13.8f, 3.4f, -2f, "#ffd2a0", 10, 1.3f);
            L("hatch", 13.25f, 2.8f, -2f, "#c8a060", 8, 1.0f, true); L("restF", -20.85f, 2.8f, -43.25f, "#f0e0ff", 8, 1.5f);
            L("stage", -10.35f, 4.2f, -41.5f, "#ffb0c0", 11, 1.6f, false, true); L("stage", -10.35f, 4.2f, -45.5f, "#ffd890", 9, 1.4f);
            raw = false;

            officeLight = MakeLight(V(0, 2.8f, .5f), new Color(1f, 0.9f, 0.7f), 1.5f, 9f, true);
            officeLight.name = "Office light";
        }

        Light MakeLight(Vector3 pos, Color c, float intensity, float range, bool shadows)
        {
            var g = new GameObject("Light");
            g.transform.SetParent(levelRoot, false);
            g.transform.position = pos;
            var l = g.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            Box(Vector3.up * 0.15f, new Vector3(0.5f, 0.04f, 0.5f), Color.Lerp(c, Color.white, 0.5f), false, g.transform, PrimitiveType.Cube, true);
            return l;
        }
    }
}
