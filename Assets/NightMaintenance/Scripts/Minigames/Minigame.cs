using UnityEngine;

namespace NightMaintenance
{
    public enum MgKind : byte { Pizza, Wiring, Mop, Scrub, Trash, Busing, Arcade, Wash, CamLink }

    // what the player is doing with the pointer this frame, in the minigame's own 1000 x 600 space
    public struct MgInput
    {
        public Vector2 p;                      // pointer position
        public bool down, pressed, released;   // left button
        public bool space;                     // SPACE pressed this frame
        // 3D tasks (Minigame3D): the mouse ray, and the part under it (-1 = none)
        public Ray ray; public bool has3d; public int hit; public Vector3 hitPos; public float wheel;

        public bool Hit(float x, float y, float w, float h) => pressed && p.x >= x && p.x <= x + w && p.y >= y && p.y <= y + h;
        public bool Over(float x, float y, float w, float h) => p.x >= x && p.x <= x + w && p.y >= y && p.y <= y + h;
    }

    // One minigame, played locally by the guard who holds the station. The host only learns the result
    // (and each mistake, which makes noise at night). Ported from the web build's day minigames.
    public abstract class Minigame
    {
        public const float W = 1000f, H = 600f;
        public MgKind kind;
        public bool night;           // night version: mistakes are noise, no money
        public float difficulty;     // 0 (night 1 / day 1) .. 1 (night 6)
        public float t;
        public bool done; public float doneT;
        public int score = 100, mistakes;
        public string status = "";
        public System.Action<string> onMistake;
        protected System.Random rng; protected int seed;

        public void Init(MgKind k, int seed, bool isNight, float diff)
        {
            kind = k; night = isNight; difficulty = Mathf.Clamp01(diff);
            rng = new System.Random(seed); this.seed = seed;
            Setup();
        }

        public abstract string Title { get; }
        public abstract float Progress { get; }               // 0..1, shown on body cams and the job marker
        protected abstract void Setup();
        protected abstract void Step(float dt, MgInput i);
        public abstract void Draw(MgGfx g);

        protected Vector2 pointer; protected bool pointerDown;
        public void Tick(float dt, MgInput i) { t += dt; pointer = i.p; pointerDown = i.down; if (!done) Step(dt, i); }


        protected void Mistake(string why)
        {
            mistakes++; score = Mathf.Max(0, score - 12); status = why;
            onMistake?.Invoke(why);
        }

        protected void Finish(int s) { if (done) return; done = true; doneT = t; score = Mathf.Clamp(s, 0, 100); }

        protected float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        protected int RI(int a, int bInclusive) => rng.Next(a, bInclusive + 1);
        protected void Shuffle<T>(T[] a) { for (int i = a.Length - 1; i > 0; i--) { int j = rng.Next(i + 1); (a[i], a[j]) = (a[j], a[i]); } }

        public static Minigame Create(MgKind k)
        {
            switch (k)
            {
                case MgKind.Pizza: return new MgPizza();
                case MgKind.Wiring: return new MgWiring();
                case MgKind.Mop: return new MgMop(false);
                case MgKind.Scrub: return new MgMop(true);
                case MgKind.Trash: return new MgTrash();
                case MgKind.Busing: return new MgBusing();
                case MgKind.Wash: return new MgWash();
                case MgKind.CamLink: return new MgCamLink();
                default: return new MgArcade();
            }
        }

        public static string Name(MgKind k)
        {
            switch (k)
            {
                case MgKind.Pizza: return "PIZZA STATION";
                case MgKind.Wiring: return "WIRING REPAIR";
                case MgKind.Mop: return "MOP CLEANUP";
                case MgKind.Scrub: return "SCRUB THE GRIME";
                case MgKind.Trash: return "SORT THE TRASH";
                case MgKind.Busing: return "BUS THE DISHES";
                case MgKind.Wash: return "WASH THE DISHES";
                case MgKind.CamLink: return "CAMERA RELINK";
                default: return "ARCADE REPAIR";
            }
        }
    }

