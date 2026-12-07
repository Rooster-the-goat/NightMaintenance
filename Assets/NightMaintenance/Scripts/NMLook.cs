using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // the kinds of surface the building is made of (NMLook.cs). Each has a generated texture and normal map; NMCast's
    // SURFACES slots swap in your own.
    public enum Surf { Plain, Floor, Carpet, Stage, Checker, Quarry, Plaster, WallTile, Brick, Concrete, Ceiling, Wood, Metal }

    // THE LOOK: every texture in the building is made here, in code, the first time the scene is built (saved in
    // Assets/NightMaintenance/Materials/Generated, so it's only made once):
    //  - surfaces: vinyl floor tiles, the rock-star carpet, stage boards, the dining checkerboard, kitchen quarry tiles,
    //    plaster, wall tiles, brick, concrete, ceiling tiles, wood grain, brushed metal, and a light grime on the rest.
    //    They tile by the metre (the walls and floors get their own UVs) and have normal maps.
    //  - pictures: the rock posters, the arcade games' screens and marquees, the cabinets' side art, the monitors' idle screen.
    // Furniture picks wood / metal / plain by its colour. Your own textures: NMCast > SURFACES (then Rebuild the scene).
    public partial class NMGame
    {
        const int LOOK_VERSION = 1;   // (bump to make every generated texture again)
        static readonly int SURF_N = System.Enum.GetValues(typeof(Surf)).Length;
        // metres per repeat, normal map strength, smoothness, metallic, texture size, tinted by the object's colour
        static readonly (float tile, float bump, float smooth, float metal, int size, bool tint)[] SURF_INFO =
        {
            (2f, .35f, .18f, 0f, 256, true),     // Plain (a light grime)
            (2f, .6f, .45f, 0f, 512, true),      // Floor (50 cm vinyl tiles)
            (2f, .5f, .05f, 0f, 512, false),     // Carpet (the rock-star pattern)
            (2f, .8f, .35f, 0f, 512, false),     // Stage boards
            (2f, .4f, .5f, 0f, 512, false),      // Checker (1 m squares)
            (1f, .7f, .3f, 0f, 512, false),      // Quarry (50 cm red / black)
            (2f, .35f, .1f, 0f, 512, true),      // Plaster
            (1.2f, .7f, .6f, 0f, 512, true),     // WallTile (15 cm)
            (2f, 1f, .1f, 0f, 512, true),        // Brick
            (2f, .6f, .1f, 0f, 512, true),       // Concrete
            (1.2f, .5f, .05f, 0f, 512, true),    // Ceiling (60 cm tiles)
            (1f, .5f, .35f, 0f, 256, true),      // Wood
            (1f, .3f, .55f, .25f, 256, true),    // Metal
        };
        [SerializeField, HideInInspector] Texture2D[] surfTex = new Texture2D[0], surfNrm = new Texture2D[0];
        readonly Dictionary<(int, Color), Material> surfMats = new Dictionary<(int, Color), Material>();
        readonly Dictionary<Vector3Int, Mesh> uvCubes = new Dictionary<Vector3Int, Mesh>();
        Mesh cube01, cabSide, cabTrim, cabArtL, cabArtR, pennant;
        const string GEN_DIR = "Assets/NightMaintenance/Materials/Generated";

        // (BuildGeometry) start the building's materials and meshes afresh
        void LookReset() { surfMats.Clear(); picMats.Clear(); uvCubes.Clear(); cube01 = null; cabSide = cabTrim = cabArtL = cabArtR = pennant = null; }

        // what the scene was built with (a different texture in NMCast's SURFACES builds it again)
        string LookStamp()
        {
            if (cast == null) return "";
            var sb = new System.Text.StringBuilder();
            for (int k = 0; k < SURF_N; k++) { var s = cast.Surface((Surf)k); if (s != null && s.texture != null) sb.Append(k).Append(s.texture.name).Append(s.normalMap != null ? s.normalMap.name : "").Append(s.tileMetres); }
            return sb.Length == 0 ? "" : "|look:" + sb;
        }

        // ================= noise (tileable: u, v in 0..1 wrap round) =================
        static float Hash(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 982451653);
                h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
                return (h & 0xffffff) / 16777215f;
            }
        }
        static float VNoise(float u, float v, int p, int s)
        {
            float x = u * p, y = v * p; int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int X0 = ((x0 % p) + p) % p, Y0 = ((y0 % p) + p) % p, X1 = (X0 + 1) % p, Y1 = (Y0 + 1) % p;
            return Mathf.Lerp(Mathf.Lerp(Hash(X0, Y0, s), Hash(X1, Y0, s), fx), Mathf.Lerp(Hash(X0, Y1, s), Hash(X1, Y1, s), fx), fy);
        }
        static float Fbm(float u, float v, int p, int s, int oct = 4)
        {
            float t = 0, amp = .5f, norm = 0;
            for (int o = 0; o < oct; o++) { t += VNoise(u, v, p << o, s + o * 17) * amp; norm += amp; amp *= .5f; }
            return t / norm;
        }
        static float Frac(float x) => x - Mathf.Floor(x);
        // a 5-pointed star (r = its outer radius): true inside
        static bool InStar(float x, float y, float r, float spin = 0)
        {
            float d = Mathf.Sqrt(x * x + y * y); if (d > r) return false;
            float a = Mathf.Atan2(x, y) + spin;
            float k = Mathf.Abs(Mathf.Cos(a * 2.5f));
            return d < Mathf.Lerp(r * .42f, r, Mathf.Pow(k, 6f));
        }
        // a zig-zag lightning bolt in a 1 x 1 box round 0
        static bool InBolt(float x, float y, float w = .09f)
        {
            if (Mathf.Abs(y) > .45f) return false;
            float zig = y > .05f ? (y - .25f) * -.9f : y > -.1f ? (y + .02f) * 2.4f - .05f : (y + .25f) * -.9f + .05f;
            return Mathf.Abs(x - zig) < w * (1f - Mathf.Abs(y) * .9f);
        }

        // ================= surfaces =================
        static void SurfPixel(Surf s, float u, float v, int n, out Color c, out float h)
        {
            float g = Fbm(u, v, 8, 1), f = Fbm(u, v, 32, 2, 3);
            switch (s)
            {
                case Surf.Floor:
                {
                    float tu = u * 4, tv = v * 4; int ix = Mathf.FloorToInt(tu), iy = Mathf.FloorToInt(tv);
                    float e = Mathf.Min(Mathf.Min(tu - ix, 1 - (tu - ix)), Mathf.Min(tv - iy, 1 - (tv - iy)));
                    bool grout = e < .012f;
                    float speck = Hash(Mathf.FloorToInt(u * n), Mathf.FloorToInt(v * n), 9) > .975f ? -.14f : 0;
                    float l = grout ? .32f : .8f + Hash(ix & 3, iy & 3, 5) * .14f + speck + (g - .5f) * .14f + (f - .5f) * .05f;
                    c = new Color(l, l, l); h = grout ? 0 : .6f + f * .15f; return;
                }
                case Surf.Carpet:
                {
                    const int CELLS = 6;
                    int cx = Mathf.FloorToInt(u * CELLS), cy = Mathf.FloorToInt(v * CELLS);
                    float lx = Frac(u * CELLS) - .5f, ly = Frac(v * CELLS) - .5f;
                    float jx = (Hash(cx, cy, 31) - .5f) * .2f, jy = (Hash(cx, cy, 32) - .5f) * .2f;
                    float px = lx - jx, py = ly - jy;
                    int shape = Mathf.FloorToInt(Hash(cx, cy, 33) * 4);
                    float spin = Hash(cx, cy, 34) * 6.28f, cs = Mathf.Cos(spin), sn = Mathf.Sin(spin);
                    float rx = px * cs - py * sn, ry = px * sn + py * cs;
                    Color[] neon = { new Color(1f, .2f, .65f), new Color(.2f, .9f, 1f), new Color(1f, .85f, .2f), new Color(.65f, .3f, 1f), new Color(.5f, 1f, .3f) };
                    var nc = neon[Mathf.FloorToInt(Hash(cx, cy, 35) * neon.Length) % neon.Length];
                    bool on = shape == 0 ? InStar(px, py, .3f, spin) : shape == 1 ? InBolt(rx * 1.4f, ry * 1.4f) : shape == 2 ? Mathf.Abs(Mathf.Sqrt(px * px + py * py) - .22f) < .035f
                            : (Mathf.Sqrt((px - .12f) * (px - .12f) + py * py) < .06f || Mathf.Sqrt((px + .1f) * (px + .1f) + (py - .1f) * (py - .1f)) < .045f || Mathf.Sqrt(px * px + (py + .14f) * (py + .14f)) < .05f);
                    bool dots = Hash(Mathf.FloorToInt(u * 64), Mathf.FloorToInt(v * 64), 36) > .93f && Mathf.Abs(Frac(u * 64) - .5f) < .3f && Mathf.Abs(Frac(v * 64) - .5f) < .3f;
                    var bg = Color.Lerp(new Color(.06f, .03f, .1f), new Color(.12f, .05f, .16f), g);
                    c = on ? nc * (.75f + f * .3f) : dots ? Color.Lerp(bg, neon[(cx + cy) % neon.Length], .5f) : bg * (.8f + f * .4f);
                    c.a = 1; h = (on ? .7f : .4f) + f * .3f; return;
                }
                case Surf.Stage:
                {
                    const int BOARDS = 10;
                    int row = Mathf.FloorToInt(v * BOARDS); float rv = Frac(v * BOARDS);
                    float off = Hash(row, 0, 41), along = u * 2 + off; int plank = Mathf.FloorToInt(along); float pu = Frac(along);
                    bool gap = rv < .04f || pu < .006f;
                    float shade = .75f + Hash(row, plank & 1, 42) * .35f;
                    float grain = .5f + .5f * Mathf.Sin((v * BOARDS * 18f) + Fbm(u, v, 4, 43) * 9f + plank * 3f);
                    var wood = new Color(.33f, .19f, .11f) * shade * (.8f + grain * .25f) * (.9f + (g - .5f) * .3f);
                    c = gap ? new Color(.05f, .03f, .02f) : wood; c.a = 1; h = gap ? 0 : .7f + grain * .1f; return;
                }
                case Surf.Checker:
                {
                    int ix = Mathf.FloorToInt(u * 2), iy = Mathf.FloorToInt(v * 2);
                    float e = Mathf.Min(Mathf.Min(Frac(u * 2), 1 - Frac(u * 2)), Mathf.Min(Frac(v * 2), 1 - Frac(v * 2)));
                    bool light = ((ix + iy) & 1) == 0;
                    var b = light ? new Color(.9f, .88f, .82f) : new Color(.07f, .07f, .08f);
                    float scuff = Mathf.Clamp01((VNoise(u, v * .25f + .1f, 16, 44) - .78f) * 4f) * (light ? .25f : -.05f);
                    c = b * (.88f + (g - .5f) * .2f) - new Color(scuff, scuff, scuff, 0);
                    if (e < .004f) c = new Color(.25f, .24f, .22f);
                    c.a = 1; h = e < .004f ? 0 : .6f + f * .1f; return;
                }
                case Surf.Quarry:
                {
                    int ix = Mathf.FloorToInt(u * 2), iy = Mathf.FloorToInt(v * 2);
                    float e = Mathf.Min(Mathf.Min(Frac(u * 2), 1 - Frac(u * 2)), Mathf.Min(Frac(v * 2), 1 - Frac(v * 2)));
                    var b = ((ix + iy) & 1) == 0 ? new Color(.44f, .15f, .11f) : new Color(.08f, .07f, .07f);
                    c = b * (.8f + Hash(ix, iy, 45) * .2f) * (.85f + (g - .5f) * .35f + (f - .5f) * .1f);
                    if (e < .02f) c = new Color(.22f, .2f, .18f);
                    c.a = 1; h = e < .02f ? 0 : .65f + f * .2f; return;
                }
                case Surf.Plaster:
                {
                    float crack = Mathf.Abs(VNoise(u, v, 6, 46) - .5f) < .005f && VNoise(u, v, 3, 47) > .6f ? -.12f : 0;
                    float l = .88f + (g - .5f) * .14f + (f - .5f) * .07f + crack;
                    c = new Color(l, l, l); h = g * .6f + f * .4f + crack; return;
                }
                case Surf.WallTile:
                {
                    const int T = 8;
                    float tu = Frac(u * T), tv = Frac(v * T); float e = Mathf.Min(Mathf.Min(tu, 1 - tu), Mathf.Min(tv, 1 - tv));
                    int ix = Mathf.FloorToInt(u * T), iy = Mathf.FloorToInt(v * T);
                    bool grout = e < .04f;
                    float l = grout ? .55f + f * .1f : .92f + Hash(ix, iy, 48) * .06f + (g - .5f) * .06f;
                    c = new Color(l, l, l); h = grout ? 0 : Mathf.Clamp01((e - .04f) * 12f) * .8f + .2f; return;
                }
                case Surf.Brick:
                {
                    const int ROWS = 26, PER = 8;
                    int row = Mathf.FloorToInt(v * ROWS); float rv = Frac(v * ROWS);
                    float bu = u * PER + ((row & 1) == 1 ? .5f : 0); int brick = Mathf.FloorToInt(bu); float pu = Frac(bu);
                    bool mortar = rv < .14f || pu < .035f;
                    float l = mortar ? .85f + f * .1f : .55f + Hash(brick % PER, row, 49) * .25f + (f - .5f) * .15f + (g - .5f) * .1f;
                    c = new Color(l, l * .97f, l * .95f); h = mortar ? .1f : .8f + f * .2f; return;
                }
                case Surf.Concrete:
                {
                    float pore = Hash(Mathf.FloorToInt(u * n), Mathf.FloorToInt(v * n), 50) > .985f ? -.2f : 0;
                    float stain = Mathf.Clamp01((Fbm(u, v, 4, 51) - .6f) * 3f) * -.18f;
                    float l = .72f + (g - .5f) * .25f + (f - .5f) * .1f + pore + stain;
                    c = new Color(l, l, l); h = g * .5f + f * .5f + pore; return;
                }
                case Surf.Ceiling:
                {
                    float tu = Frac(u * 2), tv = Frac(v * 2); float e = Mathf.Min(Mathf.Min(tu, 1 - tu), Mathf.Min(tv, 1 - tv));
                    bool bar = e < .018f;
                    float pin = Hash(Mathf.FloorToInt(u * n), Mathf.FloorToInt(v * n), 52) > .955f ? -.18f : 0;
                    float l = bar ? 1f : .86f + pin + (f - .5f) * .08f + (g - .5f) * .06f;
                    c = new Color(l, l, l); h = bar ? 0 : .7f + pin; return;
                }
                case Surf.Wood:
                {
                    float ring = .5f + .5f * Mathf.Sin(v * 70f + Fbm(u, v, 3, 53) * 10f);
                    float l = .78f + ring * .16f + (f - .5f) * .12f;
                    c = new Color(l, l, l); h = ring * .6f + f * .2f; return;
                }
                case Surf.Metal:
                {
                    float streak = VNoise(.37f, v, 128, 54) * .6f + VNoise(.71f, v, 256, 55) * .4f;
                    float scratch = Mathf.Abs(VNoise(u, v, 5, 56) - .5f) < .004f ? .12f : 0;
                    float l = .78f + (streak - .5f) * .22f + (g - .5f) * .1f + scratch;
                    c = new Color(l, l, l); h = streak * .5f; return;
                }
                default:   // Plain: a light grime
                {
                    float l = .9f + (g - .5f) * .16f + (f - .5f) * .07f;
                    c = new Color(l, l, l); h = g * .6f + f * .4f; return;
                }
            }
        }

        // a texture and its normal map (from the height), tiling
        static void GenSurf(Surf s, int n, float bump, out Texture2D tex, out Texture2D nrm)
        {
            var col = new Color[n * n]; var hgt = new float[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    SurfPixel(s, (x + .5f) / n, (y + .5f) / n, n, out var c, out var h);
                    c.a = 1; col[y * n + x] = c; hgt[y * n + x] = h;
                }
            tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Surf_" + s, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            tex.SetPixels(col); tex.Apply(true);
            nrm = NormalFrom(hgt, n, n, 2.5f * Mathf.Max(.2f, bump), "Surf_" + s + "_N", true);
        }

        static Texture2D NormalFrom(float[] hgt, int w, int hh, float strength, string name, bool wrap)
        {
            var px = new Color[w * hh];
            float H(int x, int y)
            {
                if (wrap) { x = ((x % w) + w) % w; y = ((y % hh) + hh) % hh; }
                else { x = Mathf.Clamp(x, 0, w - 1); y = Mathf.Clamp(y, 0, hh - 1); }
                return hgt[y * w + x];
            }
            for (int y = 0; y < hh; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = (H(x + 1, y) - H(x - 1, y)) * strength, dy = (H(x, y + 1) - H(x, y - 1)) * strength;
                    var nv = new Vector3(-dx, -dy, 1f).normalized;
                    px[y * w + x] = new Color(nv.x * .5f + .5f, nv.y * .5f + .5f, nv.z * .5f + .5f, 1f);
                }
            var t = new Texture2D(w, hh, TextureFormat.RGBA32, true, true) { name = name, wrapMode = wrap ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            t.SetPixels(px); t.Apply(true);
            return t;
        }

        // a generated texture, from the asset folder if it was made before (the editor), or made now
        Texture2D Generated(string file, System.Func<Texture2D> make)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                string path = GEN_DIR + "/" + file + ".asset";
                var have = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (have != null) return have;
                var t = make();
                if (!UnityEditor.AssetDatabase.IsValidFolder("Assets/NightMaintenance/Materials")) UnityEditor.AssetDatabase.CreateFolder("Assets/NightMaintenance", "Materials");
                if (!UnityEditor.AssetDatabase.IsValidFolder(GEN_DIR)) UnityEditor.AssetDatabase.CreateFolder("Assets/NightMaintenance/Materials", "Generated");
                UnityEditor.AssetDatabase.CreateAsset(t, path);
                return t;
            }
