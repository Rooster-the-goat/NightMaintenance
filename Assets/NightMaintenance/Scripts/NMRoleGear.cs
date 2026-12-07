using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // ROLE GEAR: at night each role wears its own gear over the wardrobe outfit (NMRush.cs picks the roles).
    //  - From the guard model itself: SECURITY a navy cap and the hi-vis vest; MAINTENANCE the full tool belt and gloves;
    //    JANITOR a green cap and gloves; COOK short sleeves (no jacket).
    //  - Extra pieces (your models in Cast and Props › ROLE GEAR, or simple stand-ins): the COOK's chef hat and apron,
    //    MAINTENANCE's hard hat, the JANITOR's mop on their back.
    //  - By day, and on ALL JOBS, everyone wears just their wardrobe look.
    public partial class NMGame
    {
        class GearSet { public int role = -2; public Transform root, head, front, back; }
        readonly Dictionary<GuardRig, GearSet> gear = new Dictionary<GuardRig, GearSet>();
        readonly GuardLook[] roleSrc = new GuardLook[MAXP + 1];
        readonly GuardLook[] roleOut = new GuardLook[MAXP + 1];
        readonly int[] roleOutR = { -9, -9, -9, -9, -9 };

        // the role a guard is dressed for right now (-1: just the wardrobe look)
        int GearRole(int slot)
        {
            if (slot < 0 || slot >= MAXP || rolePick) return -1;
            if (phase != Phase.Night && phase != Phase.End) return -1;
            int r = rushRole[slot];
            return r >= 0 && r < R_ALL ? r : -1;
        }

        // the wardrobe look with the role's own parts swapped in (cached: it only changes when the look or the role does)
        GuardLook RoleLook(GuardLook L, int slot, int role)
        {
            if (role < 0) return L;
            int c = slot < 0 || slot >= MAXP ? MAXP : slot;
            if (roleOut[c] != null && roleOutR[c] == role && roleSrc[c] != null && roleSrc[c].Same(L)) return roleOut[c];
            var o = L.Clone();
            switch (role)
            {
                case R_COOK: o.head = 0; o.outer = 0; o.sleeves = 1; o.vest = 0; break;
                case R_SECURITY: o.head = 1; o.cCap = 0; o.vest = 2; break;
                case R_MAINT: o.head = 0; o.belt = 2; o.gear |= GuardLook.G_GLOVES; break;
                case R_JANITOR: o.head = 1; o.cCap = 3; o.vest = 0; o.gear |= GuardLook.G_GLOVES; break;
            }
            roleSrc[c] = L.Clone(); roleOut[c] = o; roleOutR[c] = role;
            return o;
        }

        // (after the rig is posed) the extra pieces: build them when the role changes, then follow the bones
        void RoleGear(GuardRig g, int role)
        {
            if (g == null || g.root == null) return;
            if (!gear.TryGetValue(g, out var set)) gear[g] = set = new GearSet();
            if (set.role != role)
            {
                if (set.root != null) Destroy(set.root.gameObject);
                set.root = null; set.head = set.front = set.back = null; set.role = role;
                if (role < 0) return;
                set.root = new GameObject("Role gear").transform; set.root.SetParent(g.root, false);
                int layer = g.PartLayer;
                Transform Piece(GameObject custom, System.Action<Transform> standIn)
                {
                    var t = new GameObject("piece").transform; t.SetParent(set.root, false);
                    if (custom != null) { var m = Instantiate(custom, t); m.transform.localPosition = Vector3.zero; m.transform.localRotation = Quaternion.identity; foreach (var col in m.GetComponentsInChildren<Collider>()) col.enabled = false; }
                    else standIn(t);
                    foreach (var tr in t.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = layer;
                    return t;
                }
                void P(Transform par, PrimitiveType ty, Vector3 lp, Vector3 sc, Color c, Vector3 eul = default)
                {
                    var o = GameObject.CreatePrimitive(ty); Destroy(o.GetComponent<Collider>());
                    o.transform.SetParent(par, false); o.transform.localPosition = lp; o.transform.localScale = sc; o.transform.localRotation = Quaternion.Euler(eul);
                    o.GetComponent<Renderer>().sharedMaterial = Mat(c);
                }
                var white = new Color(0.96f, 0.96f, 0.94f);
                switch (role)
                {
                    case R_COOK:
                        set.head = Piece(cast != null ? cast.cookHat : null, t =>
                        {
                            P(t, PrimitiveType.Cylinder, new Vector3(0, 0.02f, 0), new Vector3(0.22f, 0.05f, 0.22f), white);    // the band
                            P(t, PrimitiveType.Sphere, new Vector3(0, 0.12f, 0), new Vector3(0.27f, 0.16f, 0.27f), white);      // the puff
                        });
                        set.front = Piece(cast != null ? cast.cookApron : null, t =>
                        {
                            P(t, PrimitiveType.Cube, Vector3.zero, new Vector3(0.34f, 0.55f, 0.02f), white);
                            P(t, PrimitiveType.Cube, new Vector3(0, -0.08f, 0.012f), new Vector3(0.2f, 0.1f, 0.01f), new Color(0.86f, 0.32f, 0.2f));   // a pocket
                        });
                        break;
                    case R_MAINT:
                        set.head = Piece(cast != null ? cast.maintHardHat : null, t =>
                        {
                            P(t, PrimitiveType.Sphere, new Vector3(0, 0.03f, 0), new Vector3(0.25f, 0.15f, 0.28f), new Color(1f, 0.78f, 0.1f));
                            P(t, PrimitiveType.Cylinder, new Vector3(0, -0.02f, 0.03f), new Vector3(0.3f, 0.008f, 0.33f), new Color(1f, 0.78f, 0.1f));   // the brim
                        });
                        break;
                    case R_JANITOR:
                        set.back = Piece(cast != null ? cast.janitorBackMop : null, t =>
                        {
                            P(t, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.03f, 0.6f, 0.03f), new Color(0.75f, 0.6f, 0.35f), new Vector3(0, 0, 25f));   // the handle, across the back
                            P(t, PrimitiveType.Cube, new Vector3(0.26f, -0.55f, 0), new Vector3(0.3f, 0.12f, 0.1f), new Color(0.88f, 0.88f, 0.82f), new Vector3(0, 0, 25f));
                        });
                        break;
                }
            }
            if (set.root == null) return;
            // follow the bones (turned the way the body faces, so a nodding head doesn't spin the hat)
            var rot = g.root.rotation;
            Transform head = g.BoneT("head"), spine = g.BoneT("spine"), hips = g.BoneT("hips");
            float k = g.root.lossyScale.y;
            if (set.head != null && head != null) set.head.SetPositionAndRotation(head.position + rot * Vector3.up * ((0.17f + (cast != null ? cast.roleHatLift : 0f)) * k), rot);
            if (set.front != null && spine != null && hips != null) set.front.SetPositionAndRotation((spine.position + hips.position) / 2 + rot * Vector3.forward * 0.14f * k, rot);
            if (set.back != null && spine != null) set.back.SetPositionAndRotation(spine.position + rot * (Vector3.back * 0.16f + Vector3.up * 0.1f) * k, rot);
        }
    }
}
