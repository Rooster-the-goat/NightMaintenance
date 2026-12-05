using UnityEngine;

namespace NightMaintenance
{
    // Wiring repair, hands-on: a fuse panel on the repair bench.
    //  1. Hold the mouse on each of the 4 screws to back it out (the screwdriver spins). The cover drops off.
    //  2. Drag each loose wire's plug to the terminal with the same colour light.
    //     A wrong terminal ZAPS you: that's the mistake (and at night, a loud crack that animatronics hear).
    public class MgWiring : Minigame3D
    {
        static readonly Color[] COLS = { new Color(.9f, .2f, .2f), new Color(.2f, .4f, 1f), new Color(1f, .8f, .13f), new Color(.13f, .78f, .27f), new Color(.85f, .4f, 1f) };
        const float PW = 0.7f, PH = 0.55f, SCREW_TIME = 0.5f;
        const int ID_SCREW = 0, ID_PLUG = 10;

        int n; int[] right; int[] conn;            // right[terminal] = the wire that belongs there; conn[wire] = its terminal (-1 = loose)
        readonly float[] screw = new float[4];       // 0..1 backed out
        int drag = -1; float shock, coverT = -1;

        GameObject cover, spark, led; readonly GameObject[] screws = new GameObject[4];
        Transform[] plugs; LineRenderer[] lines; GameObject[] lights;

        public override string Title => "WIRING REPAIR";
        public override float Progress
        {
            get
            {
                int s = 0; foreach (var v in screw) if (v >= 1) s++;
                int c = 0; if (conn != null) foreach (var x in conn) if (x >= 0) c++;
                return s < 4 ? s / 4f * .3f : .3f + .7f * c / n;
            }
        }
        public override float ViewDist => 0.75f;
        protected override float AnchorLift => 0.3f;   // it sits on the bench

        float Y(int i) => 0.18f - i * (0.36f / (n - 1));
        Vector3 Home(int k) => new Vector3(-0.14f, Y(k) - 0.02f, 0.03f);
        Vector3 Term(int j) => new Vector3(0.2f, Y(j), 0.02f);
        bool ScrewsOut { get { foreach (var v in screw) if (v < 1) return false; return true; } }
        public override bool WantsTool => !ScrewsOut;

        protected override void Setup()
        {
            n = difficulty > .6f ? 5 : 4;
            right = new int[n]; conn = new int[n];
            for (int i = 0; i < n; i++) { right[i] = i; conn[i] = -1; }
            Shuffle(right);
            status = "Hold on each screw to undo the cover";
        }

