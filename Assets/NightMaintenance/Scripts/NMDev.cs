using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // Dev menu (CTRL + SHIFT + D). Only in the Editor and in Development Builds: in a normal build it does nothing.
    // Everything here changes the host's world, so in co-op only the host can use it (it syncs to everyone as usual).
    public partial class NMGame
    {
        [System.NonSerialized] public bool devOpen, devNoBots;

        void DevUpdate()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var kb = Keyboard.current;
            if (kb == null) return;
            bool ctrl = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed, shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            if (ctrl && shift && kb.dKey.wasPressedThisFrame) devOpen = !devOpen;
            if (devOpen) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
#endif
        }

        Vector2 devScroll; const float DEV_H = 750f;
        void DrawDev(float w, float h)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!devOpen) return;
            var r = new Rect(w - 300, 100, 284, Mathf.Min(760, h - 110));
            Fill(r, new Color(0.05f, 0.05f, 0.08f, 0.94f));
            GUI.Label(new Rect(r.x + 12, r.y + 8, 260, 24), "DEV MENU  ·  CTRL+SHIFT+D", Tint(label, new Color(0.4f, 1f, 0.6f)).Left());
            float bw = 260, bh = 30;
            if (!isHost) { GUI.Label(new Rect(r.x + 12, r.y + 40, bw, 60), "Only the host can use the dev menu in co-op.", small); return; }
            // it scrolls (mouse wheel or the bar) when the screen is too short to fit it all
            var view = new Rect(r.x, r.y + 36, r.width, r.height - 40);
            devScroll = GUI.BeginScrollView(view, devScroll, new Rect(0, 0, r.width - 18, DEV_H));
            float x = 12, y = 4;
            bool inShift = phase == Phase.Night || phase == Phase.Day;

            GUI.enabled = inShift;
            if (GUI.Button(new Rect(x, y, bw, bh), "Complete all tasks")) DevCompleteAll(); y += bh + 6;
            GUI.enabled = phase == Phase.Night;
            if (GUI.Button(new Rect(x, y, bw, bh), "Skip to 6 AM")) DevSkipTo6(); y += bh + 6;
            GUI.enabled = phase == Phase.Day && !dayOver;
            if (GUI.Button(new Rect(x, y, bw, bh), "End the Day Shift")) dayClock = DAY_LEN; y += bh + 6;
            GUI.enabled = phase == Phase.Night;
            if (GUI.Button(new Rect(x, y, bw, bh), "Full power")) power = 100; y += bh + 6;
            GUI.enabled = true;
            if (GUI.Button(new Rect(x, y, bw, bh), "Give $500 + 100 tickets")) { money += 500; myTickets += 100; SaveWallet(); SaveMine(); } y += bh + 6;
            if (GUI.Button(new Rect(x, y, bw, bh), devNoBots ? "Animatronics: OFF (god mode)" : "Animatronics: on")) DevToggleBots(); y += bh + 12;

            GUI.enabled = inShift;
            GUI.Label(new Rect(x, y, bw, 22), "Add a task here and now", small); y += 24;
            if (GUI.Button(new Rect(x, y, 62, bh), "Arcade")) DevSpawn(JobType.Arcade);
            if (GUI.Button(new Rect(x + 66, y, 62, bh), "Wiring")) DevSpawn(JobType.Repair);
            if (GUI.Button(new Rect(x + 132, y, 62, bh), "Pizza")) DevSpawn(JobType.Kitchen);
            if (GUI.Button(new Rect(x + 198, y, 62, bh), "Sound")) DevSpawn(JobType.Patch);
            y += bh + 4;
            if (GUI.Button(new Rect(x, y, 49, bh), "Mop")) DevSpawn(JobType.Mop);
            if (GUI.Button(new Rect(x + 52, y, 49, bh), "Scrub")) DevSpawn(JobType.Scrub);
            if (GUI.Button(new Rect(x + 104, y, 49, bh), "Trash")) DevSpawn(JobType.Trash);
            if (GUI.Button(new Rect(x + 156, y, 49, bh), "Sort")) DevSpawn(JobType.Sort);
            if (GUI.Button(new Rect(x + 208, y, 52, bh), "Bus")) DevSpawn(JobType.Bus);
            y += bh + 4;
            GUI.enabled = inShift && phase == Phase.Night;
            if (GUI.Button(new Rect(x, y, 260, bh), "Bus + carry + wash (night version)")) DevSpawn(JobType.Bus, true);
            y += bh + 10;
            GUI.enabled = true;

            GUI.enabled = phase == Phase.Night;
            GUI.Label(new Rect(x, y, bw, 22), phase == Phase.Night ? "Break something now (faults)" : "Faults: nights only (jump to a night below)", small); y += 24;
            if (GUI.Button(new Rect(x, y, 84, bh), "W door")) DevFault(F_DOOR_L);
            if (GUI.Button(new Rect(x + 88, y, 84, bh), "E door")) DevFault(F_DOOR_R);
            if (GUI.Button(new Rect(x + 176, y, 84, bh), "Fan")) DevFault(F_FAN);
            y += bh + 4;
            if (GUI.Button(new Rect(x, y, 84, bh), "W cams")) DevFault(F_CAMS_W);
            if (GUI.Button(new Rect(x + 88, y, 84, bh), "E cams")) DevFault(F_CAMS_E);
            if (GUI.Button(new Rect(x + 176, y, 84, bh), "Lights")) DevFault(F_LIGHTS);
            y += bh + 4;
            if (FaultDefs.Count > F_BUILTIN)   // your own faults (the map editor's): pick one, break it
            {
                devFaultPick = Mathf.Clamp(devFaultPick, F_BUILTIN, FaultDefs.Count - 1);
                if (GUI.Button(new Rect(x, y, 30, bh), "◀")) devFaultPick = devFaultPick > F_BUILTIN ? devFaultPick - 1 : FaultDefs.Count - 1;
                if (GUI.Button(new Rect(x + 34, y, 192, bh), "Break: " + FaultDefs[devFaultPick].name)) DevFault(devFaultPick);
                if (GUI.Button(new Rect(x + 230, y, 30, bh), "▶")) devFaultPick = devFaultPick < FaultDefs.Count - 1 ? devFaultPick + 1 : F_BUILTIN;
                y += bh + 4;
            }
            if (GUI.Button(new Rect(x, y, 260, bh), "Vent crawler → office duct")) DevVentCrawler();
            y += bh + 4;
            if (GUI.Button(new Rect(x, y, 128, bh), "Fix all faults")) DevFixFaults();
            if (GUI.Button(new Rect(x + 132, y, 128, bh), "+2 spare fuses")) fusesNow = (byte)Mathf.Min(255, fusesNow + 2);
            y += bh + 10;
            GUI.enabled = true;

            GUI.Label(new Rect(x, y, bw, 22), "Jump to night", small); y += 24;
            for (int n = 1; n <= 6; n++)
                if (GUI.Button(new Rect(x + (n - 1) * 44, y, 40, bh), n.ToString())) { devOpen = false; HostStartNight(n); }
            y += bh + 6;
            if (GUI.Button(new Rect(x, y, bw, bh), "Start a Day Shift")) { devOpen = false; HostStartDay(); } y += bh + 12;

            GUI.Label(new Rect(x, y, bw, 60), "Phase: " + phase + (phase == Phase.Night ? "  ·  " + ClockText() + "  ·  power " + Mathf.CeilToInt(power) + "%" : "") +
                "\nWallet: $" + money + " · you " + myTickets + " tickets · " + stars.ToString("0.0") + " ★", small);
            GUI.EndScrollView();
