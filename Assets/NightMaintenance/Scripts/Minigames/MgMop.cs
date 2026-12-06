using UnityEngine;

namespace NightMaintenance
{
    // Mop cleanup and scrub the grime, hands-on.
    //  Mop: a spill on the floor where you stand. Hold the mouse and push the mop over the mess.
    //  Scrub: grime on a wall (or the stage floor). Hold the mouse and scrub with the sponge.
    //  Going too fast is loud (squeak, splash): that's the mistake. Watch the NOISE bar.
    public class MgMop : Minigame3D
    {
        readonly bool scrub;
        struct Stain { public float u, v, ru, rv, dirt; public GameObject a, b; }
        Stain[] st; Vector3? last; float loudT, coolT, speed;
        GameObject held; Transform heldTf;

        public MgMop(bool scrub) { this.scrub = scrub; }
        public override string Title => scrub ? "SCRUB THE GRIME" : "MOP CLEANUP";
        public override float Progress { get { if (st == null) return 0; float d = 0; foreach (var s in st) d += 1 - s.dirt; return d / st.Length; } }

        bool Flat => !scrub || onFloor;                    // the mess lies on the floor (else: on a wall)
        float HalfU => scrub ? 0.38f : 0.7f;
        float HalfV => scrub ? 0.28f : 0.5f;
        float Width => HalfU * 2;
        float Limit => (night ? 1.5f : 2.6f) * Width;       // how fast (m/s) before it gets loud: the web version's limits, scaled
        float Reach => scrub ? 0.07f : 0.16f;               // how big the mop head / sponge is

        protected override bool AtFloor => !scrub;
        protected override float AnchorOut => Flat ? 0.02f : 0.08f;   // wall grime: sit well clear of the wall's surface, or the wall hides it

        protected override Vector3 ViewDirLocal => Flat ? new Vector3(0, 1.3f, 0.9f) : Vector3.forward;
        public override float ViewDist => scrub ? (Flat ? 1.15f : 0.85f) : 1.9f;
        protected override bool ShowHand => false;
        public override string MeterLabel => "NOISE";
        public override float MeterValue => speed / Limit;

        // a point on the surface, from (u, v) in metres (u = right, v = up the wall / away on the floor)
        Vector3 Surf(float u, float v, float lift = 0.004f) => Flat ? new Vector3(u, lift, -v) : new Vector3(u, v, lift);

        protected override void Setup()
        {
            int n = scrub ? RI(8, 10) : RI(6, 8);
            st = new Stain[n];
            for (int i = 0; i < n; i++)
            {
                float ru = scrub ? R(0.025f, 0.045f) : R(0.06f, 0.12f), rv = scrub ? R(0.02f, 0.035f) : R(0.04f, 0.07f);
                st[i] = new Stain { u = R(-HalfU * 0.8f, HalfU * 0.8f), v = R(-HalfV * 0.75f, HalfV * 0.75f), ru = ru, rv = rv, dirt = 1 };
            }
            status = night ? "Hold and " + (scrub ? "scrub" : "mop") + " the mess away. Not too fast: it's loud." : "Hold and " + (scrub ? "scrub" : "mop") + " the mess away";
        }

        protected override void BuildParts()
        {
            var col = scrub ? new Color(.2f, .14f, .06f) : new Color(.45f, .6f, .1f);
            var col2 = scrub ? new Color(.14f, .1f, .04f) : new Color(.38f, .5f, .08f);
            var rot = Flat ? Quaternion.identity : FACE;
            for (int i = 0; i < st.Length; i++)
            {
                st[i].a = Prim(PrimitiveType.Cylinder, T, Surf(st[i].u, st[i].v), new Vector3(st[i].ru * 2, 0.001f, st[i].rv * 2), col, false, rot);
                st[i].b = Prim(PrimitiveType.Cylinder, T, Surf(st[i].u + st[i].ru * .5f, st[i].v + st[i].rv * .3f, 0.005f), new Vector3(st[i].ru, 0.001f, st[i].rv), col2, false, rot);
            }
            // what you hold: your mop model, or a stand-in mop / sponge
            var model = !scrub && G.TaskCast != null ? G.TaskCast.mopModel : null;
            if (model != null) held = Object.Instantiate(model, T);
            else
            {
                held = new GameObject(scrub ? "Sponge" : "Mop"); held.transform.SetParent(T, false);
                if (scrub) Prim(PrimitiveType.Cube, held.transform, new Vector3(0, 0, 0.02f), new Vector3(0.1f, 0.06f, 0.04f), new Color(1f, .85f, .2f));
                else
                {
                    Prim(PrimitiveType.Cube, held.transform, new Vector3(0, 0.02f, 0), new Vector3(0.32f, 0.04f, 0.1f), new Color(.85f, .85f, .8f));
                    Prim(PrimitiveType.Cylinder, held.transform, new Vector3(0, 0.6f, 0.25f), new Vector3(0.025f, 0.62f, 0.025f), new Color(.42f, .33f, .2f), false, Quaternion.Euler(22, 0, 0));
                }
            }
            heldTf = held.transform; held.SetActive(false);
        }