        protected override void BuildParts()
        {
            Prim(PrimitiveType.Cube, T, new Vector3(0, 0, -0.07f), new Vector3(PW + 0.04f, PH + 0.04f, 0.14f), new Color(.32f, .36f, .33f));   // the box
            Prim(PrimitiveType.Cube, T, new Vector3(0, 0, -0.005f), new Vector3(PW, PH, 0.01f), new Color(.1f, .11f, .12f));                    // the inside
            led = Prim(PrimitiveType.Sphere, T, new Vector3(0, PH / 2 + 0.035f, 0.0f), Vector3.one * 0.03f, new Color(1f, .15f, .1f), true);   // power light
            Label(T, new Vector3(0, -PH / 2 - 0.045f, 0.0f), "FUSE PANEL 3B", 0.03f, new Color(1, 1, 1, .7f));

            plugs = new Transform[n]; lines = new LineRenderer[n]; lights = new GameObject[n];
            for (int k = 0; k < n; k++)
            {
                Prim(PrimitiveType.Cube, T, new Vector3(-0.27f, Y(k), 0.01f), new Vector3(0.05f, 0.035f, 0.03f), new Color(.05f, .05f, .05f));   // where the wire comes from
                var p = Prim(PrimitiveType.Cube, T, Home(k), new Vector3(0.035f, 0.028f, 0.03f), COLS[k]).transform;
                plugs[k] = p; AddPart(p, ID_PLUG + k, 1.6f);
                var lr = new GameObject("Wire").AddComponent<LineRenderer>();
                lr.transform.SetParent(T, false); lr.useWorldSpace = true; lr.positionCount = 10;
                lr.startWidth = lr.endWidth = 0.012f; lr.sharedMaterial = G.TaskMat(COLS[k]); lr.numCapVertices = 2;
                lines[k] = lr;
                // the terminal and its colour light
                Prim(PrimitiveType.Cube, T, Term(k) + new Vector3(0, 0, -0.01f), new Vector3(0.05f, 0.04f, 0.02f), new Color(.6f, .6f, .62f));
                lights[k] = Prim(PrimitiveType.Sphere, T, Term(k) + new Vector3(0.06f, 0, 0), Vector3.one * 0.022f, COLS[right[k]] * 0.5f, true);
            }
            spark = Prim(PrimitiveType.Sphere, T, Vector3.zero, Vector3.one * 0.08f, new Color(1f, 1f, .7f), true); spark.SetActive(false);

            cover = new GameObject("Cover"); cover.transform.SetParent(T, false);
            Prim(PrimitiveType.Cube, cover.transform, new Vector3(0, 0, 0.012f), new Vector3(PW, PH, 0.012f), new Color(.45f, .5f, .46f));
            Prim(PrimitiveType.Cube, cover.transform, new Vector3(0, 0.12f, 0.02f), new Vector3(PW * 0.8f, 0.06f, 0.004f), new Color(1f, .8f, .1f));
            Label(cover.transform, new Vector3(0, 0.12f, 0.024f), "<b>DANGER  HIGH VOLTAGE</b>", 0.032f, Color.black);
            for (int s = 0; s < 4; s++)
            {
                screws[s] = Prim(PrimitiveType.Cylinder, cover.transform, ScrewP(s), new Vector3(0.028f, 0.006f, 0.028f), new Color(.75f, .75f, .78f), false, FACE);
                Prim(PrimitiveType.Cube, screws[s].transform, new Vector3(0, 1.1f, 0), new Vector3(0.75f, 0.4f, 0.12f), new Color(.25f, .25f, .25f));   // the slot
                AddPart(screws[s].transform, ID_SCREW + s, 2.2f);
            }
            RefreshWires();
        }

        static Vector3 ScrewP(int s) => new Vector3(s % 2 == 0 ? -0.31f : 0.31f, s < 2 ? 0.235f : -0.235f, 0.022f);

        protected override void Step(float dt, MgInput i)
        {
            shock = Mathf.Max(0, shock - dt);
            if (!ScrewsOut)
            {
                // hold on a screw to back it out
                if (i.down && i.hit >= ID_SCREW && i.hit < ID_SCREW + 4 && screw[i.hit] < 1)
                {
                    screw[i.hit] = Mathf.Min(1, screw[i.hit] + dt / SCREW_TIME);
                    if (screw[i.hit] >= 1) { Sfx(ClickSfx, .6f); if (ScrewsOut) { coverT = 0; status = "Plug each wire into the terminal with the same colour light"; } }
                }
                return;
            }
            if (i.pressed && shock <= 0 && i.hit >= ID_PLUG && i.hit < ID_PLUG + n && conn[i.hit - ID_PLUG] < 0) drag = i.hit - ID_PLUG;
            if (drag >= 0)
            {
                var lp = PanelPoint(i.ray, 0.03f);
                lp.x = Mathf.Clamp(lp.x, -PW / 2 + 0.03f, PW / 2 - 0.03f); lp.y = Mathf.Clamp(lp.y, -PH / 2 + 0.03f, PH / 2 - 0.03f);
                plugs[drag].localPosition = lp;
                if (i.released || !i.down)
                {
                    int k = drag; drag = -1; int best = -1; float bd = 0.06f;
                    for (int j = 0; j < n; j++) { float d = ((Vector2)(lp - Term(j))).magnitude; if (d < bd) { bd = d; best = j; } }
                    bool taken = false; if (best >= 0) foreach (var c in conn) if (c == best) taken = true;
                    if (best < 0 || taken) plugs[k].localPosition = Home(k);
                    else if (right[best] == k)
                    {
                        conn[k] = best; plugs[k].localPosition = Term(best) + new Vector3(0, 0, 0.012f); Sfx(ClickSfx);
                        if (Progress >= 1f) { status = "POWER RESTORED"; Paint(led, new Color(.2f, 1f, .3f), true); Sfx(DoneSfx); Finish(score); }
                    }
                    else
                    {
                        shock = .5f; plugs[k].localPosition = Home(k);
                        spark.transform.localPosition = Term(best) + new Vector3(0, 0, 0.04f); spark.SetActive(true);
                        Sfx(ZapSfx); Mistake("ZAP! Wrong terminal.");
                    }
                }
            }
        }

