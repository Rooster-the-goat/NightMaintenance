using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // Wash the dishes, hands-on, at the kitchen sink (night Bus job, after the tub is carried in).
    // Each plate: drag it into the soapy water -> scrub the food off (hold the mouse and rub) ->
    // drag it under the tap and hold it there to rinse -> drag it into the drying rack.
    // Mistakes (noise at night): letting go of a plate in mid-air (SMASH), racking a plate that isn't rinsed.
    // Layout reads left to right for the guard: dirty stack, soapy basin, rinse basin + tap, drying rack.
    // (Panel frame: +x is the guard's LEFT.)
    public class MgWash : Minigame3D
    {
        class Plate { public int state; public float grime = 1f; public Transform tf, food, suds; public GameObject body; }
        readonly List<Plate> plates = new List<Plate>();
        int drag = -1; float rinseT; Vector3? last; Transform sponge, stream;
        static readonly Vector3 STACK = new Vector3(0.5f, 0, -0.02f), WASH = new Vector3(0.17f, 0, -0.02f), RINSE = new Vector3(-0.17f, 0, -0.02f), RACK = new Vector3(-0.5f, 0, -0.02f);
        const float BASIN = 0.13f, DIA = 0.2f, RINSE_TIME = 1.1f;
        const int ID_PLATE = 100;
        enum Zone { None, Stack, Wash, Rinse, Rack }

        public override string Title => "WASH THE DISHES";
        public override float Progress { get { if (plates.Count == 0) return 0; int s = 0; foreach (var p in plates) s += p.state; return s / (4f * plates.Count); } }
        public override Vector3 FocusLocal => new Vector3(0f, 0.05f, -0.02f);
        protected override Vector3 ViewDirLocal => new Vector3(0, 1.3f, 1f);
        public override float ViewDist => 1.25f;
        public override Vector3 AimPoint(Ray ray) => World(TablePoint(ray, 0.06f));
        public override string MeterLabel => Plate1() >= 0 ? "FOOD LEFT" : null;
        public override float MeterValue { get { int k = Plate1(); return k >= 0 ? plates[k].grime : 0; } }

        int Plate1() { for (int k = 0; k < plates.Count; k++) if (plates[k].state == 1) return k; return -1; }   // the one in the soapy water
        int InRinse() { for (int k = 0; k < plates.Count; k++) if (plates[k].state == 3 || (plates[k].state == 2 && rinsing == k)) return k; return -1; }
        int rinsing = -1;   // a scrubbed plate sitting under the tap

        protected override void Setup()
        {
            int n = Mathf.Clamp(3 + Mathf.RoundToInt(difficulty * 2), 3, 5);
            for (int i = 0; i < n; i++) plates.Add(new Plate());
            status = "Drag a plate into the soapy water.";
        }

        protected override void BuildParts()
        {
            var steel = new Color(.55f, .58f, .62f); var rim = new Color(.4f, .43f, .47f);
            // two basins sunk into a steel counter: soapy water and clean rinse water
            foreach (var (c, water) in new[] { (WASH, new Color(.78f, .86f, .92f)), (RINSE, new Color(.45f, .65f, .85f)) })
            {
                Prim(PrimitiveType.Cube, T, c + new Vector3(0, 0.003f, 0), new Vector3(0.3f, 0.006f, 0.3f), rim);
                foreach (var (x, z, w, d) in new[] { (0f, 0.145f, 0.3f, 0.01f), (0f, -0.145f, 0.3f, 0.01f), (0.145f, 0f, 0.01f, 0.3f), (-0.145f, 0f, 0.01f, 0.3f) })
                    Prim(PrimitiveType.Cube, T, c + new Vector3(x, 0.05f, z), new Vector3(w, 0.1f, d), steel);
                Prim(PrimitiveType.Cube, T, c + new Vector3(0, 0.045f, 0), new Vector3(0.28f, 0.004f, 0.28f), water);
            }
            for (int b = 0; b < 7; b++)   // foam on the soapy side
                Prim(PrimitiveType.Sphere, T, WASH + new Vector3(R(-0.11f, 0.11f), 0.05f, R(-0.11f, 0.11f)), Vector3.one * R(0.025f, 0.045f), new Color(.97f, .98f, 1f));
            Label(T, WASH + new Vector3(0, 0.14f, -0.15f), "SOAP", 0.025f, Color.white);
            Label(T, RINSE + new Vector3(0, 0.14f, -0.15f), "RINSE", 0.025f, Color.white);
            // the tap over the rinse basin, and its stream
            Prim(PrimitiveType.Cylinder, T, RINSE + new Vector3(0, 0.12f, -0.15f), new Vector3(0.025f, 0.12f, 0.025f), steel);
            Prim(PrimitiveType.Cube, T, RINSE + new Vector3(0, 0.235f, -0.09f), new Vector3(0.025f, 0.025f, 0.13f), steel);
            stream = Prim(PrimitiveType.Cylinder, T, RINSE + new Vector3(0, 0.14f, -0.03f), new Vector3(0.012f, 0.09f, 0.012f), new Color(.6f, .8f, 1f), true).transform;
            // the drying rack
            Prim(PrimitiveType.Cube, T, RACK + new Vector3(0, 0.01f, 0), new Vector3(0.2f, 0.02f, 0.24f), rim);
            for (int g = 0; g < 7; g++)
            {
                Prim(PrimitiveType.Cube, T, RACK + new Vector3(-0.09f + g * 0.03f, 0.05f, -0.1f), new Vector3(0.004f, 0.08f, 0.004f), new Color(.8f, .82f, .85f));
                Prim(PrimitiveType.Cube, T, RACK + new Vector3(-0.09f + g * 0.03f, 0.05f, 0.1f), new Vector3(0.004f, 0.08f, 0.004f), new Color(.8f, .82f, .85f));
            }
            Label(T, RACK + new Vector3(0, 0.17f, -0.12f), "RACK", 0.025f, Color.white);
            Label(T, STACK + new Vector3(0, 0.17f, -0.12f), "DIRTY", 0.025f, new Color(1f, .7f, .5f));
            // the sponge, sat on the counter between the basins
            sponge = Prim(PrimitiveType.Cube, T, new Vector3(0, 0.02f, 0.12f), new Vector3(0.08f, 0.035f, 0.05f), new Color(1f, .85f, .2f)).transform;
            Prim(PrimitiveType.Cube, sponge, new Vector3(0, 0.6f, 0), new Vector3(1f, 0.3f, 1f), new Color(.2f, .6f, .3f));

            for (int k = 0; k < plates.Count; k++)
            {
                var p = plates[k];
                var g = Prim(PrimitiveType.Cylinder, T, Home(k), new Vector3(DIA, 0.008f, DIA), new Color(.95f, .95f, .93f));
                Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0, 1.05f, 0), new Vector3(0.62f, 0.05f, 0.62f), new Color(.86f, .86f, .84f));
                p.food = Prim(PrimitiveType.Cylinder, g.transform, new Vector3(R(-0.12f, 0.12f), 1.6f, R(-0.12f, 0.12f)), new Vector3(0.42f, 0.6f, 0.32f), new Color(.6f, .3f, .1f)).transform;
                Prim(PrimitiveType.Sphere, p.food, new Vector3(0.3f, 0.5f, 0.2f), new Vector3(0.5f, 1.2f, 0.5f), new Color(.75f, .15f, .08f));
                p.suds = new GameObject("Suds").transform; p.suds.SetParent(g.transform, false);
                for (int b = 0; b < 4; b++) Prim(PrimitiveType.Sphere, p.suds, new Vector3(R(-0.3f, 0.3f), 2f, R(-0.3f, 0.3f)), new Vector3(0.18f, 3f, 0.18f), new Color(.97f, .98f, 1f));
                p.body = g; p.tf = g.transform;
                AddPart(p.tf, ID_PLATE + k, 1.15f);
            }
        }

        // where a plate rests for its state
        Vector3 Home(int k)
        {
            var p = plates[k];
            switch (p.state)
            {
                case 0: { int below = 0; for (int q = 0; q < k; q++) if (plates[q].state == 0) below++; return STACK + new Vector3(0, 0.01f + below * 0.018f, 0); }
                case 1: return WASH + new Vector3(0, 0.05f, 0);
                case 2: return rinsing == k ? RINSE + new Vector3(0, 0.05f, 0) : WASH + new Vector3(0, 0.05f, 0);
                case 3: return RINSE + new Vector3(0, 0.05f, 0);
                default: { int slot = 0; for (int q = 0; q < k; q++) if (plates[q].state == 4) slot++; return RACK + new Vector3(0.075f - slot * 0.035f, DIA * 0.5f + 0.02f, 0); }
            }
        }

        Zone ZoneAt(Vector3 lp)
        {
            bool In(Vector3 c, float r) => Mathf.Abs(lp.x - c.x) < r && Mathf.Abs(lp.z - c.z) < r;
            if (In(WASH, 0.16f)) return Zone.Wash;
            if (In(RINSE, 0.16f)) return Zone.Rinse;
            if (In(RACK, 0.14f)) return Zone.Rack;
            if (In(STACK, 0.14f)) return Zone.Stack;
            return Zone.None;
        }

        // the dirty plate on top of the stack
        int TopOfStack() { int top = -1; for (int k = 0; k < plates.Count; k++) if (plates[k].state == 0) top = k; return top; }

        protected override void Step(float dt, MgInput i)
        {
            // pick a plate up: from the stack (the top one), a scrubbed one from the soap, a rinsed one from the tap
            if (i.pressed && drag < 0 && i.hit >= ID_PLATE && i.hit < ID_PLATE + plates.Count)
            {
                int k = i.hit - ID_PLATE; var p = plates[k];
                if (p.state == 0) k = TopOfStack();
                if (k >= 0 && plates[k].state != 4 && plates[k].state != 1) { drag = k; if (rinsing == k) rinsing = -1; rinseT = 0; }
            }

            // scrubbing the plate in the soapy water
            int s1 = Plate1();
            var tp = TablePoint(i.ray, 0.05f);
            if (drag < 0 && s1 >= 0 && i.down && Mathf.Abs(tp.x - WASH.x) < BASIN && Mathf.Abs(tp.z - WASH.z) < BASIN)
            {
                var here = tp; float d = last.HasValue ? (here - last.Value).magnitude : 0f; last = here;
                var p = plates[s1];
                p.grime = Mathf.Max(0, p.grime - d * (1.6f - difficulty * 0.5f));
                if (p.grime <= 0.02f) { p.grime = 0; p.state = 2; Sfx(ClickSfx, .7f); status = "Clean! Drag it under the tap to rinse."; }
                else status = "Scrub the food off - hold and rub.";
            }
            else last = null;

            // rinsing under the tap
            if (rinsing >= 0 && plates[rinsing].state == 2)
            {
                rinseT += dt;
                if (rinseT >= RINSE_TIME) { plates[rinsing].state = 3; rinsing = -1; rinseT = 0; Sfx(ClickSfx, .7f); status = "Rinsed! Into the drying rack."; }
            }

            if (drag < 0) { CheckDone(); return; }
            var dp = plates[drag];
            var lp = TablePoint(i.ray, 0.14f);
            dp.tf.localPosition = lp; dp.tf.localRotation = Quaternion.identity;
            if (!(i.released || !i.down)) return;

            int kk = drag; drag = -1;
            var z = ZoneAt(lp);
            switch (z)
            {
                case Zone.None:
                    Sfx(ZapSfx); Mistake(night ? "SMASH! You dropped a plate - that was loud." : "SMASH! You dropped a plate.");
                    break;
                case Zone.Stack:
                    if (dp.state != 0) status = "That one's already washed.";
                    break;
                case Zone.Wash:
                    if (dp.state == 0)
                    {
                        if (Plate1() >= 0 || AnyAt(2, false)) status = "One plate in the soap at a time.";
                        else { dp.state = 1; dp.grime = 1f; Sfx(ClickSfx, .5f); status = "Scrub the food off - hold and rub."; }
                    }
                    else if (dp.state == 3) status = "It's already clean - rack it.";
                    break;
                case Zone.Rinse:
                    if (dp.state == 0) status = "Wash it in the soapy water first.";
                    else if (dp.state == 2)
                    {
                        if (InRinse() >= 0 && InRinse() != kk) status = "The rinse basin's full.";
                        else { rinsing = kk; rinseT = 0; Sfx(ClickSfx, .4f); status = "Rinsing..."; }
                    }
                    break;
                case Zone.Rack:
                    if (dp.state == 3) { dp.state = 4; Sfx(ClickSfx, .6f); status = "Racked."; }
                    else
                    {
                        Sfx(ZapSfx); Mistake(dp.state == 2 ? "Still soapy! Rinse it before it goes in the rack." : "DIRTY PLATE in the rack! Wash it first.");
                    }
                    break;
            }
            CheckDone();
        }

        bool AnyAt(int state, bool inRinse) { for (int k = 0; k < plates.Count; k++) if (plates[k].state == state && (rinsing == k) == inRinse) return true; return false; }

        void CheckDone()
        {
            if (!done && Progress >= 1f) { status = "All washed and drying"; Sfx(DoneSfx); Finish(score); }
        }

        protected override void HeldPose(Vector3 at, bool pressing)
        {
            if (sponge == null) return;
            var lp = T.InverseTransformPoint(at);
            bool scrubbing = Plate1() >= 0 && drag < 0 && Mathf.Abs(lp.x - WASH.x) < BASIN && Mathf.Abs(lp.z - WASH.z) < BASIN;
            if (scrubbing) { sponge.localPosition = new Vector3(lp.x, pressing ? 0.075f : 0.1f, lp.z); sponge.localRotation = Quaternion.Euler(0, Mathf.Sin(t * 12f) * (pressing ? 15f : 0), 0); }
            else { sponge.localPosition = new Vector3(0, 0.02f, 0.12f); sponge.localRotation = Quaternion.identity; }
            if (scrubbing) gripR = sponge.position + T.up * 0.03f;   // the guard's hand is on the sponge
        }

        public override void Animate(float dt)
        {
            if (!localNow && sponge != null) { sponge.localPosition = new Vector3(0, 0.02f, 0.12f); sponge.localRotation = Quaternion.identity; }
            if (stream != null) stream.localScale = new Vector3(0.012f + (rinsing >= 0 ? 0.006f : 0) + Mathf.Sin(t * 30f) * 0.001f, 0.09f, 0.012f + (rinsing >= 0 ? 0.006f : 0));
            for (int k = 0; k < plates.Count; k++)
            {
                var p = plates[k];
                float g = p.state == 0 ? 1f : p.state == 1 ? p.grime : 0f;
                p.food.gameObject.SetActive(g > 0.02f);
                p.food.localScale = new Vector3(0.42f, 0.6f, 0.32f) * Mathf.Lerp(0.35f, 1f, g);
                p.suds.gameObject.SetActive(p.state == 1 || (p.state == 2 && rinsing != k) || (p.state == 2 && rinseT < RINSE_TIME * 0.6f));
                if (k == drag) continue;
                var to = Home(k);
                var rot = p.state == 4 ? Quaternion.Euler(0, 0, 90) : p.state == 2 && rinsing == k ? Quaternion.Euler(Mathf.Sin(t * 8f) * 12f, 0, 0) : Quaternion.identity;
                p.tf.localPosition = Vector3.Lerp(p.tf.localPosition, to, Mathf.Min(1, dt * 12));
                p.tf.localRotation = Quaternion.Slerp(p.tf.localRotation, rot, Mathf.Min(1, dt * 12));
            }
        }

        // another guard's view (or picking up a half-washed sink): fill plates in order
        protected override void ApplyProgress(float p)
        {
            int total = Mathf.Clamp(Mathf.RoundToInt(p * 4 * plates.Count), 0, 4 * plates.Count);
            drag = -1; rinsing = -1; rinseT = 0; last = null;
            foreach (var pl in plates)
            {
                pl.state = Mathf.Min(4, total); total -= pl.state;
                pl.grime = pl.state >= 2 ? 0 : 1;
            }
        }

        public override void Draw(MgGfx g) { }
    }
}
