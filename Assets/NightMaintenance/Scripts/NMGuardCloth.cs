using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // Fine detail for the guard models' materials: a fabric weave, denim, ripstop, cordura, hi-vis mesh, leather grain,
    // knit and skin pores, each a small tiling texture (near white, so the wardrobe colours still tint it) and a normal
    // map. They're made in code the first time a guard is dressed. The .glb files carry the UVs (in metres) and tangents.
    public static class GuardCloth
    {
        public enum Kind { None, Poplin, Twill, Denim, Ripstop, Cordura, HiVisMesh, Leather, Knit, Skin }
        // metres per repeat, and how strong the bump is
        static readonly Dictionary<Kind, (float tile, float bump)> INFO = new Dictionary<Kind, (float, float)>
        {
            { Kind.Poplin, (.03f, .5f) }, { Kind.Twill, (.05f, .9f) }, { Kind.Denim, (.05f, 1.1f) }, { Kind.Ripstop, (.06f, .7f) },
            { Kind.Cordura, (.04f, 1.2f) }, { Kind.HiVisMesh, (.03f, 1.0f) }, { Kind.Leather, (.06f, .8f) }, { Kind.Knit, (.05f, 1.6f) }, { Kind.Skin, (.04f, .35f) },
        };
        static readonly Dictionary<Kind, (Texture2D tex, Texture2D nrm)> made = new Dictionary<Kind, (Texture2D, Texture2D)>();

        // which detail each of the model's materials gets
        public static Kind For(string material, GuardLook L)
        {
            switch (material)
            {
                case "shirt": return Kind.Poplin;
                case "trousers": return L != null && L.trousers == 1 ? Kind.Denim : Kind.Twill;
                case "cap": case "tie": return Kind.Twill;
                case "jacket": return L != null && L.outer == 2 ? Kind.None : Kind.Ripstop;   // (the raincoat stays smooth and shiny)
                case "vest_tac": return Kind.Cordura;
                case "vest_hi": return Kind.HiVisMesh;
                case "boot": case "belt": case "leather": case "glove": return Kind.Leather;
                case "beanie": return Kind.Knit;
                case "skin": case "face": case "skin_lid": return Kind.Skin;
                default: return Kind.None;
            }
        }

        public static void Apply(Material m, Kind k)
        {
            if (m == null) return;
            Texture2D tex = null, nrm = null; var sc = Vector2.one;
            if (k != Kind.None)
            {
                if (!made.TryGetValue(k, out var t) || t.tex == null) { t = Make(k, 256); made[k] = t; }
                tex = t.tex; nrm = t.nrm; sc = Vector2.one / INFO[k].tile;
            }
            m.mainTexture = tex; m.mainTextureScale = sc;
            if (m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", tex); m.SetTextureScale("_BaseMap", sc); }
            if (m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", nrm); m.SetTextureScale("_BumpMap", sc);
                if (nrm != null) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
                if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1f);
            }
        }

        // ---- the generators: (u, v) in 0..1 across one tile, out a brightness (0..1, mostly near 1) and a height ----
        static float Hash(int x, int y, int s) { unchecked { int h = x * 374761393 + y * 668265263 + s * 982451653; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; } }
        static float VNoise(float u, float v, int p, int s)
        {
            float x = u * p, y = v * p; int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y); float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float H(int a, int b) => Hash(((a % p) + p) % p, ((b % p) + p) % p, s);
            return Mathf.Lerp(Mathf.Lerp(H(x0, y0), H(x0 + 1, y0), fx), Mathf.Lerp(H(x0, y0 + 1), H(x0 + 1, y0 + 1), fx), fy);
        }
        static float Fbm(float u, float v, int p, int s) { float a = 0, w = .5f; for (int o = 0; o < 4; o++) { a += VNoise(u, v, p << o, s + o) * w; w *= .5f; } return a / .9375f; }
        const float TAU = Mathf.PI * 2;

        static void Pixel(Kind k, float u, float v, out float c, out float h)
        {
            switch (k)
            {
                case Kind.Poplin:   // a fine plain weave
                    {
                        float a = .5f + .5f * Mathf.Sin(u * TAU * 24), b = .5f + .5f * Mathf.Sin(v * TAU * 24);
                        h = Mathf.Lerp(a, b, Mathf.Repeat(Mathf.Floor(u * 24) + Mathf.Floor(v * 24), 2)) * .6f + Fbm(u, v, 8, 1) * .4f;
                        c = .93f + .07f * h; return;
                    }
                case Kind.Twill:    // diagonal ribs, each thread a little different
                    {
                        float r = .5f + .5f * Mathf.Sin((u + v) * TAU * 16);
                        float th = VNoise(u - v, 0, 32, 2);
                        h = r * (.75f + .25f * th); c = .88f + .12f * h - .05f * Fbm(u, v, 4, 3); return;
                    }
                case Kind.Denim:    // a steep twill in blue, the white weft showing through in flecks and slubs
                    {
                        float r = .5f + .5f * Mathf.Sin((u * 2 + v) * TAU * 12);
                        float weft = Mathf.Pow(VNoise(u * 3, v * .4f, 48, 4), 3);
                        float slub = Fbm(u * .2f, v, 16, 5);
                        h = r * .8f + weft * .2f; c = .72f + .22f * r + .35f * weft + .1f * (slub - .5f); return;
                    }
                case Kind.Ripstop:  // a fine weave with a thicker reinforcing grid
                    {
                        float gu = Mathf.Abs(Mathf.Repeat(u * 8, 1) - .5f), gv = Mathf.Abs(Mathf.Repeat(v * 8, 1) - .5f);
                        float grid = Mathf.Max(Mathf.SmoothStep(.42f, .48f, gu), Mathf.SmoothStep(.42f, .48f, gv));
                        float fine = .5f + .25f * (Mathf.Sin(u * TAU * 48) + Mathf.Sin(v * TAU * 48));
                        h = fine * .4f + grid * .6f; c = .92f + .06f * fine - .06f * grid; return;
                    }
                case Kind.Cordura:  // a chunky basket weave
                    {
                        float a = Mathf.Sin(u * TAU * 12), b = Mathf.Sin(v * TAU * 12);
                        h = .5f + .25f * (a * Mathf.Sign(b) + b * Mathf.Sign(a)) * .5f + .25f * Fbm(u, v, 8, 6);
                        c = .85f + .15f * h; return;
                    }
                case Kind.HiVisMesh: // a net of little holes
                    {
                        float x = u * 10, y = v * 10 + (Mathf.Floor(u * 10) % 2) * .5f;
                        float d = new Vector2(Mathf.Repeat(x, 1) - .5f, Mathf.Repeat(y, 1) - .5f).magnitude;
                        float hole = 1 - Mathf.SmoothStep(.22f, .3f, d);
                        h = 1 - hole; c = 1 - .35f * hole; return;
                    }
                case Kind.Leather:  // pebbled grain with fine creases
                    {
                        float cell = 1f;
                        float x = u * 14, y = v * 14; int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
                        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                            {
                                int cx = xi + dx, cy = yi + dy;
                                float px = cx + Hash(((cx % 14) + 14) % 14, ((cy % 14) + 14) % 14, 7), py = cy + Hash(((cx % 14) + 14) % 14, ((cy % 14) + 14) % 14, 8);
                                cell = Mathf.Min(cell, new Vector2(x - px, y - py).magnitude);
                            }
                        float crease = Mathf.Abs(Fbm(u, v, 4, 9) - .5f);
                        h = Mathf.SmoothStep(0, .7f, cell) * .8f + Mathf.SmoothStep(0, .08f, crease) * .2f; c = .86f + .14f * h; return;
                    }
                case Kind.Knit:     // rows of V stitches
                    {
                        float col = Mathf.Repeat(u * 10, 1), row = v * 14 + Mathf.Abs(col - .5f) * 1.2f;
                        float st = Mathf.Abs(Mathf.Sin(row * Mathf.PI));
                        float edge = Mathf.SmoothStep(.0f, .12f, Mathf.Abs(col - .5f) < .06f ? Mathf.Abs(col - .5f) : .2f);
                        h = st * edge; c = .78f + .22f * h; return;
                    }
                case Kind.Skin:     // soft mottling, fine pores
                    {
                        float pore = 0;
                        float x = u * 40, y = v * 40; int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
                        float px = xi + .2f + .6f * Hash(xi % 40, yi % 40, 11), py = yi + .2f + .6f * Hash(xi % 40, yi % 40, 12);
                        pore = 1 - Mathf.SmoothStep(.05f, .16f, new Vector2(x - px, y - py).magnitude);
                        float mott = Fbm(u, v, 4, 13);
                        h = .6f * mott - .4f * pore; c = .95f + .05f * mott - .05f * pore; return;
                    }
            }
            c = 1; h = 0;
        }

        static (Texture2D, Texture2D) Make(Kind k, int n)
        {
            var px = new Color[n * n]; var hg = new float[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Pixel(k, (x + .5f) / n, (y + .5f) / n, out var c, out var h);
                    px[y * n + x] = new Color(c, c, c, 1); hg[y * n + x] = h;
                }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Guard " + k, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            tex.SetPixels(px); tex.Apply(true);
            var np = new Color[n * n]; float s = 3f * INFO[k].bump;
            float H(int x, int y) => hg[((y % n + n) % n) * n + ((x % n + n) % n)];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var nv = new Vector3(-(H(x + 1, y) - H(x - 1, y)) * s, -(H(x, y + 1) - H(x, y - 1)) * s, 1).normalized;
                    np[y * n + x] = new Color(nv.x * .5f + .5f, nv.y * .5f + .5f, nv.z * .5f + .5f, 1);
                }
            var nrm = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "Guard " + k + " N", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            nrm.SetPixels(np); nrm.Apply(true);
            return (tex, nrm);
        }
    }
}