        public override void Animate(float dt)
        {
            for (int s = 0; s < 4; s++)
            {
                screws[s].transform.localPosition = ScrewP(s) + new Vector3(0, 0, screw[s] * 0.03f);
                screws[s].transform.localRotation = FACE * Quaternion.Euler(0, screw[s] * 900f, 0);
                screws[s].SetActive(screw[s] < 1);
            }
            // the cover drops off and falls away, then it's gone
            if (coverT >= 0)
            {
                coverT += dt;
                cover.transform.localPosition = new Vector3(0, -coverT * coverT * 1.6f, coverT * 0.25f);
                cover.transform.localRotation = Quaternion.Euler(coverT * 70f, 0, coverT * 25f);
                if (coverT > 0.7f) { cover.SetActive(false); coverT = -1; }
            }
            else { cover.SetActive(!ScrewsOut); if (!ScrewsOut) { cover.transform.localPosition = Vector3.zero; cover.transform.localRotation = Quaternion.identity; } }
            if (spark.activeSelf && shock <= 0.3f) spark.SetActive(false);
            for (int j = 0; j < n; j++)
            {
                bool lit = false; foreach (var c in conn) if (c == j) lit = true;
                Paint(lights[j], lit ? COLS[right[j]] : COLS[right[j]] * 0.45f, true);
            }
            if (Progress >= 1f) Paint(led, new Color(.2f, 1f, .3f), true);
            RefreshWires();
        }

        void RefreshWires()
        {
            for (int k = 0; k < n; k++)
            {
                Vector3 a = World(new Vector3(-0.25f, Y(k), 0.015f)), b = plugs[k].position;
                var sag = -T.up * (0.04f + 0.25f * (a - b).magnitude) * (conn[k] >= 0 ? 0.3f : 1f);
                for (int s = 0; s < 10; s++)
                {
                    float u = s / 9f;
                    lines[k].SetPosition(s, Vector3.Lerp(a, b, u) + sag * (4 * u * (1 - u)) + T.forward * 0.01f);
                }
            }
        }

        protected override void ApplyProgress(float p)
        {
            int sOut = p >= .3f - 1e-3f ? 4 : Mathf.FloorToInt(p / .3f * 4 + 1e-3f);
            for (int s = 0; s < 4; s++) screw[s] = s < sOut ? 1 : 0;
            coverT = -1;
            int c = sOut < 4 ? 0 : Mathf.Clamp(Mathf.RoundToInt((p - .3f) / .7f * n), 0, n);
            for (int k = 0; k < n; k++) conn[k] = -1;
            for (int k = 0; k < c; k++) for (int j = 0; j < n; j++) if (right[j] == k) conn[k] = j;
            for (int k = 0; k < n; k++) plugs[k].localPosition = conn[k] >= 0 ? Term(conn[k]) + new Vector3(0, 0, 0.012f) : Home(k);
            drag = -1;
        }

        public override void Draw(MgGfx g) { }
    }
}
