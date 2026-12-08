using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // The band plays. While an animatronic is home on its stage, its hands go onto its instrument
    // (two-bone IK on the stand-in arms) and it plays along to one beat that every player shares.
    // Away from the stage, guitars and the keytar are slung on its back; drumsticks, the mic and the
    // tambourine can't be slung, so they stay on the stage (hidden on the bot until it gets home).
    // Everything here is procedural: no Animator clips are needed. Models from your NMCast slots use
    // their own Animator instead (Speed / Chase / Attack).
    public partial class NMGame
    {
        const float BAND_BPM = 120f;
        float bandT;   // the band's time in seconds; follows the synced clock so everyone hears the same beat

        // the host's night clock (or the day clock) is in every snapshot, so the beat is the same on every screen.
        // bandT runs smoothly with the frame time and is nudged towards that clock; big jumps snap.
        void BandClock(float dt, bool inNight, bool isDay)
        {
            bandT += dt;
            if (!inNight && !isDay) return;
            float src = inNight ? clock : dayClock, d = src - bandT;
            if (Mathf.Abs(d) > 1f) bandT = src; else bandT += d * Mathf.Min(1f, dt * 2f);
        }

        float Beat => bandT * BAND_BPM / 60f;

        // finds the forearms, the instrument and the stage-only props once
        void BandRig(BotState b)
        {
            b.rigged = true;
            if (b.parts == null || b.parts.Length < 8) return;
            if (b.parts[4] != null) b.foreL = b.parts[4].Find("Fore");
            if (b.parts[5] != null) b.foreR = b.parts[5].Find("Fore");
            var tor = b.parts[1];
            if (tor == null) return;
            b.instr = tor.Find("Guitar");
            if (b.instr == null) { b.instr = tor.Find("Keytar"); b.keytar = b.instr != null; }
            if (b.instr != null) { b.instrPos = b.instr.localPosition; b.instrRot = b.instr.localRotation; b.instrScale = b.instr.localScale.x; }
            var stage = new List<Transform>();
            foreach (var t in b.tf.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Drumstick" || t.name == "Mic" || t.name == "Tambourine") stage.Add(t);
                if (t.name == "Mic") b.mic = t;
            }
            b.stageOnly = stage.ToArray();
        }

        // home on the stage? (the band only performs there)
        bool BandHome(BotState b)
        {
            if (!homes.TryGetValue(b.def.id, out var h)) return false;
            float dx = b.shownPos.x - h.p.x, dz = b.shownPos.z - h.p.z;
            return dx * dx + dz * dz < 1.5f * 1.5f;
        }

        // slings or unslings the instrument and shows or hides the stage-only props. True while performing.
        bool BandUpdate(BotState b)
        {
            if (!b.rigged) BandRig(b);
            if (b.parts == null || b.parts.Length < 8) return false;
            bool home = BandHome(b);
            float dt = Time.deltaTime;
            if (b.instr != null)
            {
                // on the back: the body behind the shoulders, neck up and across
                var backPos = b.keytar ? new Vector3(0, .45f, -.5f) : new Vector3(0, .4f, -.48f);   // clear of the speaker pack and any spines
                var backRot = Quaternion.Euler(b.keytar ? new Vector3(0, 180, 70) : new Vector3(0, 180, -35));
                b.sling = Mathf.MoveTowards(b.sling, home ? 0f : 1f, dt * 2.5f);
                float s = Mathf.SmoothStep(0, 1, b.sling);
                var mid = Vector3.Lerp(b.instrPos, backPos, s) + new Vector3(s * (1 - s) * .6f, 0, 0);   // swings out to the side on the way round
                b.instr.localPosition = mid;
                b.instr.localRotation = Quaternion.Slerp(b.instrRot, backRot, s);
            }
            if (b.stageOnly != null) foreach (var t in b.stageOnly) if (t != null && t.gameObject.activeSelf != home) t.gameObject.SetActive(home);
            bool perform = home && b.mvS < .15f && (b.instr == null || b.sling < .02f);
            b.bandW = Mathf.MoveTowards(b.bandW, perform ? 1f : 0f, dt * 2f);
            return b.bandW > 0f;
        }

        static void Ease(Transform t, Quaternion q, float k) { if (t != null) t.localRotation = Quaternion.Slerp(t.localRotation, q, k); }

        // the body, in the torso's space, for keeping arms out of it: the torso capsule and the belly.
        // Returns how far inside p is (0 = outside); m is the arm's thickness.
        static float BodyDepth(Vector3 p, float m)
        {
            float rx = .39f + m, rz = .29f + m, dy = Mathf.Max(0f, Mathf.Abs(p.y - .4f) - .13f);   // a capsule 1.04 tall, .78 x .58 across
            float t = Mathf.Sqrt(p.x * p.x / (rx * rx) + dy * dy / (rx * rx) + p.z * p.z / (rz * rz));
            float bx = (p.x) / (.26f + m), by = (p.y - .34f) / (.25f + m), bz = (p.z - .2f) / (.15f + m);   // the belly
            float bl = Mathf.Sqrt(bx * bx + by * by + bz * bz);
            return Mathf.Max(0f, 1f - t) + Mathf.Max(0f, 1f - bl);
        }

        // where the elbow points, tried in order: out and back, out, out and forward, forward and out, forward
        static readonly Vector3[] POLES = { new Vector3(.6f, -1f, -.5f), new Vector3(1f, -.8f, -.1f), new Vector3(1f, -.5f, .35f), new Vector3(.7f, -.3f, .7f), new Vector3(.4f, -.1f, 1f) };

        static void Bend(Vector3 S, Vector3 target, Vector3 pole, out Vector3 dir, out float d, out Vector3 p, out Vector3 u)
        {
            const float A = .42f, B = .42f;
            var to = target - S;
            d = Mathf.Clamp(to.magnitude, .1f, A + B - .002f);
            dir = to.sqrMagnitude > 1e-6f ? to.normalized : Vector3.down;
            p = pole - dir * Vector3.Dot(pole, dir);
            p = p.sqrMagnitude > 1e-6f ? p.normalized : Vector3.Cross(dir, Vector3.right).normalized;
            float ca = Mathf.Clamp((A * A + d * d - B * B) / (2f * A * d), -1f, 1f);
            u = dir * ca + p * Mathf.Sqrt(1f - ca * ca);   // the upper arm's direction: bent towards the pole
        }

        // how far inside the instrument (at its playing pose) a point in the torso's space is (0 = outside).
        // The guitar: a body and a neck; the keytar: its body and its neck. m is the arm's thickness.
        static float InstrDepth(BotState b, Vector3 p, float m)
        {
            if (b == null || b.instr == null || b.sling > .02f) return 0f;
            var l = Quaternion.Inverse(b.instrRot) * (p - b.instrPos) / b.instrScale;
            m /= b.instrScale;
            float InBox(Vector3 c, Vector3 h)   // 0 outside, up to 1 deep inside
            {
                var q = l - c;
                float dx = 1f - Mathf.Abs(q.x) / (h.x + m), dy = 1f - Mathf.Abs(q.y) / (h.y + m), dz = 1f - Mathf.Abs(q.z) / (h.z + m);
                return Mathf.Max(0f, Mathf.Min(dx, Mathf.Min(dy, dz)));
            }
            if (b.keytar) return InBox(Vector3.zero, new Vector3(.31f, .08f, .04f)) + InBox(new Vector3(-.47f, .05f, 0), new Vector3(.18f, .05f, .03f));
            var e = new Vector3(l.x / (.2f + m), (l.y + .08f) / (.26f + m), l.z / (.045f + m));
            return Mathf.Max(0f, 1f - e.magnitude) + InBox(new Vector3(0, .38f, 0), new Vector3(.035f, .34f, .025f));
        }

        // how much of the arm would be inside the body or the instrument (sampled along both bones, away from the
        // shoulder; the hand itself sits on the instrument, so the forearm's last stretch isn't checked against it)
        static float ArmDepth(BotState b, Vector3 S, Vector3 u, Vector3 H)
        {
            var E = S + u * .42f; float sum = 0;
            for (int i = 2; i <= 4; i++) { var q = Vector3.Lerp(S, E, i / 4f); sum += BodyDepth(q, .09f) + 2f * InstrDepth(b, q, .08f); }
            for (int i = 1; i <= 4; i++) { var q = Vector3.Lerp(E, H, i / 4f); sum += BodyDepth(q, .09f) + (i < 4 ? 2f * InstrDepth(b, q, .07f) : 0f); }
            return sum;
        }

        // two-bone IK in the torso's space: the arm hangs along -Y, the elbow is .42 down, the palm .42 below that.
        // side: +1 left arm, -1 right arm. The hand is kept out of the body, and the elbow points whichever way
        // keeps the arm clear of the torso and belly (sticking with the last choice unless another is clearly better).
        static void Reach(BotState b, Transform arm, Transform fore, Vector3 target, float side, float k, ref int pole)
        {
            if (arm == null) return;
            const float A = .42f;
            var S = arm.localPosition;
            for (int i = 0; i < 8 && BodyDepth(target, .08f) > 0f; i++) target.z += .03f;   // a hand inside the body comes out the front
            float best = float.MaxValue; int pick = pole;
            for (int c = 0; c < POLES.Length; c++)
            {
                var pl = POLES[c]; pl.x *= side;
                Bend(S, target, pl, out _, out float dd, out _, out var uu);
                var dr = (target - S).sqrMagnitude > 1e-6f ? (target - S).normalized : Vector3.down;
                float sc = ArmDepth(b, S, uu, S + dr * dd) + c * .01f;   // a little preference for the natural pose
                if (c == pole) sc -= .05f;                            // and for the current one, so it doesn't flicker
                if (sc < best) { best = sc; pick = c; }
            }
            pole = pick;
            var P = POLES[pole]; P.x *= side;
            Bend(S, target, P, out var dir, out float d, out var p, out var u);
            var E = S + u * A;
            var f = (S + dir * d - E).normalized;              // the forearm's direction
            var fwd = -p - u * Vector3.Dot(-p, u);             // the inside of the elbow faces the way the forearm bends
            if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
            var q = Quaternion.LookRotation(fwd.normalized, -u);
            Ease(arm, q, k);
            if (fore != null) Ease(fore, Quaternion.FromToRotation(Vector3.down, Quaternion.Inverse(q) * f), k);
        }

        // a point on the instrument (in its own space, at its playing pose) in the torso's space
        static Vector3 OnInstr(BotState b, Vector3 local) => b.instrPos + b.instrRot * (local * b.instrScale);

        // the performance: one pose per beat, eased in by bandW so walking on and off the stage blends
        void BandPerform(BotState b)
        {
            var P = b.parts;
            float beat = Beat;   // every member on the same beat
            float ph = beat * Mathf.PI * 2f;
            float frac = beat - Mathf.Floor(beat);
            float hit = Mathf.Exp(-frac * 8f);                 // a pulse on every beat
            float sway = Mathf.Sin(ph * .5f);                  // side to side over two beats
            float nod = Mathf.Abs(Mathf.Sin(ph * .5f));        // a nod on every beat
            float k = .3f * b.bandW, w = b.bandW;
            var tor = P[1];
            Transform al = P[4], ar = P[5];
            Vector3 tl = new Vector3(.45f, -.24f, 0), tr = new Vector3(-.45f, -.24f, 0);   // hands at rest (with the arms hanging)
            float jaw = 0;
            switch (b.def.id)
            {
                case "mopsy": case "crank":   // left hand strums, right hand moves along the neck every bar
                    if (b.instr != null)
                    {
                        tl = OnInstr(b, new Vector3(.02f, -.12f + .05f * Mathf.Sin(ph * 2f), .13f));   // the palm on the strings, in front of the body
                        tr = OnInstr(b, new Vector3(0, .3f + .1f * (Mathf.Floor(beat / 4f) % 3f), .1f));
                    }
                    break;
                case "rattle":   // left hand runs up and down the keys, right hand on the keytar's neck
                    if (b.instr != null)
                    {
                        tl = OnInstr(b, new Vector3(-.15f + .3f * Mathf.PingPong(beat * .5f, 1f), .02f * hit, .12f));
                        tr = OnInstr(b, new Vector3(-.47f, .05f, .1f));
                    }
                    break;
                case "thump":   // the sticks alternate, one hit per beat
                    {
                        bool left = ((int)Mathf.Floor(beat) & 1) == 0;
                        tl = new Vector3(.22f, .35f - .12f * (left ? hit : 0) + .1f * (left ? 0 : 1 - hit), .52f);
                        tr = new Vector3(-.22f, .35f - .12f * (left ? 0 : hit) + .1f * (left ? 1 - hit : 0), .52f);
                    }
                    break;
                case "drip":   // the mic at the mouth, the other hand swaying, singing
                    tr = new Vector3(-.08f, .62f, .42f);
                    tl = new Vector3(.42f, .7f + .2f * sway, .35f);
                    jaw = 10f + 12f * Mathf.Abs(Mathf.Sin(ph * 1.5f));
                    break;
                case "honk":   // tambourine up and shaking, hit on the backbeat
                    {
                        float shake = Mathf.Sin(ph * 4f);
                        tl = new Vector3(.35f, .95f + .1f * shake, .3f);
                        bool back = ((int)Mathf.Floor(beat) & 1) == 1;
                        tr = Vector3.Lerp(new Vector3(-.05f, .7f, .35f), new Vector3(.25f, .92f, .32f), back ? hit : 0);
                    }
                    break;
                case "hum":   // a hand on the headphones, the other pumping on the beat
                    tl = new Vector3(.31f, 1.02f, .02f);
                    tr = new Vector3(-.35f, .9f + .25f * hit, .3f);
                    break;
            }
            // blend from hanging to playing with bandW (the targets themselves move from rest)
            var restL = al != null ? al.localPosition + Vector3.down * .84f : tl;
            var restR = ar != null ? ar.localPosition + Vector3.down * .84f : tr;
            Reach(b, al, b.foreL, Vector3.Lerp(restL, tl, w), 1f, Mathf.Max(k, .05f), ref b.poleL);
            Reach(b, ar, b.foreR, Vector3.Lerp(restR, tr, w), -1f, Mathf.Max(k, .05f), ref b.poleR);
            if (b.mic != null && tor != null)   // point the mic at the mouth
            {
                var mouth = tor.TransformPoint(new Vector3(0, .85f, .3f));
                var to = mouth - b.mic.position;
                if (to.sqrMagnitude > 1e-6f) b.mic.rotation = Quaternion.FromToRotation(Vector3.up, to);
            }
            Ease(P[0], Quaternion.Euler(0, 0, sway * 3f * w), k);
            Ease(tor, Quaternion.Euler(4f * w, sway * 6f * w, 0), k);
            Ease(P[2], Quaternion.Euler((-4f + 8f * nod) * w, 0, sway * 4f * w), k);
            Ease(P[3], Quaternion.Euler((jaw + 6f * hit) * w, 0, 0), k);
            Ease(P[6], Quaternion.Euler(-10f * hit * w, 0, 0), k);   // a foot tap on the beat
            Ease(P[7], Quaternion.identity, k);
        }

        // not playing: the forearms straighten, the hips settle
        void BandRelax(BotState b)
        {
            Ease(b.foreL, Quaternion.identity, .2f); Ease(b.foreR, Quaternion.identity, .2f);
            if (b.parts != null && b.parts.Length > 0) Ease(b.parts[0], Quaternion.identity, .2f);
        }
    }
}
