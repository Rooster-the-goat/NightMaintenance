using UnityEngine;

namespace NightMaintenance
{
    // Your own view: floating hands (like a lot of first-person games) instead of your guard's arms.
    //  - Your guard body is still there for everyone else, the CCTV and the office TV (NMShop.cs PoseSelf) - just not in your own eyes.
    //  - The hands show when they're doing something: carrying a job item, holding the flashlight, or on a hands-on task
    //    (where they sit exactly on the task's grip points: the mop handle, the sponge, the screwdriver, what you point at).
    //  - Hand model: NMCast.handModel (a right hand; the left is mirrored), or simple stand-in gloves.
    public partial class NMGame
    {
        public const int FP_LAYER = 30;   // only your own camera draws the floating hands
        Transform fpRoot, fpR, fpL, fpTorch;
        float fpMaskT, fpBob, fpSpeed; Vector3 fpLastPos;

        public bool FloatingHands => fpRoot != null;

        Transform FpHand(bool left)
        {
            Transform h;
            var model = cast != null ? cast.handModel : null;
            if (model != null) h = Instantiate(model, fpRoot).transform;
            else
            {
                h = new GameObject(left ? "Left hand (stand-in)" : "Right hand (stand-in)").transform;
                h.SetParent(fpRoot, false);
                var glove = new Color(0.16f, 0.16f, 0.18f);
                FpPrim(PrimitiveType.Cube, h, new Vector3(0, 0, 0.05f), new Vector3(0.075f, 0.03f, 0.09f), glove);   // palm
                for (int f = 0; f < 4; f++) FpPrim(PrimitiveType.Cube, h, new Vector3(-0.027f + f * 0.018f, 0, -0.015f), new Vector3(0.014f, 0.016f, 0.055f), glove);
                FpPrim(PrimitiveType.Cube, h, new Vector3(0.045f, 0, 0.04f), new Vector3(0.016f, 0.016f, 0.05f), glove).localRotation = Quaternion.Euler(0, -35, 0);   // thumb
            }
            if (left) { var s = h.localScale; s.x = -s.x; h.localScale = s; }
            foreach (var t in h.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = FP_LAYER;
            foreach (var c in h.GetComponentsInChildren<Collider>(true)) Destroy(c);
            return h;
        }

        Transform FpPrim(PrimitiveType type, Transform parent, Vector3 lp, Vector3 size, Color c)
        {
            var g = GameObject.CreatePrimitive(type);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false); g.transform.localPosition = lp; g.transform.localScale = size;
            var r = g.GetComponent<Renderer>(); r.sharedMaterial = Mat(c, false); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            g.layer = FP_LAYER;
            return g.transform;
        }

        // a hand at 'at', fingers pointing along 'dir'
        static void FpPlace(Transform h, Vector3 at, Vector3 dir, Vector3 up)
        {
            h.gameObject.SetActive(true);
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
            h.SetPositionAndRotation(at, Quaternion.LookRotation(-dir.normalized, up));   // the stand-in's fingers point down -z
        }