#endif
        }

        void DevCompleteAll()
        {
            if (!isHost) return;
            if (phase == Phase.Day)
            {
                foreach (var j in jobs) DayReward(j, 100);
                jobs.Clear();
                return;
            }
            for (int ji = jobs.Count - 1; ji >= 0; ji--)   // backwards: a finished day ticket removes itself
            {
                var j = jobs[ji];
                if (j.Done) continue;
                j.cb = -1; j.lockBy = -1; j.si = j.S.Count;
                JobAdvance(j, ji);
            }
            foreach (var p in players) p.mgUid = -1;
        }

        // a station task right now (as a Day Shift ticket, or added to tonight's checklist), straight to its minigame
        void DevSpawn(JobType ty, bool full = false)
        {
            if (!isHost || (phase != Phase.Night && phase != Phase.Day)) return;
            int[] pa = ty == JobType.Arcade ? new[] { Random.Range(0, arcadeSpots.Count) } : ty == JobType.Repair ? new[] { 0, 1, 2 }
                : ty == JobType.Mop ? new[] { NearestOf(spills) } : ty == JobType.Scrub ? new[] { Random.Range(0, grime.Count) }
                : ty == JobType.Trash ? new[] { NearestOf(bags) } : ty == JobType.Bus ? new[] { Random.Range(0, tables.Count) }
                : ty == JobType.Sort ? new[] { NearestOf(sortStands) } : new[] { 0 };
            var j = MakeJob(ty, pa, !full);   // the day version: just the station, no fetching (full = the night version, every step)
            j.wt = 999f;
            // (it stays a "day" job even at night, so every computer builds the same single step; finishing it pays and removes it)
            jobs.Add(j);
            Announce("DEV: added " + JobName(ty));
        }

        // a fault right now (fuse-box ones: the hall nearest you), and fixing them all (NMFaults.cs)
        int devFaultPick = F_BUILTIN;
        void DevFault(int kind)
        {
            if (!isHost || phase != Phase.Night) return;
            int hall = 0;
            if (kind >= FaultDefs.Count) return;
            bool fuse = Def(kind).place == FaultPlace.AnyFuseBox;
            if (fuse)
            {
                float bd = float.MaxValue;
                for (int i = 0; i < hallFuse.Count; i++) { float d = (hallFuse[i].s - players[me].pos).sqrMagnitude; if (d < bd) { bd = d; hall = i; } }
            }
            if (FaultOn(kind, fuse ? hall : -1)) { Announce("DEV: that's already broken"); return; }
            var sp = FaultSpot(kind, hall);
            if (sp == null) { Announce("DEV: that fault has nowhere to be fixed (give it a panel in the map editor)"); return; }
            if (TaskNear(sp)) { Announce("DEV: another task is right by that panel, finish it first"); return; }
            BreakFault(kind, hall, "DEV: ");
        }

        void DevFixFaults()
        {
            if (!isHost) return;
            jobs.RemoveAll(j => j.ty == JobType.Fault);
            foreach (var p in players) p.mgUid = -1;
            Announce("DEV: every fault fixed");
        }

        int NearestOf(System.Collections.Generic.List<Vector3> pts)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < pts.Count; i++) { float d = (pts[i] - players[me].pos).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
            return best;
        }

        void DevSkipTo6()
        {
            if (!isHost || phase != Phase.Night) return;
            clock = 6 * NIGHTS[night].hour;   // the night ends now if the checklist is done, otherwise overtime starts
        }

        void DevToggleBots()
        {
            devNoBots = !devNoBots;
            if (!devNoBots) return;
            foreach (var b in bots)
            {
                b.st = "home"; b.going = false; b.mv = 0;
                b.pos = homes[b.def.id].p; b.yaw = homes[b.def.id].yaw;
                if (b.ag != null) WarpAgent(b.ag, b.pos);
            }
            foreach (var j in junkers) { j.st = 0; j.t = float.MaxValue; }
        }
    }
}
