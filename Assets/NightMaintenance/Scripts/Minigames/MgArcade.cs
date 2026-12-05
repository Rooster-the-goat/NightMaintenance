using UnityEngine;

namespace NightMaintenance
{
    // Arcade repair, hands-on, at the cabinet itself:
    //  1. Hold on the 4 screws of the coin-door panel to back them out; the panel drops away.
    //  2. Pull the jammed coins out (one is rusted in and takes three pulls). At the back is something that isn't a coin.
    //  3. Flip the three DIP switches to match the service screen, then press START.
    //     START with the wrong switches is the mistake: a loud buzzer.
    public class MgArcade : Minigame3D
    {
        enum Ph { Screws, Coins, Dip }
        const float SCREW_TIME = 0.45f, PULL_TIME = 0.35f;
        const int ID_SCREW = 0, ID_COIN = 10, ID_DIP = 20, ID_START = 30;
        static readonly Vector3 PANEL = new Vector3(0, -0.52f, 0);

        readonly float[] screw = new float[4];
        int[] coinHp; bool[] coinOut; readonly float[] pullT = new float[6]; int rust;
        readonly bool[] pat = new bool[3], dip = new bool[3];
        float creepy, shake, buzz; bool alive;

        GameObject cover, dipBlock, screenBg; readonly GameObject[] screws = new GameObject[4], coins = new GameObject[6];
        readonly Transform[] knobs = new Transform[3]; TextMesh screen;

        public override string Title => "ARCADE REPAIR";
        Ph ph { get { foreach (var v in screw) if (v < 1) return Ph.Screws; foreach (var b in coinOut) if (!b) return Ph.Coins; return Ph.Dip; } }
        public override float Progress
        {
            get
            {
                if (coinOut == null) return 0;
                int s = 0; foreach (var v in screw) if (v >= 1) s++;
                int c = 0; foreach (var b in coinOut) if (b) c++;
                int d = 0; for (int i = 0; i < 3; i++) if (dip[i] == pat[i]) d++;
                var p = ph;
                return p == Ph.Screws ? s / 4f * .3f : p == Ph.Coins ? .3f + c / 6f * .4f : alive ? 1f : .7f + d / 3f * .29f;
            }
        }
        public override Vector3 FocusLocal => new Vector3(0, -0.3f, 0);
        public override float ViewDist => 1.0f;
        public override bool WantsTool => ph == Ph.Screws;

        protected override void Setup()
        {
            for (int i = 0; i < 3; i++) pat[i] = rng.NextDouble() < .5;
            if (!pat[0] && !pat[1] && !pat[2]) pat[RI(0, 2)] = true;
            for (int i = 0; i < 3; i++) dip[i] = !pat[i];   // they start all wrong
            coinHp = new int[6]; coinOut = new bool[6]; rust = RI(0, 4);
            for (int i = 0; i < 6; i++) coinHp[i] = i == rust ? 3 : 1;
            status = "Hold on each screw to open the coin door";
        }

        static Vector3 ScrewP(int s) => PANEL + new Vector3(s % 2 == 0 ? -0.19f : 0.19f, s < 2 ? 0.115f : -0.115f, 0.02f);
        static Vector3 CoinP(int k) => PANEL + new Vector3(-0.13f + (k % 3) * 0.13f, k < 3 ? 0.06f : -0.06f, 0.0f);

