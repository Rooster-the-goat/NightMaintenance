using UnityEngine;

namespace NightMaintenance
{
    // Camera fault, fixed ON the office's side monitor (its screen becomes the task):
    //  1. REBOOT: four camera tiles show NO SIGNAL. Click each to reboot it (clicking one that's already rebooting crashes it: a mistake).
    //  2. TUNE: drag the slider and keep it inside the drifting green band until the signal meter fills.
    public class MgCamLink : Minigame3D
    {
        const int TILES = 4, ID_TILE = 1, ID_KNOB = 10, ID_BAR = 11;
        const float SW = 0.64f, SH = 0.40f;   // the monitor's screen (metres)
        float[] boot = new float[TILES];      // 0 = no signal, 0..1 rebooting, >= 1 OK
        float tune, knobX, phaseOff; bool dragging;
        Transform[] tile = new Transform[TILES]; TextMesh[] tileText = new TextMesh[TILES];
        Transform band, knob, meter; TextMesh head;

        public override string Title => "CAMERA RELINK";
        public override float Progress { get { float b = 0; foreach (var v in boot) b += Mathf.Clamp01(v); return b / TILES * 0.6f + Mathf.Clamp01(tune) * 0.4f; } }
        public override float ViewDist => 0.62f;
        protected override float AnchorOut => 0.012f;   // just on the glass

        bool Booted { get { foreach (var v in boot) if (v < 1) return false; return true; } }

        protected override void Setup()
        {
            phaseOff = R(0, 6.28f);
            status = "Click each camera to reboot it";
        }

        protected override void BuildParts()
        {
            Prim(PrimitiveType.Cube, T, new Vector3(0, 0, -0.002f), new Vector3(SW, SH, 0.004f), new Color(.03f, .05f, .06f), true);   // the screen
            head = Label(T, new Vector3(0, 0.165f, 0.002f), "CAM LINK · REBOOT", 0.022f, new Color(.5f, 1f, .7f));
            for (int k = 0; k < TILES; k++)
            {
                var g = Prim(PrimitiveType.Cube, T, new Vector3(-0.225f + k * 0.15f, 0.06f, 0.002f), new Vector3(0.13f, 0.1f, 0.004f), new Color(.25f, .25f, .27f), true);
                tile[k] = g.transform; AddPart(tile[k], ID_TILE + k, 1.05f);
                tileText[k] = Label(T, new Vector3(-0.225f + k * 0.15f, 0.06f, 0.006f), "NO SIGNAL", 0.014f, Color.white);
            }
            var bar = Prim(PrimitiveType.Cube, T, new Vector3(0, -0.11f, 0.002f), new Vector3(0.5f, 0.03f, 0.004f), new Color(.15f, .17f, .2f), true);
            AddPart(bar.transform, ID_BAR, 1.6f);
            band = Prim(PrimitiveType.Cube, T, new Vector3(0, -0.11f, 0.005f), new Vector3(0.08f, 0.032f, 0.003f), new Color(.2f, .8f, .35f), true).transform;
            knob = Prim(PrimitiveType.Cube, T, new Vector3(-0.22f, -0.11f, 0.009f), new Vector3(0.022f, 0.06f, 0.006f), new Color(.95f, .95f, .9f), true).transform;
            AddPart(knob, ID_KNOB, 1.8f);
            Prim(PrimitiveType.Cube, T, new Vector3(0, -0.16f, 0.002f), new Vector3(0.5f, 0.012f, 0.004f), new Color(.1f, .1f, .12f), true);
            meter = Prim(PrimitiveType.Cube, T, new Vector3(-0.25f, -0.16f, 0.004f), new Vector3(0.001f, 0.012f, 0.004f), new Color(.4f, .9f, 1f), true).transform;
            Label(T, new Vector3(0, -0.075f, 0.002f), "SIGNAL TUNE", 0.016f, new Color(.6f, .8f, .9f));
            knobX = -0.22f;
            Refresh();
        }

        protected override void Step(float dt, MgInput i)
        {
            for (int k = 0; k < TILES; k++) if (boot[k] > 0 && boot[k] < 1) { boot[k] += dt / 0.9f; if (boot[k] >= 1) { boot[k] = 1; Sfx(ClickSfx, .5f); } }
            if (!Booted)
            {
                if (i.pressed && i.hit >= ID_TILE && i.hit < ID_TILE + TILES)
                {
                    int k = i.hit - ID_TILE;
                    if (boot[k] <= 0) { boot[k] = 0.01f; Sfx(ClickSfx, .7f); }
                    else if (boot[k] < 1) { boot[k] = 0; Sfx(ZapSfx, .5f); Mistake("Let it finish rebooting! Camera crashed."); }
                }
                status = "Click each camera to reboot it";
                Refresh(); return;
            }
            // tuning
            status = "Drag the slider and keep it in the green band";
            if (i.pressed && (i.hit == ID_KNOB || i.hit == ID_BAR)) dragging = true;
            if (!i.down) dragging = false;
            if (dragging) knobX = Mathf.Clamp(PanelPoint(i.ray, 0.009f).x, -0.24f, 0.24f);
            float bx = BandX();
            bool inBand = Mathf.Abs(knobX - bx) < 0.045f;
            tune = Mathf.Clamp01(tune + (inBand ? dt / 2.5f : -dt * 0.25f));
            if (tune >= 1) { status = "All cameras back online"; Sfx(DoneSfx); Finish(score); }
            Refresh();
        }

        float BandX() => 0.17f * Mathf.Sin(t * (0.5f + difficulty * 0.5f) + phaseOff);

        void Refresh()
        {
            for (int k = 0; k < TILES; k++)
            {
                float b = boot[k];
                Paint(tile[k].gameObject, b >= 1 ? new Color(.12f, .45f, .22f) : b > 0 ? new Color(.45f, .4f, .1f) : new Color(.25f, .25f, .27f), true);
                tileText[k].text = b >= 1 ? "CAM OK" : b > 0 ? "REBOOT " + Mathf.RoundToInt(b * 100) + "%" : "NO SIGNAL";
            }
            bool on = Booted;
            if (head != null) head.text = on ? "CAM LINK · TUNE THE SIGNAL" : "CAM LINK · REBOOT";
            band.gameObject.SetActive(on); knob.gameObject.SetActive(on);
            band.localPosition = new Vector3(on ? BandX() : 0, -0.11f, 0.005f);
            knob.localPosition = new Vector3(knobX, -0.11f, 0.009f);
            float m = Mathf.Clamp01(tune) * 0.5f;
            meter.localScale = new Vector3(Mathf.Max(0.001f, m), 0.012f, 0.004f);
            meter.localPosition = new Vector3(-0.25f + m / 2, -0.16f, 0.004f);
        }

        public override void Animate(float dt) { if (!localNow && Booted) Refresh(); }

        protected override void ApplyProgress(float p)
        {
            float b = Mathf.Clamp01(p / 0.6f) * TILES;
            for (int k = 0; k < TILES; k++) boot[k] = k < Mathf.FloorToInt(b + 0.001f) ? 1 : 0;
            tune = Mathf.Clamp01((p - 0.6f) / 0.4f);
            if (tile[0] != null) Refresh();
        }

        public override void Draw(MgGfx g) { }
    }
}
