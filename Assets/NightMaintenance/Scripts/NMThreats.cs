using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace NightMaintenance
{
    // The design doc's planned changes that need their own systems:
    //   2. the office window behind the desk and its blind (Honk's way in)
    //   3. generator junkers: if one reaches the generator unflashed, power drains twice as fast until it's driven off
    // (1. Mopsy using both doors lives in NMBots: BotDef.bothDoors.)
    public class Junker
    {
        public byte st;                 // 0 off, 1 walking in, 2 at the generator, 3 driven off (walking back)
        public bool via;                // has passed through Parts & Service
        public Vector3 pos, shownPos; public float yaw, shownYaw, mv, t, held;
        public NavMeshAgent ag; public Transform tf; public Animator anim; public AudioSource tell;
    }

    public partial class NMGame
    {
        public const int MAX_JUNKERS = 2;
        public const float BLIND_DRAIN = 0.12f;              // per second, like the doors (0.3) but lighter
        public const float FLASH_COST = 1.5f, FLASH_CD = 5f;  // the doc's open question: both a power cost and a cooldown
        public const float FLASHLIGHT_HOLD = 1.5f;            // a guard on foot drives one off by holding the flashlight on it
        const float JUNKER_SPEED = 0.9f;

        [System.NonSerialized] public bool blind;             // the office window's blind is down
        [System.NonSerialized] public float flashCD;
        [System.NonSerialized] public readonly List<Junker> junkers = new List<Junker>();
        [SerializeField] Transform blindTf;
        AudioSource genHum; float sputterT;

        public bool GeneratorHit { get { foreach (var j in junkers) if (j.st == 2) return true; return false; } }
        public float DrainMul => GeneratorHit ? 2f : 1f;      // capped at x2 however many are there

        void CreateJunkers()
        {
            junkers.Clear();
            foreach (var tf in junkerTfs)
            {
                if (tf == null) continue;
                var j = new Junker { tf = tf, pos = junkerSpawn, shownPos = junkerSpawn };
                j.ag = MakeAgent(tf.gameObject, junkerSpawn);
                junkers.Add(j);
            }
            if (cast != null && cast.generatorHum != null)
            {
                var g = new GameObject("Generator hum");
                g.transform.SetParent(transform, false);
                g.transform.position = generatorPos;
                genHum = g.AddComponent<AudioSource>();
                genHum.clip = cast.generatorHum; genHum.loop = true; genHum.spatialBlend = 1f; genHum.minDistance = 2f; genHum.maxDistance = 30f;
                genHum.rolloffMode = AudioRolloffMode.Linear; genHum.volume = 0.5f; genHum.Play();
            }
        }

        void StartJunkers()
        {
            var N = NIGHTS[night];
            for (int i = 0; i < junkers.Count; i++)
            {
                var j = junkers[i];
                j.st = 0; j.via = false; j.held = 0; j.mv = 0; j.pos = junkerSpawn;
                // the first one comes at junkerWake o'clock, any second one a minute or so later
                j.t = i < N.junkers ? Mathf.Max(25f, N.junkerWake * N.hour) + i * Random.Range(50f, 80f) : float.MaxValue;
                WarpAgent(j.ag, j.pos);
            }
        }

        // host only
        void JunkersUpdate(float dt)
        {
            float mul = Coop ? 1.2f : 1f;
            foreach (var j in junkers)
            {
                switch (j.st)
                {
                    case 0:
                        if (clock < j.t) break;
                        WarpAgent(j.ag, junkerSpawn); j.pos = junkerSpawn; j.via = false; j.held = 0;
                        if (JunkerNav(j, junkerVia)) j.st = 1; else j.t = clock + 10f;
                        break;
                    case 1:
                        if (JunkerStep(j, JUNKER_SPEED * mul, dt))
                        {
                            if (!j.via) { j.via = true; JunkerNav(j, generatorFront); }
                            else { j.st = 2; j.yaw = 180f; Announce("The generator is sputtering! Power is draining twice as fast."); }
                        }
                        break;
                    case 2:
                        j.mv = 0;
                        break;
                    case 3:
                        if (JunkerStep(j, JUNKER_SPEED * 1.6f, dt)) { j.st = 0; j.t = clock + Random.Range(40f, 70f); }
                        break;
                }
                // a guard on foot holding a flashlight on it drives it off too
                if (j.st == 1 || j.st == 2)
                {
                    bool lit = false;
                    for (int i = 0; i < MAXP; i++)
                    {
                        var p = players[i];
                        if (!p.active || p.ko > 0 || p.hidden || !p.flashlight) continue;
                        var to = j.pos - p.pos; to.y = 0; float d = to.magnitude;
                        if (d > 6f) continue;
                        var fwd = Quaternion.Euler(0, p.yaw, 0) * Vector3.forward;
                        if (Vector3.Dot(fwd, to / Mathf.Max(d, .01f)) > 0.8f && LineOfSight(p.pos, j.pos)) { lit = true; break; }
                    }
                    j.held = lit ? j.held + dt : Mathf.Max(0, j.held - dt);
                    if (j.held >= FlashHold) DriveOff(j);
                }
            }
        }

        bool JunkerNav(Junker j, Vector3 to)
        {
            var ag = j.ag;
            if (ag == null || !ag.isOnNavMesh || !NavMesh.SamplePosition(to, out var hit, 1.5f, NavMesh.AllAreas)) return false;
            if (!ag.CalculatePath(hit.position, navPath) || navPath.status != NavMeshPathStatus.PathComplete) return false;
            ag.SetPath(navPath);
            return true;
        }

        bool JunkerStep(Junker j, float spd, float dt)
        {
            var ag = j.ag;
            if (ag == null || !ag.isOnNavMesh) return true;
            ag.speed = spd;
            var o = j.pos; var np = ag.nextPosition;
            j.pos = new Vector3(np.x, 0, np.z);
            float mv = new Vector2(j.pos.x - o.x, j.pos.z - o.z).magnitude;
            j.mv = mv / Mathf.Max(dt, 1e-3f);
            if (mv > 1e-4f) j.yaw = Mathf.Atan2(j.pos.x - o.x, j.pos.z - o.z) * Mathf.Rad2Deg;
            return !ag.pathPending && ag.remainingDistance <= 0.3f;
        }

        void DriveOff(Junker j)
        {
            bool wasOn = j.st == 2;
            j.st = 3; j.held = 0;
            if (!JunkerNav(j, junkerSpawn)) { j.st = 0; j.t = clock + Random.Range(40f, 70f); }
            Announce(JunkerName + " driven off" + (wasOn && !GeneratorHit ? ". The generator steadies." : "."));
        }

        // FLASH from a camera: drives off every junker in that camera's room (the generator room, or on the way there)
        void CamFlash(int room)
        {
            if (room < 0 || room >= rooms.Count || flashCD > 0 || power <= 0) return;
            flashCD = FLASH_CD * ToolCdMul; if (!Supplied(2)) power = Mathf.Max(0, power - FLASH_COST);   // flash bulbs: no power cost (NMShop.cs)
            flickRoom = room; flickT = 0.35f;   // the room's lights pop (visual only)
            foreach (var j in junkers) if ((j.st == 1 || j.st == 2) && RoomAt(j.pos) == room) DriveOff(j);
            RushFlash(room);   // a peeker in the kitchen bolts (NMRush.cs)
        }

        // a guard can work the blind from the chair, or standing at the window inside the office
        bool CanUseBlind(int i)
        {
            var p = players[i];
            if (p.ko > 0) return false;
            if (seatedBy == i) return true;
            return InOffice(p.pos) && (WindowPos - p.pos).magnitude < 2.2f;
        }

        // ---- every window: junker bodies, the blind, the generator's sound ----
        void UpdateThreatVisuals(float dt, float k, bool inNight)
        {
            foreach (var j in junkers)
            {
                bool on = inNight && j.st != 0;
                if (j.tf.gameObject.activeSelf != on) { j.tf.gameObject.SetActive(on); j.shownPos = j.pos; }
                if (!on) continue;
                if (isHost) { j.shownPos = j.pos; j.shownYaw = j.yaw; }
                else { j.shownPos = (j.shownPos - j.pos).sqrMagnitude > 25f ? j.pos : Vector3.Lerp(j.shownPos, j.pos, k); j.shownYaw = Mathf.LerpAngle(j.shownYaw, j.yaw, k); }
                j.tf.SetPositionAndRotation(j.shownPos, Quaternion.Euler(0, j.shownYaw, 0));   // no hopping
                if (j.anim != null) { j.anim.SetFloat("Speed", j.mv); j.anim.SetBool("Chase", false); j.anim.SetBool("Attack", j.st == 2); }
                if (j.tell != null) j.tell.volume = j.st == 2 ? 0.8f : 0.5f;
            }
            if (blindTf != null)
            {
                var wp = WindowPos;
                var target = new Vector3(wp.x, blind ? 1.5f : 2.35f, wp.z + 0.12f);
                blindTf.position = Vector3.Lerp(blindTf.position, target, k);
                blindTf.localScale = new Vector3(blindTf.localScale.x, Mathf.Lerp(blindTf.localScale.y, blind ? 1.2f : 0.15f, k), blindTf.localScale.z);
            }
            if (genHum != null)
            {
                bool hit = inNight && GeneratorHit && power > 0;
                genHum.volume = inNight && power <= 0 ? 0 : 0.5f;
                genHum.pitch = hit ? 0.85f + Mathf.PerlinNoise(Time.time * 3f, 0) * 0.3f : 1f;
                if (hit && cast != null && cast.generatorSputter != null)
                {
                    sputterT -= dt;
                    if (sputterT <= 0) { sputterT = Random.Range(2.5f, 6f); OneShotAt(generatorPos, cast.generatorSputter, 0.9f); }
                }
            }
        }
    }
}
