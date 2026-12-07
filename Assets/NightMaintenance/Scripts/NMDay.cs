using System.IO;
using UnityEngine;

namespace NightMaintenance
{
    // The Day Shift (co-op): after each night you survive, the team runs the pizzeria from 9 AM to 5 PM.
    // Tickets pop up around the building (pizza orders, spills, dishes, broken arcade cabinets...); each one is a
    // minigame station from NMStations.cs. Finishing one pays the shared team wallet: money, prize tickets, stars.
    // A ticket left too long walks out and costs a star. The host keeps the wallet (saved on the host's computer).
    public partial class NMGame
    {
        public const float DAY_LEN = 240f;   // 9 AM to 5 PM, 30 s an hour

        [System.NonSerialized] public int money, tickets;
        [System.NonSerialized] public float stars = 3f;
        [System.NonSerialized] public float dayClock;
        [System.NonSerialized] public bool dayOver;
        [System.NonSerialized] public int dayEarned, dayTickets, dayDone, dayMissed;
        float daySpawnT;
        int dayActor = -1;   // (host) who finished the ticket being paid: their tickets are theirs

        // ---- the wallet ----
        void LoadWallet()
        {
            money = PlayerPrefs.GetInt("nm_money", 0);
            tickets = PlayerPrefs.GetInt("nm_tickets", 0);
            stars = PlayerPrefs.GetFloat("nm_stars", 3f);
        }

        void SaveWallet()
        {
            PlayerPrefs.SetInt("nm_money", money); PlayerPrefs.SetInt("nm_tickets", tickets); PlayerPrefs.SetFloat("nm_stars", stars);
            PlayerPrefs.Save();
        }

        // ---- the day (host) ----
        public void HostStartDay()
        {
            if (!isHost) return;
            nightId++;
            phase = Phase.Day; result = 0; paused = false; overtime = false;
            dayClock = 0; dayOver = false; dayEarned = dayTickets = dayDone = dayMissed = 0; daySpawnT = 1.5f;
            doorL = doorR = blind = false; seatedBy = -1; power = 100; pings.Clear();
            jobs.Clear(); doneOrder.Clear();
            SuppliesDayStart();   // each day starts low on stock (NMSupplies.cs)
            int k = 0;
            for (int i = 0; i < MAXP; i++)
            {
                var p = players[i];
                p.ko = 0; p.inv = 0; p.work = -1; p.mgUid = -1; p.SyncApplied();
                if (p.active) { p.spawnPos = EntrancePoint(k++); p.spawnN++; p.pos = p.spawnPos; }   // in through the front doors
            }
            foreach (var b in bots) { b.st = "home"; b.going = false; b.mv = 0; b.pos = homes[b.def.id].p; b.yaw = homes[b.def.id].yaw; }
            foreach (var j in junkers) { j.st = 0; j.t = float.MaxValue; }
            OnNightStartedLocal();
            Announce("DAY SHIFT · the doors are open. Keep the customers happy!");
        }

        void DayStep(float dt)
        {
            for (int i = 0; i < MAXP; i++) if (players[i].active) ApplyActions(i);
            if (HostShopStep(dt)) return;   // a vote, and everyone clocked in = the next night (NMShop.cs)
            if (dayOver) return;
            dayClock += dt;
            StationsHost();
            // tickets wait for so long, then the customer walks out
            for (int n = jobs.Count - 1; n >= 0; n--)
            {
                var j = jobs[n];
                if (j.lockBy >= 0) continue;
                j.wt -= dt;
                if (j.wt <= 0) { jobs.RemoveAt(n); dayMissed++; stars = Mathf.Clamp(stars - 0.2f, 0, 5); Announce("A customer gave up waiting · -0.2 ★"); }
            }
            daySpawnT -= dt;
            int want = Mathf.Min(2 + ActivePlayers(), 6);
            if (daySpawnT <= 0 && jobs.Count < want && dayClock < DAY_LEN - 20f) { AddDayJob(); daySpawnT = Random.Range(8f, 16f) * (1f - 0.04f * ActivePlayers()); }
            if (dayClock >= DAY_LEN)
            {
                dayOver = true; jobs.Clear();
                foreach (var p in players) p.mgUid = -1;
                SaveWallet();
                Announce("5 PM · closing time");
            }
        }