        protected override void BuildParts()
        {
            screenBg = Prim(PrimitiveType.Cube, T, new Vector3(0, 0, 0.0f), new Vector3(0.56f, 0.42f, 0.01f), new Color(.02f, .05f, .18f), true);
            screen = Label(T, new Vector3(0, 0, 0.008f), "", 0.06f, Color.white);
            Prim(PrimitiveType.Cube, T, PANEL + new Vector3(0, 0, -0.02f), new Vector3(0.44f, 0.28f, 0.04f), new Color(.04f, .03f, .06f));   // the coin box
            for (int k = 0; k < 6; k++)
            {
                if (k == 5)
                {
                    coins[k] = Prim(PrimitiveType.Sphere, T, CoinP(k), Vector3.one * 0.045f, new Color(.95f, .95f, .9f));   // ...a glass eye
                    Prim(PrimitiveType.Sphere, coins[k].transform, new Vector3(0, 0, 0.32f), Vector3.one * 0.5f, new Color(.2f, .4f, .7f));
                    Prim(PrimitiveType.Sphere, coins[k].transform, new Vector3(0, 0, 0.45f), Vector3.one * 0.25f, Color.black);
                }
                else coins[k] = Prim(PrimitiveType.Cylinder, T, CoinP(k), new Vector3(0.055f, 0.004f, 0.055f), k == rust ? new Color(.55f, .33f, .15f) : new Color(1f, .82f, .3f), false, FACE);
                AddPart(coins[k].transform, ID_COIN + k, k == 5 ? 1.4f : 1.6f);
            }
            // the DIP switches and START (behind the coins)
            dipBlock = new GameObject("DIP switches"); dipBlock.transform.SetParent(T, false); dipBlock.transform.localPosition = PANEL;
            for (int i = 0; i < 3; i++)
            {
                var body = Prim(PrimitiveType.Cube, dipBlock.transform, new Vector3(0.1f - i * 0.1f, 0.04f, 0.0f), new Vector3(0.05f, 0.09f, 0.02f), new Color(.15f, .15f, .2f));
                knobs[i] = Prim(PrimitiveType.Cube, dipBlock.transform, new Vector3(0.1f - i * 0.1f, 0.04f, 0.015f), new Vector3(0.035f, 0.035f, 0.02f), Color.white).transform;
                AddPart(body.transform, ID_DIP + i, 1.3f);
                Label(dipBlock.transform, new Vector3(0.1f - i * 0.1f, -0.025f, 0.012f), (i + 1).ToString(), 0.025f, Color.white);
            }
            var start = Prim(PrimitiveType.Cylinder, dipBlock.transform, new Vector3(0, -0.085f, 0.01f), new Vector3(0.07f, 0.012f, 0.07f), new Color(.85f, .1f, .1f), true, FACE);
            AddPart(start.transform, ID_START, 1.4f);
            Label(dipBlock.transform, new Vector3(-0.09f, -0.085f, 0.012f), "START", 0.022f, Color.white);

            cover = new GameObject("Coin door"); cover.transform.SetParent(T, false);
            Prim(PrimitiveType.Cube, cover.transform, PANEL + new Vector3(0, 0, 0.008f), new Vector3(0.46f, 0.3f, 0.012f), new Color(.25f, .22f, .32f));
            Prim(PrimitiveType.Cube, cover.transform, PANEL + new Vector3(0, 0.03f, 0.016f), new Vector3(0.05f, 0.09f, 0.004f), new Color(1f, .55f, .1f), true);   // the coin slot light
            Label(cover.transform, PANEL + new Vector3(0, -0.07f, 0.016f), "25¢", 0.04f, new Color(1f, .8f, .3f));
            for (int s = 0; s < 4; s++)
            {
                screws[s] = Prim(PrimitiveType.Cylinder, cover.transform, ScrewP(s), new Vector3(0.024f, 0.005f, 0.024f), new Color(.75f, .75f, .78f), false, FACE);
                Prim(PrimitiveType.Cube, screws[s].transform, new Vector3(0, 1.1f, 0), new Vector3(0.75f, 0.4f, 0.12f), new Color(.25f, .25f, .25f));
                AddPart(screws[s].transform, ID_SCREW + s, 2.2f);
            }
        }

        protected override void Step(float dt, MgInput i)
        {
            creepy = Mathf.Max(0, creepy - dt); shake = Mathf.Max(0, shake - dt); buzz = Mathf.Max(0, buzz - dt);
            switch (ph)
            {
                case Ph.Screws:
                    if (i.down && i.hit >= ID_SCREW && i.hit < ID_SCREW + 4 && screw[i.hit] < 1)
                    {
                        screw[i.hit] = Mathf.Min(1, screw[i.hit] + dt / SCREW_TIME);
                        if (screw[i.hit] >= 1) { Sfx(ClickSfx, .6f); if (ph != Ph.Screws) status = "Pull out the jammed coins"; }
                    }
                    break;
                case Ph.Coins:
                    if (!i.pressed || i.hit < ID_COIN || i.hit >= ID_COIN + 6) break;
                    int k = i.hit - ID_COIN;
                    if (coinOut[k]) break;
                    if (k == 5) { for (int q = 0; q < 5; q++) if (!coinOut[q]) { status = "Something's wedged in behind the coins"; return; } }
                    coinHp[k]--;
                    if (coinHp[k] > 0) { shake = 0.25f; status = "That one's rusted in - keep pulling!"; Sfx(ClickSfx, .4f); break; }
                    coinOut[k] = true; pullT[k] = 0.0001f; Sfx(ClickSfx, .8f);
                    if (k == 5) { creepy = 2.5f; status = "...is that a glass eye? Whose is it?"; }
                    if (ph == Ph.Dip) status = "Set the DIP switches to match the screen, then press START";
                    break;
                case Ph.Dip:
                    if (!i.pressed) break;
                    if (i.hit >= ID_DIP && i.hit < ID_DIP + 3) { dip[i.hit - ID_DIP] = !dip[i.hit - ID_DIP]; Sfx(ClickSfx, .5f); }
                    else if (i.hit == ID_START)
                    {
                        bool ok = true; for (int q = 0; q < 3; q++) if (dip[q] != pat[q]) ok = false;
                        if (ok) { alive = true; status = "IT'S ALIVE"; Sfx(DoneSfx); Finish(score); }
                        else { buzz = 0.6f; Sfx(ZapSfx); Mistake("BZZZT! Wrong switches."); }
                    }
                    break;
            }
        }

