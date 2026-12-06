using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    public partial class NMGame
    {
        string codeIn = "", ipIn = "127.0.0.1", portIn = "7777";
        GUIStyle title, big, label, small;
        string toastMsg = ""; float toastT;

        public void ShowToast(string s) { toastMsg = s; toastT = 3.5f; }

        void Styles()
        {
            if (title != null) return;
            title = new GUIStyle(GUI.skin.label) { fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            title.normal.textColor = new Color(1f, 0.81f, 0.25f);
            big = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            big.normal.textColor = Color.white;
            label = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true };
            label.normal.textColor = new Color(0.86f, 0.86f, 0.86f);
            small = new GUIStyle(label) { fontSize = 13 };
            small.normal.textColor = new Color(0.68f, 0.68f, 0.68f);
            GUI.skin.button.fontSize = 15;
            GUI.skin.textField.fontSize = 18;
        }

        void OnGUI()
        {
            Styles();
            float w = Screen.width, h = Screen.height;
            if (isHost && lastEvent.Length > 0 && eventN != lastEventSeen) { lastEventSeen = eventN; ShowToast(lastEvent); }
            switch (phase)
            {
                case Phase.Menu: DrawMenu(w, h); break;
                case Phase.Lobby: DrawLobby(w, h); break;
                case Phase.Night: DrawHud(w, h); break;
                case Phase.Day: DrawDayHud(w, h); break;
                case Phase.End: DrawEnd(w, h); break;
            }
            if (phase == Phase.Menu || phase == Phase.Lobby)
                if (!wardrobeOpen && GUI.Button(new Rect(w - 200, 20, 180, 40), "WARDROBE")) OpenWardrobe(false);
            DrawShop(w, h);
            DrawWardrobe(w, h);
            DrawDev(w, h);

            if (toastT > 0)
            {
                toastT -= Time.unscaledDeltaTime;
                var r = new Rect(w / 2 - 300, 70, 600, 34);
                Fill(r, new Color(0, 0, 0, 0.7f));
                GUI.Label(r, toastMsg, Tint(label, new Color(1f, 0.81f, 0.25f)).Center());
            }
        }

        static void Fill(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = o; }
        void Dim(float a) => Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, a));

        // ---- main menu ----
        void DrawMenu(float w, float h)
        {
            Dim(0.55f);
            GUI.Label(new Rect(0, 26, w, 56), "NIGHT MAINTENANCE", title);
            GUI.Label(new Rect(0, 78, w, 24), "co-op · up to 4 guards · Unity", small.Center());
            float x = w / 2 - 230, y = 115;
            GUI.Label(new Rect(x, y, 460, 22), "Your name and colour", label);
            var n = GUI.TextField(new Rect(x, y + 24, 300, 34), myName, 14);
            if (n != myName) { myName = n; PlayerPrefs.SetString("nm_name", n); }
            ColourPicker(x + 310, y + 26);
            y += 74;
            GUI.enabled = !busy;
            GUI.Label(new Rect(x, y, 460, 22), "ONLINE WITH A JOIN CODE (anywhere)", label);
            if (GUI.Button(new Rect(x, y + 24, 460, 38), "HOST - get a join code")) HostWithCode();
            codeIn = GUI.TextField(new Rect(x, y + 68, 220, 38), codeIn, 12);
            if (GUI.Button(new Rect(x + 230, y + 68, 230, 38), "JOIN WITH CODE")) JoinWithCode(codeIn);
            y += 120;
            GUI.Label(new Rect(x, y, 460, 22), "DIRECT IP (same network, or a forwarded port)", label);
            if (GUI.Button(new Rect(x, y + 24, 320, 38), "HOST ON PORT")) HostDirect(ParsePort());
            portIn = GUI.TextField(new Rect(x + 330, y + 24, 130, 38), portIn, 5);
            ipIn = GUI.TextField(new Rect(x, y + 68, 320, 38), ipIn, 40);
            if (GUI.Button(new Rect(x + 330, y + 68, 130, 38), "JOIN IP")) JoinDirect(ipIn, ParsePort());
            y += 120;
            GUI.Label(new Rect(x, y, 460, 22), "SOLO", label);
            if (GUI.Button(new Rect(x, y + 24, 300, 38), "CONTINUE · DAY " + weekNight)) PlaySolo(weekNight);
            if (GUI.Button(new Rect(x + 310, y + 24, 150, 38), "NEW WEEK")) { NewWeek(); PlaySolo(1); }
            if (weekDone && GUI.Button(new Rect(x, y + 68, 460, 34), "★ NIGHT 6 · OVERTIME")) PlaySolo(6);
            GUI.enabled = true;
            if (status.Length > 0) GUI.Label(new Rect(x - 120, y + 108, 700, 50), status, label.Center());
            GUI.Label(new Rect(0, h - 44, w, 30), "Survive 12 AM to 6 AM, finish the checklist, and keep each other alive. Co-op is about 20% harder.", small.Center());
        }

        void ColourPicker(float x, float y)
        {
            for (int i = 0; i < COLORS.Length; i++)
            {
                var r = new Rect(x + i * 25, y, 21, 30);
                if (i == myColor) Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), Color.white);
                Fill(r, COLORS[i]);
                if (GUI.Button(r, "", GUIStyle.none)) { myColor = i; PlayerPrefs.SetInt("nm_color", i); }
            }
        }

        ushort ParsePort() => ushort.TryParse(portIn, out var p) && p > 0 ? p : (ushort)7777;

        // ---- lobby ----
        void DrawLobby(float w, float h)
        {
            Dim(0.55f);
            GUI.Label(new Rect(0, 30, w, 56), "LOBBY", title);
            float x = w / 2 - 280, y = 100;
            Fill(new Rect(x, y, 560, 470), new Color(0.08f, 0.08f, 0.1f, 0.92f));
            GUI.Label(new Rect(x, y + 10, 560, 22), netMode == "code" ? (isHost ? "JOIN CODE - tell your friends" : "Joined code") : (isHost ? "Your friends join this address" : "Connected to"), small.Center());
            GUI.Label(new Rect(x, y + 32, 560, 48), joinCode, netMode == "code" ? title : big);
            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i];
                var r = new Rect(x + 30, y + 100 + i * 38, 500, 32);
                Fill(r, new Color(1, 1, 1, 0.04f));
                bool mine = i == me;
                bool on = p.active || mine;
                if (on) Fill(new Rect(r.x, r.y, 8, r.height), COLORS[(mine ? myColor : p.color) % COLORS.Length]);
                string nm = mine ? myName : p.name;
                GUI.Label(new Rect(r.x + 18, r.y + 4, 480, 24), on ? (nm.Length > 0 ? nm : "Guard") + (mine ? "  (you)" : "") + (i == 0 ? "  · HOST" : "") : "waiting for a guard...", on ? label : small);
            }
            if (!isHost) ColourPicker(x + 30, y + 262);
            float by = y + 310;
            if (isHost)
            {
                if (GUI.Button(new Rect(x + 30, by, 330, 46), "START · DAY " + weekNight)) { night = Mathf.Max(0, weekNight - 1); HostStartDay(); }   // the day first, then clock in for the night
                if (GUI.Button(new Rect(x + 370, by, 160, 46), "NEW WEEK")) { NewWeek(); night = 0; HostStartDay(); }
                if (weekDone && GUI.Button(new Rect(x + 30, by + 54, 500, 36), "★ NIGHT 6 · OVERTIME")) HostStartNight(6);
            }
            else GUI.Label(new Rect(x + 30, by + 6, 500, 40), HostSilent ? "Waiting for the host to answer..." : "The host starts the night (their week: Night " + weekNight + ")", label.Center());
            if (GUI.Button(new Rect(x + 30, y + 420, 150, 36), "LEAVE")) Leave();
            GUI.Label(new Rect(x + 190, y + 424, 340, 30), ActivePlayers() + " / " + MAXP + " guards", small.Right());
            if (status.Length > 0) GUI.Label(new Rect(x - 60, y + 476, 680, 44), status, label.Center());
        }

        // ---- the night ----
        void DrawHud(float w, float h)
        {
            var p = players[me];
            bool seated = seatedBy == me;
            if (p.mask && !seated) { Fill(new Rect(0, 0, w, h * 0.28f), new Color(0, 0, 0, 0.85f)); Fill(new Rect(0, h * 0.72f, w, h * 0.28f), new Color(0, 0, 0, 0.85f)); }
            if (seated && p.camsOpen)
            {
                int bodySlot = BodyCamSlot(camIndex);
                DrawCctv(w, h);
                GUI.Label(new Rect(20, 16, 700, 30), "CAM " + (camIndex + 1).ToString("00") + " · " + (bodySlot < 0 ? CamName(camIndex) : "BODY CAM"), Tint(big, Color.white).Left());
                if (bodySlot >= 0) DrawBodyCamPanel(bodySlot, w, h);
                DrawCamMap(w, h);
                GUI.Label(new Rect(20, 48, 800, 22), "Click the map or A / D, 1-9 to switch · C close · L audio lure" + (lureCD > 0 ? " (" + Mathf.CeilToInt(lureCD) + "s)" : "") +
                    " · F flick the lights" + (flickCD > 0 ? " (" + Mathf.CeilToInt(flickCD) + "s)" : "") +
                    " · X flash" + (flashCD > 0 ? " (" + Mathf.CeilToInt(flashCD) + "s)" : "") + " · G ping this room", small);
                if ((int)(Time.time * 2) % 2 == 0) GUI.Label(new Rect(w - 90, 16, 70, 24), "● REC", Tint(label, new Color(1f, 0.3f, 0.3f)));
            }
            // top right: time, power, doors
            GUI.Label(new Rect(w - 280, 12, 260, 32), ClockText(), big.Right());
            GUI.Label(new Rect(w - 280, 42, 260, 22), "NIGHT " + night + (night == 6 ? " · OVERTIME" : ""), small.Right());
            GUI.Label(new Rect(w - 280, 62, 260, 22), "POWER " + Mathf.CeilToInt(power) + "%", (power < 20 ? Tint(small, new Color(1f, 0.4f, 0.35f)) : small).Right());
            GUI.Label(new Rect(w - 420, 82, 400, 22), "DOORS  W " + (doorL ? "SHUT" : "open") + "  ·  E " + (doorR ? "SHUT" : "open") + "  ·  BLIND " + (blind ? "DOWN" : "up"), small.Right());
            if (GeneratorHit && (int)(Time.time * 2) % 2 == 0) GUI.Label(new Rect(w - 280, 102, 260, 22), "GENERATOR ×2 DRAIN", Tint(small, new Color(1f, 0.55f, 0.2f)).Right());
            DrawChecklist(16, seated && p.camsOpen ? 80 : 16);
            DrawFaultWarning(w);
            // bottom left: the team
            float ty = h - 24;
            for (int i = MAXP - 1; i >= 0; i--)
            {
                var o = players[i];
                if (!o.active || i == me) continue;
                Fill(new Rect(16, ty + 4, 10, 14), COLORS[o.color % COLORS.Length]);
                GUI.Label(new Rect(32, ty, 500, 22), o.name + (o.ko > 0 ? " - KNOCKED OUT (" + Mathf.CeilToInt(o.ko) + "s)" : seatedBy == i ? " - in the guard chair" : o.hidden ? " - hiding" : o.mgUid >= 0 ? " - " + Minigame.Name((MgKind)o.mgKind) + " " + Mathf.RoundToInt(o.mgProg / 2.55f) + "%" : ""), small);
                ty -= 22;
            }
            if (overtime) GUI.Label(new Rect(0, 108, w, 30), "OVERTIME - finish the checklist!", Tint(big, new Color(1f, 0.4f, 0.35f)));
            if (seated && !p.camsOpen)   // the chair's controls: two short lines on a dark strip
            {
                Fill(new Rect(0, h - 74, w, 50), new Color(0, 0, 0, 0.55f));
                if (phase == Phase.Night) DrawVentRadar(w, h);   // (NMVents.cs)
                GUI.Label(new Rect(0, h - 72, w, 22), "Q west door  ·  R east door  ·  W blind  ·  V vent door  ·  T turn " + (turnedRound ? "back to the desk" : "to the window") + "  ·  SPACE stand up  ·  TAB map", small.Center());
                GUI.Label(new Rect(0, h - 50, w, 22), "TV:  scroll to lean in  ·  C or click it for full screen  ·  click a desk button to change camera", small.Center());
            }
            if (InMinigame) DrawMinigame();
            else
            {
                if (prompt.Length > 0) GUI.Label(new Rect(0, h * 0.62f, w, 30), prompt, big);
                if (p.hidden == false && !(seated && p.camsOpen)) GUI.Label(new Rect(w / 2 - 6, h / 2 - 14, 12, 26), "·", big);
                if (!(seated && p.camsOpen)) { DrawNameTags(); DrawPings(); DrawJobMarkers(); DrawDogHud(w, h); }
                if (mapOpen) DrawMap(w, h);
            }

            if (p.ko > 0)
            {
                Dim(0.6f);
                Fill(new Rect(0, 0, w, h), new Color(0.6f, 0, 0, 0.25f));
                GUI.Label(new Rect(0, h / 2 - 50, w, 44), "KNOCKED OUT", Tint(title, new Color(1f, 0.35f, 0.3f)));
                GUI.Label(new Rect(0, h / 2, w, 30), "You'll wake up in Parts & Service in " + Mathf.CeilToInt(p.ko) + "s" + (ActivePlayers() > 1 ? " - if everyone goes down, the night is over" : ""), label.Center());
            }
            if (paused || HostSilent)
            {
                Dim(0.7f);
                GUI.Label(new Rect(0, h / 2 - 60, w, 44), "PAUSED", title);
                GUI.Label(new Rect(0, h / 2 - 10, w, 30), isHost ? "A guard disconnected. Waiting for them to come back with the same code / address." : "Waiting for the host...", label.Center());
                if (isHost && GUI.Button(new Rect(w / 2 - 210, h / 2 + 40, 200, 40), "CARRY ON WITHOUT THEM")) CarryOnWithout();
                if (GUI.Button(new Rect(w / 2 + (isHost ? 10 : -100), h / 2 + 40, 200, 40), "LEAVE")) Leave();
            }
            if (menuOpen)
            {
                Dim(0.6f);
                GUI.Label(new Rect(0, h / 2 - 110, w, 44), "MENU", title);
                if (GUI.Button(new Rect(w / 2 - 110, h / 2 - 40, 220, 42), "RESUME")) menuOpen = false;
                if (GUI.Button(new Rect(w / 2 - 110, h / 2 + 10, 220, 42), online ? "LEAVE THE GAME" : "QUIT TO MENU")) { menuOpen = false; if (online) Leave(); else { phase = Phase.Menu; ShowMenuCamera(); } }
                GUI.Label(new Rect(0, h / 2 + 70, w, 90), "WASD move · mouse look · SHIFT run (loud) · CTRL crouch · F flashlight · V mask · E use / hold E to work · G ping · TAB map\n" +
                    "Guard chair: Q / R doors · W blind · T turn round · C cameras (the last ones are your team's body cams) · on cameras: A / D switch, L lure, F flick lights, X flash, G ping · SPACE stand up\n" +
                    "Stations: E to play the minigame · ESC or right-click quick-exits and keeps your progress · mistakes make noise", small.Center());
            }
        }

        void DrawChecklist(float x, float y)
        {
            Fill(new Rect(x, y, 270, 26 + jobs.Count * 20), new Color(0, 0, 0, 0.55f));
            GUI.Label(new Rect(x + 10, y + 3, 250, 20), "CHECKLIST " + JobsDone() + "/" + ChecklistCount(), Tint(small, new Color(1f, 0.81f, 0.25f)));
            int row = 0;
            for (int i = 0; i < jobs.Count; i++)
            {
                var j = jobs[i]; var s = j.Cur;
                if (j.ty == JobType.Fault) continue;
                string line = JOB_NAMES[(int)j.ty] + (j.Done ? "  ✓" : j.cb >= 0 ? "  (" + players[j.cb].name + " is carrying)"
                    : s != null && s.k == StepKind.Station && j.lockBy >= 0 ? "  (" + players[j.lockBy].name + " " + Mathf.RoundToInt(j.hp * 100) + "%)"
                    : s != null && j.S.Count > 1 ? "  " + j.si + "/" + j.S.Count : "");
                GUI.Label(new Rect(x + 10, y + 23 + row++ * 20, 260, 20), line, j.Done ? Tint(small, new Color(0.5f, 0.9f, 0.5f)) : small);
            }
            foreach (var j in jobs)   // faults: under the checklist, in red (NMFaults.cs)
            {
                if (j.ty != JobType.Fault || j.Done) continue;
                GUI.Label(new Rect(x + 10, y + 23 + row++ * 20, 260, 20), "⚠ " + FaultName(j) + (j.lockBy >= 0 ? "  (" + players[j.lockBy].name + ")" : ""), Tint(small, new Color(1f, 0.4f, 0.35f)));
            }
        }

        bool ToScreen(Vector3 world, out Vector2 s)
        {
            var v = cam.WorldToScreenPoint(world);
            s = new Vector2(v.x, Screen.height - v.y);
            return v.z > 0.1f;
        }

        void DrawNameTags()
        {
            for (int i = 0; i < MAXP; i++)
            {
                var o = players[i];
                if (i == me || !o.active || o.hidden) continue;
                var at = (seatedBy == i ? chairPos : o.pos) + Vector3.up * 2.35f;
                if (!ToScreen(at, out var s) || (at - camTf.position).magnitude > 30f) continue;
                GUI.Label(new Rect(s.x - 100, s.y - 12, 200, 24), o.name, Tint(label, COLORS[o.color % COLORS.Length]).Center());
            }
        }

        void DrawPings()
        {
            foreach (var g in pings)
            {
                if (!ToScreen(g.pos, out var s)) continue;
                var c = COLORS[players[g.slot].color % COLORS.Length];
                float pulse = 12f + Mathf.Sin(Time.time * 8f) * 3f;
                Fill(new Rect(s.x - pulse / 2, s.y - pulse / 2, pulse, pulse), c);
                GUI.Label(new Rect(s.x - 100, s.y - 34, 200, 22), players[g.slot].name + " pinged · " + Mathf.RoundToInt((g.pos - camTf.position).magnitude) + " m", Tint(small, c).Center());
            }
        }

        void DrawJobMarkers()
        {
            bool carrying = CarriedBy(me) >= 0;
            foreach (var j in jobs)
            {
                var s = j.Cur;
                if (s == null) continue;
                if (carrying && !(s.k == StepKind.Drop && j.cb == me)) continue;   // carrying something: show only where it goes
                if (!carrying && s.k == StepKind.Drop) continue;
                float d = (s.at - camTf.position).magnitude;
                if (d > 22f || !ToScreen(s.at + Vector3.up * 1.4f, out var p)) continue;
                string t = s.k == StepKind.Drop ? "▼ " + s.to : s.k == StepKind.Pick ? "◆ " + s.item : s.k == StepKind.Wait ? "baking"
                    : s.k == StepKind.Station ? (j.lockBy >= 0 ? "■ " + players[j.lockBy].name + " · " : "★ ") + Minigame.Name(s.game) : "◆ " + s.lab;
                GUI.Label(new Rect(p.x - 110, p.y - 11, 220, 22), t, Tint(small, new Color(1f, 0.85f, 0.35f)).Center());
            }
        }

        // ---- TAB: the building map (north = the stage at the top) ----
        // ---- the cameras: an old CCTV look (grain, scanlines, a dark edge, a green-grey tint, static when you switch) ----
        static Texture2D grainTex, lineTex, vignetteTex;
        int cctvLastCam = -1; float cctvStatic;
        void DrawCctv(float w, float h)
        {
            if (grainTex == null)
            {
                grainTex = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
                var px = new Color32[128 * 128];
                for (int i = 0; i < px.Length; i++) { byte v = (byte)Random.Range(0, 256); px[i] = new Color32(v, v, v, 255); }
                grainTex.SetPixels32(px); grainTex.Apply();
                lineTex = new Texture2D(1, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
                lineTex.SetPixels32(new[] { new Color32(0, 0, 0, 90), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 40) }); lineTex.Apply();
                vignetteTex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var vp = new Color32[64 * 64];
                for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                    {
                        float dx = (x - 31.5f) / 31.5f, dy = (y - 31.5f) / 31.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
                        vp[y * 64 + x] = new Color32(0, 0, 0, (byte)(255 * Mathf.Clamp01((r - .55f) / .6f)));
                    }
                vignetteTex.SetPixels32(vp); vignetteTex.Apply();
            }
            if (camIndex != cctvLastCam) { cctvLastCam = camIndex; cctvStatic = 0.35f; }   // a burst of static when you switch
            cctvStatic = Mathf.Max(0, cctvStatic - Time.deltaTime);
            var full = new Rect(0, 0, w, h);
            Fill(full, new Color(0.15f, 0.3f, 0.2f, 0.10f));   // tint
            var o = GUI.color;
            GUI.color = new Color(1, 1, 1, 0.07f + cctvStatic * 2.4f);
            GUI.DrawTextureWithTexCoords(full, grainTex, new Rect(Random.value, Random.value, w / 256f, h / 256f));
            GUI.color = Color.white;
            GUI.DrawTextureWithTexCoords(full, lineTex, new Rect(0, Time.time * .5f, 1, h / 4f));
            GUI.DrawTexture(full, vignetteTex, ScaleMode.StretchToFill);
            GUI.color = o;
            if (Random.value < 0.04f) Fill(new Rect(0, Random.Range(0f, h), w, Random.Range(2f, 10f)), new Color(1, 1, 1, 0.06f));   // a rolling glitch line
            if (BodyCamSlot(camIndex) < 0 && CamDown(camIndex))   // a camera fault: no picture (NMFaults.cs)
            {
                GUI.color = new Color(1, 1, 1, 0.92f);
                GUI.DrawTextureWithTexCoords(full, StaticTex, new Rect(Random.value, Random.value, w / 192f, h / 128f));
                GUI.color = o;
                GUI.Label(new Rect(0, h / 2 - 40, w, 40), "NO SIGNAL", title);
                GUI.Label(new Rect(0, h / 2 + 4, w, 26), "Look at the " + (cams[camIndex].eye.x < 0 ? "left" : "right") + " side monitor from the chair and press E to fix it", Tint(label, Color.white).Center());
            }
            // timestamp, under the camera's name
            GUI.Label(new Rect(w - 420, 126, 400, 22), "NIGHT " + night + "  " + ClockText(), Tint(small, new Color(0.9f, 0.95f, 0.85f)).Right());
        }

        // a small map of the building on the camera screen: click a room's camera to jump to it (body cams listed under it)
        void DrawCamMap(float w, float h)
        {
            float minX = 0, maxX = 0, minZ = 0, maxZ = 0;
            foreach (var Rm in rooms) { minX = Mathf.Min(minX, Rm.x0); maxX = Mathf.Max(maxX, Rm.x1); minZ = Mathf.Min(minZ, Rm.z0); maxZ = Mathf.Max(maxZ, Rm.z1); }
            float bw = Mathf.Min(w * 0.42f, 600f), cs = bw / (maxX - minX), bh = (maxZ - minZ) * cs;
            float ox = w - bw - 18, oy = h - bh - 70 - 24 * Mathf.Max(0, TotalCams - CamCount);
            Fill(new Rect(ox - 8, oy - 26, bw + 16, bh + 34 + 24 * Mathf.Max(0, TotalCams - CamCount)), new Color(0.02f, 0.03f, 0.03f, 0.85f));
            GUI.Label(new Rect(ox, oy - 24, bw, 20), "CAMERAS · click to switch · scroll to zoom", small.Left());
            Vector2 M(Vector3 p) => new Vector2(ox + (p.x - minX) * cs, oy + (maxZ - p.z) * cs);
            int curRoom = BodyCamSlot(camIndex) < 0 ? CamRoom(camIndex) : -1;
            for (int i = 0; i < rooms.Count; i++)
            {
                var R = rooms[i];
                var a = M(new Vector3(R.x0, 0, R.z1)); var b = M(new Vector3(R.x1, 0, R.z0));
                var rr = new Rect(a.x, a.y, b.x - a.x, b.y - a.y);
                Fill(rr, new Color(0.35f, 0.45f, 0.38f));
                Fill(new Rect(rr.x + 1, rr.y + 1, rr.width - 2, rr.height - 2), i == curRoom ? new Color(0.2f, 0.42f, 0.25f) : i == officeRoom ? new Color(0.25f, 0.2f, 0.12f) : new Color(0.07f, 0.1f, 0.08f));
            }
            // each camera: a numbered tag in its room (nudged so tags never cover each other)
            var placed = new List<Rect>();
            var num = new GUIStyle(small) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            for (int c = 0; c < CamCount; c++)
            {
                var R = rooms[CamRoom(c)];
                CamPose(c, out var eye, out _);
                var q = M(new Vector3(Mathf.Clamp(eye.x, R.x0 + 1, R.x1 - 1), 0, Mathf.Clamp(eye.z, R.z0 + 1, R.z1 - 1)));
                var r = new Rect(q.x - 12, q.y - 9, 24, 18);
                for (int tries = 0; tries < 8 && placed.Exists(o => o.Overlaps(r)); tries++) r.x += 13;
                placed.Add(r);
                bool on = c == camIndex;
                Fill(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), Color.black);
                Fill(r, on ? new Color(1f, 0.82f, 0.2f) : new Color(0.16f, 0.32f, 0.5f));
                num.normal.textColor = on ? Color.black : Color.white;
                GUI.Label(r, (c + 1).ToString(), num);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) camIndex = c;
            }
            float by = oy + bh + 8;
            for (int v = CamCount; v < TotalCams; v++)
            {
                int s = BodyCamSlot(v); if (s < 0) continue;
                var r = new Rect(ox, by, bw, 22);
                if (GUI.Button(r, "BODY CAM · " + players[s].name)) camIndex = v;
                by += 24;
            }
        }

        void DrawMap(float w, float h)
        {
            float minX = 0, maxX = 0, minZ = 0, maxZ = 0;   // Unity coordinates of the whole building
            foreach (var Rm in rooms) { minX = Mathf.Min(minX, Rm.x0); maxX = Mathf.Max(maxX, Rm.x1); minZ = Mathf.Min(minZ, Rm.z0); maxZ = Mathf.Max(maxZ, Rm.z1); }
            minX -= 0.5f; maxX += 0.5f; minZ -= 0.5f; maxZ += 0.5f;
            float cs = Mathf.Min((w * 0.84f) / (maxX - minX), (h * 0.8f) / (maxZ - minZ));
            float mw = (maxX - minX) * cs, mh = (maxZ - minZ) * cs;
            float ox = (w - mw) / 2, oy = (h - mh) / 2 + 10;
            Vector2 M(Vector3 p) => new Vector2(ox + (p.x - minX) * cs, oy + (maxZ - p.z) * cs);
            Fill(new Rect(ox - 12, oy - 34, mw + 24, mh + 46), new Color(0.03f, 0.03f, 0.05f, 0.94f));
            GUI.Label(new Rect(ox, oy - 30, mw, 24), seatedBy == me ? "MAP · the cameras show the animatronics" : "MAP · sit in the guard chair to see the animatronics", small.Center());
            for (int i = 0; i < rooms.Count; i++)
            {
                var R = rooms[i];
                var a = M(new Vector3(R.x0, 0, R.z1)); var b = M(new Vector3(R.x1, 0, R.z0));
                var rr = new Rect(a.x, a.y, b.x - a.x, b.y - a.y);
                Fill(rr, new Color(0.3f, 0.3f, 0.34f));
                Fill(new Rect(rr.x + 2, rr.y + 2, rr.width - 4, rr.height - 4), flickRoom == i ? new Color(0.3f, 0.3f, 0.2f) : R.noBot ? new Color(0.12f, 0.12f, 0.16f) : new Color(0.08f, 0.08f, 0.1f));
                // every room's name: across it, or up the middle of a narrow hall
                var ls = Tint(small, new Color(0.55f, 0.55f, 0.6f)).Center();
                if (rr.height > rr.width * 1.6f && rr.width < 60)
                {
                    var keep = GUI.matrix;
                    GUIUtility.RotateAroundPivot(-90, rr.center);
                    GUI.Label(new Rect(rr.center.x - rr.height / 2, rr.center.y - 9, rr.height, 18), R.name, ls);
                    GUI.matrix = keep;
                }
                else GUI.Label(new Rect(rr.x, rr.center.y - 9, rr.width, 18), R.name, ls);
            }
            foreach (var d in doors)   // doorways: a gap in the walls (office doors red when shut)
            {
                var c = M(d.Pt); float L = d.w * cs;
                var r = d.ax == 'x' ? new Rect(c.x - 3, c.y - L / 2, 6, L) : new Rect(c.x - L / 2, c.y - 3, L, 6);
                bool shut = d.office == 'L' ? doorL : d.office == 'R' ? doorR : d.office == 'W' && blind;
                Fill(r, shut ? new Color(0.9f, 0.25f, 0.2f) : d.office == 'W' ? new Color(0.4f, 0.55f, 0.7f) : d.office != '\0' ? new Color(0.3f, 0.6f, 0.3f) : new Color(0.08f, 0.08f, 0.1f));
            }
            foreach (var o in obs) { var a = M(new Vector3(o.x0, 0, o.z1)); var b = M(new Vector3(o.x1, 0, o.z0)); Fill(new Rect(a.x, a.y, b.x - a.x, b.y - a.y), new Color(0.18f, 0.18f, 0.21f)); }
            foreach (var j in jobs)
            {
                var s = j.Cur;
                if (s == null) continue;
                var q = M(s.at);
                if (j.ty == JobType.Fault) { if ((int)(Time.time * 3) % 2 == 0) Fill(new Rect(q.x - 7, q.y - 7, 14, 14), new Color(1f, 0.2f, 0.15f)); GUI.Label(new Rect(q.x + 8, q.y - 10, 200, 20), FaultName(j), Tint(small, new Color(1f, 0.45f, 0.4f))); continue; }   // a fault (NMFaults.cs)
                Fill(new Rect(q.x - 4, q.y - 4, 8, 8), new Color(1f, 0.85f, 0.3f));
            }
            foreach (var g in pings) { var q = M(g.pos); Fill(new Rect(q.x - 7, q.y - 7, 14, 14), COLORS[players[g.slot].color % COLORS.Length] * new Color(1, 1, 1, 0.6f)); }
            if (seatedBy == me)
                foreach (var b in bots)
                {
                    if (!b.Active) continue;
                    var q = M(b.shownPos);
                    Fill(new Rect(q.x - 6, q.y - 6, 12, 12), b.st == "chase" ? new Color(1f, 0.15f, 0.15f) : b.def.col);
                    GUI.Label(new Rect(q.x - 60, q.y + 5, 120, 18), DisplayName(b.def), Tint(small, new Color(1f, 0.6f, 0.55f)).Center());
                }
            if (seatedBy == me)
                foreach (var j in junkers)
                {
                    if (j.st == 0) continue;
                    var q = M(j.shownPos);
                    Fill(new Rect(q.x - 5, q.y - 5, 10, 10), j.st == 2 ? new Color(1f, 0.55f, 0.2f) : new Color(0.7f, 0.6f, 0.45f));
                    GUI.Label(new Rect(q.x - 60, q.y + 5, 120, 18), JunkerName, Tint(small, new Color(1f, 0.75f, 0.5f)).Center());
                }

            for (int i = 0; i < MAXP; i++)
            {
                var o = players[i];
                if (!o.active) continue;
                var q = M(seatedBy == i ? chairPos : o.pos);
                Fill(new Rect(q.x - 5, q.y - 5, 10, 10), Color.white);
                Fill(new Rect(q.x - 4, q.y - 4, 8, 8), COLORS[(i == me ? myColor : o.color) % COLORS.Length]);
                GUI.Label(new Rect(q.x - 60, q.y - 22, 120, 18), i == me ? "you" : o.name, small.Center());
            }
        }

        // ---- the end of a night ----
        void DrawEnd(float w, float h)
        {
            Dim(0.85f);
            bool won = result == 1;
            GUI.Label(new Rect(0, h / 2 - 110, w, 56), won ? "6 AM · NIGHT " + night + " SURVIVED" : "SHIFT TERMINATED", Tint(title, won ? new Color(0.5f, 1f, 0.5f) : new Color(1f, 0.35f, 0.3f)));
            string sub = won ? (night == 5 ? "The week is done. Night 6 · Overtime is unlocked." : night == 6 ? "Overtime survived. You should not have come." : "Checklist done. Progress saved.")
                             : (ActivePlayers() > 1 ? "Every guard was down at once." : "The animatronics got you.");
            GUI.Label(new Rect(0, h / 2 - 50, w, 30), sub, label.Center());
            if (isHost)
            {
                if (won && night < 6) { if (GUI.Button(new Rect(w / 2 - 230, h / 2, 220, 46), "DAY SHIFT  →")) HostAfterNight(true); }

                else if (!won) { if (GUI.Button(new Rect(w / 2 - 230, h / 2, 220, 46), "TRY NIGHT " + night + " AGAIN")) HostStartNight(night); }
                if (GUI.Button(new Rect(w / 2 + 10, h / 2, 220, 46), online ? "BACK TO LOBBY" : "MAIN MENU")) HostAfterNight(false);
            }
            else
            {
                GUI.Label(new Rect(0, h / 2 + 6, w, 30), "Waiting for the host...", label.Center());
                if (GUI.Button(new Rect(w / 2 - 100, h / 2 + 50, 200, 40), "LEAVE")) Leave();
            }
        }

        static GUIStyle Tint(GUIStyle s, Color c) { var r = new GUIStyle(s); r.normal.textColor = c; return r; }
    }

    static class GuiStyleExt
    {
        public static GUIStyle Center(this GUIStyle s) => new GUIStyle(s) { alignment = TextAnchor.MiddleCenter };
        public static GUIStyle Left(this GUIStyle s) => new GUIStyle(s) { alignment = TextAnchor.MiddleLeft };
        public static GUIStyle Right(this GUIStyle s) => new GUIStyle(s) { alignment = TextAnchor.MiddleRight };
    }
}