        void FirstPersonHands(bool working, float dt)
        {
            if (camTf == null) return;
            if (fpRoot == null)
            {
                fpRoot = new GameObject("First-person hands").transform; fpRoot.SetParent(transform, false);
                fpR = FpHand(false); fpL = FpHand(true);
                fpTorch = new GameObject("Torch (stand-in)").transform; fpTorch.SetParent(fpRoot, false);
                // a heavy-duty torch: knurled grip, a rubber switch, a flared head and a glowing lens behind a chrome bezel
                var body = new Color(0.12f, 0.12f, 0.13f); var bezel = new Color(0.7f, 0.72f, 0.75f);
                FpPrim(PrimitiveType.Cylinder, fpTorch, Vector3.zero, new Vector3(0.035f, 0.08f, 0.035f), body).localRotation = Quaternion.Euler(90, 0, 0);
                for (int kn = 0; kn < 4; kn++) FpPrim(PrimitiveType.Cylinder, fpTorch, new Vector3(0, 0, -0.06f + kn * 0.022f), new Vector3(0.038f, 0.004f, 0.038f), new Color(0.2f, 0.2f, 0.22f)).localRotation = Quaternion.Euler(90, 0, 0);   // knurling
                FpPrim(PrimitiveType.Cylinder, fpTorch, new Vector3(0, 0, -0.082f), new Vector3(0.037f, 0.006f, 0.037f), bezel).localRotation = Quaternion.Euler(90, 0, 0);   // the tail cap
                FpPrim(PrimitiveType.Cube, fpTorch, new Vector3(0, 0.018f, 0.03f), new Vector3(0.012f, 0.008f, 0.02f), new Color(0.6f, 0.1f, 0.1f));   // the switch
                FpPrim(PrimitiveType.Cylinder, fpTorch, new Vector3(0, 0, 0.07f), new Vector3(0.045f, 0.012f, 0.045f), body).localRotation = Quaternion.Euler(90, 0, 0);   // the head flaring out
                FpPrim(PrimitiveType.Cylinder, fpTorch, new Vector3(0, 0, 0.083f), new Vector3(0.054f, 0.006f, 0.054f), bezel).localRotation = Quaternion.Euler(90, 0, 0);   // the bezel
                FpPrim(PrimitiveType.Cylinder, fpTorch, new Vector3(0, 0, 0.087f), new Vector3(0.046f, 0.004f, 0.046f), new Color(1f, 0.95f, 0.7f)).localRotation = Quaternion.Euler(90, 0, 0);
                FpPrim(PrimitiveType.Cube, fpTorch, new Vector3(0, -0.02f, -0.07f), new Vector3(0.004f, 0.03f, 0.03f), new Color(0.1f, 0.1f, 0.1f));   // a wrist-strap loop
            }
            if (cam != null) cam.cullingMask |= (1 << FP_LAYER) | (1 << VIEW_LAYER);
            if ((fpMaskT -= dt) <= 0)   // no other camera (CCTV, TV, previews) draws them
            {
                fpMaskT = 1f;
                foreach (var c in Camera.allCameras) if (c != cam) c.cullingMask &= ~((1 << FP_LAYER) | (1 << VIEW_LAYER));
            }
            fpR.gameObject.SetActive(false); fpL.gameObject.SetActive(false); fpTorch.gameObject.SetActive(false);
            var p = players[me];
            if (!working || p.ko > 0 || p.hidden || seatedBy == me) return;

            Vector3 F = camTf.forward, U = camTf.up, R = camTf.right, E = camTf.position;
            var m3 = mg as Minigame3D;
            if (p.grip != 0 && m3 != null)
            {
                // on a hands-on task: the hands sit on the task's own grip points
                // one hand reaches in from your eyes; two hands on a mop point down the handle
                FpPlace(fpR, m3.gripR, m3.gripTwo ? m3.gripAim - m3.gripR : m3.gripAim - E, U);
                if (m3.gripTwo) FpPlace(fpL, m3.gripL, m3.gripAim - m3.gripL, U);
                return;
            }
            // a little bob while you walk
            var mv = p.pos - fpLastPos; mv.y = 0; fpLastPos = p.pos;
            fpSpeed = Mathf.Lerp(fpSpeed, dt > 0 ? Mathf.Min(mv.magnitude / dt, 8f) : 0, Mathf.Min(1, dt * 8));
            float sp = p.run ? 1.4f : 1f;
            fpBob += dt * (p.run ? 11f : 7.5f) * Mathf.Clamp01(fpSpeed / 2f);
            var bob = U * (Mathf.Abs(Mathf.Sin(fpBob)) * 0.012f * sp) + R * (Mathf.Sin(fpBob) * 0.008f);
            int ji = CarriedBy(me);
            if (ji >= 0)
            {
                // the item floats where NMJobs puts it (in front, a little low and right): hold it either side
                var item = E + F * 0.55f - U * 0.32f + R * 0.18f + bob;
                FpPlace(fpR, item + R * 0.12f - U * 0.04f, F * 0.6f - R * 0.8f, U);
                FpPlace(fpL, item - R * 0.12f - U * 0.04f, F * 0.6f + R * 0.8f, U);
                return;
            }
            if (p.flashlight)
            {
                var at = E + F * 0.42f - U * 0.22f + R * 0.2f + bob;
                FpPlace(fpR, at, F, U);
                fpTorch.gameObject.SetActive(true);
                fpTorch.SetPositionAndRotation(at + F * 0.03f + U * 0.02f, Quaternion.LookRotation(F, U));
            }
        }
    }
}