        public override void Animate(float dt)
        {
            var p = ph;
            for (int s = 0; s < 4; s++)
            {
                screws[s].transform.localPosition = ScrewP(s) + new Vector3(0, 0, screw[s] * 0.025f);
                screws[s].transform.localRotation = FACE * Quaternion.Euler(0, screw[s] * 900f, 0);
                screws[s].SetActive(screw[s] < 1);
            }
            cover.SetActive(p == Ph.Screws);
            for (int k = 0; k < 6; k++)
            {
                var c = coins[k].transform;
                if (coinOut[k])
                {
                    if (pullT[k] > 0 && pullT[k] < PULL_TIME) { pullT[k] += dt; float u = pullT[k] / PULL_TIME; c.localPosition = CoinP(k) + new Vector3(0, u * 0.05f, u * 0.2f); }
                    else coins[k].SetActive(false);
                }
                else
                {
                    coins[k].SetActive(p != Ph.Screws);
                    float sh = k == rust && shake > 0 ? Mathf.Sin(t * 80f) * 0.006f : 0;
                    c.localPosition = CoinP(k) + new Vector3(sh, 0, 0);
                }
            }
            dipBlock.SetActive(p == Ph.Dip);
            for (int q = 0; q < 3; q++) knobs[q].localPosition = new Vector3(0.1f - q * 0.1f, dip[q] ? 0.065f : 0.015f, 0.015f);

            // the screen
            if (creepy > 0 && ((int)(t * 10)) % 2 == 0) { Paint(screenBg, Color.black, true); screen.text = "<color=#cc1111>DON'T\nTURN AROUND</color>"; }
            else if (alive || Progress >= 1f) { Paint(screenBg, new Color(.02f, .15f, .05f), true); screen.text = "<color=#66ff66>IT'S ALIVE</color>\n<size=40>INSERT COIN</size>"; }
            else if (p == Ph.Dip)
            {
                Paint(screenBg, buzz > 0 ? new Color(.3f, .02f, .02f) : new Color(.02f, .05f, .18f), true);
                string s = "<size=40>SERVICE MODE</size>\n";
                for (int q = 0; q < 3; q++) s += "<color=" + (dip[q] == pat[q] ? "#66ff66" : "#ff7777") + ">" + (q + 1) + ":" + (pat[q] ? "ON" : "OFF") + "</color>  ";
                screen.text = s;
            }
            else { Paint(screenBg, new Color(.02f, .05f, .18f), true); screen.text = ((int)(t * 2)) % 2 == 0 ? "<color=#ff4444>TILT</color>" : "<color=#ff4444>COIN JAM</color>"; }
        }

        protected override void ApplyProgress(float p)
        {
            int sOut = p >= .3f - 1e-3f ? 4 : Mathf.FloorToInt(p / .3f * 4 + 1e-3f);
            for (int s = 0; s < 4; s++) screw[s] = s < sOut ? 1 : 0;
            int c = sOut < 4 ? 0 : p >= .7f - 1e-3f ? 6 : Mathf.Clamp(Mathf.FloorToInt((p - .3f) / .4f * 6 + 1e-3f), 0, 6);
            for (int k = 0; k < 6; k++) { coinOut[k] = k < c; pullT[k] = 0; coinHp[k] = coinOut[k] ? 0 : k == rust ? 3 : 1; }
            int d = c < 6 ? 0 : Mathf.Clamp(Mathf.FloorToInt((p - .7f) / .29f * 3 + 1e-3f), 0, 3);
            for (int q = 0; q < 3; q++) dip[q] = q < d ? pat[q] : !pat[q];
            alive = p >= 0.999f;
        }

        public override void Draw(MgGfx g) { }
    }
}
