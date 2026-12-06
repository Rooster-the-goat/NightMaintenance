using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // A hands-on task built from real 3D parts at the station (an electrical panel, an arcade cabinet...).
    //  - The parts exist on every computer, as the job's visual. Whoever plays it drives them with the mouse;
    //    everyone else sees them follow the station's progress (ApplyProgress), so a half-done panel looks half done.
    //  - It uses the same plumbing as the 2D minigames: progress, mistakes (noise at night), the station lock, quick exit.
    //  - The panel's frame (T) faces the guard: local +Z points at them, +Y is up, sizes are in metres.
    public abstract class Minigame3D : Minigame
    {
        public GameObject root;
        protected NMGame G;
        protected Transform T;
        public Transform hand, tool;
        Light work;
        int quant = -1;
        float lean;

        class Part { public Transform t; public int id; public Vector3 half; }
        readonly List<Part> parts = new List<Part>();

        // where the camera looks while you work, in the panel's frame, and how far back it sits
        public virtual Vector3 FocusLocal => Vector3.zero;
        public virtual float ViewDist => 0.8f;
        protected virtual float AnchorLift => 0f;          // raise the panel off the anchor (e.g. to sit on a bench)
        protected virtual float AnchorOut => 0.02f;        // and bring it this far out towards the guard
        protected virtual float AnchorSide => 0f;          // and shift it sideways (so two at one spot don't overlap)
        public virtual bool WantsTool => false;            // show the screwdriver instead of the hand
        protected virtual Vector3 ViewDirLocal => Vector3.forward;   // where the camera sits, from the focus (panel frame)
        protected virtual bool AtFloor => false;           // built on the floor where the guard stands (a spill, a bin, a trash bag)
        public virtual bool CanTurn => AtFloor;            // may turn to face whoever starts it
        public float pushOut;                              // set before Build: bring it further out (a panel on a wall, not a bench)
        public bool onFloor;                               // set before Build: the surface is flat (floor grime, not a wall)


        public Vector3 Focus => T.TransformPoint(FocusLocal);
        public Vector3 Normal => T.forward;

        public void Build(NMGame g, Transform parent, Vector3 anchor, Vector3 standPos)
        {
            G = g;
            root = new GameObject(Title);
            root.transform.SetParent(parent, false);
            if (AtFloor) anchor = standPos;
            var toP = standPos - anchor; toP.y = 0;
            if (toP.sqrMagnitude < 0.04f) { toP = g.LocalPlayerPos - anchor; toP.y = 0; }
            if (toP.sqrMagnitude < 1e-4f) toP = Vector3.back;
            var rot = Quaternion.LookRotation(toP.normalized, Vector3.up);
            root.transform.SetPositionAndRotation(anchor + Vector3.up * AnchorLift + rot * Vector3.forward * (AnchorOut + pushOut) + rot * Vector3.right * AnchorSide, rot);
            T = root.transform;

            var wl = new GameObject("Work light");
            wl.transform.SetParent(T, false); wl.transform.localPosition = FocusLocal + new Vector3(0.15f, 0.35f, 0.7f);
            work = wl.AddComponent<Light>(); work.type = LightType.Point; work.range = 2.2f; work.intensity = 1.3f; work.color = new Color(1f, 0.95f, 0.85f); work.enabled = false;

            BuildParts();
            MakeHand();
        }

        protected abstract void BuildParts();
        // put the parts in the state for this much progress (someone else is playing it, or you just joined)
        protected abstract void ApplyProgress(float p);
        public virtual void Animate(float dt) { }

        // called every frame on computers that aren't playing it
        public void FollowProgress(float p)
        {
            int q = Mathf.RoundToInt(Mathf.Clamp01(p) * 255);
            if (q == quant) return;
            quant = q; ApplyProgress(Mathf.Clamp01(p));
        }
        // called every frame while you play it, so your own progress isn't snapped back when you quick-exit
        public void MarkLocal() { quant = Mathf.RoundToInt(Mathf.Clamp01(Progress) * 255); }

        protected bool localNow;   // this computer's guard is playing it right now
        public virtual string MeterLabel => null;   // an extra bar on the HUD (e.g. NOISE), 0..1
        public virtual float MeterValue => 0;

        public void SetLocal(bool on, float wheel)
        {
            localNow = on;
            if (work != null) work.enabled = on;
            if (!on) { if (hand != null) hand.gameObject.SetActive(false); if (tool != null) tool.gameObject.SetActive(false); lean = 0; return; }
            lean = Mathf.Clamp(lean + wheel * 0.06f, -0.25f, 0.4f);
        }
        public Vector3 EyePos => Focus + T.TransformDirection(ViewDirLocal.normalized) * (ViewDist - lean);

        // floor tasks turn to face the guard who starts them (so the camera comes in from where they stand)
        public void FaceTowards(Vector3 p)
        {
            var d = p - T.position; d.y = 0;
            if (d.sqrMagnitude > 0.01f) T.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
        }

        // ---------------- the hand (or your Inspector model) ----------------
        void MakeHand()
        {
            var cast = G.TaskCast;
            hand = MakeHeld(cast != null ? cast.handModel : null, true);
            tool = MakeHeld(cast != null ? cast.screwdriverModel : null, false);
        }

        Transform MakeHeld(GameObject model, bool isHand)
        {
            Transform h;
            if (model != null) h = Object.Instantiate(model, root.transform).transform;
            else
            {
                h = new GameObject(isHand ? "Hand (stand-in)" : "Screwdriver (stand-in)").transform;
                h.SetParent(root.transform, false);
                if (isHand)
                {
                    var glove = new Color(0.2f, 0.35f, 0.6f);
                    Prim(PrimitiveType.Cube, h, new Vector3(0, 0, 0.05f), new Vector3(0.075f, 0.03f, 0.09f), glove);                  // palm
                    for (int f = 0; f < 4; f++) Prim(PrimitiveType.Cube, h, new Vector3(-0.027f + f * 0.018f, 0, -0.015f), new Vector3(0.014f, 0.016f, 0.055f), glove);
                    Prim(PrimitiveType.Cube, h, new Vector3(0.045f, 0, 0.04f), new Vector3(0.016f, 0.016f, 0.05f), glove, false, Quaternion.Euler(0, -35, 0));   // thumb
                    Prim(PrimitiveType.Cylinder, h, new Vector3(0, 0, 0.16f), new Vector3(0.07f, 0.07f, 0.07f), new Color(0.15f, 0.15f, 0.18f), false, Quaternion.Euler(90, 0, 0));   // sleeve
                }
                else
                {
                    Prim(PrimitiveType.Cylinder, h, new Vector3(0, 0, 0.11f), new Vector3(0.03f, 0.05f, 0.03f), new Color(0.95f, 0.75f, 0.1f), false, Quaternion.Euler(90, 0, 0));
                    Prim(PrimitiveType.Cylinder, h, new Vector3(0, 0, 0.03f), new Vector3(0.007f, 0.04f, 0.007f), new Color(0.7f, 0.72f, 0.75f), false, Quaternion.Euler(90, 0, 0));
                }
            }
            h.gameObject.SetActive(false);
            return h;
        }

        // the hand (or the tool) hovers just in front of the point you're aiming at, reaching in from the camera
        // where the guard's own hands go (world), so their body's arms line up with the task (NMGuard.cs IK)
        public Vector3 gripR, gripL, gripAim; public bool gripTwo, gripTool;

        public void PoseHand(Vector3 at, bool pressing, bool useTool, Vector3 eye)
        {
            var reach = (at - eye).normalized;
            var pos = at - reach * (pressing ? 0.015f : 0.05f);
            gripAim = at; gripTwo = false; gripTool = useTool;
            gripR = useTool ? pos - reach * 0.13f : pos - reach * 0.06f;   // the palm on the screwdriver's handle, or behind the fingers
            var upHint = Mathf.Abs(Vector3.Dot(reach, T.up)) > 0.9f ? T.forward : T.up;
            var look = Quaternion.LookRotation(-reach, upHint);
            if (hand != null)
            {
                hand.gameObject.SetActive(!useTool && ShowHand && !G.MyArmsShown);   // your floating hands do it (NMFirstPerson.cs)
                hand.SetPositionAndRotation(pos - upHint * 0.01f, look);
            }
            if (tool != null)
            {
                tool.gameObject.SetActive(useTool);
                tool.SetPositionAndRotation(pos, look * Quaternion.Euler(0, 0, pressing ? t * 720f : 0));
            }
            HeldPose(at, pressing);
        }

        protected virtual bool ShowHand => true;
        protected virtual void HeldPose(Vector3 at, bool pressing) { }   // a task's own held thing (the mop, the sponge)

        // ---------------- building blocks ----------------
        protected GameObject Prim(PrimitiveType type, Transform parent, Vector3 lp, Vector3 size, Color c, bool glow = false, Quaternion? rot = null)
        {
            var g = GameObject.CreatePrimitive(type);
            var col = g.GetComponent<Collider>(); if (col != null) Object.Destroy(col);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = lp; g.transform.localRotation = rot ?? Quaternion.identity; g.transform.localScale = size;
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = G.TaskMat(c, glow);
            if (glow) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g;
        }
        protected void Paint(GameObject g, Color c, bool glow = false) { if (g != null) g.GetComponent<Renderer>().sharedMaterial = G.TaskMat(c, glow); }
        // a coin, a screw head, a button: a flat cylinder facing the guard
        protected static readonly Quaternion FACE = Quaternion.Euler(90, 0, 0);

        protected TextMesh Label(Transform parent, Vector3 lp, string text, float size, Color c)
        {
            var g = new GameObject("Label");
            g.transform.SetParent(parent, false); g.transform.localPosition = lp;
            g.transform.localRotation = Quaternion.Euler(0, 180, 0);   // TextMesh reads along +X facing -Z: turn it to face the guard
            var tm = g.AddComponent<TextMesh>();
            tm.font = G.TaskFont; tm.GetComponent<MeshRenderer>().sharedMaterial = tm.font != null ? tm.font.material : null;
            tm.text = text; tm.color = c; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
            tm.fontSize = 64; tm.characterSize = size / 64f * 10f; tm.richText = true;
            return tm;
        }

        // clickable parts: tested against their own box (no physics colliders, so nothing blocks the guards or the animatronics)
        protected void AddPart(Transform t, int id, float pad = 1.2f) => parts.Add(new Part { t = t, id = id, half = Vector3.one * 0.5f * pad });

        public bool Pick(Ray ray, out int id, out Vector3 pos)
        {
            id = -1; pos = default; float best = float.MaxValue;
            foreach (var p in parts)
            {
                if (p.t == null || !p.t.gameObject.activeInHierarchy) continue;
                var o = p.t.InverseTransformPoint(ray.origin); var d = p.t.InverseTransformVector(ray.direction);
                float tmin = -1e9f, tmax = 1e9f; bool ok = true;
                for (int a = 0; a < 3; a++)
                {
                    float oa = o[a], da = d[a], h = p.half[a];
                    if (Mathf.Abs(da) < 1e-7f) { if (oa < -h || oa > h) { ok = false; break; } continue; }
                    float t1 = (-h - oa) / da, t2 = (h - oa) / da;
                    if (t1 > t2) { var s = t1; t1 = t2; t2 = s; }
                    tmin = Mathf.Max(tmin, t1); tmax = Mathf.Min(tmax, t2);
                    if (tmin > tmax) { ok = false; break; }
                }
                if (!ok || tmax < 0) continue;
                var wp = ray.origin + ray.direction * Mathf.Max(tmin, 0);
                float dist = (wp - ray.origin).sqrMagnitude;
                if (dist < best) { best = dist; id = p.id; pos = wp; }
            }
            return id >= 0;
        }

        // where the mouse ray meets the panel's face (z = depth in the panel's frame), in the panel's frame
        public Vector3 PanelPoint(Ray ray, float depth = 0f)
        {
            var pl = new Plane(T.forward, T.TransformPoint(new Vector3(0, 0, depth)));
            if (!pl.Raycast(ray, out float e)) e = 1f;
            var lp = T.InverseTransformPoint(ray.GetPoint(e)); lp.z = depth;
            return lp;
        }
        public Vector3 World(Vector3 local) => T.TransformPoint(local);
        // where the hand goes when the mouse isn't over a part
        public virtual Vector3 AimPoint(Ray ray) => World(PanelPoint(ray, 0.02f));

        // where the mouse ray meets a flat surface (a counter, the floor) at this height, in the panel's frame
        public Vector3 TablePoint(Ray ray, float height = 0f)
        {
            var pl = new Plane(T.up, T.TransformPoint(new Vector3(0, height, 0)));
            if (!pl.Raycast(ray, out float e)) e = 1f;
            var lp = T.InverseTransformPoint(ray.GetPoint(e)); lp.y = height;
            return lp;
        }

        protected void Sfx(AudioClip c, float vol = 1f) { if (c != null && T != null) AudioSource.PlayClipAtPoint(c, T.position, vol); }
        protected AudioClip ClickSfx => G.TaskCast != null ? G.TaskCast.taskClick : null;
        protected AudioClip ZapSfx => G.TaskCast != null ? G.TaskCast.taskZap : null;
        protected AudioClip DoneSfx => G.TaskCast != null ? G.TaskCast.taskDone : null;
    }
}