        public override Vector3 AimPoint(Ray ray) => Flat ? World(TablePoint(ray, 0)) : World(PanelPoint(ray, 0));

        // the point under the mouse, on the surface, as (u, v)
        Vector2 UV(Ray ray)
        {
            if (Flat) { var p = TablePoint(ray, 0); return new Vector2(p.x, -p.z); }
            var q = PanelPoint(ray, 0); return new Vector2(q.x, q.y);
        }

        protected override void Step(float dt, MgInput i)
        {
            coolT = Mathf.Max(0, coolT - dt);
            var uv = UV(i.ray);
            uv.x = Mathf.Clamp(uv.x, -HalfU - 0.1f, HalfU + 0.1f); uv.y = Mathf.Clamp(uv.y, -HalfV - 0.1f, HalfV + 0.1f);
            var here = Surf(uv.x, uv.y, 0);
            if (i.down)
            {
                var lp = last ?? here; float d = (here - lp).magnitude;
                speed = Mathf.Lerp(speed, d / Mathf.Max(dt, 1e-3f), Mathf.Min(1, dt * 8));
                float rate = (scrub ? 2.2f : 3.5f) / Width;
                for (int k = 0; k < st.Length; k++)
                {
                    float du = (uv.x - st[k].u) / (st[k].ru + Reach), dv = (uv.y - st[k].v) / (st[k].rv + Reach);
                    if (du * du + dv * dv < 1) st[k].dirt = Mathf.Max(0, st[k].dirt - d * rate);
                }
                loudT = speed > Limit ? loudT + dt : Mathf.Max(0, loudT - dt * 2);
                if (loudT > .35f && coolT <= 0) { Sfx(ZapSfx, .5f); Mistake(scrub ? "SQUEAK! Too loud." : "SPLASH! Too loud."); coolT = 1.5f; loudT = 0; }
                last = here;
            }
            else { last = null; speed = Mathf.Lerp(speed, 0, Mathf.Min(1, dt * 8)); }
            bool clean = true; foreach (var s in st) if (s.dirt >= .06f) clean = false;
            if (clean) { status = "SPARKLING"; Sfx(DoneSfx); Finish(score); }
        }

        protected override void HeldPose(Vector3 at, bool pressing)
        {
            if (heldTf == null) return;
            var lp = T.InverseTransformPoint(at);
            heldTf.localPosition = Flat ? new Vector3(lp.x, pressing ? 0 : 0.03f, lp.z) : new Vector3(lp.x, lp.y, pressing ? 0.005f : 0.03f);
            heldTf.localRotation = Flat ? Quaternion.Euler(0, Mathf.Sin(t * 9f) * (pressing ? 12f : 0), 0) : Quaternion.Euler(0, 0, Mathf.Sin(t * 14f) * (pressing ? 15f : 0));
            // the guard's hands: both on the mop handle (top and middle), or one on the sponge
            if (scrub) gripR = heldTf.TransformPoint(0, 0, 0.04f);
            else { gripR = heldTf.TransformPoint(0, 1.1f, 0.45f); gripL = heldTf.TransformPoint(0, 0.8f, 0.33f); gripTwo = true; }
        }

        public override void Animate(float dt)
        {
            if (held != null) held.SetActive(localNow);
            for (int k = 0; k < st.Length; k++)
            {
                float s = 0.25f + 0.75f * st[k].dirt;
                bool on = st[k].dirt >= .06f;
                st[k].a.SetActive(on); st[k].b.SetActive(on && st[k].dirt > .4f);
                st[k].a.transform.localScale = new Vector3(st[k].ru * 2 * s, 0.001f, st[k].rv * 2 * s);
            }
        }

        protected override void ApplyProgress(float p)
        {
            float left = p * st.Length;   // clean the first ones fully, then part of the next
            for (int k = 0; k < st.Length; k++) { float c = Mathf.Clamp01(left - k); st[k].dirt = 1 - c; }
            last = null;
        }

        public override void Draw(MgGfx g) { }
    }
}
