using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // The shop, the wardrobe and the time clock (Day Shift).
    //  - Money is the team's (the host keeps it). Tickets are each player's own: whoever finishes a Day ticket earns them,
    //    and every player banks theirs on their own computer, with the cosmetics they bought and the look they wear.
    //  - The shop computer on the ticket counter is open during the day. Permanent upgrades need everyone to agree:
    //    one guard proposes, the others press Y (or N) within 30 s, and the team's money pays. One-night supplies
    //    are bought straight away by anyone. Cosmetics cost your own tickets.
    //  - The time clock on the booth's east wall: once every guard has clocked in, the next night starts.
    public partial class NMGame
    {
        // ---------------- the catalogue ----------------
        public class Upgrade { public string name, desc; public int[] price; }
        public static readonly Upgrade[] UPGRADES =
        {
            new Upgrade { name = "Power saver", desc = "Everything drains 8% less power, per level.", price = new[] { 150, 300, 450 } },
            new Upgrade { name = "Heavy-duty doors", desc = "Shut doors and the blind drain 25% less, per level.", price = new[] { 120, 240 } },
            new Upgrade { name = "Quick hands", desc = "Hold-E tasks go 15% faster, per level.", price = new[] { 120, 240 } },
            new Upgrade { name = "Brighter flashlight", desc = "A longer, wider beam that drives animatronics off 20% sooner, per level.", price = new[] { 100, 200 } },
            new Upgrade { name = "Camera tools", desc = "Lure, flicker and flash recharge 20% faster, per level.", price = new[] { 150, 300 } },
            new Upgrade { name = "Sturdy wiring", desc = "Faults happen 25% less often, per level.", price = new[] { 150, 300 } },
        };
        public class Supply { public string name, desc; public int price; }
        public static readonly Supply[] SUPPLIES =
        {
            new Supply { name = "Spare battery", desc = "When the power runs out, it comes back at 20% (once).", price = 60 },
            new Supply { name = "Energy drinks", desc = "Every guard moves 10% faster.", price = 40 },
            new Supply { name = "Flash bulbs", desc = "The camera flash uses no power.", price = 50 },
            new Supply { name = "Spare fuses", desc = "Two fuses: R at a fault's panel fixes it on the spot.", price = 45 },
            new Supply { name = "Dog treats", desc = "Each guard can give the office dog a treat: longer calm, and it warns you earlier.", price = 30 },
        };
        public const float VOTE_TIME = 30f;

        // the team's upgrades (levels) and supplies (bits: bought for the next night / in use tonight). The host's, sent to everyone.
        [System.NonSerialized] public byte[] upLv = new byte[6];
        [System.NonSerialized] public byte supplyNext, supplyNow, fusesNow;
        [System.NonSerialized] public sbyte voteItem = -1, voteBy = -1;
        [System.NonSerialized] public float voteT;
        [System.NonSerialized] public byte voteMask;

        public float PowerSaveMul => 1f - 0.08f * upLv[0];
        public float DoorDrainMul => 1f - 0.25f * upLv[1];
        public float WorkMul => 1f + 0.15f * upLv[2];
        public float FlashHold => FLASHLIGHT_HOLD * (1f - 0.2f * upLv[3]);
        public float ToolCdMul => 1f - 0.2f * upLv[4];
        public bool Supplied(int s) => (supplyNow & (1 << s)) != 0;

        void LoadUpgrades()
        {
            var s = PlayerPrefs.GetString("nm_upgrades", "");
            for (int i = 0; i < upLv.Length; i++) upLv[i] = (byte)(i < s.Length ? Mathf.Clamp(s[i] - '0', 0, UPGRADES[i].price.Length) : 0);
            supplyNext = (byte)PlayerPrefs.GetInt("nm_supplies", 0);
        }

        void SaveUpgrades()
        {
            var s = ""; foreach (var b in upLv) s += (char)('0' + b);
            PlayerPrefs.SetString("nm_upgrades", s); PlayerPrefs.SetInt("nm_supplies", supplyNext);
        }

        void WriteShop(System.IO.BinaryWriter w)
        {
            w.Write(upLv); w.Write(supplyNext); w.Write(supplyNow); w.Write(fusesNow);
            w.Write(voteItem); w.Write(voteBy); w.Write(voteT); w.Write(voteMask);
        }

        void ReadShop(System.IO.BinaryReader r)
        {
            var u = r.ReadBytes(upLv.Length); System.Array.Copy(u, upLv, Mathf.Min(u.Length, upLv.Length));
            supplyNext = r.ReadByte(); supplyNow = r.ReadByte(); fusesNow = r.ReadByte();
            voteItem = r.ReadSByte(); voteBy = r.ReadSByte(); voteT = r.ReadSingle(); voteMask = r.ReadByte();
        }

        // ---------------- my own things: tickets, wardrobe, look ----------------
        [System.NonSerialized] public int myTickets;
        [System.NonSerialized] public GuardLook myLook = new GuardLook();
        readonly HashSet<string> owned = new HashSet<string>();
        int tixSeen;

        void LoadMine()
        {
            myTickets = PlayerPrefs.GetInt("nm_my_tickets", 0);
            myLook = GuardLook.Load(PlayerPrefs.GetString("nm_look", ""));
            owned.Clear();
            foreach (var id in PlayerPrefs.GetString("nm_owned", "").Split(',')) if (id.Length > 0) owned.Add(id);
            players[me].look = myLook;
        }

        void SaveMine()
        {
            PlayerPrefs.SetInt("nm_my_tickets", myTickets);
            PlayerPrefs.SetString("nm_look", myLook.Save());
            PlayerPrefs.SetString("nm_owned", string.Join(",", owned));
            PlayerPrefs.Save();
        }

        // bank the tickets the host says I've earned (every frame, any role)
        void BankTickets()
        {
            var p = players[me];
            p.look = myLook;
            if (p.tix < tixSeen) tixSeen = p.tix;   // a new game: the host's count starts again
            if (p.tix > tixSeen) { myTickets += p.tix - tixSeen; tixSeen = p.tix; SaveMine(); }
        }

        // ---- what's for sale in the wardrobe. Skin, eyes, hair and the face are the character, so they're free;
        //      clothes, gear and clothing colours cost tickets (the first two colours of each are free) ----
        static int CosmeticPrice(string id)
        {
            switch (id)
            {
                case "head2": return 25;      // beanie
                case "head3": return 30;      // headset
                case "sleeves1": return 10;   // short sleeves
                case "vest1": return 40;      // tactical vest
                case "vest2": return 35;      // hi-vis vest
                case "outer1": return 45;     // jacket
                case "outer2": return 50;     // raincoat
                case "trousers1": return 15;  // jeans
                case "belt2": return 30;      // full duty belt
                case "g1": return 15;         // tie
                case "g2": return 20;         // gloves
                case "g4": return 15;         // lanyard ID
                case "g16": return 20;        // shoulder mic
                case "g32": return 25;        // body camera
                case "g64": return 30;        // sunglasses
            }
            if (id.StartsWith("col")) { int i = id[id.Length - 1] - '0'; return i < 2 ? 0 : 10; }
            return 0;
        }
        bool Owns(string id) => CosmeticPrice(id) == 0 || owned.Contains(id);

        bool BuyCosmetic(string id)
        {
            int c = CosmeticPrice(id);
            if (Owns(id) || myTickets < c) return false;
            myTickets -= c; owned.Add(id); SaveMine(); PlayClip(cast != null ? cast.shopBuy : null);
            ShowToast("Bought for " + c + " tickets. It's yours to wear.");
            return true;
        }

        void PlayClip(AudioClip c) { if (c != null && camTf != null) AudioSource.PlayClipAtPoint(c, camTf.position, 0.8f); }

        // ---------------- host ----------------
        void HostShopActions(int i)
        {
            var p = players[i];
            if (p.cClock != p.aClock)
            {
                p.aClock = p.cClock;
                if (phase == Phase.Day && night < 6 && (clockAt - p.pos).magnitude < 2.6f)
                {
                    p.clocked = !p.clocked;
                    int n = 0; foreach (var q in players) if (q.active && q.clocked) n++;
                    Announce((p.name.Length > 0 ? p.name : "A guard") + (p.clocked ? " clocked in" : " clocked out") + " · " + n + "/" + ActivePlayers());
                }
            }
            if (p.cShop != p.aShop)
            {
                p.aShop = p.cShop;
                if (phase == Phase.Day && (shopAt - p.pos).magnitude < 3f) HostShop(i, p.shopKind, p.shopItem);
            }
            if (p.cVote != p.aVote)
            {
                p.aVote = p.cVote;
                if (voteItem >= 0)
                {
                    if (p.voteYes) voteMask |= (byte)(1 << i);
                    else { Announce((p.name.Length > 0 ? p.name : "A guard") + " said no to " + UPGRADES[voteItem].name); voteItem = -1; voteBy = -1; }
                }
            }
        }

        void HostShop(int i, int kind, int item)
        {
            var p = players[i]; string who = p.name.Length > 0 ? p.name : "A guard";
            if (kind == 1)
            {
                if (item < 0 || item >= SUPPLIES.Length || (supplyNext & (1 << item)) != 0) return;
                var s = SUPPLIES[item];
                if (money < s.price) return;
                money -= s.price; supplyNext |= (byte)(1 << item); SaveUpgrades(); SaveWallet();
                Announce(who + " bought " + s.name + " for tonight (-$" + s.price + ")");
                return;
            }
            if (item < 0 || item >= UPGRADES.Length || voteItem >= 0) return;
            var u = UPGRADES[item]; int lv = upLv[item];
            if (lv >= u.price.Length || money < u.price[lv]) return;
            if (ActivePlayers() <= 1) { BuyUpgrade(item); return; }
            voteItem = (sbyte)item; voteBy = (sbyte)i; voteT = VOTE_TIME; voteMask = (byte)(1 << i);
            Announce(who + " wants " + u.name + " " + Roman(lv + 1) + " for $" + u.price[lv] + " · Y to agree, N to refuse");
        }

        void BuyUpgrade(int item)
        {
            var u = UPGRADES[item]; int lv = upLv[item];
            if (lv >= u.price.Length || money < u.price[lv]) { Announce("Not enough money for " + u.name); return; }
            money -= u.price[lv]; upLv[item]++; SaveUpgrades(); SaveWallet();
            Announce("Upgrade bought: " + u.name + " " + Roman(lv + 1) + " (-$" + u.price[lv] + ")");
        }

        // (host, every frame of the day) the vote, and the time clock
        bool HostShopStep(float dt)
        {
            if (voteItem >= 0)
            {
                bool all = true;
                for (int i = 0; i < MAXP; i++) if (players[i].active && (voteMask & (1 << i)) == 0) all = false;
                voteT -= dt;
                if (all) { int it = voteItem; voteItem = -1; voteBy = -1; BuyUpgrade(it); }
                else if (voteT <= 0) { Announce("Nobody agreed in time · " + UPGRADES[voteItem].name + " wasn't bought"); voteItem = -1; voteBy = -1; }
            }
            if (night < 6 && ActivePlayers() > 0)
            {
                bool all = true;
                foreach (var p in players) if (p.active && !p.clocked) all = false;
                if (all) { HostStartNight(night + 1); return true; }
            }
            return false;
        }

        // (host) when a night starts: tonight's supplies are the ones bought, and everyone's clocked out again
        void ShopNightStarts()
        {
            supplyNow = supplyNext; supplyNext = 0; voteItem = -1; voteBy = -1;
            foreach (var p in players) p.clocked = false;
            SaveUpgrades(); PlayerPrefs.Save();
        }

        static string Roman(int n) => n == 1 ? "I" : n == 2 ? "II" : n == 3 ? "III" : n.ToString();

        // ---------------- this guard: using the computer and the clock ----------------
        [System.NonSerialized] public bool shopOpen, wardrobeOpen;
        int shopTab; bool wardrobeAtShop;
        Vector2 wardScroll; string dogNameEdit;

        // (from Interact) true if the shop or the clock took the E key
        bool ShopInteract(PlayerState p)
        {
            if (phase != Phase.Day) return false;
            if ((shopAt - p.pos).magnitude < 1.6f)
            {
                prompt = "E · use the shop computer";
                if (Pressed(Key.E)) { shopOpen = true; shopTab = 0; }
                return true;
            }
            if ((clockAt - p.pos).magnitude < 1.6f && night < 6)
            {
                prompt = "E · " + (p.clocked ? "clock out" : "clock in for Night " + (night + 1));
                if (Pressed(Key.E)) { p.cClock++; PlayClip(cast != null ? cast.clockIn : null); }
                return true;
            }
            return false;
        }

        // Y / N on someone else's proposal
        void VoteKeys(PlayerState p)
        {
            if (voteItem < 0 || (voteMask & (1 << me)) != 0) return;
            if (Pressed(Key.Y)) { p.voteYes = true; p.cVote++; }
            else if (Pressed(Key.N)) { p.voteYes = false; p.cVote++; }
        }

        // ---------------- drawing ----------------
        void DrawVoteBanner(float w)
        {
            if (voteItem < 0) return;
            var u = UPGRADES[voteItem]; int lv = upLv[voteItem];
            var r = new Rect(w / 2 - 330, 112, 660, 56);
            Fill(r, new Color(0.05f, 0.05f, 0.08f, 0.85f));
            string who = voteBy >= 0 && voteBy < MAXP ? (voteBy == me ? "You" : players[voteBy].name) : "Someone";
            int yes = 0, all = 0; for (int i = 0; i < MAXP; i++) if (players[i].active) { all++; if ((voteMask & (1 << i)) != 0) yes++; }
            GUI.Label(new Rect(r.x, r.y + 4, r.width, 24), who + " proposed " + u.name + " " + Roman(lv + 1) + " · $" + (lv < u.price.Length ? u.price[lv] : 0) + " · " + yes + "/" + all + " agree · " + Mathf.CeilToInt(voteT) + "s", Tint(label, new Color(1f, 0.81f, 0.25f)).Center());
            GUI.Label(new Rect(r.x, r.y + 28, r.width, 22), (voteMask & (1 << me)) != 0 ? "Waiting for the others..." : "Y · agree      N · refuse", small.Center());
        }

        void DrawClockStatus(float w, float h)
        {
            if (night >= 6) return;
            int n = 0, all = 0; foreach (var p in players) if (p.active) { all++; if (p.clocked) n++; }
            string s = dayOver ? "CLOSING TIME · shop at the ticket counter, then clock in at the time clock (booth, east wall) to start Night " + (night + 1)
                               : "Clock in at the ticket booth's time clock when you're ready for Night " + (night + 1);
            GUI.Label(new Rect(0, h - 70, w, 22), s + "  ·  " + n + "/" + all + " clocked in", Tint(small, dayOver ? new Color(1f, 0.81f, 0.25f) : new Color(0.8f, 0.8f, 0.8f)).Center());
        }

        void DrawShop(float w, float h)
        {
            if (!shopOpen) return;
            if (phase != Phase.Day) { shopOpen = false; return; }
            Dim(0.6f);
            float pw = 720, ph = 560, x = w / 2 - pw / 2, y = h / 2 - ph / 2;
            Fill(new Rect(x, y, pw, ph), new Color(0.06f, 0.1f, 0.07f, 0.96f));
            GUI.Label(new Rect(x, y + 8, pw, 34), "PIZZERIA SUPPLY CO.", Tint(big, new Color(0.4f, 1f, 0.55f)).Center());
            GUI.Label(new Rect(x + 16, y + 40, pw - 32, 22), "Team money $" + money + "   ·   your tickets " + myTickets, Tint(small, new Color(0.6f, 1f, 0.6f)).Center());
            string[] tabs = { "UPGRADES (team vote)", "SUPPLIES (tonight)", "WARDROBE (your tickets)" };
            for (int t = 0; t < 3; t++)
            {
                var tr = new Rect(x + 16 + t * 232, y + 68, 224, 32);
                if (t == shopTab) Fill(new Rect(tr.x, tr.y + tr.height, tr.width, 3), new Color(0.4f, 1f, 0.55f));
                if (GUI.Button(tr, tabs[t]))
                {
                    if (t == 2) { shopOpen = false; OpenWardrobe(true); return; }
                    shopTab = t;
                }
            }
            var p = players[me];
            float ry = y + 116;
            if (shopTab == 0)
            {
                for (int i = 0; i < UPGRADES.Length; i++)
                {
                    var u = UPGRADES[i]; int lv = upLv[i]; bool max = lv >= u.price.Length;
                    var r = new Rect(x + 16, ry + i * 58, pw - 32, 52);
                    Fill(r, new Color(1, 1, 1, 0.04f));
                    string pips = ""; for (int k = 0; k < u.price.Length; k++) pips += k < lv ? "■" : "□";
                    GUI.Label(new Rect(r.x + 10, r.y + 4, 420, 24), u.name + "  " + pips, label);
                    GUI.Label(new Rect(r.x + 10, r.y + 26, 470, 22), u.desc, small);
                    GUI.enabled = !max && voteItem < 0 && money >= u.price[Mathf.Min(lv, u.price.Length - 1)];
                    string btn = max ? "MAXED" : (ActivePlayers() > 1 ? "PROPOSE $" : "BUY $") + u.price[lv];
                    if (GUI.Button(new Rect(r.xMax - 170, r.y + 9, 160, 34), btn)) { p.shopKind = 0; p.shopItem = (byte)i; p.cShop++; }
                    GUI.enabled = true;
                }
                GUI.Label(new Rect(x + 16, ry + UPGRADES.Length * 58 + 4, pw - 32, 22), ActivePlayers() > 1 ? "Upgrades are for good, so every guard has to agree (Y) within 30 seconds." : "Upgrades are for good.", small.Center());
            }
            else
            {
                for (int i = 0; i < SUPPLIES.Length; i++)
                {
                    var s = SUPPLIES[i]; bool got = (supplyNext & (1 << i)) != 0;
                    var r = new Rect(x + 16, ry + i * 58, pw - 32, 52);
                    Fill(r, new Color(1, 1, 1, 0.04f));
                    GUI.Label(new Rect(r.x + 10, r.y + 4, 420, 24), s.name, label);
                    GUI.Label(new Rect(r.x + 10, r.y + 26, 470, 22), s.desc, small);
                    GUI.enabled = !got && money >= s.price;
                    if (GUI.Button(new Rect(r.xMax - 170, r.y + 9, 160, 34), got ? "READY FOR TONIGHT" : "BUY $" + s.price)) { p.shopKind = 1; p.shopItem = (byte)i; p.cShop++; }
                    GUI.enabled = true;
                }
                GUI.Label(new Rect(x + 16, ry + SUPPLIES.Length * 58 + 4, pw - 32, 22), "Supplies last one night. Anyone can buy them with the team's money.", small.Center());
            }
            if (GUI.Button(new Rect(x + pw / 2 - 90, y + ph - 50, 180, 36), "LOG OFF (Esc)") || Pressed(Key.Escape)) shopOpen = false;
        }

        // ---- the wardrobe: from the main menu, the lobby, or the shop computer (only the shop sells) ----
        Camera prevCam; RenderTexture prevRT; GuardRig prevRig; Transform prevRoot; int prevGender = -1; float prevYaw = -20f;   // facing the camera, turned a little
        static readonly Vector3 PREVIEW_AT = new Vector3(0, -300, 0);

        void OpenWardrobe(bool atShop) { wardrobeOpen = true; wardrobeAtShop = atShop; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }

        void UpdatePreview()
        {
            if (!wardrobeOpen && phase != Phase.Menu) { if (prevCam != null) prevCam.enabled = false; return; }   // (the main menu shows your guard too)
            if (prevRoot == null)
            {
                prevRoot = new GameObject("Wardrobe preview").transform;
                prevRoot.position = PREVIEW_AT;
                prevRT = new RenderTexture(480, 640, 24) { name = "Wardrobe" };
                prevCam = new GameObject("Wardrobe camera").AddComponent<Camera>();
                prevCam.transform.SetParent(prevRoot, false);
                prevCam.transform.localPosition = new Vector3(0, 1.05f, 3.3f);
                prevCam.transform.localRotation = Quaternion.Euler(4f, 180f, 0);
                prevCam.fieldOfView = 34f; prevCam.nearClipPlane = 0.1f; prevCam.farClipPlane = 12f;
                prevCam.clearFlags = CameraClearFlags.SolidColor; prevCam.backgroundColor = new Color(0.2f, 0.19f, 0.18f);
                prevCam.targetTexture = prevRT; prevCam.depth = -20;
                var key = new GameObject("Key light").AddComponent<Light>(); key.type = LightType.Point; key.range = 9f; key.intensity = 2.2f; key.color = new Color(1f, 0.92f, 0.82f);
                key.transform.SetParent(prevRoot, false); key.transform.localPosition = new Vector3(1.6f, 2.6f, 2.4f);
                var fill = new GameObject("Fill light").AddComponent<Light>(); fill.type = LightType.Point; fill.range = 8f; fill.intensity = 1.1f; fill.color = new Color(0.8f, 0.86f, 1f);
                fill.transform.SetParent(prevRoot, false); fill.transform.localPosition = new Vector3(-2f, 1.5f, 2f);
            }
            prevCam.enabled = true;
            if (prevRig == null || prevGender != myLook.gender)
            {
                if (prevRig != null) prevRig.Destroy();
                prevGender = myLook.gender;
                prevRig = GuardRig.Make(GuardModel(myLook.gender), myLook.gender == 1, prevRoot, "Preview guard");
            }
            if (prevRig == null) return;
            prevRig.Apply(myLook);
            prevRig.root.localRotation = Quaternion.Euler(0, prevYaw, 0);
            prevRig.Pose(prevRig.root.position, false, false, false, GuardRig.Mode.Stand, Time.unscaledDeltaTime);
        }

        // your studio guard is everyone's body. If the Cast slots are empty, the editor finds the models in Models/Guard
        // (Rebuild Scene saves them into the Cast so a built game has them too).
        GameObject GuardModel(int gender)
        {
            if (cast == null) return null;
#if UNITY_EDITOR
            if (cast.guardMale == null || cast.guardFemale == null || cast.guardCapBadge == null)
            {
                const string G = "Assets/NightMaintenance/Models/Guard/";
                T Load<T>(T cur, string path) where T : Object => cur != null ? cur : UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
                cast.guardMale = Load(cast.guardMale, G + "guard_male.glb");
                cast.guardFemale = Load(cast.guardFemale, G + "guard_female.glb");
                cast.guardCapBadge = Load(cast.guardCapBadge, G + "Decals/capBadge.png");
                cast.guardNameTab = Load(cast.guardNameTab, G + "Decals/nameTab.png");
                cast.guardShieldPatch = Load(cast.guardShieldPatch, G + "Decals/shieldPatch.png");
                cast.guardFlag = Load(cast.guardFlag, G + "Decals/flag.png");
                cast.guardIdCard = Load(cast.guardIdCard, G + "Decals/idCard.png");
                cast.guardBackText = Load(cast.guardBackText, G + "Decals/backText.png");
                if (cast.guardMale == null && !guardWarned) { guardWarned = true; Debug.LogWarning("Night Maintenance: no guard model found in " + G + " (is the glTFast package installed?). The capsule guards are used."); }
            }
#endif
            GuardRig.SetDecals(cast.guardCapBadge, cast.guardNameTab, cast.guardShieldPatch, cast.guardFlag, cast.guardIdCard, cast.guardBackText);
            return gender == 1 && cast.guardFemale != null ? cast.guardFemale : cast.guardMale;
        }

        void DrawWardrobe(float w, float h)
        {
            if (!wardrobeOpen) return;
            if (wardrobeAtShop && phase != Phase.Day) wardrobeOpen = false;
            Dim(0.7f);
            float pw = Mathf.Min(1040, w - 40), ph = Mathf.Min(660, h - 40), x = w / 2 - pw / 2, y = h / 2 - ph / 2;
            Fill(new Rect(x, y, pw, ph), new Color(0.08f, 0.08f, 0.1f, 0.97f));
            GUI.Label(new Rect(x, y + 8, pw, 34), "WARDROBE", big.Center());
            GUI.Label(new Rect(x, y + 40, pw, 20), "Your tickets: " + myTickets + (wardrobeAtShop ? "   ·   click a locked item to buy it" : "   ·   buy locked items at the shop computer (ticket booth)"), Tint(small, new Color(1f, 0.81f, 0.25f)).Center());
            // the preview (drag to turn)
            var pr = new Rect(x + 16, y + 68, (ph - 130) * 0.75f, ph - 130);
            if (cast == null || cast.guardMale == null) GUI.Label(pr, "No guard model yet.\nPut your .glb in Night Maintenance > Cast and Props.", small.Center());
            else if (prevRT != null) GUI.DrawTexture(pr, prevRT, ScaleMode.ScaleToFit);
            var e = Event.current;
            if (e.type == EventType.MouseDrag && pr.Contains(e.mousePosition)) { prevYaw -= e.delta.x * 0.6f; e.Use(); }
            // the options
            var area = new Rect(pr.xMax + 16, y + 68, x + pw - pr.xMax - 32, ph - 130);
            float rowH = 30, colW = area.width;
            var view = new Rect(0, 0, colW - 20, 1460);
            wardScroll = GUI.BeginScrollView(area, wardScroll, view);
            float ry = 0;
            var L = myLook;
            void Header(string s) { GUI.Label(new Rect(0, ry, view.width, 24), s, Tint(label, new Color(0.6f, 0.85f, 1f))); ry += 26; }
            // a row of choices: id prefix + index makes the shop id; free ones have no price
            int Choice(string lab, string[] names, int cur, string idPre)
            {
                GUI.Label(new Rect(0, ry + 4, 130, 22), lab, small);
                float bx = 132, bw = Mathf.Min(120, (view.width - 132) / Mathf.Max(1, names.Length) - 4);
                int pick = cur;
                for (int i = 0; i < names.Length; i++)
                {
                    string id = idPre == null ? null : idPre + i;
                    bool own = id == null || Owns(id);
                    var r = new Rect(bx + i * (bw + 4), ry, bw, rowH - 4);
                    if (i == cur) Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), new Color(0.4f, 1f, 0.55f));
                    string t = own ? names[i] : names[i] + " · " + CosmeticPrice(id) + " tix";
                    if (GUI.Button(r, t)) { if (own) pick = i; else if (wardrobeAtShop && BuyCosmetic(id)) pick = i; else if (!wardrobeAtShop) ShowToast("Buy it at the shop computer in the ticket booth"); else ShowToast("Not enough tickets"); }
                }
                ry += rowH + 2;
                return pick;
            }
            int Swatches(string lab, string[] pal, int cur, string idPre)
            {
                GUI.Label(new Rect(0, ry + 4, 130, 22), lab, small);
                int pick = cur % pal.Length;
                for (int i = 0; i < pal.Length; i++)
                {
                    string id = idPre == null ? null : idPre + i;
                    bool own = id == null || Owns(id);
                    var r = new Rect(132 + i * 34, ry, 28, rowH - 4);
                    if (i == cur % pal.Length) Fill(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), Color.white);
                    ColorUtility.TryParseHtmlString(pal[i], out var c);
                    Fill(r, own ? c : c * 0.45f);
                    if (!own) GUI.Label(r, "x", small.Center());
                    if (GUI.Button(r, "", GUIStyle.none)) { if (own) pick = i; else if (wardrobeAtShop && BuyCosmetic(id)) pick = i; else ShowToast(wardrobeAtShop ? "Not enough tickets (10 each)" : "Buy colours at the shop computer (10 tickets)"); }
                }
                ry += rowH + 2;
                return pick;
            }
            bool Toggle(string lab, byte bit, string id)
            {
                bool own = Owns(id), on = L.Has(bit);
                var r = new Rect(0, ry, 300, rowH - 4);
                string t = (on ? "☑ " : "☐ ") + lab + (own ? "" : " · " + CosmeticPrice(id) + " tix");
                if (GUI.Button(r, t, label.Left()))
                {
                    if (own || (wardrobeAtShop && BuyCosmetic(id))) on = !on;
                    else ShowToast(wardrobeAtShop ? "Not enough tickets" : "Buy it at the shop computer in the ticket booth");
                }
                ry += rowH - 2;
                return on;
            }

            Header("YOU (free)");
            L.gender = (byte)Choice("Guard", new[] { "Male", "Female" }, L.gender, null);
            var hs = GuardLook.HAIR[L.gender % 2];
            L.hair = (byte)Choice("Hairstyle", hs, L.hair % hs.Length, null);
            L.cHair = (byte)Swatches("Hair colour", GuardLook.HAIRC, L.cHair, null);
            L.cSkin = (byte)Swatches("Skin", GuardLook.SKIN, L.cSkin, null);
            L.cEyes = (byte)Swatches("Eyes", GuardLook.EYES, L.cEyes, null);
            if (L.gender == 0) L.beard = (byte)Choice("Beard", new[] { "None", "Stubble", "Goatee", "Chinstrap", "Full" }, L.beard, null);
            ry += 6;
            Header("BODY (free)");
            sbyte Slider(string lab, sbyte cur, string lo, string hi)
            {
                GUI.Label(new Rect(0, ry + 4, 130, 22), lab, small);
                GUI.Label(new Rect(132, ry + 4, 60, 22), lo, small);
                float v = GUI.HorizontalSlider(new Rect(190, ry + 10, view.width - 300, 20), cur, -100, 100);
                GUI.Label(new Rect(view.width - 104, ry + 4, 60, 22), hi, small);
                if (GUI.Button(new Rect(view.width - 44, ry + 2, 40, rowH - 8), "↺")) v = 0;
                ry += rowH + 2;
                return (sbyte)Mathf.Clamp(Mathf.RoundToInt(v / 5f) * 5, -100, 100);
            }
            L.height = Slider("Height", L.height, "short", "tall");
            L.build = Slider("Build", L.build, "slim", "broad");
            L.weight = Slider("Weight", L.weight, "light", "heavy");
            ry += 6;
            Header("UNIFORM");
            L.head = (byte)Choice("Headwear", new[] { "None", "Cap", "Beanie", "Headset" }, L.head, "head");
            L.sleeves = (byte)Choice("Sleeves", new[] { "Long", "Short" }, L.sleeves, "sleeves");
            L.vest = (byte)Choice("Vest", new[] { "None", "Tactical", "Hi-vis" }, L.vest, "vest");
            L.outer = (byte)Choice("Outerwear", new[] { "None", "Jacket", "Raincoat" }, L.outer, "outer");
            L.trousers = (byte)Choice("Trousers", new[] { "Cargo", "Jeans" }, L.trousers, "trousers");
            L.belt = (byte)Choice("Belt", new[] { "Minimal", "Standard", "Full duty" }, L.belt, "belt");
            ry += 6;
            Header("COLOURS");
            L.cShirt = (byte)Swatches("Shirt", GuardLook.SHIRT, L.cShirt, "colShirt");
            L.cTrousers = (byte)Swatches("Trousers", GuardLook.TROUSERS, L.cTrousers, "colTrousers");
            L.cCap = (byte)Swatches("Hat and tie", GuardLook.CAPC, L.cCap, "colCap");
            L.cOuter = (byte)Swatches("Outerwear", GuardLook.OUTERC, L.cOuter, "colOuter");
            ry += 6;
            Header("GEAR");
            byte g = 0;
            if (Toggle("Radio on belt", GuardLook.G_RADIO, "radio")) g |= GuardLook.G_RADIO;
            if (Toggle("Tie", GuardLook.G_TIE, "g1")) g |= GuardLook.G_TIE;
            if (Toggle("Gloves", GuardLook.G_GLOVES, "g2")) g |= GuardLook.G_GLOVES;
            if (Toggle("Lanyard ID", GuardLook.G_LANYARD, "g4")) g |= GuardLook.G_LANYARD;
            if (Toggle("Shoulder mic", GuardLook.G_MIC, "g16")) g |= GuardLook.G_MIC;
            if (Toggle("Body camera", GuardLook.G_CAM, "g32")) g |= GuardLook.G_CAM;
            if (Toggle("Sunglasses", GuardLook.G_SHADES, "g64")) g |= GuardLook.G_SHADES;
            L.gear = g;
            ry += 6;
            Header("THE OFFICE DOG (shared by the team)");
            GUI.Label(new Rect(0, ry + 4, 130, 22), "Name", small);
            if (dogNameEdit == null) dogNameEdit = DogName;
            dogNameEdit = GUI.TextField(new Rect(132, ry, 200, rowH - 4), dogNameEdit, 14);
            ry += rowH + 2;
            int coat = Swatches("Coat", DOG_COATS, dogCoat, "colDogCoat");
            int collar = Swatches("Collar", DOG_COLLARS, dogCollar, "colDogCollar");
            string nm = CleanDogName(dogNameEdit);
            if (coat != dogCoat || collar != dogCollar || nm != DogName)
            {
                var me_ = players[me];
                me_.dogCoat = (byte)coat; me_.dogCollar = (byte)collar; me_.dogName = nm; me_.cDog++;
                if (isHost || phase == Phase.Menu) { dogCoat = (byte)coat; dogCollar = (byte)collar; dogName = nm; if (isHost) SaveDog(); }
            }
            ry += 6;
            GUI.EndScrollView();
            if (GUI.changed) SaveMine();
            if (GUI.Button(new Rect(x + pw / 2 - 90, y + ph - 52, 180, 38), "DONE") || Pressed(Key.Escape)) { wardrobeOpen = false; SaveMine(); }
        }

        // ---------------- the other guards' bodies ----------------
        bool guardWarned;
        readonly GuardRig[] rigs = new GuardRig[MAXP];
        readonly int[] rigGender = { -1, -1, -1, -1 };

        // ---- what a guard has in their hands right now (shared by your own body and everyone else's) ----
        GuardRig.Hold HoldFor(int slot, out Color item)
        {
            item = default;
            var p = players[slot];
            if (p.ko > 0) return GuardRig.Hold.None;
            int ji = CarriedBy(slot);
            if (ji >= 0)
            {
                var j = jobs[ji];
                string it = j.si > 0 && j.si - 1 < j.S.Count ? j.S[j.si - 1].item : "";
                switch (it)
                {
                    case "trash bag": return GuardRig.Hold.Bag;
                    case "bus tub": return GuardRig.Hold.Tub;
                    case "pizza": return GuardRig.Hold.Pizza;
                    case "dough": item = new Color(0.93f, 0.85f, 0.65f); return GuardRig.Hold.Item;
                    case "sauce": item = new Color(0.75f, 0.1f, 0.06f); return GuardRig.Hold.Item;
                    case "cheese": item = new Color(1f, 0.85f, 0.3f); return GuardRig.Hold.Item;
                    case "servo": item = new Color(0.5f, 0.5f, 0.55f); return GuardRig.Hold.Item;
                    case "wire bundle": item = new Color(0.85f, 0.2f, 0.15f); return GuardRig.Hold.Item;
                    case "glass eye": item = new Color(0.9f, 0.95f, 1f); return GuardRig.Hold.Item;
                    default: item = new Color(0.6f, 0.6f, 0.6f); return GuardRig.Hold.Item;
                }
            }
            if (p.mgUid >= 0 && p.grip != 0)   // hands on the task right now (waiting for the station or looking up: hands free)
            {
                switch ((MgKind)p.mgKind)
                {
                    case MgKind.Mop: return GuardRig.Hold.Mop;
                    case MgKind.Scrub: return GuardRig.Hold.Scrub;
                    case MgKind.Trash: return GuardRig.Hold.Sort;
                    case MgKind.Wash: return GuardRig.Hold.Wash;
                    case MgKind.Pizza: return GuardRig.Hold.Dough;
                    case MgKind.Wiring: return GuardRig.Hold.Screw;
                    default: return GuardRig.Hold.Reach;   // busing, arcade
                }
            }
            if (p.work >= 0 && p.work < jobs.Count)
            {
                var ty = jobs[p.work].ty;
                return ty == JobType.Mop ? GuardRig.Hold.Mop : ty == JobType.Scrub ? GuardRig.Hold.Scrub : ty == JobType.Kitchen ? GuardRig.Hold.Dough : GuardRig.Hold.Reach;
            }
            return GuardRig.Hold.None;
        }

        // true while this guard's body is drawn holding the job item (so the old floating copy hides)
        public bool MyArmsShown => FloatingHands;   // the task's own floating glove steps aside for your floating hands
        public bool HandsShowItem(int slot) => slot != me && slot >= 0 && slot < MAXP && rigs[slot] != null;   // (your own item floats in front of you, in your floating hands)

        // ---- your own body: the same guard. Only the head goes on a layer your own camera skips, so you
        //      see your arms, hands and legs like in real life, and the CCTV/TV/Scene view see all of you ----
        public const int SELF_LAYER = 31;
        float viewBack;
        GuardRig myRig, myViewRig; int myRigGender = -1, myRigInTask = -1; Transform myBody;
        public const int VIEW_LAYER = 29;   // only your own camera: your body without head or arms (NMFirstPerson.cs hides it from the rest)

        void PoseSelf(bool working, float dt)
        {
            var p = players[me];
            if (cam != null) cam.cullingMask &= ~(1 << SELF_LAYER);
            var model = GuardModel(myLook.gender);
            bool show = working && model != null && !p.hidden;
            if (myBody == null) { myBody = new GameObject("Me (guard model)").transform; myBody.SetParent(transform, false); }
            myBody.gameObject.SetActive(show);
            if (!show) return;
            if (myRig == null || myRigGender != myLook.gender)
            {
                if (myRig != null) myRig.Destroy();
                if (myViewRig != null) { myViewRig.Destroy(); myViewRig = null; }
                myRig = GuardRig.Make(model, myLook.gender == 1, myBody, "Guard model");
                myViewRig = GuardRig.Make(model, myLook.gender == 1, myBody, "Guard model (your view)");
                if (myViewRig != null) myViewRig.SetLayers(VIEW_LAYER, VIEW_LAYER);
                myRigGender = myLook.gender;
                if (myRig == null) return;
                myRigInTask = -1;
            }
            // your body is for everyone else and the cameras; your own view has floating hands
            if (myRigInTask != 0) { myRig.SetLayers(SELF_LAYER, SELF_LAYER); myRig.realTools = true; myRigInTask = 0; }   // your eyes get floating hands instead (NMFirstPerson.cs)
            myRig.root.localPosition = Vector3.zero;   // (a task can step it closer each frame)
            bool seated = seatedBy == me;
            var fwd = Quaternion.Euler(0, seated ? seatBaseShown : p.yaw, 0) * Vector3.forward;
            myBody.position = (seated ? chairPos : p.pos) - (p.ko > 0 ? Vector3.zero : fwd * (seated ? 0.06f : 0.15f));   // body sits a little behind the eyes, like a real neck
            myBody.rotation = p.ko > 0 ? Quaternion.Euler(-90f, p.yaw, 0) : Quaternion.Euler(0, seated ? seatBaseShown : p.yaw, 0);
            if (p.grip != 0 && !seated && p.ko <= 0) { myBody.position = p.gripBody; myBody.rotation = Quaternion.Euler(0, p.gripYaw, 0); }   // stand at the task
            myRig.Apply(RoleLook(myLook, me, GearRole(me)));   // tonight's role gear (NMRoleGear.cs)
            var hold = HoldFor(me, out var itemCol);
            myRig.SetGrip(seated ? (byte)0 : p.grip, p.gripR, p.gripL, p.gripAim);
            myRig.Pose(myBody.position, p.crouch, p.run, p.flashlight && p.ko <= 0, seated ? GuardRig.Mode.Sit : p.ko > 0 ? GuardRig.Mode.Down : GuardRig.Mode.Stand, dt, hold, itemCol);
            RoleGear(myRig, GearRole(me));
            // what you see of yourself: legs and body when you look down (not in a task close-up, where the camera leaves your head)
            if (myViewRig != null)
            {
                bool viewOn = p.grip == 0 && p.ko <= 0;
                if (myViewRig.root.gameObject.activeSelf != viewOn) myViewRig.root.gameObject.SetActive(viewOn);
                if (viewOn)
                {
                    myViewRig.Apply(RoleLook(myLook, me, GearRole(me)));
                    myViewRig.Pose(myBody.position, p.crouch, p.run, false, seated ? GuardRig.Mode.Sit : GuardRig.Mode.Stand, dt);
                    myViewRig.HideForView();
                    // crouched, your eyes are at 0.95 m and the chest leans forward: the view copy steps back so it's under you, not around your eyes
                    viewBack = Mathf.Lerp(viewBack, p.crouch && !seated ? 0.42f : 0f, Mathf.Min(1, dt * 10));
                    myViewRig.root.localPosition = new Vector3(0, 0, -viewBack);
                }
            }
        }

        // (from UpdateVisuals, for each shown guard) returns false if there's no guard model (the capsule stays)
        bool PoseGuard(int i, Transform a, PlayerState o, float dt)
        {
            var model = GuardModel(o.look.gender);
            if (model == null) return false;
            if (rigs[i] == null || rigGender[i] != o.look.gender)
            {
                if (rigs[i] != null) rigs[i].Destroy();
                rigs[i] = GuardRig.Make(model, o.look.gender == 1, a, "Guard model");
                rigGender[i] = o.look.gender;
                if (rigs[i] == null) return false;
                foreach (var r in a.GetComponentsInChildren<Renderer>(true)) if (!r.transform.IsChildOf(rigs[i].root)) r.enabled = false;   // the old capsule
            }
            var g = rigs[i];
            g.Apply(RoleLook(o.look, i, GearRole(i)));   // tonight's role gear (NMRoleGear.cs)
            var hold = HoldFor(i, out var itemCol);
            // on a hands-on task the body stands where their hands can reach it (sent with their input), otherwise on their spot
            bool gr = o.grip != 0 && seatedBy != i && o.ko <= 0;
            if (gr) g.root.SetPositionAndRotation(o.gripBody, Quaternion.Euler(0, o.gripYaw, 0));
            else { g.root.localPosition = Vector3.zero; g.root.localRotation = Quaternion.identity; }
            g.SetGrip(gr ? o.grip : (byte)0, o.gripR, o.gripL, o.gripAim);
            g.Pose(g.root.position, o.crouch, o.run, o.flashlight && o.ko <= 0, seatedBy == i ? GuardRig.Mode.Sit : o.ko > 0 ? GuardRig.Mode.Down : GuardRig.Mode.Stand, dt, hold, itemCol);
            RoleGear(g, GearRole(i));
            return true;
        }
    }
}
