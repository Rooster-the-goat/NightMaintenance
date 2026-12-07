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

        // the band's stand-in (each animatronic is in the rock-star band): jointed like the web version's models (hip,
        // torso, head, jaw, arms, legs), with elbows and knees, hands, platform boots, a star on the chest, and its
        // own look and instrument. Your model in NMCast replaces it when the game starts.
        void BuildShapeBot(BotDef d, Transform root)
        {
            var c = d.col; var light = Color.Lerp(c, Color.white, 0.35f); var deep = c * .75f; deep.a = 1;
            int bi = System.Array.IndexOf(BOT_DEFS, d); if (bi < 0) bi = 0;
            var accent = NEON[bi % NEON.Length]; var joint = new Color(.32f, .32f, .35f); var black = new Color(.06f, .06f, .07f);
            var stand = Group("Stand-in", Vector3.zero, root);
            var hip = Group("Bd", new Vector3(0, .95f, 0), stand);
            Box(Vector3.zero, new Vector3(.5f, .25f, .4f), joint, false, hip, PrimitiveType.Sphere);
            var tor = Group("Tor", new Vector3(0, .1f, 0), hip);
            Box(new Vector3(0, .4f, 0), new Vector3(.78f, .52f, .58f), c, false, tor, PrimitiveType.Capsule);
            Box(new Vector3(0, .34f, .2f), new Vector3(.52f, .5f, .3f), light, false, tor, PrimitiveType.Sphere);            // the belly
            StarShape(tor, new Vector3(0, .66f, .3f), .09f, accent, true);                                                  // the star on the chest
            Box(new Vector3(0, .86f, 0), new Vector3(.42f, .03f, .42f), joint, false, tor, PrimitiveType.Cylinder);         // the collar
            foreach (int s in new[] { 1, -1 }) Box(new Vector3(s * .4f, .8f, 0), new Vector3(.3f, .2f, .32f), accent * .8f, false, tor, PrimitiveType.Sphere);   // glam shoulder pads
            Box(new Vector3(0, .93f, 0), new Vector3(.14f, .07f, .14f), joint, false, tor, PrimitiveType.Cylinder);         // the neck
            foreach (int s in new[] { 1, -1 })
            {
                Box(new Vector3(s * .27f, .36f, .27f), new Vector3(.015f, .42f, .02f), deep, false, tor);                  // the belly panel's seams
                for (int r = 0; r < 3; r++) Box(new Vector3(s * .43f, .72f + r * .05f, .1f - r * .05f), Vector3.one * .03f, new Color(.75f, .75f, .8f), false, tor, PrimitiveType.Sphere);   // rivets on the pads
            }
            var pack = Box(new Vector3(0, .45f, -.3f), new Vector3(.42f, .44f, .12f), joint, false, tor);                     // the speaker pack on its back
            for (int k = 0; k < 5; k++) Box(new Vector3(0, .3f + k * .07f, -.365f), new Vector3(.34f, .02f, .01f), black, false, tor);
            Box(new Vector3(.15f, .62f, -.365f), new Vector3(.03f, .03f, .01f), new Color(1f, .2f, .2f), false, tor, PrimitiveType.Sphere, true);
            Box(new Vector3(0, -.03f, 0), new Vector3(.8f, .04f, .62f), black, false, tor, PrimitiveType.Cylinder);         // the belt
            StarShape(tor, new Vector3(0, -.03f, .31f), .06f, new Color(1f, .85f, .3f), true);                              // its buckle
            var head = Group("H", new Vector3(0, .75f, 0), tor);
            Box(new Vector3(0, .25f, 0), new Vector3(.6f, .55f, .55f), c, false, head, PrimitiveType.Sphere);
            Box(new Vector3(0, .14f, .2f), new Vector3(.36f, .22f, .26f), light, false, head, PrimitiveType.Sphere);          // the muzzle
            Box(new Vector3(0, .22f, .33f), new Vector3(.1f, .07f, .07f), black, false, head, PrimitiveType.Sphere);          // the nose
            Box(new Vector3(0, .07f, .2f), new Vector3(.28f, .06f, .2f), new Color(.1f, .02f, .03f), false, head);              // inside the mouth
            for (int t = 0; t < 4; t++) Box(new Vector3(-.09f + t * .06f, .095f, .29f), new Vector3(.04f, .04f, .02f), new Color(.95f, .93f, .86f), false, head);   // the top teeth
            foreach (int s in new[] { 1, -1 })
            {
                var lid = Box(new Vector3(s * .12f, .37f, .27f), new Vector3(.17f, .08f, .11f), c, false, head, PrimitiveType.Sphere); lid.transform.localRotation = Quaternion.Euler(0, 0, s * -8f);   // heavy eyelids
                Box(new Vector3(s * .16f, .11f, .25f), new Vector3(.13f, .1f, .1f), light, false, head, PrimitiveType.Sphere);   // cheek fluff
                Box(new Vector3(s * .12f, .32f, .24f), new Vector3(.16f, .16f, .1f), black, false, head, PrimitiveType.Sphere);   // the eye sockets
                var brow = Box(new Vector3(s * .12f, .43f, .25f), new Vector3(.15f, .03f, .04f), deep, false, head); brow.transform.localRotation = Quaternion.Euler(0, 0, s * -12f);
            }
            var jaw = Group("J", new Vector3(0, .1f, 0), head);
            Box(new Vector3(0, 0, .2f), new Vector3(.32f, .08f, .26f), light, false, jaw);
            for (int t = 0; t < 4; t++) Box(new Vector3(-.09f + t * .06f, .045f, .3f), new Vector3(.04f, .04f, .02f), new Color(.95f, .93f, .86f), false, jaw);   // teeth
            Box(new Vector3(0, -.01f, .31f), new Vector3(.3f, .03f, .04f), deep, false, jaw);   // the lower lip
            var al = Group("AL", new Vector3(.45f, .6f, 0), tor); Limb(al, c, light, accent, joint, true);
            var ar = Group("AR", new Vector3(-.45f, .6f, 0), tor); Limb(ar, c, light, accent, joint, true);
            var ll = Group("LL", new Vector3(.18f, 0, 0), hip); Limb(ll, deep, light, accent, joint, false);
            var lr = Group("LR", new Vector3(-.18f, 0, 0), hip); Limb(lr, deep, light, accent, joint, false);
            BandLook(d.id, head, tor, al, ar, c, light, accent);
            // forearms: everything below the elbow moves to a "Fore" joint so the band can bend its elbows (NMBand.cs)
            foreach (var arm in new[] { al, ar })
            {
                var fore = Group("Fore", new Vector3(0, -.42f, 0), arm);
                var move = new List<Transform>();
                foreach (Transform ch in arm) if (ch != fore && ch.localPosition.y < -.45f) move.Add(ch);
                foreach (var ch in move) ch.SetParent(fore, true);
            }
            botTfs.Add(root);
            botParts.AddRange(new[] { hip, tor, head, jaw, al, ar, ll, lr });
            foreach (int s in new[] { 1, -1 })
            {
                var g = Box(new Vector3(s * .12f, .32f, .26f), Vector3.one * .1f, Color.white, false, head, PrimitiveType.Sphere, true);
                g.name = "Eye"; botEyes.Add(g.GetComponent<Renderer>());
            }
        }

        // an arm (from the shoulder) or a leg (from the hip), hanging down: upper, a metal joint, lower, then a hand or a boot
        void Limb(Transform g, Color c, Color light, Color accent, Color joint, bool arm)
        {
            if (arm)
            {
                Box(new Vector3(0, -.2f, 0), new Vector3(.17f, .2f, .17f), c, false, g, PrimitiveType.Capsule);
                Box(new Vector3(0, -.42f, 0), new Vector3(.15f, .15f, .15f), joint, false, g, PrimitiveType.Sphere);
                Box(new Vector3(0, -.6f, 0), new Vector3(.16f, .18f, .16f), c, false, g, PrimitiveType.Capsule);
                Box(new Vector3(0, -.74f, 0), new Vector3(.18f, .03f, .18f), accent, false, g, PrimitiveType.Cylinder);   // a wristband
                Box(new Vector3(0, -.84f, .02f), new Vector3(.18f, .16f, .14f), light, false, g, PrimitiveType.Sphere);   // the palm
                for (int f = 0; f < 4; f++) Box(new Vector3(-.06f + f * .04f, -.95f, .03f), new Vector3(.035f, .055f, .035f), light, false, g, PrimitiveType.Capsule);   // fingers
                var thumb = Box(new Vector3(0, -.84f, .11f), new Vector3(.04f, .06f, .04f), light, false, g, PrimitiveType.Capsule); thumb.transform.localRotation = Quaternion.Euler(50, 0, 0);
                return;
            }
            Box(new Vector3(0, -.22f, 0), new Vector3(.22f, .22f, .22f), c, false, g, PrimitiveType.Capsule);
            Box(new Vector3(0, -.47f, 0), new Vector3(.18f, .18f, .18f), joint, false, g, PrimitiveType.Sphere);
            Box(new Vector3(0, -.47f, .08f), new Vector3(.16f, .14f, .08f), accent * .7f, false, g, PrimitiveType.Sphere);   // a knee pad
            Box(new Vector3(0, -.68f, 0), new Vector3(.2f, .2f, .2f), c, false, g, PrimitiveType.Capsule);
            Box(new Vector3(0, -.8f, .05f), new Vector3(.25f, .025f, .35f), new Color(.75f, .75f, .8f), false, g);   // the boot's buckle strap
            StarShape(g, new Vector3(0, -.84f, .225f), .045f, Color.white, true);
            Box(new Vector3(0, -.84f, .05f), new Vector3(.24f, .12f, .34f), accent * .85f, false, g);                     // a platform boot
            Box(new Vector3(0, -.92f, .05f), new Vector3(.26f, .07f, .37f), new Color(.92f, .9f, .86f), false, g);        // its sole
        }

        // who plays what: ears, hair and hats, and an instrument (original designs: a glam-rock band)
        void BandLook(string id, Transform head, Transform tor, Transform al, Transform ar, Color c, Color light, Color accent)
        {
            var black = new Color(.06f, .06f, .07f); var gold = new Color(1f, .82f, .3f); var pink = new Color(1f, .5f, .7f);
            switch (id)
            {
                case "mopsy":   // tall ears, a bass guitar
                    foreach (int s in new[] { 1, -1 })
                    {
                        var ear = Box(new Vector3(s * .13f, .66f, -.02f), new Vector3(.12f, .3f, .07f), c, false, head, PrimitiveType.Capsule); ear.transform.localRotation = Quaternion.Euler(0, 0, s * -12f);
                        var inner = Box(new Vector3(s * .135f, .66f, .015f), new Vector3(.06f, .22f, .02f), pink, false, head, PrimitiveType.Capsule); inner.transform.localRotation = Quaternion.Euler(0, 0, s * -12f);
                    }
                    Guitar(tor, new Vector3(0, .3f, .45f), new Vector3(0, 0, 35f), new Color(.2f, .45f, .9f), 0, 1.1f);
                    Strap(tor);
                    Box(new Vector3(0, -.05f, -.26f), new Vector3(.2f, .2f, .2f), light, false, tor.parent, PrimitiveType.Sphere);   // a pom-pom tail
                    foreach (int s in new[] { 1, -1 }) Box(new Vector3(s * .025f, .07f, .31f), new Vector3(.045f, .07f, .02f), Color.white, false, head);   // buck teeth
                    break;
                case "thump":   // round ears, a sweatband, drumsticks
                    foreach (int s in new[] { 1, -1 }) Box(new Vector3(s * .23f, .47f, 0), new Vector3(.17f, .17f, .08f), c, false, head, PrimitiveType.Sphere);
                    Box(new Vector3(0, .4f, 0), new Vector3(.62f, .05f, .57f), accent, false, head, PrimitiveType.Cylinder);
                    foreach (var arm in new[] { al, ar }) { var st = Box(new Vector3(0, -.86f, .18f), new Vector3(.03f, .2f, .03f), new Color(.85f, .7f, .45f), false, arm, PrimitiveType.Cylinder); st.transform.localRotation = Quaternion.Euler(70, 0, 0); st.name = "Drumstick"; }
                    foreach (int s in new[] { 1, -1 }) Box(new Vector3(s * .23f, .47f, .03f), new Vector3(.09f, .09f, .03f), light, false, head, PrimitiveType.Sphere);   // inner ears
                    StarShape(head, new Vector3(0, .41f, .29f), .05f, Color.white, true);   // a star on the sweatband
                    foreach (int s in new[] { 1, -1 }) Box(new Vector3(s * .1f, .74f, .26f), new Vector3(.08f, .06f, .04f), black, false, tor);   // a bow tie
                    Box(new Vector3(0, .74f, .27f), new Vector3(.04f, .04f, .04f), black, false, tor, PrimitiveType.Sphere);
                    break;
                case "crank":   // pointed ears, star shades pushed up, a star guitar
                    foreach (int s in new[] { 1, -1 }) { var ear = Box(new Vector3(s * .2f, .5f, 0), new Vector3(.15f, .15f, .06f), c, false, head); ear.transform.localRotation = Quaternion.Euler(0, 0, 45); }
                    foreach (int s in new[] { 1, -1 }) StarShape(head, new Vector3(s * .12f, .5f, .22f), .08f, accent, true);
                    Box(new Vector3(0, .5f, .22f), new Vector3(.08f, .015f, .015f), black, false, head);
                    foreach (int s in new[] { 1, -1 }) for (int w = 0; w < 2; w++) { var wh = Box(new Vector3(s * .25f, .17f + w * .04f, .28f), new Vector3(.16f, .006f, .006f), black, false, head); wh.transform.localRotation = Quaternion.Euler(0, s * 15f, s * (w == 0 ? -8f : 8f)); }   // whiskers
                    for (int k = 0; k < 3; k++) { var tl = Box(new Vector3(0, .05f + k * .15f, -.3f - k * .08f), new Vector3(.09f, .1f, .09f), c, false, tor.parent, PrimitiveType.Capsule); tl.transform.localRotation = Quaternion.Euler(-30 - k * 20, 0, 0); }   // a curling tail
                    Guitar(tor, new Vector3(0, .32f, .45f), new Vector3(0, 0, 30f), new Color(.9f, .15f, .2f), 1);
                    Strap(tor);
                    break;
                case "drip":   // a crest, a scarf, a microphone
                    for (int k = 0; k < 4; k++) { var fin = Box(new Vector3(0, .5f + k * .02f, .12f - k * .1f), new Vector3(.04f, .16f - k * .02f, .1f), accent, false, head); fin.transform.localRotation = Quaternion.Euler(-20 + k * 10, 0, 0); }
                    Box(new Vector3(0, .88f, 0), new Vector3(.48f, .06f, .48f), accent, false, tor, PrimitiveType.Cylinder);
                    Box(new Vector3(.12f, .7f, .27f), new Vector3(.1f, .3f, .03f), accent, false, tor);
                    foreach (var arm in new[] { al, ar }) { var ef = Box(new Vector3(0, -.42f, -.1f), new Vector3(.03f, .12f, .1f), accent, false, arm); ef.transform.localRotation = Quaternion.Euler(-30, 0, 0); }   // fins on the elbows
                    for (int t = 0; t < 5; t++) Box(new Vector3(-.1f + t * .05f, .085f, .3f), new Vector3(.025f, .05f, .02f), Color.white, false, head);   // sharp teeth
                    { var mic = Group("Mic", new Vector3(0, -.86f, .14f), ar); Box(Vector3.zero, new Vector3(.04f, .1f, .04f), black, false, mic, PrimitiveType.Cylinder); Box(new Vector3(0, .12f, 0), new Vector3(.08f, .08f, .08f), new Color(.7f, .7f, .74f), false, mic, PrimitiveType.Sphere); }
                    break;
                case "rattle":   // a mohawk, a keytar
                    for (int k = 0; k < 5; k++) { var sp = Box(new Vector3(0, .52f + Mathf.Sin(k * .7f) * .03f, .18f - k * .1f), new Vector3(.03f, .13f, .1f), pink, false, head); sp.transform.localRotation = Quaternion.Euler(45, 0, 0); }
                    Guitar(tor, new Vector3(0, .28f, .47f), new Vector3(0, 0, 20f), new Color(.95f, .95f, .98f), 2);
                    Strap(tor);
                    for (int k = 0; k < 4; k++) { var tl = Box(new Vector3(0, -.1f - k * .12f, -.32f - k * .12f), new Vector3(.12f - k * .02f, .12f, .12f - k * .02f), c, false, tor.parent, PrimitiveType.Capsule); tl.transform.localRotation = Quaternion.Euler(-50, 0, 0); }   // a long tail
                    for (int k = 0; k < 4; k++) { var bs = Box(new Vector3(0, .2f + k * .17f, -.37f), new Vector3(.03f, .1f, .08f), pink, false, tor); bs.transform.localRotation = Quaternion.Euler(-30, 0, 0); }   // spikes down the back
                    break;
                case "honk":   // a beak, a top hat, a tambourine
                    Box(new Vector3(0, .17f, .36f), new Vector3(.18f, .08f, .2f), new Color(1f, .6f, .15f), false, head, PrimitiveType.Sphere);
                    Box(new Vector3(0, .52f, 0), new Vector3(.42f, .02f, .42f), black, false, head, PrimitiveType.Cylinder);
                    Box(new Vector3(0, .68f, 0), new Vector3(.28f, .16f, .28f), black, false, head, PrimitiveType.Cylinder);
                    Box(new Vector3(0, .56f, 0), new Vector3(.29f, .03f, .29f), accent, false, head, PrimitiveType.Cylinder);
                    for (int k = 0; k < 3; k++) { var tf = Box(new Vector3(.08f - k * .08f, .5f, -.2f), new Vector3(.04f, .1f, .04f), light, false, head, PrimitiveType.Capsule); tf.transform.localRotation = Quaternion.Euler(-40, 0, (k - 1) * 20f); }   // feather tufts
                    foreach (int s in new[] { 1, -1 }) Box(new Vector3(s * .1f, .74f, .26f), new Vector3(.08f, .06f, .04f), accent, false, tor);   // a bow tie
                    foreach (var arm in new[] { al, ar }) for (int k = 0; k < 3; k++) Box(new Vector3(0, -.3f - k * .14f, -.1f), new Vector3(.04f, .14f, .12f), light, false, arm);   // wing feathers
                    {
                        var tb = Group("Tambourine", new Vector3(0, -.86f, .16f), al); tb.localRotation = Quaternion.Euler(90, 0, 0);
                        Box(Vector3.zero, new Vector3(.26f, .025f, .26f), new Color(.85f, .65f, .35f), false, tb, PrimitiveType.Cylinder);
                        for (int k = 0; k < 5; k++) { var p = Quaternion.Euler(0, k * 72f, 0) * Vector3.forward * .13f; Box(p, new Vector3(.05f, .01f, .05f), gold, false, tb, PrimitiveType.Cylinder); }
                    }
                    break;
                case "hum":   // headphones, a glowing antenna
                    foreach (int s in new[] { 1, -1 }) { var cup = Box(new Vector3(s * .3f, .28f, 0), new Vector3(.18f, .05f, .18f), black, false, head, PrimitiveType.Cylinder); cup.transform.localRotation = Quaternion.Euler(0, 0, 90); }
                    { var band = Box(new Vector3(0, .53f, 0), new Vector3(.62f, .04f, .06f), black, false, head); }
                    Box(new Vector3(0, .65f, 0), new Vector3(.02f, .14f, .02f), new Color(.6f, .6f, .65f), false, head, PrimitiveType.Cylinder);
                    Box(new Vector3(0, .8f, 0), new Vector3(.07f, .07f, .07f), accent, false, head, PrimitiveType.Sphere, true);
                    for (int k = 0; k < 5; k++) Box(new Vector3(-.12f + k * .06f, .28f + (k % 3) * .04f, .35f), new Vector3(.04f, .08f + (k % 3) * .06f, .01f), NEON[k % NEON.Length], false, tor, PrimitiveType.Cube, true);   // a light-up meter on the belly
                    { var mb = Box(new Vector3(.22f, .12f, .2f), new Vector3(.015f, .25f, .015f), black, false, head, PrimitiveType.Cylinder); mb.transform.localRotation = Quaternion.Euler(70, -30, 0); Box(new Vector3(.12f, .05f, .33f), new Vector3(.04f, .04f, .04f), black, false, head, PrimitiveType.Sphere); }   // the headset mic
                    break;
            }
        }

        // a guitar strap across the chest, from the left shoulder to the right hip
        void Strap(Transform tor)
        {
            var st = Box(new Vector3(0, .42f, .3f), new Vector3(.06f, .85f, .02f), new Color(.08f, .07f, .08f), false, tor);
            st.transform.localRotation = Quaternion.Euler(0, 0, -38f);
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
            AttachLookModels();   // your arcade cabinet and monitor models (NMLook.cs)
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
            if (BandUpdate(b)) { BandPerform(b); return; }   // home on the stage: playing (NMBand.cs)
            BandRelax(b);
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