        void AddDayJob()
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float r = Random.value;
                JobType ty = r < .22f ? JobType.Kitchen : r < .34f ? JobType.Bus : r < .46f ? JobType.Mop : r < .55f ? JobType.Scrub : r < .64f ? JobType.Trash : r < .72f ? JobType.Sort : r < .82f ? JobType.Repair : r < .92f ? JobType.Arcade : JobType.Patch;
                int[] pa;
                switch (ty)
                {
                    case JobType.Mop: pa = new[] { Random.Range(0, spills.Count) }; break;
                    case JobType.Scrub: pa = new[] { Random.Range(0, grime.Count) }; break;
                    case JobType.Trash: pa = new[] { Random.Range(0, bags.Count) }; break;
                    case JobType.Bus: pa = new[] { Random.Range(0, tables.Count) }; break;
                    case JobType.Arcade: pa = new[] { Random.Range(0, arcadeSpots.Count) }; break;
                    case JobType.Sort: pa = new[] { Random.Range(0, Mathf.Max(1, sortAts.Count)) }; break;
                    default: pa = new[] { 0 }; break;   // one pizza station, one repair bench
                }
                bool clash = false;
                foreach (var o in jobs) if (o.ty == ty && o.pa[0] == pa[0]) clash = true;
                if (clash) continue;
                var j = MakeJob(ty, pa, true);
                j.wt = 85f - 25f * ((night - 1) / 5f);
                jobs.Add(j);
                return;
            }
        }

        static int BasePay(JobType ty) => ty == JobType.Kitchen ? 30 : ty == JobType.Repair ? 25 : ty == JobType.Arcade || ty == JobType.Patch ? 20 : ty == JobType.Bus ? 15 : 12;

        void DayReward(Job j, int score)
        {
            int cash = Mathf.RoundToInt(BasePay(j.ty) * (0.4f + score / 100f));
            int tix = j.ty == JobType.Arcade ? 10 + score / 10 : score >= 80 ? 3 : 1;
            float st = (score - 50) / 100f * 0.3f;
            money += cash; stars = Mathf.Clamp(stars + st, 0, 5);
            // tickets go to whoever finished it (everyone banks their own, NMShop.cs)
            if (dayActor >= 0 && dayActor < MAXP && players[dayActor].active) players[dayActor].tix += tix;
            else foreach (var q in players) if (q.active) q.tix += tix;
            string by = dayActor >= 0 && dayActor < MAXP ? players[dayActor].name : "";
            dayActor = -1;
            dayEarned += cash; dayTickets += tix; dayDone++;
            Announce(JOB_NAMES[(int)j.ty] + " · " + score + "% · +$" + cash + " · +" + tix + " tickets" + (by.Length > 0 ? " for " + by : "") + (st >= 0 ? " · +" : " · ") + st.ToString("0.00") + " ★");
        }

        // ---- sending it ----
        void WriteDay(BinaryWriter w)
        {
            w.Write(money); w.Write(tickets); w.Write(stars);
            w.Write(dayClock); w.Write(dayOver); w.Write(dayEarned); w.Write(dayTickets); w.Write(dayDone); w.Write(dayMissed);
        }

        void ReadDay(BinaryReader r)
        {
            money = r.ReadInt32(); tickets = r.ReadInt32(); stars = r.ReadSingle();
            dayClock = r.ReadSingle(); bool over = r.ReadBoolean(); dayEarned = r.ReadInt32(); dayTickets = r.ReadInt32(); dayDone = r.ReadInt32(); dayMissed = r.ReadInt32();
            if (over && !dayOver) SaveWallet();   // every player keeps the team's wallet
            dayOver = over;
        }

        public string DayClockText()
        {
            int h = 9 + Mathf.Min(8, Mathf.FloorToInt(dayClock / (DAY_LEN / 8f)));
            return (h > 12 ? h - 12 : h) + (h >= 12 ? " PM" : " AM");
        }

        // ---- the HUD ----
        void DrawDayHud(float w, float h)
        {
            var p = players[me];
            GUI.Label(new Rect(w - 280, 12, 260, 32), DayClockText(), big.Right());
            GUI.Label(new Rect(w - 280, 42, 260, 22), "DAY SHIFT · after night " + night, small.Right());
            GUI.Label(new Rect(w - 280, 62, 260, 22), "$" + money + " team   ·   " + myTickets + " your tickets", Tint(small, new Color(0.5f, 1f, 0.5f)).Right());
            string st = ""; for (int i = 0; i < 5; i++) st += stars >= i + 0.75f ? "★" : stars >= i + 0.25f ? "☆" : "·";
            GUI.Label(new Rect(w - 280, 82, 260, 22), st + "  " + stars.ToString("0.0"), Tint(small, new Color(1f, 0.81f, 0.25f)).Right());

            // the tickets
            Fill(new Rect(16, 16, 300, 26 + jobs.Count * 22), new Color(0, 0, 0, 0.55f));
            GUI.Label(new Rect(26, 19, 280, 20), "TICKETS · " + jobs.Count, Tint(small, new Color(1f, 0.81f, 0.25f)));
            float maxW = 85f - 25f * ((night - 1) / 5f);
            for (int i = 0; i < jobs.Count; i++)
            {
                var j = jobs[i]; float y = 40 + i * 22;
                GUI.Label(new Rect(26, y, 200, 20), JOB_NAMES[(int)j.ty] + (j.lockBy >= 0 ? " · " + players[j.lockBy].name : ""), small);
                Fill(new Rect(226, y + 7, 80, 6), new Color(0, 0, 0, 0.6f));
                float k = Mathf.Clamp01(j.wt / maxW);
                Fill(new Rect(226, y + 7, 80 * k, 6), k > 0.4f ? new Color(0.4f, 0.85f, 0.4f) : k > 0.2f ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 0.3f, 0.3f));
            }

            if (!InMinigame) { DrawNameTags(); DrawPings(); DrawJobMarkers(); if (prompt.Length > 0) GUI.Label(new Rect(0, h * 0.62f, w, 30), prompt, big); GUI.Label(new Rect(w / 2 - 6, h / 2 - 14, 12, 26), "·", big); }
            if (mapOpen) DrawMap(w, h);
            DrawMinigame();

            // closing time: the summary stays up top while everyone shops and clocks in (the time clock starts the night, NMShop.cs)
            if (dayOver)
            {
                var r = new Rect(w / 2 - 300, 112, 600, 64);
                Fill(r, new Color(0, 0, 0, 0.6f));
                GUI.Label(new Rect(r.x, r.y + 4, r.width, 26), "CLOSING TIME", Tint(big, new Color(1f, 0.81f, 0.25f)).Center());
                GUI.Label(new Rect(r.x, r.y + 34, r.width, 24), dayDone + " tickets done · " + dayMissed + " walked out · +$" + dayEarned + " · team $" + money + " · " + stars.ToString("0.0") + " ★", small.Center());
            }
            DrawVoteBanner(w);
            DrawClockStatus(w, h);
            if (menuOpen)
            {
                Dim(0.6f);
                GUI.Label(new Rect(0, h / 2 - 110, w, 44), "MENU", title);
                if (GUI.Button(new Rect(w / 2 - 110, h / 2 - 40, 220, 42), "RESUME")) menuOpen = false;
                if (isHost && online && GUI.Button(new Rect(w / 2 - 110, h / 2 + 60, 220, 42), "BACK TO LOBBY")) { menuOpen = false; phase = Phase.Lobby; ShowMenuCamera(); }
                if (GUI.Button(new Rect(w / 2 - 110, h / 2 + 10, 220, 42), online ? "LEAVE THE GAME" : "QUIT TO MENU")) { menuOpen = false; if (online) Leave(); else { phase = Phase.Menu; ShowMenuCamera(); } }
            }
        }
    }
}
