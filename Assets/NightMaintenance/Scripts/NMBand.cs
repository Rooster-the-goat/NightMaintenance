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
                var backPos = b.keytar ? new Vector3(0, .45f, -.42f) : new Vector3(0, .4f, -.42f);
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

        // two-bone IK in the torso's space: the arm hangs along -Y, the elbow is .42 down, the palm .42 below that.
        // side: +1 left arm, -1 right arm (the elbow points out to that side, down and back).
        static void Reach(Transform arm, Transform fore, Vector3 target, float side, float k)
        {
            if (arm == null) return;
            const float A = .42f, B = .42f;
            var S = arm.localPosition;
            var to = target - S;
            float d = Mathf.Clamp(to.magnitude, .1f, A + B - .002f);
            var dir = to.sqrMagnitude > 1e-6f ? to.normalized : Vector3.down;
            var pole = new Vector3(side * .6f, -1f, -.5f);
            var p = pole - dir * Vector3.Dot(pole, dir);
            p = p.sqrMagnitude > 1e-6f ? p.normalized : Vector3.Cross(dir, Vector3.right).normalized;
            float ca = Mathf.Clamp((A * A + d * d - B * B) / (2f * A * d), -1f, 1f);
            var u = dir * ca + p * Mathf.Sqrt(1f - ca * ca);   // the upper arm's direction: bent towards the pole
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
                        tl = OnInstr(b, new Vector3(.02f, -.12f + .05f * Mathf.Sin(ph * 2f), .09f));
                        tr = OnInstr(b, new Vector3(0, .3f + .1f * (Mathf.Floor(beat / 4f) % 3f), .06f));
                    }
                    break;
                case "rattle":   // left hand runs up and down the keys, right hand on the keytar's neck
                    if (b.instr != null)
                    {
                        tl = OnInstr(b, new Vector3(-.15f + .3f * Mathf.PingPong(beat * .5f, 1f), .02f * hit, .07f));
                        tr = OnInstr(b, new Vector3(-.47f, .05f, .05f));
                    }
                    break;
                case "thump":   // the sticks alternate, one hit per beat
                    {
                        bool left = ((int)Mathf.Floor(beat) & 1) == 0;
                        tl = new Vector3(.22f, .35f - .12f * (left ? hit : 0) + .1f * (left ? 0 : 1 - hit), .45f);
                        tr = new Vector3(-.22f, .35f - .12f * (left ? 0 : hit) + .1f * (left ? 1 - hit : 0), .45f);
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
            Reach(al, b.foreL, Vector3.Lerp(restL, tl, w), 1f, Mathf.Max(k, .05f));
            Reach(ar, b.foreR, Vector3.Lerp(restR, tr, w), -1f, Mathf.Max(k, .05f));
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
