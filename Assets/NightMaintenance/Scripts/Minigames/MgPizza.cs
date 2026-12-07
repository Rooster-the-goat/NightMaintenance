using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // Pizza station, hands-on, on the kitchen prep counter (you look down at it):
    //  1. Click the dough ball to flatten it (5 taps).
    //  2. Drag from the topping tubs onto the pizza: sauce, cheese, and the order's topping. A wrong topping is a mistake.
    //  3. Click the countertop oven to slide it in. Watch the gauge; click the oven again to take it out in the green.
    //     Leaving it to burn is a mistake (smoke alarm).
    //  4. Click the box to put the pizza in, click again to close the lid.
    //  5. By day, some orders want a soda: hold the lever to fill the cup to between the lines, then click the cup.
    //     Overfilling it is a mistake.
    // At night the COOK's tickets (NMRush.cs) set spec = { topping, pizzarito, side, soda }, which adds:
    //  - PIZZARITO: when it comes out of the oven, click it 4 times to roll it up.
    //  - A SIDE: after the box, click the right pot (BEANS or CORN). The wrong one is a mistake.
    //  - A SODA, at night too.
    // ... and spec[4], the dish: 0 a pizza (above), or
    //  - 1 a BURRITO: click the tortilla twice to lay it out, click the BEANS or CORN pot to fill it, (cheese if you
    //    like), click the MICROWAVE, take it out in the green, click it 4 times to roll it up, box it, (soda), bell.
    //  - 2 NACHOS: click the chips 3 times to pour them out, drag the CHEESE on, MICROWAVE them, click the BEANS or
    //    CORN pot to top them, box them, (soda), bell.
    //  Sauce, pepperoni or sausage on a burrito / nachos is a mistake, and so is the wrong pot.
    public class MgPizza : Minigame3D
    {
        enum Ph { Dough, Top, Oven, Roll, Box, Side, Drink, Bell }
        public int[] spec;   // set before Init: the kitchen's ticket (topping, pizzarito, side 0/1 beans/2 corn, soda)
        static readonly string[] SIDE_NAME = { "", "BEANS", "CORN" };
        const int ID_POT = 60;
        static readonly Vector3 POT0 = new Vector3(-0.9f, 0, -0.24f), POT1 = new Vector3(-0.9f, 0, 0.0f), SIDECUP = new Vector3(-0.8f, 0, 0.32f);
        bool roll, sided; int side, rolls, sideWrong; GameObject potSet, sideCup;
        int dish, wrongTub; GameObject fillDisc;   // 0 pizza, 1 burrito, 2 nachos
        static readonly string[] DISH = { "PIZZA", "BURRITO", "NACHOS" };
        int NTaps => dish == 1 ? 2 : dish == 2 ? 3 : 5;
        string Cooker => dish == 0 ? "oven" : "microwave";
        Color BaseCol => dish == 2 ? new Color(.95f, .72f, .3f) : dish == 1 ? new Color(.96f, .9f, .74f) : new Color(.93f, .85f, .65f);
        static Color SideCol(int s) => s == 1 ? new Color(.48f, .29f, .16f) : new Color(.9f, .75f, .2f);
        static readonly string[] KINDS = { "CHEESE", "PEPPERONI", "SAUSAGE" };
        static readonly Color[] TUB = { new Color(.71f, .2f, .12f), new Color(.96f, .85f, .44f), new Color(.65f, .16f, .13f), new Color(.43f, .26f, .15f) };
        static readonly string[] TUB_NAME = { "SAUCE", "CHEESE", "PEPPERONI", "SAUSAGE" };
        const float DONE = .8f, BURN = 1.35f, MAX = 1.7f;
        const int ID_DOUGH = 1, ID_TUB = 10, ID_OVEN = 20, ID_BOX = 30, ID_LEVER = 40, ID_CUP = 41, ID_BELL = 50;
        static readonly Vector3 PIZZA = new Vector3(0, 0, 0.1f), OVEN = new Vector3(0.55f, 0, -0.15f), BOX = new Vector3(-0.52f, 0, 0.12f), CUP = new Vector3(0.95f, 0, 0.12f);
        static readonly Vector3 BELL = new Vector3(-0.2f, 0, 0.34f);   // the order-up bell, front of the counter
        static readonly Vector3 OUT = OVEN + new Vector3(0, 0.02f, 0.33f);   // where it goes when it comes out of the oven

        Ph ph; int order, taps, box; bool sauce, cheese, drink, spilled, burnWarned; float cook, fill, squish, slide;
        readonly List<int> tops = new List<int>();   // 1 pepperoni, 2 sausage
        int dragTub = -1; bool pouring;
        static bool SpaceHeld() => UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.spaceKey.isPressed;

        Transform pizza, lid, plunger; float ding; GameObject dough, sauceDisc, cheeseDisc, blob, ovenMouth, needle, cupFill, sodaStream, boxBase;
        readonly List<GameObject>[] bits = { null, new List<GameObject>(), new List<GameObject>() };
        GameObject drinkSet;

        public override string Title => "PIZZA STATION · " + (dish == 1 ? SIDE_NAME[side] + " BURRITO" : dish == 2 ? "NACHOS + " + SIDE_NAME[side]
            : KINDS[order] + (roll ? " PIZZARITO" : "") + (side > 0 ? " + " + SIDE_NAME[side] : "")) + (drink ? " + SODA" : "");
        public override float Progress => ph == Ph.Dough ? taps / (float)NTaps * .2f : ph == Ph.Top ? (dish == 1 ? .35f : .3f) : ph == Ph.Oven ? .4f + Mathf.Min(cook / DONE, 1) * .3f : ph == Ph.Roll ? .7f + rolls * .02f : ph == Ph.Side ? (dish == 1 ? .3f : dish == 2 ? .75f : .9f) : ph == Ph.Box ? .8f + box * .05f : ph == Ph.Bell ? (drink ? .99f : .95f) : .9f + Mathf.Min(fill, 1f) * .09f;
        public override Vector3 FocusLocal => new Vector3(ph == Ph.Drink ? 0.45f : ph == Ph.Side ? -0.45f : 0.12f, 0.05f, -0.02f);   // slide over to the soda machine for the drink
        protected override Vector3 ViewDirLocal => new Vector3(0, 1.25f, 1f);
        public override float ViewDist => 1.7f;
        protected override float AnchorLift => -0.035f;   // sit on the counter top
        public override string MeterLabel => ph == Ph.Drink ? "SODA " + Mathf.RoundToInt(fill * 100) + "%   (fill to 72-97%)" : ph == Ph.Oven ? Cooker.ToUpper() : null;
        public override float MeterValue => ph == Ph.Drink ? fill : cook / BURN;

        public override Vector3 AimPoint(Ray ray) => World(TablePoint(ray, 0.03f));

        protected override void Setup()
        {
            order = RI(0, 2); drink = !night && rng.NextDouble() < .4;
            if (spec != null && spec.Length >= 4) { order = Mathf.Clamp(spec[0], 0, 2); roll = spec[1] == 1; side = Mathf.Clamp(spec[2], 0, 2); drink = spec[3] == 1; }
            if (spec != null && spec.Length >= 5) dish = Mathf.Clamp(spec[4], 0, 2);
            if (dish != 0) { roll = dish == 1; side = Mathf.Clamp(side, 1, 2); order = 0; }
            string sd = drink ? " + a soda" : "";
            status = dish == 1 ? "Ticket: a " + SIDE_NAME[side].ToLower() + " burrito" + sd + ". Click the tortilla to lay it out"
                   : dish == 2 ? "Ticket: nachos with " + SIDE_NAME[side].ToLower() + sd + ". Click the chips to pour them out"
                   : "Ticket: " + KINDS[order].ToLower() + (roll ? " pizzarito" : " pizza") + (side > 0 ? " + " + SIDE_NAME[side].ToLower() : "") + sd + ". Click the dough to flatten it";
        }

        Vector3 Bit(int k, int n, float r)
        {
            float a = n * 2.4f + k, d = (n % 3 + 1) / 4f * r * .7f;
            return new Vector3(Mathf.Cos(a) * d, 0.021f, Mathf.Sin(a) * d);
        }
        float Dia => 0.12f + 0.16f * Mathf.Min(1, taps / (float)NTaps);

        protected override void BuildParts()
        {

            // the topping tubs
            for (int k = 0; k < 4; k++)
            {
                var tp = new Vector3(0.27f - k * 0.18f, 0.025f, -0.36f);   // left to right as you look at it: sauce, cheese, pepperoni, sausage
                var tub = Prim(PrimitiveType.Cylinder, T, tp, new Vector3(0.13f, 0.025f, 0.13f), new Color(.8f, .8f, .82f));
                Prim(PrimitiveType.Cylinder, T, tp + new Vector3(0, 0.026f, 0), new Vector3(0.11f, 0.002f, 0.11f), TUB[k]);
                AddPart(tub.transform, ID_TUB + k, 1.3f);
                Label(T, tp + new Vector3(0, 0.03f, 0.08f), TUB_NAME[k], 0.018f, Color.white);
            }
            blob = Prim(PrimitiveType.Sphere, T, Vector3.zero, new Vector3(0.05f, 0.02f, 0.05f), TUB[0]); blob.SetActive(false);

            // the pizza
            pizza = new GameObject("Pizza").transform; pizza.SetParent(T, false); pizza.localPosition = PIZZA;
            dough = Prim(PrimitiveType.Cylinder, pizza, new Vector3(0, 0.012f, 0), new Vector3(0.16f, 0.012f, 0.16f), BaseCol);
            AddPart(dough.transform, ID_DOUGH, 1.15f);
            sauceDisc = Prim(PrimitiveType.Cylinder, pizza, new Vector3(0, 0.015f, 0), new Vector3(0.1f, 0.002f, 0.1f), TUB[0]);
            cheeseDisc = Prim(PrimitiveType.Cylinder, pizza, new Vector3(0, 0.018f, 0), new Vector3(0.1f, 0.002f, 0.1f), TUB[1]);
            fillDisc = Prim(PrimitiveType.Cylinder, pizza, new Vector3(0, 0.021f, 0), new Vector3(0.1f, 0.004f, 0.1f), SideCol(Mathf.Max(1, side)));   // a burrito's filling / the nachos' topping
            for (int k = 1; k <= 2; k++)
                for (int n = 0; n < 9; n++) bits[k].Add(Prim(PrimitiveType.Cylinder, pizza, Vector3.zero, new Vector3(0.028f, 0.003f, 0.028f), TUB[k + 1]));

            // the countertop oven, its gauge on top
            var oven = Prim(PrimitiveType.Cube, T, OVEN + new Vector3(0, 0.12f, 0), new Vector3(0.3f, 0.24f, 0.34f), new Color(.35f, .36f, .38f));
            AddPart(oven.transform, ID_OVEN, 1.05f);
            ovenMouth = Prim(PrimitiveType.Cube, T, OVEN + new Vector3(0, 0.09f, 0.171f), new Vector3(0.24f, 0.07f, 0.004f), new Color(.15f, .05f, .02f), true);
            Prim(PrimitiveType.Cube, T, OVEN + new Vector3(0, 0.27f, 0.12f), new Vector3(0.28f, 0.03f, 0.01f), new Color(.2f, .2f, .2f));
            float Gx(float v) => -0.14f + 0.28f * v / MAX;
            Prim(PrimitiveType.Cube, T, OVEN + new Vector3((Gx(DONE) + Gx(BURN)) / 2, 0.27f, 0.126f), new Vector3(Gx(BURN) - Gx(DONE), 0.026f, 0.004f), new Color(.27f, .8f, .27f), true);
            Prim(PrimitiveType.Cube, T, OVEN + new Vector3((Gx(BURN) + Gx(MAX)) / 2, 0.27f, 0.126f), new Vector3(Gx(MAX) - Gx(BURN), 0.026f, 0.004f), new Color(.5f, .15f, .04f), true);
            needle = Prim(PrimitiveType.Cube, T, OVEN + new Vector3(Gx(0), 0.27f, 0.132f), new Vector3(0.006f, 0.045f, 0.004f), Color.white, true);
            Label(T, OVEN + new Vector3(0, 0.31f, 0.12f), Cooker.ToUpper(), dish == 0 ? 0.022f : 0.015f, Color.white);

            // the box (and its lid, hinged at the back)
            boxBase = Prim(PrimitiveType.Cube, T, BOX + new Vector3(0, 0.01f, 0), new Vector3(0.3f, 0.02f, 0.3f), new Color(.72f, .53f, .3f));
            AddPart(boxBase.transform, ID_BOX, 2.5f);
            lid = new GameObject("Lid").transform; lid.SetParent(T, false); lid.localPosition = BOX + new Vector3(0, 0.03f, -0.15f);
            var lidPanel = Prim(PrimitiveType.Cube, lid, new Vector3(0, 0, 0.15f), new Vector3(0.3f, 0.01f, 0.3f), new Color(.75f, .56f, .32f));
            AddPart(lidPanel.transform, ID_BOX, 1.1f);   // the open lid is the easiest thing to click
            Label(lid, new Vector3(0, 0.006f, 0.15f), DISH[dish], dish == 0 ? 0.03f : 0.022f, new Color(.48f, .1f, .08f)).transform.localRotation = Quaternion.Euler(90, 180, 0);

            // the soda (by day, some orders)
            drinkSet = new GameObject("Soda"); drinkSet.transform.SetParent(T, false);
            Prim(PrimitiveType.Cube, drinkSet.transform, CUP + new Vector3(0, 0.2f, -0.1f), new Vector3(0.14f, 0.4f, 0.1f), new Color(.6f, .1f, .1f));
            var lever = Prim(PrimitiveType.Cube, drinkSet.transform, CUP + new Vector3(0, 0.27f, -0.035f), new Vector3(0.03f, 0.08f, 0.03f), new Color(.85f, .85f, .85f));
            AddPart(lever.transform, ID_LEVER, 2f);
            var cup = Prim(PrimitiveType.Cylinder, drinkSet.transform, CUP + new Vector3(0, 0.06f, 0), new Vector3(0.07f, 0.06f, 0.07f), new Color(1, 1, 1, .9f));
            AddPart(cup.transform, ID_CUP, 1.8f);
            cupFill = Prim(PrimitiveType.Cylinder, drinkSet.transform, CUP, new Vector3(0.072f, 0.001f, 0.072f), new Color(.35f, .16f, .06f));
            foreach (var lv in new[] { .72f, .97f }) Prim(PrimitiveType.Cylinder, drinkSet.transform, CUP + new Vector3(0, 0.12f * lv, 0), new Vector3(0.078f, 0.002f, 0.078f), new Color(.3f, .9f, .3f), true);
            sodaStream = Prim(PrimitiveType.Cylinder, drinkSet.transform, CUP + new Vector3(0, 0.15f, 0), new Vector3(0.012f, 0.05f, 0.012f), new Color(.35f, .16f, .06f)); sodaStream.SetActive(false);
            drinkSet.SetActive(drink);

            // the side pots (a ticket with a side): beans and corn, and the cup the scoop goes in
            potSet = new GameObject("Sides"); potSet.transform.SetParent(T, false);
            for (int k = 0; k < 2; k++)
            {
                var pp = k == 0 ? POT0 : POT1;
                var pot = Prim(PrimitiveType.Cylinder, potSet.transform, pp + new Vector3(0, 0.06f, 0), new Vector3(0.17f, 0.06f, 0.17f), new Color(.3f, .3f, .32f));
                Prim(PrimitiveType.Cylinder, potSet.transform, pp + new Vector3(0, 0.121f, 0), new Vector3(0.15f, 0.002f, 0.15f), k == 0 ? new Color(.48f, .29f, .16f) : new Color(.9f, .75f, .2f));
                AddPart(pot.transform, ID_POT + k, 1.3f);
                Label(potSet.transform, pp + new Vector3(0, 0.13f, 0.1f), SIDE_NAME[k + 1], 0.02f, Color.white);
            }
            sideCup = Prim(PrimitiveType.Cylinder, potSet.transform, SIDECUP + new Vector3(0, 0.035f, 0), new Vector3(0.08f, 0.035f, 0.08f), new Color(.95f, .95f, .95f));
            potSet.SetActive(side > 0);
            sideCup.SetActive(dish == 0);   // a burrito's / the nachos' scoop goes on the food

            // the order-up bell: click it when the order's ready
            Prim(PrimitiveType.Cylinder, T, BELL + new Vector3(0, 0.006f, 0), new Vector3(0.11f, 0.006f, 0.11f), new Color(.15f, .12f, .1f));
            var dome = Prim(PrimitiveType.Sphere, T, BELL + new Vector3(0, 0.03f, 0), new Vector3(0.09f, 0.06f, 0.09f), new Color(.95f, .78f, .3f));
            plunger = Prim(PrimitiveType.Cylinder, T, BELL + new Vector3(0, 0.068f, 0), new Vector3(0.015f, 0.012f, 0.015f), new Color(.8f, .8f, .82f)).transform;
            AddPart(dome.transform, ID_BELL, 1.5f);
            Label(T, BELL + new Vector3(0, 0.11f, 0), "RING WHEN READY", 0.016f, new Color(1f, .9f, .5f));
        }

        protected override void Step(float dt, MgInput i)
        {
            squish = Mathf.Max(0, squish - dt * 5);
            switch (ph)
            {
                case Ph.Dough:
                    if (i.pressed && i.hit == ID_DOUGH)
                    {
                        taps++; squish = 1; Sfx(ClickSfx, .4f);
                        if (taps >= NTaps)
                        {
                            if (dish == 1) { ph = Ph.Side; status = "Fill it: click the " + SIDE_NAME[side] + " pot"; }
                            else if (dish == 2) { ph = Ph.Top; status = "Drag the CHEESE onto the chips, then click the microwave"; }
                            else { ph = Ph.Top; status = "Drag the toppings from the tubs onto the pizza, then click the oven"; }
                        }
                    }
                    break;
                case Ph.Top:
                    if (i.pressed && i.hit >= ID_TUB && i.hit < ID_TUB + 4) dragTub = i.hit - ID_TUB;
                    if (dragTub >= 0)
                    {
                        var lp = TablePoint(i.ray, 0.06f);
                        blob.transform.localPosition = lp;
                        if (i.released || !i.down)
                        {
                            int k = dragTub; dragTub = -1;
                            var d = lp - PIZZA; d.y = 0;
                            if (d.magnitude < Dia / 2 + 0.02f) AddTopping(k);
                        }
                    }
                    else if (i.pressed && i.hit == ID_OVEN)
                    {
                        if (dish == 0 && !sauce && !cheese && tops.Count == 0) status = "Put something on it first!";
                        else if (dish == 2 && !cheese) status = "Nachos need the cheese first!";
                        else { ph = Ph.Oven; cook = 0; slide = 0; Sfx(ClickSfx); status = (dish == 0 ? "Baking" : "Microwaving") + "... click the " + Cooker + " to take it out in the green"; }
                    }
                    break;
                case Ph.Oven:
                    cook = Mathf.Min(MAX, cook + dt / ((dish == 0 ? 6f : 4.5f) - 1.5f * difficulty));   // the microwave's quicker
                    if (cook >= BURN && !burnWarned) { burnWarned = true; Sfx(ZapSfx); Mistake("It's burning! The smoke alarm's going off!"); }
                    if ((i.pressed && i.hit == ID_OVEN) || i.space)
                    {
                        slide = 0; Sfx(ClickSfx);
                        if (roll) { ph = Ph.Roll; status = (dish == 1 ? "Roll the burrito" : "Pizzarito!") + " Click it 4 times to roll it up (or SPACE)"; }
                        else if (dish == 2) { ph = Ph.Side; status = "Top the nachos: click the " + SIDE_NAME[side] + " pot"; }
                        else { ph = Ph.Box; status = "Click the box to put it in"; }
                    }
                    break;
                case Ph.Roll:
                    if ((i.pressed && i.hit == ID_DOUGH) || i.space)
                    {
                        rolls++; squish = 1; Sfx(ClickSfx, .5f);
                        if (rolls >= 4) { ph = Ph.Box; status = "Rolled! Click the box to put it in"; }
                    }
                    break;
                case Ph.Box:
                    if ((i.pressed && (i.hit == ID_BOX || i.hit == ID_DOUGH)) || i.space)   // the pizza sits in the box, so clicking it counts too (or SPACE)
                    {
                        box++; Sfx(ClickSfx, .6f);
                        if (box == 1) status = "Click the box again to close the lid (or SPACE)";
                        else AfterBox();
                    }
                    break;
                case Ph.Side:
                    if (i.pressed && i.hit >= ID_POT && i.hit < ID_POT + 2)
                    {
                        int k = i.hit - ID_POT + 1;
                        if (k == side) { sided = true; Sfx(ClickSfx); status = SIDE_NAME[side].ToLower() + (dish == 0 ? " in the cup" : " on"); AfterSide(); }
                        else { sideWrong++; Sfx(ZapSfx); Mistake("That's " + SIDE_NAME[k].ToLower() + "! The ticket says " + SIDE_NAME[side].ToLower() + "."); }
                    }
                    break;
                case Ph.Drink:
                    bool pour = (i.down && (i.hit == ID_LEVER || pouring)) || SpaceHeld();
                    pouring = pour && i.down;
                    sodaStream.SetActive(pour);
                    if (pour) { fill += dt * .4f; if (fill > 1.02f && !spilled) { spilled = true; Sfx(ZapSfx); Mistake("Soda everywhere!"); } }
                    if (fill > 0 && i.pressed && !pouring && i.hit == ID_BELL) { sodaStream.SetActive(false); RingBell(); }
                    break;
                case Ph.Bell:
                    if (i.pressed && i.hit == ID_BELL) RingBell();
                    break;
            }
        }

        // after the box: a pizza's side (if the ticket has one), then the soda, then the bell
        void AfterBox()
        {
            if (dish == 0 && side > 0 && !sided) { ph = Ph.Side; status = "Scoop the side: click the " + SIDE_NAME[side] + " pot"; return; }
            Finale();
        }
        // after the pot: a burrito goes in the microwave, nachos in the box, a pizza's side is the last thing
        void AfterSide()
        {
            if (dish == 1) { ph = Ph.Top; status = "Cheese if you like, then click the microwave"; return; }
            if (dish == 2) { ph = Ph.Box; status = "Click the box to put the nachos in"; return; }
            Finale();
        }
        void Finale()
        {
            if (drink) { ph = Ph.Drink; status = "Hold the lever (or hold SPACE) to fill the cup to 72-97%, then ring the bell"; }
            else { ph = Ph.Bell; status = "Order up! Ring the bell"; }
        }

        void RingBell()
        {
            ding = 0.3f; Sfx(DoneSfx);
            ph = Ph.Bell; status = "DING! Order up";
            Finish(Score());
        }

        void AddTopping(int k)
        {
            Sfx(ClickSfx, .4f);
            if (dish != 0)   // a burrito / nachos: cheese only
            {
                if (k == 1) cheese = true;
                else { wrongTub++; Mistake("No " + TUB_NAME[k].ToLower() + " on " + (dish == 1 ? "a burrito!" : "nachos!")); }
                return;
            }
            if (k == 0) sauce = true;
            else if (k == 1) cheese = true;
            else if (!tops.Contains(k - 1))
            {
                tops.Add(k - 1);
                if (order != k - 1) Mistake("Wrong topping! That's not a " + KINDS[order].ToLower() + " pizza.");
            }
        }

        int Score()
        {
            float s;
            if (dish == 0)
            {
                s = (sauce ? 12 : 0) + (cheese ? 12 : 0);
                bool right = order == 0 || tops.Contains(order);
                if (right) s += 26;
                foreach (var k in tops) if (k != order) s -= 25;
            }
            else s = (dish == 1 || cheese ? 24 : 0) + (sided ? 26 : 0) - wrongTub * 15;   // the base, the filling / topping
            s += cook < DONE ? cook / DONE * 15 : cook <= BURN ? 35 : Mathf.Max(0, 35 - (cook - BURN) / (MAX - BURN) * 35);
            s += 15;
            if (drink && (spilled || fill < .72f || fill > .97f)) s -= 15;
            s -= sideWrong * 15;
            return Mathf.RoundToInt(Mathf.Clamp(s, 0, 100));
        }

        public override void Animate(float dt)
        {
            float dia = Dia, sq = 1 + squish * .25f;
            dough.transform.localScale = new Vector3(dia * sq, 0.007f / sq, dia * sq);
            dough.transform.localPosition = new Vector3(0, 0.007f / sq, 0);
            sauceDisc.SetActive(sauce); cheeseDisc.SetActive(cheese);
            sauceDisc.transform.localScale = new Vector3(dia * .86f, 0.002f, dia * .86f);
            cheeseDisc.transform.localScale = new Vector3(dia * .8f, 0.002f, dia * .8f);
            for (int k = 1; k <= 2; k++)
                for (int n = 0; n < bits[k].Count; n++) { bits[k][n].SetActive(tops.Contains(k)); bits[k][n].transform.localPosition = Bit(k, n, dia / 2); }
            blob.SetActive(dragTub >= 0);
            if (dragTub >= 0) Paint(blob, TUB[dragTub]);

            // baked colour, in a few steps (so it doesn't make a new material every frame)
            float c = Mathf.Round(Mathf.Clamp01(cook / MAX) * 8) / 8;
            var crust = c * MAX < DONE ? Color.Lerp(BaseCol, new Color(.85f, .62f, .32f), c * MAX / DONE) : Color.Lerp(new Color(.85f, .62f, .32f), new Color(.18f, .1f, .05f), (c * MAX - DONE) / (MAX - DONE));
            Paint(dough, crust);
            Paint(cheeseDisc, c * MAX > BURN ? new Color(.3f, .2f, .08f) : c * MAX > DONE ? new Color(.95f, .75f, .35f) : TUB[1]);

            // where the pizza is: on the counter, in the oven, in the box
            slide = Mathf.Min(1, slide + dt * 4);
            Vector3 at = PIZZA;
            if (ph == Ph.Oven) at = Vector3.Lerp(PIZZA, OVEN + new Vector3(0, 0.06f, 0), slide);
            else if (ph >= Ph.Box && box >= 1) at = BOX + new Vector3(0, 0.02f, 0);
            else if (ph == Ph.Box || ph == Ph.Roll) at = OUT;
            pizza.localPosition = Vector3.Lerp(pizza.localPosition, at, Mathf.Min(1, dt * 10));
            float rf = roll ? Mathf.Clamp01(rolls / 4f) : 0f;   // rolled up into a pizzarito: a log
            pizza.localScale = (ph == Ph.Oven && slide >= 1 ? Vector3.one * 0.9f : Vector3.one);
            if (rf > 0) pizza.localScale = new Vector3(1f - 0.62f * rf, 1f + 3.5f * rf, 1f);
            if (sideCup != null) Paint(sideCup, sided ? SideCol(side) : new Color(.95f, .95f, .95f));
            fillDisc.SetActive(dish != 0 && sided && !(dish == 1 && rolls > 0));   // rolled up: the filling's inside
            fillDisc.transform.localScale = new Vector3(dia * (dish == 1 ? .45f : .7f), 0.004f, dia * (dish == 1 ? .45f : .7f));
            Paint(ovenMouth, ph == Ph.Oven ? new Color(1f, .45f, .1f) : new Color(.15f, .05f, .02f), true);
            needle.transform.localPosition = OVEN + new Vector3(-0.14f + 0.28f * cook / MAX, 0.27f, 0.132f);
            lid.localRotation = Quaternion.Slerp(lid.localRotation, Quaternion.Euler(box >= 2 ? 0 : -110, 0, 0), Mathf.Min(1, dt * 8));
            pizza.gameObject.SetActive(!(box >= 2));
            cupFill.transform.localScale = new Vector3(0.074f, 0.06f * Mathf.Min(fill, 1.05f), 0.074f);   // a touch wider than the cup, so you see it rise
            cupFill.transform.localPosition = CUP + new Vector3(0, 0.06f * Mathf.Min(fill, 1.05f) + 0.002f, 0);
            cupFill.SetActive(fill > 0.01f);
            ding = Mathf.Max(0, ding - dt);
            plunger.localPosition = BELL + new Vector3(0, ding > 0.15f ? 0.058f : 0.068f, 0);
        }

        protected override void ApplyProgress(float p)
        {
            if (dish != 0) { ApplyProgressOther(p); return; }
            tops.Clear(); sauce = cheese = false; cook = 0; box = 0; fill = 0; dragTub = -1; rolls = 0; sided = false;
            if (p < .2f) { ph = Ph.Dough; taps = Mathf.Clamp(Mathf.RoundToInt(p / .2f * 5), 0, 4); return; }
            taps = 5; sauce = cheese = true; if (order > 0) tops.Add(order);
            if (p < .4f) { ph = Ph.Top; return; }
            if (p < .7f) { ph = Ph.Oven; cook = (p - .4f) / .3f * DONE; slide = 1; return; }
            if (roll && p < .8f) { ph = Ph.Roll; cook = DONE; rolls = Mathf.Clamp(Mathf.RoundToInt((p - .7f) / .02f), 0, 3); return; }
            if (p < .8f) { ph = Ph.Oven; cook = (p - .4f) / .3f * DONE; slide = 1; return; }
            if (roll) rolls = 4;
            if (p < .9f) { ph = Ph.Box; cook = DONE; box = Mathf.Clamp(Mathf.RoundToInt((p - .8f) / .05f), 0, 2); return; }
            cook = DONE; box = 2; sided = side > 0 && p > .9f;
            if (side > 0 && !sided) { ph = Ph.Side; return; }
            if (drink && p < .985f) { ph = Ph.Drink; fill = (p - .9f) / .09f; } else { ph = Ph.Bell; fill = drink ? .85f : 0; }
        }

        // a burrito / nachos, picked up part way (the order the phases go in, as Progress counts them)
        void ApplyProgressOther(float p)
        {
            tops.Clear(); sauce = cheese = false; cook = 0; box = 0; fill = 0; dragTub = -1; rolls = 0; sided = false; slide = 1;
            if (p < .2f) { ph = Ph.Dough; taps = Mathf.Clamp(Mathf.RoundToInt(p / .2f * NTaps), 0, NTaps - 1); return; }
            taps = NTaps;
            if (dish == 1) { if (p < .33f) { ph = Ph.Side; return; } sided = true; }
            if (p < .4f) { ph = Ph.Top; return; }
            cheese = dish == 2;
            if (p < .7f) { ph = Ph.Oven; cook = (p - .4f) / .3f * DONE; return; }
            cook = DONE;
            if (roll) { if (p < .8f) { ph = Ph.Roll; rolls = Mathf.Clamp(Mathf.RoundToInt((p - .7f) / .02f), 0, 3); return; } rolls = 4; }
            if (dish == 2) { if (p < .78f) { ph = Ph.Side; return; } sided = true; }
            if (p < .9f) { ph = Ph.Box; box = Mathf.Clamp(Mathf.RoundToInt((p - .8f) / .05f), 0, 1); return; }
            box = 2;
            if (drink && p < .985f) { ph = Ph.Drink; fill = (p - .9f) / .09f; } else { ph = Ph.Bell; fill = drink ? .85f : 0; }
        }

        public override void Draw(MgGfx g) { }
    }
}
