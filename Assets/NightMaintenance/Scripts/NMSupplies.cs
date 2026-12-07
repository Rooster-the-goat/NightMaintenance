using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // SUPPLIES and FREE ROAM: each role has its own stock, and it runs out.
    //  - COOK (the pizza station): dough, cups, beans and corn. Grab a crate at the FREEZER SHELF (dough) or the DRY STORE
    //    in the kitchen hall (cups, cans), carry it to the PIZZA STATION and press E to stock it. Each order uses a dough,
    //    and a cup / a scoop if the ticket has a soda / a side. (The burrito / nachos boxes aren't used for now.)
    //  - JANITOR: bin liners (one per trash run) from the JANITOR CLOSET, and mop water (one per mop / scrub) from the
    //    MOP SINK in the men's room. Both go straight on the cart.
    //  - MAINTENANCE: wire spools (one per wiring repair: faults, the soundboard, the bench, the broken animatronic) from
    //    the PARTS SHELF, and spare fuses from the FUSE CABINET in the generator room.
    //  - Only that role restocks it at night (anyone by day). Stock carries over from the Day Shift into the night, and
    //    each day starts low.
    //  - FREE ROAM: after the role cards, everyone walks about with the clock stopped and nothing awake: restock, get
    //    ready, press ENTER. The night starts when everyone is ready.
    public partial class NMGame
    {
        // kinds of stock: 1-6 the kitchen (carried in a crate), 7-10 straight onto your cart / belt
        const int K_DOUGH = 1, K_CUPS = 2, K_BOXB = 3, K_BOXN = 4, K_BEANS = 5, K_CORN = 6, K_LINERS = 7, K_WATER = 8, K_SPOOLS = 9, K_FUSES = 10, K_COUNT = 11;
        static readonly string[] K_NAMES = { "", "dough", "cups", "burrito boxes", "nachos boxes", "beans", "corn", "bin liners", "mop water", "wire spools", "spare fuses" };
        static readonly int[] K_MAX = { 0, 6, 8, 4, 4, 6, 6, 4, 3, 4, 4 };
        static readonly int[] K_ROLE = { -1, R_COOK, R_COOK, R_COOK, R_COOK, R_COOK, R_COOK, R_JANITOR, R_JANITOR, R_MAINT, R_MAINT };
        static bool Crate(int k) => k >= K_DOUGH && k <= K_CORN;   // the kitchen's stock comes in crates you carry to the pizza station
        const int A_TAKE = 22, A_READY = 23;

        // where the stock comes from (new map coordinates, VR): name, role, the kinds it has
        struct SupSrc { public string name; public int role; public float x, z; public int[] kinds; }
        static readonly SupSrc[] SOURCES =
        {
            new SupSrc { name = "FREEZER SHELF", role = R_COOK, x = 5.25f, z = -18.3f, kinds = new[] { K_DOUGH } },
            new SupSrc { name = "DRY STORE", role = R_COOK, x = -1.95f, z = -30f, kinds = new[] { K_CUPS, K_BEANS, K_CORN } },
            new SupSrc { name = "JANITOR CLOSET", role = R_JANITOR, x = -19.65f, z = -13.6f, kinds = new[] { K_LINERS } },
            new SupSrc { name = "MOP SINK", role = R_JANITOR, x = -27.8f, z = -43f, kinds = new[] { K_WATER } },
            new SupSrc { name = "PARTS SHELF", role = R_MAINT, x = 16.6f, z = -43f, kinds = new[] { K_SPOOLS } },
            new SupSrc { name = "FUSE CABINET", role = R_MAINT, x = 16.7f, z = -9.75f, kinds = new[] { K_FUSES } },
        };
        static Vector3 SrcAt(int s) => VR(SOURCES[s].x, SOURCES[s].z);
        static string SrcOf(int kind) { foreach (var s in SOURCES) foreach (var k in s.kinds) if (k == kind) return s.name; return "?"; }

        // ---- the host's stock (sent to everyone); the fuses are NMShop's fusesNow ----
        readonly byte[] stock = { 0, 2, 3, 1, 1, 2, 2, 1, 1, 1, 0 };
        readonly byte[] supHand = new byte[MAXP];        // a kitchen crate someone is carrying (a kind), 0 none
        [System.NonSerialized] public bool prepOn;       // free roam before the night (the clock waits)
        readonly bool[] prepReady = new bool[MAXP];
        int Stock(int k) => k == K_FUSES ? fusesNow : stock[k];
        void SetStock(int k, int v) { v = Mathf.Clamp(v, 0, k == K_FUSES ? 255 : K_MAX[k]); if (k == K_FUSES) fusesNow = (byte)v; else stock[k] = (byte)v; }
        bool SuppliesOn => phase == Phase.Night;   // they're used up at night (by day the jobs are paid tickets)

        // (host, HostStartDay) each day starts low: restock by day, or in the free roam before the night
        void SuppliesDayStart()
        {
            for (int k = 1; k < K_COUNT; k++) if (k != K_FUSES) SetStock(k, Mathf.Min(Stock(k), Mathf.Max(1, K_MAX[k] / 3)));
            for (int i = 0; i < MAXP; i++) supHand[i] = 0;
        }

        // ---- host: taking stock, delivering a crate, ready ----
        // (from RushAct, before the kitchen's checks) true if it was a supply action
        bool SupplyAct(int i, int act, int arg)
        {
            var p = players[i];
            if (act == A_READY) { if (prepOn) prepReady[i] = !prepReady[i]; return true; }
            if (act == A_TAKE)
            {
                if (p.ko > 0 || arg <= 0 || arg >= K_COUNT) return true;
                int src = -1; for (int s = 0; s < SOURCES.Length; s++) if (System.Array.IndexOf(SOURCES[s].kinds, arg) >= 0 && (SrcAt(s) - p.pos).magnitude < 2.4f) src = s;
                if (src < 0) return true;
                if (!MayRole(i, K_ROLE[arg])) { RushSay(i, SOURCES[src].name + " is " + ROLE_NAMES[K_ROLE[arg]] + "'s"); return true; }
                if (Crate(arg))   // a kitchen crate: carry it to the pizza station
                {
                    if (supHand[i] != 0 || CarriedBy(i) >= 0) { RushSay(i, "Your hands are full."); return true; }
                    supHand[i] = (byte)arg; RushSay(i, "A crate of " + K_NAMES[arg] + ": take it to the PIZZA STATION");
                    return true;
                }
                int add = arg == K_FUSES ? 2 : K_MAX[arg];
                if (Stock(arg) >= K_MAX[arg]) { RushSay(i, "You've got all the " + K_NAMES[arg] + " you can carry."); return true; }
                SetStock(arg, Mathf.Min(K_MAX[arg], Stock(arg) + add));
                RushSay(i, K_NAMES[arg] + ": " + Stock(arg) + "/" + K_MAX[arg]);
                return true;
            }
            // stocking the pizza station with a crate
            if (act == A_STOCK && supHand[i] != 0 && (prepAt - p.pos).magnitude < 2.6f)
            {
                int k = supHand[i];
                SetStock(k, K_MAX[k]); supHand[i] = 0;
                RushSay(i, K_NAMES[k] + " stocked: " + K_MAX[k] + "/" + K_MAX[k]);
                return true;
            }
            return false;
        }

        // (host) the free roam: everyone ready = the night starts
        void PrepStep()
        {
            bool all = true; int n = 0;
            for (int i = 0; i < MAXP; i++) if (players[i].active) { n++; if (!prepReady[i]) all = false; }
            if (n == 0 || !all) return;
            prepOn = false;
            for (int i = 0; i < MAXP; i++) prepReady[i] = false;
            Announce("Everyone's clocked in. 12 AM. Good luck.");
        }

        // ---- the night's jobs use stock (host) ----
        // the pizza station: a dough every order, a cup for a soda, a scoop for a side; and clean plates
        string CookShort(Job j)
        {
            if (dishes >= DISH_FULL) return "No clean plates! Wash the dishes at the sink";
            if (stock[K_DOUGH] == 0) return "Out of dough: restock at the " + SrcOf(K_DOUGH);
            if (j.pa.Length > 3 && j.pa[3] == 1 && stock[K_CUPS] == 0) return "Out of cups: restock at the " + SrcOf(K_CUPS);
            if (j.pa.Length > 2 && j.pa[2] == 1 && stock[K_BEANS] == 0) return "Out of beans: restock at the " + SrcOf(K_BEANS);
            if (j.pa.Length > 2 && j.pa[2] == 2 && stock[K_CORN] == 0) return "Out of corn: restock at the " + SrcOf(K_CORN);
            return null;
        }

        int JobSupply(Job j)
        {
            var s = j.Cur; if (s == null || j.day) return 0;
            if (s.k == StepKind.Station && (s.game == MgKind.Mop || s.game == MgKind.Scrub)) return K_WATER;
            if (s.k == StepKind.Station && s.game == MgKind.Wiring) return K_SPOOLS;
            if (s.k == StepKind.Pick && j.ty == JobType.Trash) return K_LINERS;
            return 0;
        }
        public bool SupplyOk(Job j)
        {
            if (!SuppliesOn) return true;
            if (j.ty == JobType.Cook) return CookShort(j) == null;
            int k = JobSupply(j); return k == 0 || Stock(k) > 0;
        }
        void SupplyUse(Job j)
        {
            if (!SuppliesOn) return;
            if (j.ty == JobType.Cook)
            {
                SetStock(K_DOUGH, stock[K_DOUGH] - 1);
                if (j.pa.Length > 3 && j.pa[3] == 1) SetStock(K_CUPS, stock[K_CUPS] - 1);
                if (j.pa.Length > 2 && j.pa[2] == 1) SetStock(K_BEANS, stock[K_BEANS] - 1);
                if (j.pa.Length > 2 && j.pa[2] == 2) SetStock(K_CORN, stock[K_CORN] - 1);
                return;
            }
            int k = JobSupply(j); if (k != 0) SetStock(k, Stock(k) - 1);
        }
        string SupplyMsg(Job j) { if (j.ty == JobType.Cook) return CookShort(j) ?? ""; int k = JobSupply(j); return "Out of " + K_NAMES[k] + ": restock at the " + SrcOf(k); }

        // ---- local ----
        // (from Interact) a supply source close by: digits / E take from it; ENTER readies up in the free roam
        bool SupplyInteract(PlayerState p)
        {
            if (phase == Phase.Night && prepOn && Pressed(Key.Enter)) RushSend(p, A_READY);
            if (phase != Phase.Night && phase != Phase.Day) return false;
            if (supHand[me] != 0 && (prepAt - p.pos).magnitude < 1.9f)   // carrying a crate to the pizza station
            {
                prompt = "E · stock the pizza station with " + K_NAMES[supHand[me]];
                if (Pressed(Key.E)) RushSend(p, A_STOCK);
                return true;
            }
            for (int s = 0; s < SOURCES.Length; s++)
            {
                if ((SrcAt(s) - p.pos).magnitude > 1.8f) continue;
                var src = SOURCES[s];
                if (phase == Phase.Night && src.role == R_COOK && !kitchenOn) { prompt = src.name + ": the kitchen's closed tonight"; return true; }
                if (!MayRole(me, src.role)) { prompt = src.name + ": " + ROLE_NAMES[src.role] + "'s supplies"; return true; }
                string line = "";
                int best = -1; float bestF = 2f;
                for (int n = 0; n < src.kinds.Length; n++)
                {
                    int k = src.kinds[n]; float f = Stock(k) / (float)K_MAX[k];
                    line += (line.Length > 0 ? "   " : "") + (src.kinds.Length > 1 ? (n + 1) + " · " : "E · ") + K_NAMES[k] + " " + Stock(k) + "/" + K_MAX[k];
                    if (f < bestF) { bestF = f; best = k; }
                    if (src.kinds.Length > 1 && Pressed(DIGITS[n + 1])) RushSend(p, A_TAKE, k);
                }
                prompt = src.name + "   " + line + (src.kinds.Length > 1 ? "   (E · the emptiest)" : "");
                if (Pressed(Key.E) && best > 0) RushSend(p, A_TAKE, best);
                return true;
            }
            return false;
        }

        // the HUD line: your role's stock (and the free roam's banner)
        void DrawSupplies(float w, float h)
        {
            int r = rushRole[me];
            string line = "";
            for (int k = 1; k < K_COUNT; k++)
            {
                if (r != R_ALL && K_ROLE[k] != r) continue;
                if (K_ROLE[k] == R_COOK && !kitchenOn) continue;
                if (SrcOf(k) == "?") continue;   // (not used for now)
                line += (line.Length > 0 ? "  ·  " : "") + (Stock(k) == 0 ? "⚠ " : "") + K_NAMES[k] + " " + Stock(k) + "/" + K_MAX[k];
            }
            if (line.Length > 0) GUI.Label(new Rect(w - 620, 142, 600, 22), "STOCK  " + line, Tint(small, new Color(1f, 0.85f, 0.45f)).Right());
            if (supHand[me] != 0) GUI.Label(new Rect(0, h - 96, w, 24), "Carrying a crate of " + K_NAMES[supHand[me]] + ": take it to the PIZZA STATION (E)", small.Center());
            if (!prepOn) return;
            int n = 0, ready = 0; for (int i = 0; i < MAXP; i++) if (players[i].active) { n++; if (prepReady[i]) ready++; }
            Fill(new Rect(0, 96, w, 40), new Color(0, 0, 0, 0.6f));
            GUI.Label(new Rect(0, 100, w, 32), "FREE ROAM · restock and get ready · ENTER: " + (prepReady[me] ? "not ready" : "I'm ready") + "  (" + ready + "/" + n + " ready)", Tint(big, prepReady[me] ? new Color(0.5f, 1f, 0.55f) : Color.white).Center());
        }

        // ---- the supply racks (built on every machine, by day and by night) ----
        Transform supRoot; readonly System.Collections.Generic.List<Transform> supLabels = new System.Collections.Generic.List<Transform>();
        void SupplyVisuals()
        {
            bool on = phase == Phase.Day || phase == Phase.Night || phase == Phase.End;
            if (!on) { if (supRoot != null) { Destroy(supRoot.gameObject); supRoot = null; supLabels.Clear(); } return; }
            if (supRoot != null)   // the labels turn to face you
            {
                foreach (var l in supLabels) { var d = l.position - camTf.position; d.y = 0; if (d.sqrMagnitude > 1e-4f) l.rotation = Quaternion.LookRotation(d.normalized); }
                return;
            }
            supRoot = new GameObject("Supply racks (runtime)").transform; supRoot.SetParent(transform, false);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for (int s = 0; s < SOURCES.Length; s++)
            {
                var at = SrcAt(s); at.y = FloorY(at);
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>());
                g.name = SOURCES[s].name; g.transform.SetParent(supRoot, false);
                g.transform.position = at + Vector3.up * 0.55f; g.transform.localScale = new Vector3(0.7f, 1.1f, 0.45f);
                g.GetComponent<Renderer>().sharedMaterial = Mat(Color.Lerp(ROLE_COLS[SOURCES[s].role], new Color(0.3f, 0.3f, 0.3f), 0.45f));
                for (int k = 0; k < 3; k++)   // shelves with boxes on them
                {
                    var b = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(b.GetComponent<Collider>()); b.transform.SetParent(g.transform, false);
                    b.transform.localPosition = new Vector3(0, -0.3f + k * 0.3f, 0.15f); b.transform.localScale = new Vector3(0.8f, 0.18f, 0.8f);
                    b.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.62f, 0.48f, 0.3f));
                }
                var lt = new GameObject("Label").transform; lt.SetParent(supRoot, false);
                lt.position = at + Vector3.up * 1.32f;
                var tm = lt.gameObject.AddComponent<TextMesh>();
                if (font != null) { tm.font = font; lt.GetComponent<MeshRenderer>().sharedMaterial = TextMat(font); }
                tm.text = SOURCES[s].name; tm.fontSize = 48; tm.characterSize = 0.006f; tm.anchor = TextAnchor.LowerCenter; tm.color = new Color(1f, 0.9f, 0.6f);
                supLabels.Add(lt);
            }
        }
    }
}
