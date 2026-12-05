using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // The animatronics' bodies. The scene builder makes a simple jointed stand-in for each one; when the game starts,
    // the model you put in its NMCast slot replaces the stand-in. Your props from NMCast are placed then too.
    public partial class NMGame
    {
        [SerializeField] NMCast cast;
        [SerializeField] List<Transform> botTfs = new List<Transform>();
        [SerializeField] List<Renderer> botEyes = new List<Renderer>();
        [SerializeField] List<Transform> botParts = new List<Transform>();   // 8 per animatronic: hip, torso, head, jaw, left arm, right arm, left leg, right leg
        [SerializeField] List<Transform> junkerTfs = new List<Transform>();
        public const int PARTS_PER_BOT = 8;
        public NMCast Cast => cast;

        public string DisplayName(BotDef d)
        {
            var c = cast != null ? cast.Get(d.id) : null;
            if (c != null && !string.IsNullOrWhiteSpace(c.displayName)) return c.displayName;
            return char.ToUpper(d.id[0]) + d.id.Substring(1);
        }
        public string JunkerName => cast != null && !string.IsNullOrWhiteSpace(cast.junkerName) ? cast.junkerName : "Junker";

        // ---- scene building (editor) ----
        void BuildBotModels()
        {
            var parent = Group("Animatronics", Vector3.zero);
            foreach (var d in BOT_DEFS)
            {
                if (!homes.TryGetValue(d.id, out var home)) continue;
                var root = Group(d.id, home.p + Vector3.up * FloorY(home.p), parent, home.yaw);
                BuildShapeBot(d, root);
            }
            var jp = Group("Junkers", Vector3.zero);
            for (int i = 0; i < MAX_JUNKERS; i++)
            {
                var root = Group("junker " + (i + 1), junkerSpawn, jp);
                var c = JUNKER_COLS[i % JUNKER_COLS.Length];
                var stand = Group("Stand-in", Vector3.zero, root);
                Box(new Vector3(0, .45f, 0), new Vector3(.5f, .45f, .5f), c, false, stand, PrimitiveType.Capsule);
                Box(new Vector3(0, .95f, .05f), new Vector3(.38f, .32f, .38f), c * .8f, false, stand, PrimitiveType.Sphere);
                Box(new Vector3(.08f, 1.0f, .23f), Vector3.one * .06f, new Color(1f, .6f, .2f), false, stand, PrimitiveType.Sphere, true);
                Box(new Vector3(-.08f, 1.0f, .23f), Vector3.one * .06f, new Color(1f, .6f, .2f), false, stand, PrimitiveType.Sphere, true);
                root.gameObject.SetActive(false);
                junkerTfs.Add(root);
            }
        }

        static readonly Color[] JUNKER_COLS = { new Color(.55f, .45f, .3f), new Color(.35f, .45f, .5f), new Color(.5f, .3f, .3f) };

        // a simple stand-in of the right colour, jointed like the web version's models
        void BuildShapeBot(BotDef d, Transform root)
        {
            var c = d.col; var light = Color.Lerp(c, Color.white, 0.35f);
            var stand = Group("Stand-in", Vector3.zero, root);
            var hip = Group("Bd", new Vector3(0, .95f, 0), stand);
            var tor = Group("Tor", new Vector3(0, .1f, 0), hip);
            Box(new Vector3(0, .4f, 0), new Vector3(.8f, .55f, .6f), c, false, tor, PrimitiveType.Capsule);
            Box(new Vector3(0, .4f, .22f), new Vector3(.5f, .45f, .25f), light, false, tor, PrimitiveType.Sphere);
            var head = Group("H", new Vector3(0, .75f, 0), tor);
            Box(new Vector3(0, .25f, 0), new Vector3(.6f, .55f, .55f), c, false, head, PrimitiveType.Sphere);
            var jaw = Group("J", new Vector3(0, .1f, 0), head);
            Box(new Vector3(0, 0, .2f), new Vector3(.32f, .08f, .26f), light, false, jaw);
            var al = Group("AL", new Vector3(.45f, .6f, 0), tor); Box(new Vector3(0, -.4f, 0), new Vector3(.18f, .4f, .18f), c, false, al, PrimitiveType.Capsule);
            var ar = Group("AR", new Vector3(-.45f, .6f, 0), tor); Box(new Vector3(0, -.4f, 0), new Vector3(.18f, .4f, .18f), c, false, ar, PrimitiveType.Capsule);
            var ll = Group("LL", new Vector3(.18f, 0, 0), hip); Box(new Vector3(0, -.48f, 0), new Vector3(.22f, .48f, .22f), c * .8f, false, ll, PrimitiveType.Capsule);
            var lr = Group("LR", new Vector3(-.18f, 0, 0), hip); Box(new Vector3(0, -.48f, 0), new Vector3(.22f, .48f, .22f), c * .8f, false, lr, PrimitiveType.Capsule);
            botTfs.Add(root);
            botParts.AddRange(new[] { hip, tor, head, jaw, al, ar, ll, lr });
            foreach (int s in new[] { 1, -1 })
            {
                var g = Box(new Vector3(s * .12f, .32f, .26f), Vector3.one * .1f, Color.white, false, head, PrimitiveType.Sphere, true);
                g.name = "Eye"; botEyes.Add(g.GetComponent<Renderer>());
            }
        }

        // ---- at play time: your models and props replace the stand-ins ----
        GameObject AttachModel(Transform root, GameObject prefab, Vector3 offset, Vector3 euler, float scale)
        {
            if (prefab == null) return null;
            var stand = root.Find("Stand-in");
            if (stand != null) stand.gameObject.SetActive(false);
            var g = Instantiate(prefab, root);
            g.name = "Model";
            g.transform.localPosition = offset;
            g.transform.localRotation = Quaternion.Euler(euler);
            g.transform.localScale = Vector3.one * (scale <= 0 ? 1f : scale);
            foreach (var col in g.GetComponentsInChildren<Collider>()) col.enabled = false;   // bodies never block anyone
            return g;
        }

        void AttachCastModels()
        {
            if (cast == null) return;
            foreach (var b in bots)
            {
                var c = cast.Get(b.def.id);
                if (c == null) continue;
                var m = AttachModel(b.tf, c.model, c.modelOffset, c.modelRotation, c.modelScale);
                if (m != null) { b.parts = null; b.anim = m.GetComponentInChildren<Animator>(); b.eyes = new Renderer[0]; }
                b.tell = MakeLoop(b.tf, c.tell); b.tellVol = c.tellVolume;
                b.steps = MakeLoop(b.tf, c.footsteps); b.stepVol = c.footstepVolume;
            }
            if (cast.junkerVariants != null && cast.junkerVariants.Length > 0)
                for (int i = 0; i < junkers.Count; i++)
                {
                    var v = cast.junkerVariants[i % cast.junkerVariants.Length];
                    var m = AttachModel(junkers[i].tf, v, Vector3.zero, Vector3.zero, cast.junkerScale);
                    if (m != null) junkers[i].anim = m.GetComponentInChildren<Animator>();
                }
            foreach (var j in junkers) j.tell = MakeLoop(j.tf, cast.junkerTell);
            var props = Group("Props", Vector3.zero, transform);
            foreach (var p in cast.props)
            {
                if (p == null || p.prefab == null) continue;
                var g = Instantiate(p.prefab, props);
                g.name = string.IsNullOrEmpty(p.label) ? p.prefab.name : p.label;
                g.transform.SetPositionAndRotation(p.position, Quaternion.Euler(p.rotation));
                g.transform.localScale = p.scale;
            }
        }

        AudioSource MakeLoop(Transform at, AudioClip clip)
        {
            if (clip == null) return null;
            var a = at.gameObject.AddComponent<AudioSource>();
            a.clip = clip; a.loop = true; a.spatialBlend = 1f; a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 1.5f; a.maxDistance = 24f;
            a.volume = 0; a.playOnAwake = false; a.Play();
            return a;
        }

        AudioSource OneShotAt(Vector3 pos, AudioClip clip, float vol = 1f)
        {
            if (clip == null) return null;
            AudioSource.PlayClipAtPoint(clip, pos, vol);
            return null;
        }

        // each animatronic's tell gets louder as it closes in; turned round to the window, the door sounds are muffled
        void BotSounds(BotState b, bool inNight)
        {
            if (inNight && cast != null && b.st == "bang" && b.shownSt != "bang")
                OneShotAt((b.side == 'W' ? WindowPos : OfficeDoorPos(b.side == 'L')) + Vector3.up * 1.5f, cast.bang);
            b.shownSt = b.st;
            float muffle = turnedRound && seatedBy == me && b.side != 'W' ? 0.45f : 1f;
            if (b.tell != null)
            {
                float v = !inNight || !b.Active || b.st == "home" ? 0f : b.st == "lurk" || b.st == "bang" ? 1f : b.st == "chase" ? 0.7f : 0.25f;
                b.tell.volume = Mathf.MoveTowards(b.tell.volume, v * b.tellVol * muffle, Time.deltaTime * 2f);
            }
            if (b.steps != null) b.steps.volume = inNight && b.Active ? Mathf.Clamp01(b.mv / 2f) * b.stepVol * muffle : 0f;
        }

        // walking: legs and arms swing, the jaw opens when it's chasing you (stand-ins); your Animator gets Speed / Chase / Attack

        void AnimateBot(BotState b, bool chasing)
        {
            if (b.anim != null)
            {
                b.anim.SetFloat("Speed", b.mvS);
                b.anim.SetBool("Chase", chasing);
                b.anim.SetBool("Attack", b.st == "bang");
            }
            if (b.parts == null) return;
            float sp = Mathf.Clamp01(b.mvS / 1.5f);
            b.walkT += Time.deltaTime * (2.2f + b.mvS * 2.4f) * (sp > 0.05f ? 1 : 0);
            float sw = Mathf.Sin(b.walkT) * 26f * sp;
            void R(int i, Quaternion q) { var t = b.parts[i]; if (t != null) t.localRotation = Quaternion.Slerp(t.localRotation, q, 0.25f); }
            R(6, Quaternion.Euler(sw, 0, 0)); R(7, Quaternion.Euler(-sw, 0, 0));
            R(4, Quaternion.Euler(-sw * .7f + (chasing ? -55f : 0), 0, 0)); R(5, Quaternion.Euler(sw * .7f + (chasing ? -55f : 0), 0, 0));
            R(1, Quaternion.Euler(chasing ? 8f : 0, 0, 0));
            R(2, Quaternion.Euler(b.st == "search" ? 0 : -4f, b.st == "search" ? Mathf.Sin(Time.time * 1.7f) * 35f : 0, 0));
            R(3, Quaternion.Euler(chasing ? 22f + Mathf.Sin(Time.time * 18f) * 6f : 0f, 0, 0));
        }
    }
}
