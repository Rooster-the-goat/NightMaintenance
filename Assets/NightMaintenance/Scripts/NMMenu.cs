using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // The main menu: your own guard stands big on the left (drag to spin them), a flickering neon title stamped on
    // black tape, and slanted tape buttons on the right that branch:
    //   PLAY SOLO  -> CONTINUE · DAY n / NEW WEEK / (NIGHT 6 · OVERTIME) / NIGHT RUSH / BACK
    //   CO-OP      -> HOST (get a join code) / JOIN WITH CODE / DIRECT IP -> host on port / join IP / BACK
    //   WARDROBE, QUIT
    // A torch beam sweeps slowly across the dark pizzeria behind it all.
    public partial class NMGame
    {
        int menuPage;   // 0 root · 1 solo · 2 co-op · 3 direct IP
        GUIStyle tapeText, tapeSmall, neon, crumb;
        Texture2D torchTex;

        void MenuStyles()
        {
            if (tapeText != null) return;
            tapeText = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Overflow };
            tapeText.normal.textColor = Color.white;
            tapeSmall = new GUIStyle(tapeText) { fontSize = 15, fontStyle = FontStyle.Normal };
            neon = new GUIStyle(GUI.skin.label) { fontSize = 64, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
            crumb = new GUIStyle(tapeSmall) { fontSize = 16, fontStyle = FontStyle.Bold };
            // a soft round beam for the torch sweep
            const int N = 128;
            torchTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Torch beam" };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float dx = (x - N / 2f) / (N / 2f), dy = (y - N / 2f) / (N / 2f), d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d); a = a * a * (3 - 2 * a);
                px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            torchTex.SetPixels32(px); torchTex.Apply();
        }

        // a slanted strip of black tape with a label: hover lights it up and nudges it right. Returns true on click.
        bool Tape(Rect r, string text, float angle, bool primary = false, string right = null)
        {
            var keep = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, r.center);
            bool on = GUI.enabled && r.Contains(Event.current.mousePosition);
            var rr = on ? new Rect(r.x + 10, r.y, r.width, r.height) : r;
            Fill(new Rect(rr.x + 6, rr.y + 6, rr.width, rr.height), new Color(0, 0, 0, 0.45f));        // drop shadow
            Fill(rr, new Color(0.04f, 0.04f, 0.045f, GUI.enabled ? 0.95f : 0.6f));
            // ragged torn ends
            int seed = text.Length * 7 + (int)r.y;
            for (int k = 0; k < 4; k++)
            {
                float hh = rr.height / 4f, j1 = 4 + (seed * (k + 3)) % 9, j2 = 3 + (seed * (k + 5)) % 11;
                Fill(new Rect(rr.x - j1, rr.y + k * hh, j1, hh), new Color(0.04f, 0.04f, 0.045f, 0.95f));
                Fill(new Rect(rr.xMax, rr.y + k * hh, j2, hh), new Color(0.04f, 0.04f, 0.045f, 0.95f));
            }
            Fill(new Rect(rr.x, rr.y, rr.width, 2), new Color(1, 1, 1, 0.06f));                       // a scuffed top edge
            if (on || primary) Fill(new Rect(rr.x, rr.y, 6, rr.height), on ? new Color(1f, 0.81f, 0.25f) : new Color(0.85f, 0.28f, 0.22f));
            var col = !GUI.enabled ? new Color(0.5f, 0.5f, 0.5f) : on ? new Color(1f, 0.81f, 0.25f) : primary ? new Color(0.95f, 0.4f, 0.33f) : Color.white;
            GUI.Label(new Rect(rr.x + 34, rr.y, rr.width - 40, rr.height), text, Tint(tapeText, col));
            if (right != null) GUI.Label(new Rect(rr.x, rr.y, rr.width - 22, rr.height), right, Tint(tapeSmall, new Color(0.7f, 0.7f, 0.7f)).Right());
            bool hit = GUI.Button(rr, "", GUIStyle.none);
            GUI.matrix = keep;
            return hit;
        }

        void DrawMenu(float w, float h)
        {
            MenuStyles();
            Dim(0.5f);
            float t = Time.unscaledTime;
            // the torch sweep: a warm beam drifting slowly across the dark room, with a little hand shake
            {
                float bx = w * (0.5f + 0.42f * Mathf.Sin(t * 0.23f)) + Mathf.PerlinNoise(t * 1.7f, 0) * 14f, by = h * (0.62f + 0.12f * Mathf.Sin(t * 0.31f + 1f));
                float R = h * 0.55f;
                var o = GUI.color; GUI.color = new Color(1f, 0.92f, 0.7f, 0.10f);
                GUI.DrawTexture(new Rect(bx - R, by - R, R * 2, R * 2), torchTex);
                GUI.color = new Color(1f, 0.95f, 0.8f, 0.10f);
                GUI.DrawTexture(new Rect(bx - R * 0.35f, by - R * 0.35f, R * 0.7f, R * 0.7f), torchTex);
                GUI.color = o;
            }
            // vignette: darker edges
            Fill(new Rect(0, 0, w, 40), new Color(0, 0, 0, 0.35f)); Fill(new Rect(0, h - 40, w, 40), new Color(0, 0, 0, 0.35f));

            // ---- your guard, big on the left (the wardrobe's live preview), drag to spin ----
            float gh = h * 0.92f, gw = gh * 0.75f;
            var gr = new Rect(Mathf.Max(-gw * 0.12f, w * 0.03f), h - gh, gw, gh);
            if (prevRT != null && cast != null && cast.guardMale != null)
            {
                var keep = GUI.matrix; GUIUtility.RotateAroundPivot(-2.5f, gr.center);
                var card = new Rect(gr.x + gw * 0.12f, gr.y + gh * 0.08f, gw * 0.76f, gh * 0.84f);
                Fill(new Rect(card.x + 8, card.y + 8, card.width, card.height), new Color(0, 0, 0, 0.5f));
                Fill(new Rect(card.x - 5, card.y - 5, card.width + 10, card.height + 10), new Color(0.92f, 0.92f, 0.9f));   // white comic border
                GUI.DrawTexture(card, prevRT, ScaleMode.ScaleAndCrop);
                GUI.matrix = keep;
                var e = Event.current;
                if (!wardrobeOpen && e.type == EventType.MouseDrag && gr.Contains(e.mousePosition)) { prevYaw -= e.delta.x * 0.6f; e.Use(); }
                GUI.Label(new Rect(card.x, card.yMax - 26, card.width, 20), "drag to turn", Tint(small, new Color(1, 1, 1, 0.5f)).Center());
            }
            // the name tag and colour under your guard
            {
                float nx = gr.x + gw * 0.16f, ny = h - 100;
                GUI.enabled = !wardrobeOpen;   // (the wardrobe opens over the menu: nothing under it takes clicks)
                var keep = GUI.matrix; GUIUtility.RotateAroundPivot(-1.5f, new Vector2(nx + 160, ny + 30));
                Fill(new Rect(nx - 10, ny - 8, 340, 78), new Color(1f, 0.81f, 0.25f, 0.95f));
                GUI.Label(new Rect(nx, ny - 6, 200, 20), "GUARD NAME", Tint(tapeSmall, new Color(0.1f, 0.1f, 0.1f)));
                var n = GUI.TextField(new Rect(nx, ny + 14, 168, 32), myName, 14);
                if (n != myName) { myName = n; PlayerPrefs.SetString("nm_name", n); }
                ColourPicker(nx + 176, ny + 15);
                GUI.matrix = keep;
            }

            // ---- the neon title on its black stamp ----
            {
                float tx = w * 0.36f, tw = w - tx - 30, ty = 22, th = Mathf.Clamp(h * 0.11f, 64, 104);
                var keep = GUI.matrix; GUIUtility.RotateAroundPivot(-2f, new Vector2(tx + tw / 2, ty + th / 2));
                Fill(new Rect(tx + 8, ty + 8, tw, th), new Color(0, 0, 0, 0.5f));
                Fill(new Rect(tx, ty, tw, th), new Color(0.03f, 0.03f, 0.035f, 0.96f));
                // a flickering sign: mostly steady, with the odd stutter
                float n = Mathf.PerlinNoise(t * 3.1f, 0.5f);
                bool stutter = n > 0.78f && Mathf.Repeat(t * 23f, 1f) < 0.5f;
                float lit = stutter ? 0.35f : 0.92f + 0.08f * Mathf.Sin(t * 50f);
                var glow = new Color(1f, 0.75f, 0.2f, 0.18f * lit);
                neon.fontSize = Mathf.Clamp((int)(tw / 13f), 30, 72);
                var tr = new Rect(tx, ty - 6, tw, th);
                for (int k = 0; k < 8; k++) { float a = k * Mathf.PI / 4; GUI.Label(new Rect(tr.x + Mathf.Cos(a) * 4, tr.y + Mathf.Sin(a) * 4, tr.width, tr.height), "NIGHT MAINTENANCE", Tint(neon, glow)); }
                GUI.Label(tr, "NIGHT MAINTENANCE", Tint(neon, Color.Lerp(new Color(0.35f, 0.27f, 0.1f), new Color(1f, 0.86f, 0.35f), lit)));
                GUI.Label(new Rect(tx, ty + th - 30, tw, 22), "co-op night shift  ·  up to 4 guards", Tint(tapeSmall, new Color(0.75f, 0.75f, 0.75f)).Center());
                GUI.matrix = keep;
            }

            // ---- the branching tape buttons ----
            float bx0 = Mathf.Max(gr.x + gw * 0.82f, w * 0.40f), bw = Mathf.Min(560, w - bx0 - 50), bh = Mathf.Clamp(h * 0.075f, 44, 66), gap = bh * 0.3f, y = Mathf.Clamp(h * 0.25f, 120, 190);
            tapeText.fontSize = Mathf.RoundToInt(bh * 0.46f);
            string trail = menuPage == 1 ? "PLAY SOLO" : menuPage == 2 ? "CO-OP" : menuPage == 3 ? "CO-OP  ›  DIRECT IP" : "";
            if (trail.Length > 0) GUI.Label(new Rect(bx0 + 10, y - 30, bw, 24), "MENU  ›  " + trail, Tint(crumb, new Color(1f, 0.81f, 0.25f)));
            bool back = !wardrobeOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && Event.current.type == EventType.Repaint;
            GUI.enabled = !busy && !wardrobeOpen;
            int i = 0;
            float A() => (i++ % 2 == 0 ? -2.2f : 1.4f);
            Rect Row(float extra = 0) { var r = new Rect(bx0 - (i % 2) * 18 + extra, y, bw, bh); y += bh + gap; return r; }
            switch (menuPage)
            {
                case 0:
                    if (Tape(Row(), "PLAY SOLO", A(), true, "Day " + weekNight)) menuPage = 1;
                    if (Tape(Row(), "CO-OP", A(), false, "up to 4 guards")) menuPage = 2;
                    if (Tape(Row(), "WARDROBE", A(), false, "looks · body · dog")) OpenWardrobe(false);
                    y += bh * 0.5f;
                    if (Tape(Row(), "QUIT", A()))
                    {
#if UNITY_EDITOR
                        UnityEditor.EditorApplication.isPlaying = false;
#else
                        Application.Quit();
#endif
                    }
                    break;
                case 1:
                    if (Tape(Row(), "CONTINUE · DAY " + weekNight, A(), true)) PlaySolo(weekNight);
                    if (Tape(Row(), "NEW WEEK", A(), false, "back to day 1")) { NewWeek(); PlaySolo(1); }
                    if (weekDone && Tape(Row(), "★ NIGHT 6 · OVERTIME", A())) PlaySolo(6);
                    if (Tape(Row(), "NIGHT RUSH", A(), false, "kitchen mode")) PlaySoloRush();   // (NMRush.cs)
                    y += bh * 0.35f;
                    if (Tape(Row(), "BACK", A()) || back) menuPage = 0;
                    break;
                case 2:
                    if (Tape(Row(), "HOST", A(), true, "get a join code")) HostWithCode();
                    {
                        var r = Row();
                        GUI.Label(new Rect(r.x + 4, r.y - 2, 300, 20), "JOIN CODE", Tint(tapeSmall, new Color(0.8f, 0.8f, 0.8f)));
                        codeIn = GUI.TextField(new Rect(r.x, r.y + 18, bw * 0.4f, bh - 18), codeIn, 12);
                        i++;
                        if (Tape(new Rect(r.x + bw * 0.4f + 14, r.y, bw * 0.6f - 14, bh), "JOIN", A())) JoinWithCode(codeIn);
                    }
                    if (Tape(Row(), "DIRECT IP", A(), false, "same network / port forward")) menuPage = 3;
                    y += bh * 0.35f;
                    if (Tape(Row(), "BACK", A()) || back) menuPage = 0;
                    break;
                case 3:
                    {
                        var r = Row();
                        GUI.Label(new Rect(r.x + 4, r.y - 2, 300, 20), "PORT", Tint(tapeSmall, new Color(0.8f, 0.8f, 0.8f)));
                        portIn = GUI.TextField(new Rect(r.x, r.y + 18, bw * 0.4f, bh - 18), portIn, 5);
                        i++;
                        if (Tape(new Rect(r.x + bw * 0.4f + 14, r.y, bw * 0.6f - 14, bh), "HOST ON PORT", A(), true)) HostDirect(ParsePort());
                    }
                    {
                        var r = Row();
                        GUI.Label(new Rect(r.x + 4, r.y - 2, 300, 20), "HOST'S IP", Tint(tapeSmall, new Color(0.8f, 0.8f, 0.8f)));
                        ipIn = GUI.TextField(new Rect(r.x, r.y + 18, bw * 0.4f, bh - 18), ipIn, 40);
                        i++;
                        if (Tape(new Rect(r.x + bw * 0.4f + 14, r.y, bw * 0.6f - 14, bh), "JOIN IP", A())) JoinDirect(ipIn, ParsePort());
                    }
                    y += bh * 0.35f;
                    if (Tape(Row(), "BACK", A()) || back) menuPage = 2;
                    break;
            }
            GUI.enabled = true;
            if (status.Length > 0) GUI.Label(new Rect(bx0, y + 4, bw + 40, 50), status, label);

            // the hint strip, bottom right (yellow on black, like a tag on the tape)
            const string hint = "Survive 12 AM to 6 AM, finish the checklist, and keep each other alive. Co-op is about 20% harder.";
            var hs = Tint(small, new Color(1f, 0.81f, 0.25f)).Right();
            var hr = new Rect(w * 0.4f, h - 40, w * 0.6f - 24, 26);
            Fill(new Rect(hr.xMax - Mathf.Min(hr.width, 720) - 8, hr.y - 2, Mathf.Min(hr.width, 720) + 16, hr.height + 4), new Color(0, 0, 0, 0.8f));
            GUI.Label(hr, hint, hs);
        }
    }
}