    // OnGUI drawing in the minigame's 1000 x 600 space, scaled into a screen rectangle
    public class MgGfx
    {
        public readonly Rect area; readonly float s;
        static Texture2D disc; static GUIStyle text;

        public MgGfx(Rect a) { area = a; s = a.width / Minigame.W; }

        public Rect R(float x, float y, float w, float h) => new Rect(area.x + x * s, area.y + y * s, w * s, h * s);

        public void Box(float x, float y, float w, float h, Color c)
        {
            var o = GUI.color; GUI.color = c; GUI.DrawTexture(R(x, y, w, h), Texture2D.whiteTexture); GUI.color = o;
        }

        public void Frame(float x, float y, float w, float h, Color c, float t = 2)
        {
            Box(x, y, w, t, c); Box(x, y + h - t, w, t, c); Box(x, y, t, h, c); Box(x + w - t, y, t, h, c);
        }

        public void Disc(float cx, float cy, float rx, float ry, Color c)
        {
            if (disc == null) disc = MakeDisc();
            var o = GUI.color; GUI.color = c; GUI.DrawTexture(R(cx - rx, cy - ry, rx * 2, ry * 2), disc); GUI.color = o;
        }

        public void Line(float x0, float y0, float x1, float y1, float width, Color c)
        {
            var a = new Vector2(area.x + x0 * s, area.y + y0 * s); var b = new Vector2(area.x + x1 * s, area.y + y1 * s);
            float len = (b - a).magnitude; if (len < 0.5f) return;
            float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(ang, a);
            var o = GUI.color; GUI.color = c;
            GUI.DrawTexture(new Rect(a.x, a.y - width * s / 2, len, width * s), Texture2D.whiteTexture);
            GUI.color = o; GUI.matrix = m;
        }

        // a bendy wire: a few straight pieces along a smooth curve
        public void Curve(Vector2 a, Vector2 b, float width, Color c)
        {
            Vector2 prev = a;
            for (int i = 1; i <= 12; i++)
            {
                float u = i / 12f, e = u * u * (3 - 2 * u);
                var q = new Vector2(Mathf.Lerp(a.x, b.x, u), Mathf.Lerp(a.y, b.y, e));
                Line(prev.x, prev.y, q.x, q.y, width, c); prev = q;
            }
        }

        public void Text(string str, float x, float y, float size, Color c, TextAnchor anchor = TextAnchor.MiddleCenter, float w = 600, float h = 40)
        {
            if (text == null) text = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
            text.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * s)); text.alignment = anchor; text.normal.textColor = c;
            float bx = anchor == TextAnchor.MiddleCenter || anchor == TextAnchor.UpperCenter ? x - w / 2 : anchor == TextAnchor.MiddleRight ? x - w : x;
            GUI.Label(R(bx, y - h / 2, w, h), str, text);
        }

        public void Button(float x, float y, float w, float h, string label, Color bg, bool hover, float size = 16)
        {
            Box(x, y, w, h, hover ? Color.Lerp(bg, Color.white, 0.18f) : bg);
            Frame(x, y, w, h, new Color(1, 1, 1, 0.25f));
            Text(label, x + w / 2, y + h / 2, size, Color.white, TextAnchor.MiddleCenter, w, h);
        }

        public void Bar(float x, float y, float w, float h, float v, Color c)
        {
            Box(x, y, w, h, new Color(0, 0, 0, 0.5f)); Box(x, y, w * Mathf.Clamp01(v), h, c);
        }

        public Vector2 ToVirtual(Vector2 gui) => new Vector2((gui.x - area.x) / s, (gui.y - area.y) / s);

        static Texture2D MakeDisc()
        {
            const int N = 64; var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2 - 1, dy = (y + 0.5f) / N * 2 - 1, d = Mathf.Sqrt(dx * dx + dy * dy);
                    px[y * N + x] = new Color(1, 1, 1, Mathf.Clamp01((1 - d) * N / 2));
                }
            t.SetPixels(px); t.Apply();
            return t;
        }
    }
}