#endif
            return make();
        }

        void MakeSurf(int k)
        {
            var s = (Surf)k; var info = SURF_INFO[k];
            Texture2D tex = null, nrm = null;
            string baseName = "Surf" + LOOK_VERSION + "_" + s;
            // (both made in one go: the second load finds the asset the first made)
            surfTex[k] = Generated(baseName, () => { GenSurf(s, info.size, info.bump, out tex, out nrm); return tex; });
            surfNrm[k] = Generated(baseName + "_N", () => { if (nrm == null) GenSurf(s, info.size, info.bump, out tex, out nrm); return nrm; });
        }

        Texture2D SurfTexture(int k, bool normal)
        {
            var own = cast != null ? cast.Surface((Surf)k) : null;
            if (own != null && own.texture != null) return normal ? own.normalMap : own.texture;   // yours (NMCast)
            if (surfTex == null || surfTex.Length != SURF_N || surfNrm == null || surfNrm.Length != SURF_N) { surfTex = new Texture2D[SURF_N]; surfNrm = new Texture2D[SURF_N]; }
            if (surfTex[k] == null || surfNrm[k] == null) MakeSurf(k);
            return normal ? surfNrm[k] : surfTex[k];
        }

        // a surface's material, tinted (by the room's / the object's colour, for the surfaces that are tinted)
        Material SurfMat(Surf s, Color tint)
        {
            int k = (int)s; var info = SURF_INFO[k];
            var own = cast != null ? cast.Surface(s) : null; bool mine = own != null && own.texture != null;
            var col = mine || !info.tint ? Color.white : new Color(tint.r, tint.g, tint.b, 1f);
            if (surfMats.TryGetValue((k, col), out var m) && m != null) return m;
            var tex = SurfTexture(k, false); var nrm = SurfTexture(k, true);
            m = NewMat(false);
            var sc = Vector2.one / (mine && own.tileMetres > 0.01f ? own.tileMetres : info.tile);
            m.color = col; if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            m.mainTexture = tex; m.mainTextureScale = sc;
            if (m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", tex); m.SetTextureScale("_BaseMap", sc); }
            if (nrm != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP");
                if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", mine ? 1f : 1f);
            }
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", info.smooth);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", info.smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", info.metal);
            m = SaveMat(m, "Surf_" + s + "_" + ColorUtility.ToHtmlStringRGB(col) + (mine ? "_yours" : ""));
            surfMats[(k, col)] = m;
            return m;
        }

        // furniture picks its surface by its colour: browns are wood, greys are metal, the rest a light grime
        static Surf SurfOf(Color c)
        {
            Color.RGBToHSV(c, out float hue, out float sat, out float val);
            if (hue > .03f && hue < .12f && sat > .3f && val > .12f && val < .7f) return Surf.Wood;
            if (sat < .16f && val > .3f && val < .8f) return Surf.Metal;
            return Surf.Plain;
        }

        // an object made of a surface (a cube gets UVs by the metre, so the texture tiles at its real size)
        GameObject Skin(GameObject g, Surf s, Color tint)
        {
            if (g == null) return g;
            var r = g.GetComponent<Renderer>(); if (r == null) return g;
            r.sharedMaterial = SurfMat(s, tint);
            var mf = g.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name.StartsWith("Cube")) mf.sharedMesh = WorldCube(g.transform.localScale);
            return g;
        }

        // ================= meshes: a cube with UVs in metres (by its size), and one with 0-1 on every face =================
        Mesh WorldCube(Vector3 size)
        {
            var key = new Vector3Int(Mathf.RoundToInt(size.x * 100), Mathf.RoundToInt(size.y * 100), Mathf.RoundToInt(size.z * 100));
            if (uvCubes.TryGetValue(key, out var m) && m != null) return m;
            m = BuildCube(new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)), "Cube " + key.x + "x" + key.y + "x" + key.z);
            uvCubes[key] = m;
            return m;
        }
        Mesh Cube01 => cube01 != null ? cube01 : (cube01 = BuildCube(Vector3.zero, "Cube 0-1"));

        // size zero: 0-1 on each face. The sides' textures stand upright and read the right way round from the front.
        static Mesh BuildCube(Vector3 size, string name)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tg = new List<Vector4>(); var tri = new List<int>();
            void Face(Vector3 nrm, Vector3 a, Vector3 b)
            {
                int o = v.Count;
                var c = nrm * .5f;
                float su = size == Vector3.zero ? 1 : Mathf.Abs(Vector3.Dot(a, size)), sv = size == Vector3.zero ? 1 : Mathf.Abs(Vector3.Dot(b, size));
                Vector3[] corner = { c - a * .5f - b * .5f, c + a * .5f - b * .5f, c + a * .5f + b * .5f, c - a * .5f + b * .5f };
                float w = Vector3.Dot(Vector3.Cross(nrm, a), b) > 0 ? 1 : -1;
                foreach (var p in corner) { v.Add(p); n.Add(nrm); uv.Add(new Vector2((Vector3.Dot(p, a) + .5f) * su, (Vector3.Dot(p, b) + .5f) * sv)); tg.Add(new Vector4(a.x, a.y, a.z, w)); }
                if (Vector3.Dot(Vector3.Cross(a, b), nrm) > 0) tri.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });
                else tri.AddRange(new[] { o, o + 2, o + 1, o, o + 3, o + 2 });
            }
            foreach (var side in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back }) Face(side, Vector3.Cross(side, Vector3.up), Vector3.up);
            Face(Vector3.up, Vector3.right, Vector3.forward);
            Face(Vector3.down, Vector3.right, Vector3.back);
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTangents(tg); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        // ================= pictures =================
        // 0-5 rock posters, 6-9 arcade screens, 10-13 marquees, 14 the monitors' idle screen, 15 a cabinet's side art
        const int PIC_POSTER = 0, PIC_SCREEN = 6, PIC_MARQUEE = 10, PIC_MONITOR = 14, PIC_SIDE = 15, PIC_N = 16;
        [SerializeField, HideInInspector] Texture2D[] lookPics = new Texture2D[0];
        readonly Dictionary<(int, Color, bool), Material> picMats = new Dictionary<(int, Color, bool), Material>();

        static Vector2Int PicSize(int id) => id < PIC_SCREEN ? new Vector2Int(256, 384) : id < PIC_MARQUEE ? new Vector2Int(256, 192) : id < PIC_MONITOR ? new Vector2Int(256, 64) : id == PIC_MONITOR ? new Vector2Int(256, 160) : new Vector2Int(128, 256);

        static readonly Color[] NEON = { new Color(1f, .2f, .65f), new Color(.2f, .9f, 1f), new Color(1f, .85f, .2f), new Color(.65f, .3f, 1f), new Color(.5f, 1f, .3f), new Color(1f, .45f, .15f) };

        static Color PicPixel(int id, float u, float v, float aspect)
        {
            float x = (u - .5f) * aspect, y = v - .5f;   // (x scaled so shapes stay round)
            if (id < PIC_SCREEN)   // posters: white shapes on a dark ground (the poster's colour tints them), a pale border
            {
                int k = id - PIC_POSTER;
                if (u < .05f || u > .95f || v < .04f || v > .96f) return new Color(.92f, .9f, .85f);
                float sh = .22f;   // the ground
                float px = (u - .5f) / .9f * aspect, py = (v - .5f) / .92f;
                bool on = false; float glow = 0;
                switch (k)
                {
                    case 0: on = InStar(px, py - .05f, .3f); glow = Mathf.Abs(Mathf.Sin(Mathf.Atan2(px, py - .05f) * 8f)) > .7f ? .35f : 0; break;   // a star in a sunburst
                    case 1:   // a guitar, leaning
                    {
                        float c = Mathf.Cos(.5f), s = Mathf.Sin(.5f), gx = px * c - py * s, gy = px * s + py * c;
                        on = (gx * gx / .03f + (gy + .18f) * (gy + .18f) / .02f < 1) || (gx * gx / .018f + (gy + .02f) * (gy + .02f) / .012f < 1) || (Mathf.Abs(gx) < .025f && gy > 0 && gy < .36f) || (Mathf.Abs(gx) < .045f && gy > .34f && gy < .42f);
                        glow = InStar(px + .22f, py - .3f, .06f) || InStar(px - .25f, py + .32f, .05f) ? 1 : 0; break;
                    }
                    case 2: on = InBolt(px / .7f, py / .8f, .12f); glow = Mathf.Abs(Mathf.Sqrt(px * px + py * py) - .38f) < .02f ? 1 : 0; break;   // a bolt in a ring
                    case 3: { float d = Mathf.Sqrt(px * px + (py + .05f) * (py + .05f)); on = d < .34f && d > .06f && Mathf.Sin(d * 120f) > -.6f; glow = d < .05f ? 1 : InStar(px - .2f, py - .35f, .05f) ? 1 : 0; break; }   // a record
                    case 4:   // a microphone and sparkles
                    {
                        on = (px * px + (py - .18f) * (py - .18f) < .012f) || (Mathf.Abs(px) < .035f && py < .1f && py > -.3f) || (Mathf.Abs(py + .32f) < .02f && Mathf.Abs(px) < .14f);
                        glow = InStar(px - .2f, py - .25f, .05f) || InStar(px + .22f, py - .05f, .04f) || InStar(px - .18f, py + .15f, .035f) ? 1 : 0; break;
                    }
                    default:   // a band under three spotlights
                    {
                        for (int b = -1; b <= 1; b++)
                        {
                            float bx = px - b * .2f;
                            if (bx * bx + (py + .02f) * (py + .02f) < .005f || (Mathf.Abs(bx) < .06f && py < -.05f && py > -.32f)) on = true;
                            if (py > -.32f && Mathf.Abs(bx) < (.42f - py) * .12f) glow = Mathf.Max(glow, .25f);
                        }
                        if (py < -.32f) sh = .4f;   // the stage
                        break;
                    }
                }
                float l = on ? .95f : sh + glow * .55f;
                return new Color(l, l, l);
            }
            if (id < PIC_MARQUEE)   // arcade screens: bright pixel art on black
            {
                int k = id - PIC_SCREEN;
                float qx = Mathf.Floor(u * 96) / 96, qy = Mathf.Floor(v * 72) / 72;   // chunky pixels
                float scan = Frac(v * 72) < .25f ? .7f : 1f;
                Color c = Color.black;
                switch (k)
                {
                    case 0:   // a space shooter: stars, rows of invaders, a ship
                        if (Hash(Mathf.FloorToInt(qx * 96), Mathf.FloorToInt(qy * 72), 60) > .985f) c = new Color(.7f, .7f, .8f);
                        for (int r = 0; r < 3; r++) for (int i = 0; i < 6; i++)
                            { float ix = .2f + i * .12f, iy = .78f - r * .1f; if (Mathf.Abs(qx - ix) < .035f && Mathf.Abs(qy - iy) < .03f && !(Mathf.Abs(qx - ix) < .012f && qy < iy)) c = NEON[(r + 1) % NEON.Length]; }
                        if (qy < .16f && qy > .06f && Mathf.Abs(qx - .45f) < (.16f - qy) * .6f) c = new Color(.3f, 1f, .4f);
                        if (Mathf.Abs(qx - .45f) < .008f && qy > .2f && qy < .3f) c = Color.white;
                        break;
                    case 1:   // a neon maze with dots and a runner
                    {
                        int mx = Mathf.FloorToInt(qx * 12), my = Mathf.FloorToInt(qy * 9); float fx = Frac(qx * 12), fy = Frac(qy * 9);
                        bool wallX = Hash(mx, my, 61) > .5f, edge = fx < .12f && wallX || fy < .12f && !wallX;
                        if (edge) c = new Color(.25f, .35f, 1f);
                        else if (Mathf.Abs(fx - .55f) < .08f && Mathf.Abs(fy - .55f) < .1f) c = new Color(1f, .85f, .7f);
                        if (Mathf.Abs(qx - .6f) + Mathf.Abs(qy - .45f) < .05f) c = new Color(1f, .2f, .65f);
                        break;
                    }
                    case 2:   // a road racing into a sunset
                    {
                        if (qy > .55f) { c = Color.Lerp(new Color(1f, .4f, .2f), new Color(.35f, .05f, .4f), (qy - .55f) / .45f); if ((qx - .5f) * (qx - .5f) + (qy - .6f) * (qy - .6f) < .02f && Frac(qy * 24) > .3f) c = new Color(1f, .85f, .2f); }
                        else
                        {
                            float wRoad = .05f + (.55f - qy) * .9f;
                            c = Mathf.Abs(qx - .5f) < wRoad ? new Color(.2f, .2f, .25f) : new Color(.1f, .05f, .2f);
                            if (Mathf.Abs(Mathf.Abs(qx - .5f) - wRoad) < .01f) c = new Color(1f, .2f, .65f);
                            if (Mathf.Abs(qx - .5f) < .01f && Frac(1f / (qy + .05f) * 1.5f) > .5f) c = Color.white;
                            if (qy < .14f && qy > .05f && Mathf.Abs(qx - .5f) < .07f) c = new Color(.2f, .9f, 1f);
                        }
                        break;
                    }
                    default:   // a rhythm game: four lanes, notes falling to the fret bar
                    {
                        int lane = Mathf.FloorToInt((qx - .2f) / .15f);
                        if (lane >= 0 && lane < 4)
                        {
                            float lx = Frac((qx - .2f) / .15f);
                            c = lx < .06f ? new Color(.3f, .3f, .4f) : new Color(.05f, .03f, .1f);
                            if (Mathf.Abs(qy - .15f) < .02f) c = NEON[lane];
                            if (Hash(lane, Mathf.FloorToInt(qy * 9), 62) > .55f && Frac(qy * 9) < .35f && lx > .2f && lx < .8f && qy > .2f) c = NEON[lane];
                        }
                        break;
                    }
                }
                return c * scan;
            }
            if (id < PIC_MONITOR)   // marquees: a gradient, a stripe and stars
            {
                int k = id - PIC_MARQUEE; var a = NEON[k % NEON.Length]; var b = NEON[(k + 2) % NEON.Length];
                var c = Color.Lerp(a, b, u) * .55f;
                if (Mathf.Abs(v - .5f) < .07f) c = Color.white * .9f;
                if (Mathf.Abs(v - .5f) < .12f && Mathf.Abs(v - .5f) >= .07f) c = Color.Lerp(c, Color.white, .3f);
                for (int i = 0; i < 5; i++) if (InStar((u - (.1f + i * .2f)) * aspect, v - .5f + (i % 2 == 0 ? .18f : -.18f), .14f, i)) c = i % 2 == 0 ? b : a;
                if (u < .02f || u > .98f || v < .06f || v > .94f) c = new Color(.1f, .08f, .12f);
                return c;
            }
            if (id == PIC_MONITOR)   // the monitors' idle screen: dark green, a grid, lines of 'text', scanlines
            {
                var c = new Color(.02f, .1f, .06f);
                if (Frac(u * 8) < .02f || Frac(v * 5) < .03f) c = new Color(.04f, .22f, .12f);
                int line = Mathf.FloorToInt(v * 14);
                if (line > 1 && line < 12 && u > .08f && u < .08f + Hash(line, 0, 63) * .6f && Frac(v * 14) > .3f && Frac(u * 40) > .25f) c = new Color(.25f, .9f, .45f);
                if (u > .82f && u < .92f && v > .78f && v < .88f) c = new Color(.25f, .9f, .45f);
                if (Frac(v * 80) < .3f) c *= .7f;
                return c;
            }
            {   // a cabinet's side art: a purple to pink fade, a bolt and stars
                var c = Color.Lerp(new Color(.15f, .05f, .3f), new Color(.85f, .15f, .5f), v);
                if (InBolt(x * 1.6f, y * 1.1f, .1f)) c = new Color(1f, .9f, .3f);
                if (InStar(x + .15f, y - .35f, .08f) || InStar(x - .12f, y + .32f, .06f)) c = Color.white;
                return c;
            }
        }

        Texture2D Pic(int id)
        {
            if (lookPics == null || lookPics.Length != PIC_N) lookPics = new Texture2D[PIC_N];
            if (lookPics[id] != null) return lookPics[id];
            lookPics[id] = Generated("Pic" + LOOK_VERSION + "_" + id, () =>
            {
                var sz = PicSize(id); var px = new Color[sz.x * sz.y]; float aspect = (float)sz.x / sz.y;
                for (int y = 0; y < sz.y; y++) for (int x = 0; x < sz.x; x++) { var c = PicPixel(id, (x + .5f) / sz.x, (y + .5f) / sz.y, aspect); c.a = 1; px[y * sz.x + x] = c; }
                var t = new Texture2D(sz.x, sz.y, TextureFormat.RGBA32, true) { name = "Pic_" + id, wrapMode = TextureWrapMode.Clamp, filterMode = id >= PIC_SCREEN && id < PIC_MARQUEE ? FilterMode.Point : FilterMode.Bilinear };
                t.SetPixels(px); t.Apply(true);
                return t;
            });
            return lookPics[id];
        }

        // a picture's material: glowing (screens, marquees) or lit (posters, side art), tinted
        Material PicMat(int id, Color tint, bool glow)
        {
            var key = (id, tint, glow);
            if (picMats.TryGetValue(key, out var m) && m != null) return m;
            var t = Pic(id);
            m = NewMat(glow);
            m.color = tint; if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            m.mainTexture = t; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
            if (!glow && m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .3f);
            m = SaveMat(m, "Pic_" + id + "_" + ColorUtility.ToHtmlStringRGB(tint) + (glow ? "_glow" : ""));
            picMats[key] = m;
            return m;
        }

        // which poster design (the same every build)
        static int PosterOf(string col, Vector3 at)
        {
            int h = 7; foreach (char ch in col) h = (h * 31 + ch) & 0xffff;
            return ((h + Mathf.Abs(Mathf.RoundToInt(at.x * 7 + at.z * 3))) & 0x7fffffff) % 6;
        }

        // a box showing a picture on its faces (the right way up, and round)
        GameObject PicBox(Vector3 pos, Vector3 size, int id, Color tint, bool glow, Transform par)
        {
            var g = Box(pos, size, tint, false, par, PrimitiveType.Cube, glow);
            g.GetComponent<Renderer>().sharedMaterial = PicMat(id, tint, glow);
            g.GetComponent<MeshFilter>().sharedMesh = Cube01;
            return g;
        }

        // ================= rock-star bits (local coordinates of the parent) =================
        // a flat 5-pointed star facing the parent's +Z
        void StarShape(Transform par, Vector3 at, float r, Color c, bool glow, float spin = 0)
        {
            var g = Group("Star", at, par); g.localRotation = Quaternion.Euler(0, 0, spin);
            var core = Box(Vector3.zero, new Vector3(r * .9f, .02f, r * .9f), c, false, g, PrimitiveType.Cylinder, glow);
            core.transform.localRotation = Quaternion.Euler(90, 0, 0);
            for (int i = 0; i < 5; i++)
            {
                var dir = Quaternion.Euler(0, 0, i * 72f) * Vector3.up;
                var ray = Box(dir * r * .55f, new Vector3(r * .34f, r * .62f, .02f), c, false, g, PrimitiveType.Cube, glow);
                ray.transform.localRotation = Quaternion.Euler(0, 0, i * 72f);
                var tip = Box(dir * r * .85f, new Vector3(r * .16f, r * .3f, .021f), c, false, g, PrimitiveType.Cube, glow);
                tip.transform.localRotation = Quaternion.Euler(0, 0, i * 72f);
            }
        }

        // a zig-zag lightning bolt facing the parent's +Z, h tall
        void BoltShape(Transform par, Vector3 at, float h, Color c, bool glow)
        {
            var g = Group("Bolt", at, par);
            void Seg(float x, float y, float len, float ang) { var s = Box(new Vector3(x, y, 0) * h, new Vector3(.13f * h, len * h, .02f), c, false, g, PrimitiveType.Cube, glow); s.transform.localRotation = Quaternion.Euler(0, 0, ang); }
            Seg(.06f, .27f, .5f, -25f); Seg(0, 0, .34f, 70f); Seg(-.06f, -.27f, .5f, -25f);
        }

        // a guitar (kind 0: round body, 1: star body, 2: a keytar), its strings facing +Z, its neck up along +Y
        void Guitar(Transform par, Vector3 at, Vector3 euler, Color body, int kind, float scale = 1f)
        {
            var g = Group(kind == 2 ? "Keytar" : "Guitar", at, par); g.localRotation = Quaternion.Euler(euler); g.localScale = Vector3.one * scale;
            var dark = new Color(.08f, .07f, .08f); var chrome = new Color(.75f, .76f, .8f);
            if (kind == 2)
            {
                Box(new Vector3(0, 0, 0), new Vector3(.62f, .16f, .06f), body, false, g);
                Box(new Vector3(.02f, -.03f, .032f), new Vector3(.46f, .06f, .01f), new Color(.95f, .95f, .92f), false, g);   // the keys
                for (int i = 0; i < 9; i++) if (i % 7 != 2 && i % 7 != 6) Box(new Vector3(-.19f + i * .05f, -.012f, .039f), new Vector3(.025f, .035f, .01f), dark, false, g);
                Box(new Vector3(-.44f, .05f, 0), new Vector3(.3f, .05f, .04f), body, false, g);   // the neck
                Box(new Vector3(-.6f, .07f, 0), new Vector3(.06f, .1f, .045f), dark, false, g);
                for (int i = 0; i < 3; i++) Box(new Vector3(.18f + i * .03f, .05f, .033f), new Vector3(.015f, .015f, .01f), NEON[i], false, g, PrimitiveType.Sphere, true);
                return;
            }
            if (kind == 1) StarShape(g, new Vector3(0, -.12f, 0), .24f, body, false, 18f);
            else
            {
                Box(new Vector3(0, -.16f, 0), new Vector3(.36f, .3f, .07f), body, false, g, PrimitiveType.Sphere);
                Box(new Vector3(0, .03f, 0), new Vector3(.28f, .24f, .07f), body, false, g, PrimitiveType.Sphere);
                Box(new Vector3(.06f, -.1f, .036f), new Vector3(.12f, .14f, .01f), new Color(.92f, .9f, .86f), false, g, PrimitiveType.Sphere);   // the pickguard
            }
            foreach (float py in new[] { -.08f, -.17f }) Box(new Vector3(0, py, .04f), new Vector3(.1f, .025f, .015f), chrome, false, g);   // pickups
            Box(new Vector3(0, -.25f, .04f), new Vector3(.1f, .02f, .02f), dark, false, g);   // the bridge
            Box(new Vector3(0, .33f, 0), new Vector3(.055f, .55f, .03f), new Color(.35f, .2f, .1f), false, g);   // the neck
            for (int i = 0; i < 6; i++) Box(new Vector3(0, .1f + i * .085f, .016f), new Vector3(.056f, .004f, .004f), chrome, false, g);   // frets
            Box(new Vector3(0, .12f, .02f), new Vector3(.03f, .8f, .003f), chrome, false, g);   // the strings
            Box(new Vector3(0, .65f, 0), new Vector3(.08f, .13f, .035f), dark, false, g);   // the headstock
        }

        // a mic on a stand (feet at 0)
        void MicStand(Transform par, Vector3 at, float h = 1.45f)
        {
            var g = Group("Mic stand", at, par);
            var dark = new Color(.08f, .08f, .09f);
            Box(new Vector3(0, .01f, 0), new Vector3(.3f, .01f, .3f), dark, false, g, PrimitiveType.Cylinder);
            Box(new Vector3(0, h / 2, 0), new Vector3(.025f, h / 2, .025f), new Color(.6f, .6f, .65f), false, g, PrimitiveType.Cylinder);
            var boom = Box(new Vector3(0, h, .1f), new Vector3(.02f, .12f, .02f), new Color(.6f, .6f, .65f), false, g, PrimitiveType.Cylinder);
            boom.transform.localRotation = Quaternion.Euler(70, 0, 0);
            Box(new Vector3(0, h + .04f, .22f), new Vector3(.07f, .09f, .07f), new Color(.25f, .25f, .28f), false, g, PrimitiveType.Sphere);
        }

        // a speaker cabinet (feet at 0, facing +Z)
        void Speaker(Transform par, Vector3 at, float yaw, float w, float h)
        {
            var g = Group("Speaker", at, par, yaw);
            Box(new Vector3(0, h / 2, 0), new Vector3(w, h, .5f), new Color(.07f, .07f, .08f), false, g);
            int n = h > w * 1.4f ? 2 : 1;
            for (int i = 0; i < n; i++)
            {
                float cy = h * (i + .5f) / n, r = Mathf.Min(w * .8f, h / n * .8f);
                var cone = Box(new Vector3(0, cy, .25f), new Vector3(r, .02f, r), new Color(.16f, .16f, .18f), false, g, PrimitiveType.Cylinder); cone.transform.localRotation = Quaternion.Euler(90, 0, 0);
                var cap = Box(new Vector3(0, cy, .27f), new Vector3(r * .3f, .03f, r * .3f), new Color(.3f, .3f, .32f), false, g, PrimitiveType.Sphere);
            }
            foreach (int sx in new[] { -1, 1 }) foreach (int sy in new[] { 0, 1 })
                Box(new Vector3(sx * (w / 2 - .02f), sy * h + (sy == 0 ? .02f : -.02f), .24f), new Vector3(.05f, .05f, .05f), new Color(.7f, .7f, .74f), false, g);   // metal corners
        }

        // a guitar amp (feet at 0, facing +Z)
        void Amp(Transform par, Vector3 at, float yaw, Color trim)
        {
            var g = Group("Amp", at, par, yaw);
            Box(new Vector3(0, .35f, 0), new Vector3(.7f, .7f, .32f), new Color(.08f, .08f, .09f), false, g);
            Box(new Vector3(0, .3f, .161f), new Vector3(.62f, .5f, .01f), new Color(.18f, .17f, .16f), false, g);   // the grille cloth
            Box(new Vector3(0, .63f, .162f), new Vector3(.62f, .08f, .01f), trim, false, g);   // the control strip
            for (int i = 0; i < 6; i++) { var k = Box(new Vector3(-.22f + i * .07f, .63f, .17f), new Vector3(.03f, .01f, .03f), new Color(.85f, .85f, .88f), false, g, PrimitiveType.Cylinder); k.transform.localRotation = Quaternion.Euler(90, 0, 0); }
            Box(new Vector3(.27f, .63f, .17f), new Vector3(.02f, .02f, .01f), new Color(1f, .2f, .2f), false, g, PrimitiveType.Sphere, true);
            Box(new Vector3(0, .72f, 0), new Vector3(.2f, .03f, .03f), new Color(.1f, .1f, .1f), false, g);   // the handle
        }

        // a stage spotlight can (hanging at 'at', pointing at 'target'), with its light
        void SpotCan(Transform par, Vector3 at, Vector3 target, Color c, int room)
        {
            var g = Group("Spotlight", at, par);
            g.rotation = Quaternion.LookRotation(target - at);
            Box(Vector3.zero, new Vector3(.22f, .16f, .22f), new Color(.08f, .08f, .09f), false, g, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(90, 0, 0);
            Box(new Vector3(0, 0, .17f), new Vector3(.19f, .01f, .19f), c, false, g, PrimitiveType.Cylinder, true).transform.localRotation = Quaternion.Euler(90, 0, 0);
            var lg = new GameObject("Stage spot"); lg.transform.SetParent(g, false); lg.transform.localPosition = new Vector3(0, 0, .2f);
            var l = lg.AddComponent<Light>(); l.type = LightType.Spot; l.color = c; l.intensity = 4f; l.range = 9f; l.spotAngle = 38f; l.innerSpotAngle = 20f; l.shadows = LightShadows.None;
            roomLights.Add(l); roomLightRoom.Add(room); roomLightFlicker.Add(false);
        }

        // ================= the rock-star stages =================
        // the main stage (web coordinates, like the stage itself: 12 x 4, top at 0.6, the curtain behind, the band at z -33)
        void BuildRockStage(Transform dn)
        {
            var rk = Group("Rock show", Vector3.zero, dn);
            float top = .6f; const float FACE = 180f;   // (the audience is towards -Z in Unity)
            int room = RoomAt(V(0, -33f));
            // speaker stacks at the front corners, amps at the back, a drum kit stage left, a mic in front of each of the band
            foreach (int s in new[] { -1, 1 })
            {
                Speaker(rk, V(s * 5.4f, top, -31.6f), FACE, .8f, .9f);
                Speaker(rk, V(s * 5.4f, top + .9f, -31.6f), FACE, .8f, .9f);
            }
            Amp(rk, V(3.6f, top, -34.2f), FACE, NEON[0]); Amp(rk, V(4.6f, top, -34.2f), FACE, NEON[1]);   // (stage right: the drums are stage left)
            var dk = Group("Drum kit", V(-4.5f, top, -34.0f), rk, FACE);
            Box(new Vector3(0, .1f, 0), new Vector3(1.4f, .2f, 1.1f), new Color(.1f, .08f, .12f), false, dk);   // the riser
            var bass = Box(new Vector3(0, .5f, .1f), new Vector3(.6f, .2f, .6f), new Color(.85f, .15f, .5f), false, dk, PrimitiveType.Cylinder); bass.transform.localRotation = Quaternion.Euler(90, 0, 0);
            StarShape(dk, new Vector3(0, .5f, .31f), .17f, Color.white, true);
            foreach (var (x, y, z, r) in new[] { (-.38f, .7f, .25f, .32f), (.38f, .72f, .2f, .3f), (-.15f, .9f, .05f, .26f), (.18f, .92f, .02f, .26f) })
            {
                Box(new Vector3(x, y, z), new Vector3(r, .1f, r), new Color(.85f, .15f, .5f), false, dk, PrimitiveType.Cylinder);
                Box(new Vector3(x, y + .055f, z), new Vector3(r * .96f, .005f, r * .96f), new Color(.92f, .9f, .86f), false, dk, PrimitiveType.Cylinder);
            }
            foreach (var (x, h) in new[] { (-.62f, 1.25f), (.62f, 1.35f) })
            {
                Box(new Vector3(x, .2f + h / 2, -.1f), new Vector3(.02f, h / 2, .02f), new Color(.6f, .6f, .65f), false, dk, PrimitiveType.Cylinder);
                Box(new Vector3(x, .2f + h, -.1f), new Vector3(.45f, .005f, .45f), new Color(.85f, .7f, .25f), false, dk, PrimitiveType.Cylinder);   // cymbals
            }
            foreach (var (x, z) in new[] { (0f, -32.25f), (-2.4f, -32.0f), (2.4f, -32.0f) }) MicStand(rk, V(x, top, z));
            // a lighting truss over the front of the stage, with three spotlights on the band
            var tr = Group("Truss", V(0, 3.95f, -31.3f), rk);
            float span = (V(6.2f, 0, -31.3f) - V(-6.2f, 0, -31.3f)).magnitude;
            foreach (var (y, z) in new[] { (.12f, .12f), (.12f, -.12f), (-.12f, .12f), (-.12f, -.12f) })
                Box(new Vector3(0, y, z), new Vector3(span, .04f, .04f), new Color(.7f, .7f, .74f), false, tr);
            for (float x = -span / 2; x <= span / 2; x += .4f) Box(new Vector3(x, 0, 0), new Vector3(.03f, .3f, .3f), new Color(.6f, .6f, .64f), false, tr);
            foreach (var (bx, col) in new[] { (-2.4f, NEON[0]), (0f, NEON[2]), (2.4f, NEON[1]) })
                SpotCan(rk, V(bx, 3.7f, -31.3f), V(bx, 1.4f, -33f), col, room);
            // neon on the backdrop: stars beside the banner, bolts beyond them, a row of little stars along the top
            var bd = Group("Backdrop neon", V(0, 0, -34.29f), rk, FACE);
            foreach (int s in new[] { -1, 1 })
            {
                StarShape(bd, new Vector3(s * 3.5f, 3.15f, .02f), .45f, s < 0 ? NEON[0] : NEON[1], true, s * 10f);
                BoltShape(bd, new Vector3(s * 4.8f, 3.0f, .02f), 1.1f, NEON[2], true);
            }
            for (int i = 0; i < 9; i++) StarShape(bd, new Vector3(-4f + i, 3.95f, .03f), .12f, NEON[i % NEON.Length], true, i * 13f);
        }

        // the encore stage (new coordinates): speakers, a mic, an amp and a big neon star on the back wall
        void BuildRockEncore(Transform P)
        {
            var g = Group("Encore rock show", Vector3.zero, P);
            const float FACE = 180f;   // (facing south, into the room)
            Speaker(g, VR(-27.7f, 0, -34.9f), FACE, .8f, 1.5f); Speaker(g, VR(-21.5f, 0, -34.9f), FACE, .8f, 1.5f);
            Amp(g, VR(-26.4f, 0, -35.0f), FACE, NEON[3]);
            MicStand(g, VR(-24.6f, 0, -33.6f));
            var wall = Group("Neon", VR(-24.6f, 0, -35.42f), g, FACE);
            StarShape(wall, new Vector3(0, 2.25f, .02f), .6f, NEON[0], true);
            BoltShape(wall, new Vector3(-1.4f, 2.1f, .02f), .9f, NEON[2], true);
            BoltShape(wall, new Vector3(1.4f, 2.1f, .02f), .9f, NEON[1], true);
        }

        // ================= the arcade cabinets and the office monitors =================
        // an arcade cabinet (feet at 0, facing +Z). NMCast's arcadeCabinetModel replaces the "Stand-in" when the game starts.
        Transform Cabinet(Transform par, float x, float z, float ry, int i)
        {
            var C = Group("Arcade cabinet", V(x, z), par, Yaw(ry));
            var s = Group("Stand-in", Vector3.zero, C);
            var trim = NEON[i % NEON.Length]; var body = new Color(.09f, .07f, .12f); var black = new Color(.02f, .02f, .03f);
            if (cabSide == null) BuildCabMeshes();
            foreach (int sg in new[] { -1, 1 })
            {
                var at = new Vector3(sg * .385f, 0, 0);
                MeshPart("Side", at, cabSide, Mat(body), s);                                                    // the sides: the classic profile, corners rounded
                MeshPart("Side art", at, sg > 0 ? cabArtR : cabArtL, PicMat(PIC_SIDE, Color.white, false), s);   // their art, cut to the same shape
                MeshPart("T-molding", at, cabTrim, Mat(trim, true), s, false);                                   // the glowing edge all the way round
            }
            Box(new Vector3(0, .91f, -.36f), new Vector3(.74f, 1.82f, .04f), body, false, s);   // the back
            Box(new Vector3(0, 1.885f, -.01f), new Vector3(.74f, .03f, .64f), body, false, s);   // the top
            Box(new Vector3(0, .45f, .3f), new Vector3(.74f, .9f, .12f), body, false, s);   // the lower front, with the coin door
            Box(new Vector3(0, .52f, .362f), new Vector3(.3f, .34f, .01f), new Color(.2f, .2f, .24f), false, s);
            foreach (float cx in new[] { -.06f, .06f }) Box(new Vector3(cx, .6f, .368f), new Vector3(.035f, .06f, .006f), new Color(1f, .45f, .1f), false, s, PrimitiveType.Cube, true);
            Box(new Vector3(0, .07f, .367f), new Vector3(.74f, .14f, .01f), black, false, s);   // the kick plate
            // the control panel, sloping towards you: a stick and four buttons
            var cp = Group("Controls", new Vector3(0, .96f, .33f), s); cp.localRotation = Quaternion.Euler(15, 0, 0);
            Box(Vector3.zero, new Vector3(.74f, .08f, .3f), new Color(.14f, .12f, .18f), false, cp);
            Box(new Vector3(0, 0, .15f), new Vector3(.08f, .37f, .08f), new Color(.14f, .12f, .18f), false, cp, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(0, 0, 90);   // a rounded front edge
            Box(new Vector3(0, .041f, .02f), new Vector3(.7f, .002f, .24f), PIC_PANEL_TINT(trim), false, cp);   // a coloured overlay on the panel
            Box(new Vector3(-.17f, .045f, 0), new Vector3(.08f, .01f, .08f), black, false, cp, PrimitiveType.Cylinder);
            Box(new Vector3(-.17f, .09f, 0), new Vector3(.018f, .05f, .018f), new Color(.7f, .7f, .7f), false, cp, PrimitiveType.Cylinder);
            Box(new Vector3(-.17f, .15f, 0), new Vector3(.06f, .06f, .06f), new Color(.9f, .1f, .15f), false, cp, PrimitiveType.Sphere);
            for (int b = 0; b < 4; b++)
            {
                var bp = new Vector3(.02f + (b % 2) * .08f + (b / 2) * .03f, .045f, .04f - (b / 2) * .08f);
                Box(bp, new Vector3(.06f, .006f, .06f), black, false, cp, PrimitiveType.Cylinder);   // the button's bezel
                Box(bp + Vector3.up * .008f, new Vector3(.045f, .025f, .045f), NEON[(b + i) % NEON.Length], false, cp, PrimitiveType.Sphere, true);   // a domed cap
            }
            foreach (float px in new[] { .28f, .33f }) Box(new Vector3(px, .045f, -.08f), new Vector3(.03f, .006f, .03f), Color.white, false, cp, PrimitiveType.Cylinder, true);   // 1P / 2P start
            // the screen, in a black bezel, tipped back towards you
            Box(new Vector3(0, 1.3f, .06f), new Vector3(.74f, .62f, .02f), body, false, s);
            var sc = Group("Screen", new Vector3(0, 1.3f, .2f), s); sc.localRotation = Quaternion.Euler(-12, 0, 0);
            Box(Vector3.zero, new Vector3(.68f, .56f, .03f), black, false, sc);
            Box(new Vector3(0, 0, -.06f), new Vector3(.6f, .48f, .12f), black, false, sc, PrimitiveType.Sphere);   // the tube bulging out behind the bezel
            PicBox(new Vector3(0, 0, .017f), new Vector3(.58f, .44f, .005f), PIC_SCREEN + i % 4, Color.white, true, sc);
            // the speaker grille and the lit marquee up top
            Box(new Vector3(0, 1.62f, .3f), new Vector3(.66f, .06f, .02f), black, false, s);
            Box(new Vector3(0, 1.76f, .29f), new Vector3(.74f, .22f, .14f), body, false, s);
            PicBox(new Vector3(0, 1.76f, .362f), new Vector3(.7f, .18f, .005f), PIC_MARQUEE + i % 4, Color.white, true, s);
            return C;
        }

        // a thin rope or string from a to b (world positions under par's space: the level's groups sit at the origin)
        GameObject Rope(Vector3 a, Vector3 b, float thick, Color col, Transform par)
        {
            var d = b - a;
            var r = Box((a + b) / 2, new Vector3(thick * 2, d.magnitude / 2, thick * 2), col, false, par, PrimitiveType.Cylinder);
            r.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.up);
            r.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        // a triangle pennant hanging from its top edge at 'at' (facing along z, seen from both sides)
        GameObject Pennant(Vector3 at, float w, float h, Color col, Transform par)
        {
            if (pennant == null)
            {
                pennant = new Mesh { name = "Pennant" };
                pennant.SetVertices(new List<Vector3> { new Vector3(-.5f, 0, .005f), new Vector3(.5f, 0, .005f), new Vector3(0, -1, .005f), new Vector3(-.5f, 0, -.005f), new Vector3(.5f, 0, -.005f), new Vector3(0, -1, -.005f) });
                pennant.SetNormals(new List<Vector3> { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.back, Vector3.back, Vector3.back });
                pennant.SetUVs(0, new List<Vector2> { new Vector2(0, 1), new Vector2(1, 1), new Vector2(.5f, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(.5f, 0) });
                pennant.SetTriangles(new[] { 0, 2, 1, 3, 4, 5 }, 0);
                pennant.RecalculateBounds();
            }
            var g = MeshPart("Pennant", at, pennant, Mat(col), par);
            g.transform.localScale = new Vector3(w, h, 1);
            return g;
        }

        static Color PIC_PANEL_TINT(Color trim) { var c = Color.Lerp(new Color(.14f, .12f, .18f), trim, .35f); c.a = 1; return c; }

        // a mesh object (no collider), like Box but with a mesh of its own
        GameObject MeshPart(string name, Vector3 pos, Mesh mesh, Material mat, Transform par, bool shadows = true)
        {
            var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            g.transform.SetParent(par, false); g.transform.localPosition = pos;
            g.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = mat;
            if (!shadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g;
        }

        // the cabinet's side, seen from the side: (z forward, y up, corner radius). Feet, the lower front, the control
        // panel's lip jutting out, the screen's slope back, the marquee's overhang and the top.
        static readonly Vector3[] CAB_PROFILE =
        {
            new Vector3(-.38f, 0, 0), new Vector3(.38f, 0, 0), new Vector3(.38f, .88f, .02f), new Vector3(.49f, .9f, .03f), new Vector3(.49f, .99f, .03f),
            new Vector3(.2f, 1.08f, .03f), new Vector3(.13f, 1.6f, .02f), new Vector3(.37f, 1.62f, .02f), new Vector3(.37f, 1.9f, .07f), new Vector3(-.38f, 1.9f, .07f),
        };
        const float CAB_SIDE_T = .03f;

        // the profile with its corners rounded off, counter-clockwise in (z, y)
        static List<Vector2> CabOutline()
        {
            var o = new List<Vector2>(); int n = CAB_PROFILE.Length;
            for (int i = 0; i < n; i++)
            {
                Vector2 p = CAB_PROFILE[i], a = CAB_PROFILE[(i + n - 1) % n], b = CAB_PROFILE[(i + 1) % n]; float r = CAB_PROFILE[i].z;
                if (r <= 0) { o.Add(p); continue; }
                r = Mathf.Min(r, (a - p).magnitude * .45f, (b - p).magnitude * .45f);
                Vector2 st = p + (a - p).normalized * r, en = p + (b - p).normalized * r;
                for (int k = 0; k <= 4; k++) { float t = k / 4f; o.Add((1 - t) * (1 - t) * st + 2 * (1 - t) * t * p + t * t * en); }
            }
            float area = 0; for (int i = 0; i < o.Count; i++) { var a = o[i]; var b = o[(i + 1) % o.Count]; area += a.x * b.y - b.x * a.y; }
            if (area < 0) o.Reverse();
            return o;
        }

        // ear clipping (a simple polygon, counter-clockwise): the triangles as indices into pts
        static List<int> Triangulate(List<Vector2> pts)
        {
            var idx = new List<int>(); for (int i = 0; i < pts.Count; i++) idx.Add(i);
            var tris = new List<int>();
            float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            int guard = 0;
            while (idx.Count > 3 && guard++ < 10000)
            {
                int cut = -1;
                for (int i = 0; i < idx.Count && cut < 0; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    Vector2 a = pts[ia], b = pts[ib], c = pts[ic];
                    if (Cross(a, b, c) <= 1e-8f) continue;   // a dent, not an ear
                    bool inside = false;
                    foreach (int j in idx)
                    {
                        if (j == ia || j == ib || j == ic) continue;
                        var q = pts[j];
                        if (Cross(a, b, q) >= 0 && Cross(b, c, q) >= 0 && Cross(c, a, q) >= 0) { inside = true; break; }
                    }
                    if (!inside) cut = i;
                }
                if (cut < 0) cut = 0;   // (only flat bits left: clip one anyway)
                tris.Add(idx[(cut + idx.Count - 1) % idx.Count]); tris.Add(idx[cut]); tris.Add(idx[(cut + 1) % idx.Count]);
                idx.RemoveAt(cut);
            }
            if (idx.Count == 3) tris.AddRange(idx);
            return tris;
        }

        // the side (a slab cut to the profile), its art (one face, its picture stretched over the shape and reading the
        // right way round from outside) and the T-molding (a glowing band round every edge but the floor)
        void BuildCabMeshes()
        {
            var pts = CabOutline(); var tri = Triangulate(pts); int n = pts.Count;
            float zMin = float.MaxValue, zMax = float.MinValue, yMax = 0;
            foreach (var p in pts) { zMin = Mathf.Min(zMin, p.x); zMax = Mathf.Max(zMax, p.x); yMax = Mathf.Max(yMax, p.y); }
            Mesh Make(string name, bool caps, bool walls, float side, float grow, float half, int artSign)
            {
                var v = new List<Vector3>(); var nr = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                void Tri(int a, int b, int c, Vector3 want)
                {
                    if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), want) < 0) { t.Add(a); t.Add(c); t.Add(b); } else { t.Add(a); t.Add(b); t.Add(c); }
                }
                if (caps)
                    foreach (int sg in new[] { -1, 1 })
                    {
                        if (artSign != 0 && sg != artSign) continue;
                        int o = v.Count; var nrm = new Vector3(sg, 0, 0);
                        foreach (var p in pts)
                        {
                            v.Add(new Vector3(sg * (half + side), p.y, p.x)); nr.Add(nrm);
                            uv.Add(artSign == 0 ? new Vector2(p.x, p.y) : new Vector2(artSign > 0 ? (p.x - zMin) / (zMax - zMin) : (zMax - p.x) / (zMax - zMin), p.y / yMax));
                        }
                        for (int k = 0; k < tri.Count; k += 3) Tri(o + tri[k], o + tri[k + 1], o + tri[k + 2], nrm);
                    }
                if (walls)
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 a = pts[i], b = pts[(i + 1) % n];
                        if (grow > 0 && a.y < .001f && b.y < .001f) continue;   // (no trim along the floor)
                        var d = (b - a).normalized; var out2 = new Vector2(d.y, -d.x);   // outward, for a counter-clockwise outline
                        var nrm = new Vector3(0, out2.y, out2.x);
                        a += out2 * grow; b += out2 * grow;
                        int o = v.Count; float w = half + grow;
                        v.Add(new Vector3(-w, a.y, a.x)); v.Add(new Vector3(w, a.y, a.x)); v.Add(new Vector3(w, b.y, b.x)); v.Add(new Vector3(-w, b.y, b.x));
                        float len = (b - a).magnitude;
                        uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(2 * w, 0)); uv.Add(new Vector2(2 * w, len)); uv.Add(new Vector2(0, len));
                        for (int k = 0; k < 4; k++) nr.Add(nrm);
                        Tri(o, o + 1, o + 2, nrm); Tri(o, o + 2, o + 3, nrm);
                    }
                var m = new Mesh { name = name };
                m.SetVertices(v); m.SetNormals(nr); m.SetUVs(0, uv); m.SetTriangles(t, 0);
                m.RecalculateBounds(); m.RecalculateTangents();
                return m;
            }
            float h = CAB_SIDE_T / 2;
            cabSide = Make("Cabinet side", true, true, 0, 0, h, 0);
            cabArtR = Make("Cabinet side art R", true, false, .0015f, 0, h, 1);
            cabArtL = Make("Cabinet side art L", true, false, .0015f, 0, h, -1);
            cabTrim = Make("Cabinet T-molding", false, true, 0, .004f, h + .003f, 0);
        }

        // an office monitor's casing (a CRT): the screens are the game's own, in front of it. Pivot at the screen's middle,
        // facing the chair. NMCast's officeMonitorModel replaces the "Stand-in" when the game starts.
        void MonitorCasing(Transform o, int i)
        {
            var g = Group("Monitor casing", V(i * .9f, 1.05f, .11f), o, 180f);
            var s = Group("Stand-in", Vector3.zero, g);
            var shell = new Color(.13f, .13f, .15f); var dark = new Color(.06f, .06f, .07f);
            Box(new Vector3(0, .235f, -.02f), new Vector3(.76f, .06f, .07f), shell, false, s);   // the bezel round the screen
            Box(new Vector3(0, -.24f, -.02f), new Vector3(.76f, .07f, .07f), shell, false, s);
            foreach (int sg in new[] { -1, 1 }) Box(new Vector3(sg * .355f, 0, -.02f), new Vector3(.05f, .42f, .07f), shell, false, s);
            Box(new Vector3(0, 0, -.13f), new Vector3(.72f, .48f, .16f), dark, false, s);   // the tube's box
            Box(new Vector3(0, -.01f, -.27f), new Vector3(.54f, .36f, .12f), shell, false, s);   // the back
            for (int k = 0; k < 5; k++) Box(new Vector3(-.16f + k * .08f, .175f, -.27f), new Vector3(.04f, .012f, .1f), dark, false, s);   // vents
            Box(new Vector3(0, -.268f, -.12f), new Vector3(.4f, .02f, .3f), dark, false, s);   // the foot
            Box(new Vector3(.31f, -.24f, .016f), new Vector3(.022f, .022f, .01f), new Color(.2f, 1f, .4f), false, s, PrimitiveType.Sphere, true);   // the power light
            foreach (float kx in new[] { .2f, .25f }) Box(new Vector3(kx, -.24f, .02f), new Vector3(.03f, .008f, .03f), new Color(.25f, .25f, .28f), false, s, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(90, 0, 0);
            Box(new Vector3(-.22f, -.24f, .016f), new Vector3(.12f, .025f, .005f), new Color(.55f, .55f, .6f), false, s);   // the maker's plate
            Box(new Vector3(0, -.15f, -.36f), new Vector3(.025f, .12f, .025f), dark, false, s, PrimitiveType.Cylinder).transform.localRotation = Quaternion.Euler(30, 0, 0);   // the cable
        }

        // (play time) your arcade cabinet and monitor models instead of the stand-ins
        void AttachLookModels()
        {
            if (cast == null || levelRoot == null || (cast.arcadeCabinetModel == null && cast.officeMonitorModel == null)) return;
            foreach (var t in levelRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Arcade cabinet" && cast.arcadeCabinetModel != null) AttachModel(t, cast.arcadeCabinetModel, Vector3.zero, Vector3.zero, 1f);
                else if (t.name == "Monitor casing" && cast.officeMonitorModel != null) AttachModel(t, cast.officeMonitorModel, Vector3.zero, Vector3.zero, 1f);
            }
        }
    }
}
