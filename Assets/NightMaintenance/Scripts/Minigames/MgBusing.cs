using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // Bus the dishes, hands-on, at the table (or the sink counter at night):
    // drag the plates into the bus tub, biggest first (a bigger plate on a smaller one topples the stack),
    // and the cups into the cup rack. A wrong drop clatters: that's the mistake.
    public class MgBusing : Minigame3D
    {
        class Dish { public bool cup; public int size; public Vector3 home; public bool placed; public Transform tf; }
        readonly List<Dish> dishes = new List<Dish>();
        readonly List<int> stack = new List<int>(); int cups; int drag = -1;
        static readonly Vector3 TUB = new Vector3(0.22f, 0, -0.08f), RACK = new Vector3(0.5f, 0, -0.08f);
        const int ID_DISH = 100;

        public override string Title => "BUS THE DISHES";
        public override float Progress { get { if (dishes.Count == 0) return 0; int p = 0; foreach (var d in dishes) if (d.placed) p++; return (float)p / dishes.Count; } }
        public override Vector3 FocusLocal => new Vector3(0.02f, 0.05f, -0.02f);
        protected override Vector3 ViewDirLocal => new Vector3(0, 1.3f, 1f);
        public override float ViewDist => 1.1f;
        public override Vector3 AimPoint(Ray ray) => World(TablePoint(ray, 0.03f));
        static float Dia(Dish d) => d.cup ? 0.07f : 0.15f + d.size * 0.045f;

        protected override void Setup()
        {
            int plates = RI(4, 5), cupN = RI(2, 3);
            for (int i = 0; i < plates; i++) dishes.Add(new Dish { size = RI(0, 2) });
            for (int i = 0; i < cupN; i++) dishes.Add(new Dish { cup = true });
            var order = new int[dishes.Count]; for (int i = 0; i < order.Length; i++) order[i] = i; Shuffle(order);
            for (int k = 0; k < order.Length; k++) dishes[order[k]].home = new Vector3(-0.42f + (k % 4) * 0.13f + R(-0.02f, 0.02f), 0, -0.12f + (k / 4) * 0.2f + R(-0.02f, 0.02f));
            status = "Drag the plates into the tub, biggest first. Cups go in the rack.";
        }

        protected override void BuildParts()
        {
            // the bus tub and the cup rack
            Prim(PrimitiveType.Cube, T, TUB + new Vector3(0, 0.005f, 0), new Vector3(0.3f, 0.01f, 0.3f), new Color(.25f, .27f, .3f));
            foreach (var (x, z, w, d) in new[] { (0f, 0.145f, 0.3f, 0.01f), (0f, -0.145f, 0.3f, 0.01f), (0.145f, 0f, 0.01f, 0.3f), (-0.145f, 0f, 0.01f, 0.3f) })
                Prim(PrimitiveType.Cube, T, TUB + new Vector3(x, 0.05f, z), new Vector3(w, 0.1f, d), new Color(.3f, .32f, .36f));
            Label(T, TUB + new Vector3(0, 0.13f, -0.15f), "PLATES", 0.025f, Color.white);
            Prim(PrimitiveType.Cube, T, RACK + new Vector3(0, 0.01f, 0), new Vector3(0.2f, 0.02f, 0.2f), new Color(.3f, .36f, .4f));
            for (int g = 0; g < 3; g++)
            {
                Prim(PrimitiveType.Cube, T, RACK + new Vector3(-0.1f + g * 0.1f, 0.04f, 0), new Vector3(0.006f, 0.06f, 0.2f), new Color(.5f, .55f, .6f));
                Prim(PrimitiveType.Cube, T, RACK + new Vector3(0, 0.04f, -0.1f + g * 0.1f), new Vector3(0.2f, 0.06f, 0.006f), new Color(.5f, .55f, .6f));
            }
            Label(T, RACK + new Vector3(0, 0.13f, -0.1f), "CUPS", 0.025f, Color.white);

            for (int k = 0; k < dishes.Count; k++)
            {
                var d = dishes[k];
                GameObject g;
                if (d.cup)
                {
                    g = Prim(PrimitiveType.Cylinder, T, d.home + new Vector3(0, 0.045f, 0), new Vector3(0.07f, 0.045f, 0.07f), new Color(.8f, .85f, .95f));
                    Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0, 1.01f, 0), new Vector3(0.8f, 0.01f, 0.8f), new Color(.45f, .25f, .1f));
                }
                else
                {
                    float dia = Dia(d);
                    g = Prim(PrimitiveType.Cylinder, T, d.home + new Vector3(0, 0.008f, 0), new Vector3(dia, 0.008f, dia), new Color(.95f, .95f, .93f));
                    Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0, 1.05f, 0), new Vector3(0.62f, 0.05f, 0.62f), new Color(.86f, .86f, .84f));
                    Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0.12f, 1.2f, -0.08f), new Vector3(0.3f, 0.05f, 0.2f), new Color(.6f, .3f, .1f));   // leftovers
                }
                d.tf = g.transform;
                AddPart(d.tf, ID_DISH + k, 1.15f);
            }
        }

        protected override void Step(float dt, MgInput i)
        {
            if (i.pressed && drag < 0 && i.hit >= ID_DISH && i.hit < ID_DISH + dishes.Count && !dishes[i.hit - ID_DISH].placed) drag = i.hit - ID_DISH;
            if (drag < 0) return;
            var d = dishes[drag];
            var lp = TablePoint(i.ray, 0.12f);
            d.tf.localPosition = lp;
            if (!(i.released || !i.down)) return;
            int k = drag; drag = -1;
            if (Mathf.Abs(lp.x - TUB.x) < 0.17f && Mathf.Abs(lp.z - TUB.z) < 0.17f)
            {
                if (d.cup) { Sfx(ZapSfx); Mistake("CLATTER! Cups don't go on the plates."); }
                else if (stack.Count > 0 && dishes[stack[stack.Count - 1]].size < d.size)
                {
                    Sfx(ZapSfx); Mistake("CRASH! The stack toppled - biggest plates first.");
                    foreach (var s in stack) dishes[s].placed = false;   // everything back on the table
                    stack.Clear();
                }
                else { d.placed = true; stack.Add(k); Sfx(ClickSfx, .6f); }
            }
            else if (Mathf.Abs(lp.x - RACK.x) < 0.13f && Mathf.Abs(lp.z - RACK.z) < 0.13f)
            {
                if (!d.cup) { Sfx(ZapSfx); Mistake("CLATTER! Plates don't fit the cup rack."); }
                else { d.placed = true; cups++; Sfx(ClickSfx, .6f); }
            }
            if (Progress >= 1f) { status = "All bussed"; Sfx(DoneSfx); Finish(score); }
        }

        public override void Animate(float dt)
        {
            int c = 0;
            for (int k = 0; k < dishes.Count; k++)
            {
                var d = dishes[k];
                if (k == drag) continue;
                Vector3 to;
                if (!d.placed) to = d.home + new Vector3(0, d.cup ? 0.045f : 0.008f, 0);
                else if (d.cup) { to = RACK + new Vector3(-0.05f + (c % 2) * 0.1f, 0.06f, -0.05f + (c / 2) * 0.1f); c++; }
                else to = TUB + new Vector3(0, 0.02f + stack.IndexOf(k) * 0.016f, 0);
                d.tf.localPosition = Vector3.Lerp(d.tf.localPosition, to, Mathf.Min(1, dt * 12));
            }
        }

        protected override void ApplyProgress(float p)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(p * dishes.Count), 0, dishes.Count);
            foreach (var d in dishes) d.placed = false;
            stack.Clear(); cups = 0; drag = -1;
            // biggest plates first, then the cups
            var order = new List<int>();
            for (int sz = 2; sz >= 0; sz--) for (int k = 0; k < dishes.Count; k++) if (!dishes[k].cup && dishes[k].size == sz) order.Add(k);
            for (int k = 0; k < dishes.Count; k++) if (dishes[k].cup) order.Add(k);
            for (int q = 0; q < n; q++)
            {
                var d = dishes[order[q]]; d.placed = true;
                if (d.cup) cups++; else stack.Add(order[q]);
            }
        }

        public override void Draw(MgGfx g) { }
    }
}
