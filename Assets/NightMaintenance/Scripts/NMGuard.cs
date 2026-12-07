using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // The guard model from the Security Guard Studio (one rigged .glb per gender, every piece of gear its own named mesh).
    // A GuardLook says what's worn and in which colours. It's 18 bytes, so it rides along in the network messages, and
    // every player's guard looks the same on every screen. GuardRig wraps one instance of the model: it switches the
    // parts on and off by name (the same rules as the studio), colours the materials, and poses the bones each frame
    // (idle, walk, run, crouch, sit, flashlight up), ported from the studio's procedural animation.
    public class GuardLook
    {
        public byte gender;                 // 0 male, 1 female
        public byte hair;                   // index into HAIR[gender]
        public byte beard = 1;              // BEARDS (male only)
        public byte head = 1;               // HEADS: none, cap, beanie, headset
        public byte sleeves;                // 0 long, 1 short
        public byte vest;                   // 0 none, 1 tactical, 2 hi-vis
        public byte outer;                  // 0 none, 1 jacket, 2 raincoat
        public byte trousers;               // 0 cargo, 1 jeans
        public byte belt = 1;               // 0 minimal, 1 standard, 2 full
        public byte gear = G_RADIO;         // G_* bits
        public byte cSkin = 1, cHair = 1, cEyes, cShirt, cTrousers, cCap, cOuter;

        public const byte G_TIE = 1, G_GLOVES = 2, G_LANYARD = 4, G_RADIO = 8, G_MIC = 16, G_CAM = 32, G_SHADES = 64;
        public static readonly string[][] HAIR = { new[] { "buzz", "curly", "slick" }, new[] { "bob", "ponytail", "braid", "bun", "crop" } };
        public static readonly string[] BEARDS = { "none", "stubble", "goatee", "chinstrap", "full" };
        public static readonly string[] HEADS = { "none", "cap", "beanie", "headset" };

        // colour choices (the first two of each clothing palette are free; skin, hair and eye colour are always free)
        public static readonly string[] SKIN = { "#f3d0b8", "#e2a688", "#c98a68", "#a86a48", "#7a4a30", "#4e2e1e" };
        public static readonly string[] HAIRC = { "#3d2718", "#1a1410", "#6a4428", "#a8743a", "#d8b070", "#8a8a8a", "#e8e4dc", "#8a2a1e" };
        public static readonly string[] EYES = { "#5a3a22", "#2a62c4", "#3a7a3a", "#6a6a6a", "#1a1a1a" };
        public static readonly string[] SHIRT = { "#d5dbe2", "#ffffff", "#b8c8e8", "#2a3448", "#c8b89a", "#3a3a3a", "#8a2a2a", "#2a5a3a" };
        public static readonly string[] TROUSERS = { "#1d2331", "#2a2a2a", "#3a3a30", "#5a4a38", "#3a4a5a", "#4a2a2a" };
        public static readonly string[] CAPC = { "#22304d", "#1a1a1a", "#8a1a1a", "#2a4a2a", "#c8a040", "#e8e8e8" };
        public static readonly string[] OUTERC = { "#1f2328", "#22304d", "#4a3a2a", "#2a3a2a", "#8a1a1a", "#c8a020" };

        public bool Has(byte g) => (gear & g) != 0;
        public string HairStyle => HAIR[gender % 2][hair % HAIR[gender % 2].Length];

        // body shape: -100..100 each (0 = the model as made). Height scales the whole guard, build the shoulders' width,
        // weight the body's depth (and a little width).
        public sbyte height, build, weight;
        public float HeightMul => 1f + height / 100f * 0.08f;                 // ±8%
        public Vector3 BodyScale
        {
            get { float h = HeightMul, b = 1f + build / 100f * 0.14f, wt = 1f + weight / 100f * 0.16f; return new Vector3(h * b * (1f + (wt - 1f) * 0.4f), h, h * wt); }
        }

        public byte[] Pack() => new[] { gender, hair, beard, head, sleeves, vest, outer, trousers, belt, gear, cSkin, cHair, cEyes, cShirt, cTrousers, cCap, cOuter, (byte)0, (byte)height, (byte)build, (byte)weight };
        public const int PACKED = 21;
        public void Unpack(byte[] b)
        {
            if (b == null || b.Length < 18) return;   // (saves from before the body sliders have 18 bytes)
            if (b.Length >= 21) { height = Clamp100(b[18]); build = Clamp100(b[19]); weight = Clamp100(b[20]); } else height = build = weight = 0;
            gender = (byte)(b[0] % 2); hair = b[1]; beard = (byte)(b[2] % BEARDS.Length); head = (byte)(b[3] % HEADS.Length); sleeves = (byte)(b[4] % 2);
            vest = (byte)(b[5] % 3); outer = (byte)(b[6] % 3); trousers = (byte)(b[7] % 2); belt = (byte)(b[8] % 3); gear = b[9];
            cSkin = b[10]; cHair = b[11]; cEyes = b[12]; cShirt = b[13]; cTrousers = b[14]; cCap = b[15]; cOuter = b[16];
        }
        static sbyte Clamp100(byte v) => (sbyte)Mathf.Clamp((sbyte)v, -100, 100);
        public GuardLook Clone() { var g = new GuardLook(); g.Unpack(Pack()); return g; }
        public bool Same(GuardLook o) { var a = Pack(); var b = o.Pack(); for (int i = 0; i < PACKED; i++) if (a[i] != b[i]) return false; return true; }
        public string Save() => System.Convert.ToBase64String(Pack());
        public static GuardLook Load(string s)
        {
            var g = new GuardLook();
            try { if (!string.IsNullOrEmpty(s)) g.Unpack(System.Convert.FromBase64String(s)); } catch { }
            return g;
        }
    }

    public class GuardRig
    {
        public Transform root;
        readonly Dictionary<string, List<Renderer>> parts = new Dictionary<string, List<Renderer>>();
        readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        readonly Dictionary<Renderer, string[]> matNames = new Dictionary<Renderer, string[]>();
        Transform hips; float hipY = 0.9f;
        bool female; string tailPre; float[] tailBase;
        GuardLook shown;
        public bool holdTorch;
        float phase, blinkT = 2f, blink, speedS;
        Vector3 lastPos; bool hasLast;
        static readonly Dictionary<string, Texture2D> decals = new Dictionary<string, Texture2D>();

        public static void SetDecals(Texture2D capBadge, Texture2D nameTab, Texture2D shield, Texture2D flag, Texture2D idCard, Texture2D backText)
        {
            decals["capBadge"] = capBadge; decals["nameTab"] = nameTab; decals["shieldPatch"] = shield;
            decals["flag"] = flag; decals["idCard"] = idCard; decals["backText"] = backText;
        }

        // model: the imported .glb (male or female). Returns null if there's no model.
        public static GuardRig Make(GameObject model, bool isFemale, Transform parent, string name)
        {
            if (model == null) return null;
            var go = Object.Instantiate(model, parent, false);
            go.name = name;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            foreach (var a in go.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            foreach (var a in go.GetComponentsInChildren<Animation>(true)) a.enabled = false;
            var g = new GuardRig { root = go.transform, female = isFemale };
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (!g.bones.ContainsKey(t.name)) g.bones[t.name] = t;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                // the renderer sits on the glTF node (or on a child of it when a mesh has several parts)
                string key = r.gameObject.name;
                if (!PartKnown(key) && r.transform.parent != null) key = r.transform.parent.name;
                if (!g.parts.TryGetValue(key, out var list)) g.parts[key] = list = new List<Renderer>();
                list.Add(r);
                var sm = r.sharedMaterials; var names = new string[sm.Length];
                for (int i = 0; i < sm.Length; i++) names[i] = sm[i] != null ? sm[i].name.Replace(" (Instance)", "") : "";
                g.matNames[r] = names;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
            }
            g.hips = g.Bone("hips");
            if (g.hips != null) g.hipY = g.hips.localPosition.y;
            return g;
        }

        static bool PartKnown(string n) => n.Length > 0 && !n.StartsWith("Primitive");
        Transform Bone(string n) => bones.TryGetValue(n, out var t) ? t : null;
        public Transform BoneT(string n) => Bone(n);   // (role gear, NMRoleGear.cs)
        public int PartLayer { get { foreach (var l in parts.Values) foreach (var r in l) if (r != null) return r.gameObject.layer; return 0; } }

        public void Destroy() { if (root != null) Object.Destroy(root.gameObject); foreach (var m in mats.Values) Object.Destroy(m); mats.Clear(); }

        // ---- the look ----
        public void Apply(GuardLook L)
        {
            if (shown != null && shown.Same(L)) return;
            shown = L.Clone();
            if (root != null) root.localScale = L.BodyScale;   // height / build / weight sliders
            bool fem = female, hat = L.head == 1 || L.head == 2;
            string hs = L.HairStyle;
            bool vestOn = L.vest != 0, outerJ = L.outer != 0;
            string j = outerJ ? "j" : "";
            string layer = vestOn ? (outerJ ? "vestj" : "vest") : (outerJ ? "jacket" : "shirt");
            string sleeve = outerJ ? "jacket" : "shirt";
            var show = new HashSet<string> { "body", "head_mesh", "boots", "boot_soles", "belt", "buckle", "buckle_inner", "mouth_inside", "teeth", "tongue" };
            foreach (var S in new[] { "L", "R" }) foreach (var p in new[] { "eyeball_", "iris_", "pupil_", "eyeglint_", "eyelid_", "lowerlid_", "lashes_", "eyebrow_" }) show.Add(p + S);
            show.Add("hair_" + hs + (hat ? "_hat" : ""));
            tailPre = null;
            if (hs == "ponytail" || hs == "braid")
            {
                show.Add("hair_" + hs + "_tail"); show.Add("hair_" + hs + "_tie");
                tailPre = hs == "ponytail" ? "hair_tail_" : "braid_";
                tailBase = hs == "ponytail" ? new[] { 0.75f, -0.3f, -0.14f } : new[] { 0.3f, -0.08f, -0.04f };
            }
            if (!fem && L.beard != 0) show.Add("beard_" + GuardLook.BEARDS[L.beard]);
            if (L.head == 1) { show.Add("cap"); show.Add("cap_badge"); }
            if (L.head == 2) { show.Add("beanie"); show.Add("beanie_patch"); }
            if (L.head == 3) show.Add("headset");
            show.Add(L.sleeves == 1 ? "shirt_short" : "shirt_long");
            if (L.Has(GuardLook.G_TIE)) show.Add("tie");
            show.Add(L.trousers == 0 ? "trousers_cargo" : "trousers_jeans");
            if (L.belt != 0) show.Add("pouches_standard");
            if (L.belt == 2) { show.Add("pouches_full"); show.Add("baton"); show.Add("baton_ring"); }
            if (L.vest == 1) show.Add("vest_tactical" + j);
            if (L.vest == 2) { show.Add("vest_hivis" + j); show.Add("vest_bands" + j); }
            if (outerJ) show.Add("jacket");
            if (L.Has(GuardLook.G_GLOVES)) show.Add("gloves");
            if (vestOn || outerJ) show.Add("backtext_" + (vestOn ? (outerJ ? "vestj" : "vest") : "jacket"));
            show.Add("badge_" + layer); show.Add("nametab_" + layer);
            show.Add("patch_flag_" + sleeve); show.Add("patch_shieldPatch_" + sleeve);
            if (L.Has(GuardLook.G_LANYARD)) foreach (var p in new[] { "lanyard_cord_", "idcard_", "idcard_face_", "idcard_clip_" }) show.Add(p + layer);
            if (L.Has(GuardLook.G_RADIO)) show.Add("radio");
            if (L.Has(GuardLook.G_CAM)) foreach (var p in new[] { "bodycam_", "bodycam_lens_", "bodycam_led_" }) show.Add(p + layer);
            if (L.Has(GuardLook.G_MIC)) foreach (var p in new[] { "mic_", "mic_cord_" }) show.Add(p + layer);
            if (L.Has(GuardLook.G_SHADES)) { show.Add("sunglasses_lens"); show.Add("sunglasses_frame"); }
            foreach (var kv in parts)
            {
                bool on = show.Contains(kv.Key) || ((kv.Key == "flashlight" || kv.Key == "flashlight_lens") && holdTorch);
                foreach (var r in kv.Value) r.enabled = on;
            }
            Colour(L);
        }

        // ---- materials: one set per guard, named like the studio's ----
        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }
        static string Pick(string[] pal, byte i) => pal[i % pal.Length];

        Material M(string name)
        {
            if (mats.TryGetValue(name, out var m)) return m;
            bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            var sh = srp ? Shader.Find("Universal Render Pipeline/Lit") : null;
            if (sh == null) sh = Shader.Find("Standard");
            m = new Material(sh) { name = "Guard " + name };
            mats[name] = m;
            if (decals.TryGetValue(name, out var tex) && tex != null)
            {
                m.mainTexture = tex; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                // cut out the transparent edges (the patches and the back text are shaped)
                m.SetFloat("_Cutoff", 0.5f); if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 1f);
                if (m.HasProperty("_Mode")) m.SetFloat("_Mode", 1f);
                m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = 2450;
            }
            return m;
        }

        void Set(string name, Color c, float smooth = 0.3f, float metal = 0f, float glow = 0f)
        {
            var m = M(name);
            m.color = c; if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (glow > 0) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * glow); }
        }

        void Colour(GuardLook L)
        {
            Color skin = Hex(Pick(GuardLook.SKIN, L.cSkin)), hair = Hex(Pick(GuardLook.HAIRC, L.cHair)), cap = Hex(Pick(GuardLook.CAPC, L.cCap)), outer = Hex(Pick(GuardLook.OUTERC, L.cOuter));
            foreach (var n in new[] { "skin", "face", "skin_lid" }) Set(n, skin, 0.4f);
            Set("hair", hair, 0.4f); Set("brow", hair * 0.8f, 0.3f); Set("stubble", Color.Lerp(skin, hair, 0.35f), 0.1f);
            Set("iris", Hex(Pick(GuardLook.EYES, L.cEyes)), 0.8f); Set("sclera", Hex("#f4f1ec"), 0.8f); Set("pupil", Hex("#0b0b0c"), 0.8f);
            Set("glint", Color.white, 0.9f, 0, 1f); Set("lash", Hex("#161112")); Set("mouth", Hex("#4a1c1a"), 0.1f); Set("teeth", Hex("#f6f2ea"), 0.6f); Set("tongue", Hex("#c0605a"), 0.4f);
            Set("shirt", Hex(Pick(GuardLook.SHIRT, L.cShirt)), 0.2f); Set("trousers", Hex(Pick(GuardLook.TROUSERS, L.cTrousers)), 0.15f);
            Set("cap", cap, 0.2f); Set("beanie", cap, 0.05f); Set("tie", cap * 0.55f, 0.5f);
            Set("jacket", outer, L.outer == 2 ? 0.75f : 0.4f); Set("poncho", outer, 0.75f);
            Set("boot", Hex("#2c2d30"), 0.5f); Set("sole", Hex("#141516"), 0.1f); Set("belt", Hex("#2a2220"), 0.5f);
            Set("leather", Hex("#2b2a2c"), 0.45f); Set("leather_dark", Hex("#1c1715"), 0.45f);
            Set("metal", Hex("#d9dce1"), 0.75f, 1f); Set("black", Hex("#1c1d20"), 0.55f); Set("torch", Hex("#222427"), 0.65f, 0.6f);
            Set("lens", Hex("#fff6dc"), 0.9f, 0, holdTorch ? 2.5f : 0.3f); Set("lens_dark", Hex("#0e1013"), 0.92f, 0.5f); Set("red", Hex("#ff2a2a"), 0.5f, 0, 1.2f);
            Set("headset", Hex("#1d1f22"), 0.6f); Set("shades", Hex("#15181c"), 0.94f, 0.6f); Set("frame", Hex("#c8a96a"), 0.75f, 1f);
            Set("vest_tac", Hex("#25272a"), 0.25f); Set("vest_hi", Hex("#cfe61c"), 0.35f, 0, 0.15f); Set("reflect", Hex("#d4d7db"), 0.72f, 0.5f);
            Set("glove", Hex("#1b1c1f"), 0.5f); Set("lanyard", Hex("#2a62c4"), 0.3f); Set("white", Hex("#f4f4f2"), 0.6f);
            foreach (var n in new[] { "capBadge", "nameTab", "shieldPatch", "flag", "idCard" }) Set(n, Color.white, 0.25f);
            Set("backText", L.vest == 2 ? Hex("#1b1c1e") : Hex("#ececec"), 0.25f);
            // fine detail on the cloth, leather and skin: weave, denim, grain, knit, pores (NMGuardCloth.cs)
            foreach (var n in new[] { "shirt", "trousers", "cap", "tie", "jacket", "vest_tac", "vest_hi", "boot", "belt", "leather", "glove", "beanie", "skin", "face", "skin_lid" })
                GuardCloth.Apply(M(n), GuardCloth.For(n, L));
            foreach (var kv in matNames)
            {
                var arr = new Material[kv.Value.Length];
                for (int i = 0; i < arr.Length; i++) arr[i] = M(kv.Value[i].Length > 0 ? kv.Value[i] : "white");
                kv.Key.sharedMaterials = arr;
            }
        }

        // ---- the pose (every frame) ----
        public enum Mode { Stand, Sit, Down }
        // what's in the guard's hands (NMBody.cs decides it from the job, the carried item or the station they're at)
        public enum Hold : byte { None, Mop, Scrub, Bag, Tub, Item, Pizza, Dough, Screw, Reach, Wash, Sort }
        Hold holding; Color itemCol = Color.white;
        readonly Dictionary<string, Transform> props = new Dictionary<string, Transform>();

        // your own guard: the head (hair, hats, face) goes on a layer your camera skips, so you see your body but never the inside of your head
        int propLayer;
        public void SetHeadLayer(int layer) => SetLayers(layer, 0);
        // head and body separately (in a hands-on task your camera leaves your head, so your whole body steps out of your own view)
        public void SetLayers(int layer, int bodyLayer)
        {
            propLayer = bodyLayer;
            foreach (var p in props.Values) if (p != null) p.gameObject.layer = bodyLayer;
            foreach (var kv in parts)
            {
                string n = kv.Key;
                bool head = n == "head_mesh" || n.StartsWith("hair_") || n.StartsWith("beard_") || n.StartsWith("eye") || n.StartsWith("iris_") || n.StartsWith("pupil_")
                    || n.StartsWith("lowerlid_") || n.StartsWith("lashes_") || n.StartsWith("cap") || n.StartsWith("beanie") || n == "headset" || n.StartsWith("sunglasses_")
                    || n == "mouth_inside" || n == "teeth" || n == "tongue";
                foreach (var r in kv.Value) r.gameObject.layer = head ? layer : bodyLayer;
            }
        }

        // your own view's copy: no head (you'd see inside it) and no arms (your floating hands do the arm work)
        public void HideForView()
        {
            foreach (var n in new[] { "head", "shoulder_L", "shoulder_R" }) { var b = Bone(n); if (b != null) b.localScale = Vector3.one * 0.0001f; }
        }

        // ---- hands on a hands-on task: the arms reach the real grip points (two-bone IK after the pose) ----
        byte grip; Vector3 gR, gL, gAim;
        public void SetGrip(byte bits, Vector3 right, Vector3 left, Vector3 aim) { grip = bits; gR = right; gL = left; gAim = aim; }

        // worldPos: where this guard is now (its speed is measured from it). crouch / run / torch from the player's state.
        public void Pose(Vector3 worldPos, bool crouch, bool run, bool torch, Mode mode, float dt, Hold hold = Hold.None, Color item = default)
        {
            holding = hold; if (item.a > 0) itemCol = item;
            if (root == null) return;
            if (torch != holdTorch) { holdTorch = torch; if (shown != null) { var s = shown; shown = null; Apply(s); } }
            float sp = 0;
            if (hasLast && dt > 0) { var d = worldPos - lastPos; d.y = 0; sp = Mathf.Min(d.magnitude / dt, 8f); if (d.magnitude > 3f) sp = 0; }
            lastPos = worldPos; hasLast = true;
            speedS = Mathf.Lerp(speedS, sp, 1 - Mathf.Exp(-10f * dt));
            float t = Time.time;
            var P = new Dictionary<string, float>();
            float G(string k) => P.TryGetValue(k, out var v) ? v : 0f;
            void S(string k, float v) => P[k] = v;
            // the studio's base pose: neutral face, a loose hand curl
            S("lid", -0.48f); S("cuL", 0.45f); S("cuR", 0.45f);
            float walk = Mathf.Clamp01(speedS / 1.2f);
            phase += speedS * dt * (2 * Mathf.PI / (run ? 3.4f : 2.6f));   // one full stride (two steps) every 2.6 m walking
            // idle: breathing and a slow weight shift
            float w8 = 2 * Mathf.PI / 8f, br = Mathf.Sin(t * w8 * 2), sh = Mathf.Sin(t * w8) * (1 - walk);
            S("hx", 0.016f * sh); S("hrz", -0.03f * sh);
            S("sx", 0.025f + 0.012f * br); S("sz", 0.035f * sh);
            S("shLz", 0.13f + 0.012f * br); S("shRz", -0.13f - 0.012f * br); S("shLx", 0.04f); S("shRx", 0.04f);
            S("elL", -0.22f); S("elR", -0.22f);
            S("thLz", 0.06f - G("hx") / 0.9f - G("hrz")); S("thRz", -0.06f - G("hx") / 0.9f - G("hrz"));
            S("knL", 0.04f + 0.05f * Mathf.Max(0, -sh)); S("knR", 0.04f + 0.05f * Mathf.Max(0, sh));
            S("ny", 0.25f * Mathf.Sin(t * w8 * 0.7f) * (1 - walk));
            // walking / running: the studio's patrol walk, scaled by how fast the guard is going
            if (walk > 0.01f)
            {
                float a = run ? 1.35f : 1f, s1 = Mathf.Sin(phase), c1 = Mathf.Cos(phase);
                float swL = Mathf.Pow(Mathf.Max(0, c1), 1.5f), swR = Mathf.Pow(Mathf.Max(0, -c1), 1.5f);
                Blend(P, "thLx", -0.44f * a * s1, walk); Blend(P, "thRx", 0.44f * a * s1, walk);
                Blend(P, "knL", 0.1f + 0.95f * a * swL, walk); Blend(P, "knR", 0.1f + 0.95f * a * swR, walk);
                Blend(P, "hy", -0.43f * (1 - Mathf.Cos(0.44f * a * Mathf.Abs(s1))) - 0.004f * Mathf.Abs(c1), walk);
                Blend(P, "hry", -0.11f * s1, walk); Blend(P, "hrz", -0.035f * c1, walk);
                Blend(P, "sx", run ? 0.16f : 0.05f, walk); Blend(P, "sy", 0.17f * s1, walk);
                Blend(P, "shLx", 0.4f * a * s1, walk); Blend(P, "shRx", -0.4f * a * s1, walk);
                Blend(P, "shLz", 0.08f, walk); Blend(P, "shRz", -0.08f, walk);
                Blend(P, "elL", -0.28f - (run ? 0.9f : 0.3f) * Mathf.Max(0, -s1) - (run ? 0.5f : 0), walk);
                Blend(P, "elR", -0.28f - (run ? 0.9f : 0.3f) * Mathf.Max(0, s1) - (run ? 0.5f : 0), walk);
                Blend(P, "thLz", 0.03f, walk); Blend(P, "thRz", -0.03f, walk);
                Blend(P, "ny", -G("sy") * 0.7f, walk);
            }
            if (crouch && mode == Mode.Stand)
            {
                S("hy", G("hy") - 0.32f); S("thLx", G("thLx") - 1.05f); S("thRx", G("thRx") - 1.05f);
                S("knL", G("knL") + 1.55f); S("knR", G("knR") + 1.55f); S("sx", G("sx") + 0.35f); S("nx", -0.3f);
            }
            if (mode == Mode.Sit)
            {
                S("hy", -0.42f); S("hz", -0.05f); S("thLx", -1.5f); S("thRx", -1.5f); S("knL", 1.5f); S("knR", 1.5f);
                S("thLz", 0.08f); S("thRz", -0.08f); S("sx", 0.08f); S("shLx", -0.5f); S("shRx", -0.5f); S("elL", -1.1f); S("elR", -1.1f);
            }
            if (torch && mode != Mode.Down)
            {
                // the studio's "flashlight check": the right arm points the torch ahead
                S("shRx", -1.3f); S("shRz", -0.12f); S("elR", -0.12f); S("wrRx", 0.08f); S("cuR", 1.3f);
            }
            if (hold != Hold.None && mode == Mode.Stand) HoldPose(P, hold, t);
            bool gripping = grip != 0 && mode == Mode.Stand;
            if (gripping)   // the arms follow the task, not a loop: a fist round a handle, or a loose hand pressing things
            {
                bool holds = (grip & 8) != 0 || hold == Hold.Mop || hold == Hold.Scrub || hold == Hold.Wash;
                S("sy", 0); S("cuR", holds ? 1.15f : (grip & 4) != 0 ? 0.7f : 0.4f);
                if ((grip & 2) != 0) S("cuL", 1.15f);
                else { S("shLx", 0.04f); S("shLy", 0); S("shLz", 0.13f); S("elL", -0.22f); S("cuL", 0.45f); }   // the free hand rests at your side
            }
            // feet stay flat on the floor
            S("anLz", -(G("thLz") + G("hrz"))); S("anRz", -(G("thRz") + G("hrz")));
            S("anLx", -(G("thLx") + G("knL") + G("hrx"))); S("anRx", -(G("thRx") + G("knR") + G("hrx")));
            // blinking
            blinkT -= dt; if (blinkT <= 0) { blinkT = Random.Range(2.5f, 5f); blink = 1f; }
            blink = Mathf.Max(0, blink - dt / 0.16f);
            float bl = blink > 0 ? Mathf.Sin((1 - blink) * Mathf.PI) : 0;
            ApplyPose(P, bl);
            if (gripping)
            {
                // lean in towards the hands, then (if they're still out of reach) step closer
                float reach = ArmLen("R") + 0.05f;
                float Far() { var sb = Bone("shoulder_R"); if (sb == null) return 0; float d = (gR - sb.position).magnitude; if ((grip & 2) != 0) d = Mathf.Max(d, (gL - Bone("shoulder_L").position).magnitude); return d; }
                float over = Far() - reach * 0.95f;
                if (over > 0) { S("sx", G("sx") + Mathf.Clamp(over * 1.6f, 0, 0.65f)); ApplyPose(P, bl); over = Far() - reach * 0.97f; }
                if (over > 0)
                {
                    var toward = (grip & 2) != 0 ? (gR + gL) * 0.5f - root.position : gR - root.position; toward.y = 0;
                    if (toward.sqrMagnitude > 1e-4f) root.position += toward.normalized * Mathf.Min(over, 0.45f);
                }
                ReachIK("R", gR);
                if ((grip & 2) != 0) ReachIK("L", gL);
                if (realTools) PropsOff(); else GripProps(hold);   // your own task already shows the real mop / sponge / screwdriver
            }
            else
            {
                foreach (var kv in shoulderRest) if (kv.Key != null) kv.Key.localPosition = kv.Value;
                Props(mode == Mode.Stand ? hold : Hold.None, t);
            }
        }

        // ---- the arms for each job (radians, the studio's convention: shoulder x < 0 raises the arm forward) ----
        static void HoldPose(Dictionary<string, float> P, Hold h, float t)
        {
            void S(string k, float v) => P[k] = v;
            float G(string k) => P.TryGetValue(k, out var v) ? v : 0f;
            float a = Mathf.Sin(t * 3f), b = Mathf.Sin(t * 6f), c = Mathf.Cos(t * 6f);
            switch (h)
            {
                case Hold.Mop:   // both hands on the handle, sweeping side to side
                    S("sx", G("sx") + 0.25f); S("sy", 0.25f * a);
                    S("shLx", -0.75f + 0.15f * a); S("shLz", 0.25f); S("elL", -0.6f); S("cuL", 1.2f);
                    S("shRx", -0.5f - 0.15f * a); S("shRz", -0.15f); S("elR", -0.9f); S("cuR", 1.2f);
                    break;
                case Hold.Scrub:   // the brush in circles at chest height
                    S("sx", G("sx") + 0.12f);
                    S("shRx", -1.35f + 0.12f * b); S("shRz", -0.15f + 0.12f * c); S("elR", -0.3f); S("cuR", 1.1f);
                    S("shLx", -0.3f); S("elL", -0.5f);
                    break;
                case Hold.Bag:   // a trash bag at the side
                    S("shRx", -0.1f); S("shRz", -0.22f); S("elR", -0.15f); S("cuR", 1.3f);
                    break;
                case Hold.Tub: case Hold.Item: case Hold.Pizza:   // both hands out front
                    S("shLx", -0.9f); S("shRx", -0.9f); S("shLz", 0.22f); S("shRz", -0.22f);
                    S("elL", h == Hold.Item ? -1.25f : -1.0f); S("elR", h == Hold.Item ? -1.25f : -1.0f); S("cuL", 0.6f); S("cuR", 0.6f);
                    break;
                case Hold.Dough:   // tossing the dough
                    {
                        float k = Mathf.Abs(Mathf.Sin(t * 2.5f));
                        S("shLx", -1.1f - 0.4f * k); S("shRx", -1.1f - 0.4f * k); S("shLz", 0.15f); S("shRz", -0.15f);
                        S("elL", -0.8f + 0.4f * k); S("elR", -0.8f + 0.4f * k); S("cuL", 0.2f); S("cuR", 0.2f);
                        break;
                    }
                case Hold.Screw:   // the screwdriver turning, the other hand steadying the panel
                    S("shRx", -1.25f); S("shRz", -0.1f); S("elR", -0.6f); S("wrRy", 0.8f * Mathf.Sin(t * 8f)); S("cuR", 1.2f);
                    S("shLx", -1.2f); S("shLz", 0.1f); S("elL", -0.5f); S("cuL", 0.2f);
                    break;
                case Hold.Reach:   // hands busy on something in front (cabinets, tables, the soundboard)
                    S("shLx", -1.1f + 0.2f * a); S("shRx", -1.1f - 0.2f * a); S("elL", -0.4f); S("elR", -0.4f); S("cuL", 0.5f); S("cuR", 0.5f);
                    break;
                case Hold.Wash:   // bent over the sink, scrubbing
                    S("sx", G("sx") + 0.3f);
                    S("shLx", -0.6f); S("shRx", -0.6f); S("elL", -0.9f); S("elR", -0.9f); S("shRz", -0.12f + 0.1f * b); S("cuR", 1.0f);
                    break;
                case Hold.Sort:   // picking things up and dropping them in the right bin
                    S("sx", G("sx") + 0.2f);
                    S("shLx", -0.7f + 0.3f * a); S("shRx", -0.7f - 0.3f * a); S("elL", -0.5f); S("elR", -0.5f); S("cuL", 1f); S("cuR", 1f);
                    break;
            }
        }

        // ---- the stand-in props (simple shapes, held where the hands are) ----
        Transform Prop(string key, PrimitiveType type, Color col, Transform parent)
        {
            if (props.TryGetValue(key, out var t) && t != null) return t;
            var g = GameObject.CreatePrimitive(type);
            g.name = "Prop " + key; g.layer = propLayer;
            var c = g.GetComponent<Collider>(); if (c != null) Object.Destroy(c);
            g.transform.SetParent(parent != null ? parent : root, false);
            var key2 = "prop#" + ColorUtility.ToHtmlStringRGB(col);
            if (!mats.ContainsKey(key2)) Set(key2, col, 0.3f);
            g.GetComponent<Renderer>().sharedMaterial = M(key2);
            props[key] = g.transform;
            return g.transform;
        }

        void PropsOff() { foreach (var p in props.Values) if (p != null) p.gameObject.SetActive(false); }
        Transform On(string key, PrimitiveType type, Color col, Transform parent = null) { var t = Prop(key, type, col, parent); t.gameObject.SetActive(true); return t; }

        // a stick from a to b (a cylinder is 2 units tall)
        static void Stick(Transform t, Vector3 a, Vector3 b, float thick)
        {
            t.localPosition = (a + b) / 2; t.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            t.localScale = new Vector3(thick, (b - a).magnitude / 2, thick);
        }

        void Props(Hold h, float t)
        {
            PropsOff();
            if (h == Hold.None) return;
            var wr = Bone("wrist_R");
            float a = Mathf.Sin(t * 3f);
            switch (h)
            {
                case Hold.Mop:
                    {
                        var top = new Vector3(0.05f, 1.05f, 0.3f); var bot = new Vector3(0.35f * a, 0.04f, 0.95f);
                        Stick(On("mop handle", PrimitiveType.Cylinder, new Color(.75f, .6f, .35f)), top, bot, 0.03f);
                        var hd = On("mop head", PrimitiveType.Cube, new Color(.85f, .85f, .8f));
                        hd.localPosition = bot; hd.localRotation = Quaternion.Euler(0, 15f * a, 0); hd.localScale = new Vector3(0.36f, 0.06f, 0.14f);
                        var bk = On("mop bucket", PrimitiveType.Cylinder, new Color(.95f, .8f, .1f));
                        bk.localPosition = new Vector3(-0.55f, 0.15f, 0.55f); bk.localRotation = Quaternion.identity; bk.localScale = new Vector3(0.32f, 0.15f, 0.32f);
                        break;
                    }
                case Hold.Scrub:
                    {
                        var br = On("brush", PrimitiveType.Cube, new Color(.55f, .3f, .15f), wr);
                        br.localPosition = new Vector3(0, -0.1f, 0.02f); br.localRotation = Quaternion.identity; br.localScale = new Vector3(0.08f, 0.13f, 0.06f);
                        var bs = On("bristles", PrimitiveType.Cube, new Color(.9f, .85f, .5f), wr);
                        bs.localPosition = new Vector3(0, -0.1f, 0.06f); bs.localRotation = Quaternion.identity; bs.localScale = new Vector3(0.07f, 0.12f, 0.03f);
                        break;
                    }
                case Hold.Bag:
                    {
                        var bg = On("trash bag", PrimitiveType.Sphere, new Color(.08f, .09f, .08f));
                        bg.localPosition = new Vector3(0.34f, 0.52f + 0.02f * Mathf.Sin(t * 5f), 0.06f); bg.localRotation = Quaternion.Euler(0, 0, 8f * a); bg.localScale = new Vector3(0.34f, 0.46f, 0.3f);
                        var tie = On("bag tie", PrimitiveType.Sphere, new Color(.85f, .75f, .1f));
                        tie.localPosition = new Vector3(0.34f, 0.78f, 0.06f); tie.localRotation = Quaternion.identity; tie.localScale = Vector3.one * 0.06f;
                        break;
                    }
                case Hold.Tub:
                    {
                        var tb = On("bus tub", PrimitiveType.Cube, new Color(.35f, .37f, .4f));
                        tb.localPosition = new Vector3(0, 0.98f, 0.42f); tb.localRotation = Quaternion.identity; tb.localScale = new Vector3(0.5f, 0.16f, 0.34f);
                        var pl = On("plates", PrimitiveType.Cylinder, new Color(.95f, .95f, .92f));
                        pl.localPosition = new Vector3(0.05f, 1.07f, 0.42f); pl.localRotation = Quaternion.Euler(10, 0, 5); pl.localScale = new Vector3(0.26f, 0.03f, 0.26f);
                        break;
                    }
                case Hold.Item:
                    {
                        var it = On("item", PrimitiveType.Cube, itemCol);
                        it.localPosition = new Vector3(0, 1.04f, 0.36f); it.localRotation = Quaternion.Euler(0, 20f, 0); it.localScale = Vector3.one * 0.17f;
                        break;
                    }
                case Hold.Pizza:
                    {
                        var tr = On("pizza tray", PrimitiveType.Cylinder, new Color(.7f, .7f, .72f));
                        tr.localPosition = new Vector3(0, 1.02f, 0.44f); tr.localRotation = Quaternion.identity; tr.localScale = new Vector3(0.42f, 0.008f, 0.42f);
                        var pz = On("pizza", PrimitiveType.Cylinder, new Color(.9f, .55f, .2f));
                        pz.localPosition = new Vector3(0, 1.035f, 0.44f); pz.localRotation = Quaternion.identity; pz.localScale = new Vector3(0.36f, 0.01f, 0.36f);
                        break;
                    }
                case Hold.Dough:
                    {
                        float k = Mathf.Abs(Mathf.Sin(t * 2.5f));
                        var d = On("dough", PrimitiveType.Cylinder, new Color(.95f, .88f, .7f));
                        d.localPosition = new Vector3(0, 1.15f + 0.45f * k, 0.42f); d.localRotation = Quaternion.Euler(0, t * 400f, 0); d.localScale = new Vector3(0.3f, 0.01f, 0.3f);
                        break;
                    }
                case Hold.Screw:
                    {
                        var hn = On("screwdriver handle", PrimitiveType.Cylinder, new Color(.9f, .2f, .15f), wr);
                        hn.localPosition = new Vector3(0, -0.09f, 0); hn.localRotation = Quaternion.identity; hn.localScale = new Vector3(0.035f, 0.05f, 0.035f);
                        var sh = On("screwdriver shaft", PrimitiveType.Cylinder, new Color(.8f, .82f, .85f), wr);
                        sh.localPosition = new Vector3(0, -0.19f, 0); sh.localRotation = Quaternion.identity; sh.localScale = new Vector3(0.01f, 0.06f, 0.01f);
                        break;
                    }
                case Hold.Wash:
                    {
                        var sp = On("sponge", PrimitiveType.Cube, new Color(.95f, .85f, .2f), wr);
                        sp.localPosition = new Vector3(0, -0.1f, 0.02f); sp.localRotation = Quaternion.identity; sp.localScale = new Vector3(0.07f, 0.1f, 0.04f);
                        break;
                    }
                case Hold.Sort:
                    {
                        var it = On("sort item", PrimitiveType.Cube, itemCol, wr);
                        it.localPosition = new Vector3(0, -0.1f, 0.03f); it.localRotation = Quaternion.Euler(0, 0, 30f * a); it.localScale = new Vector3(0.09f, 0.12f, 0.06f);
                        break;
                    }
            }
        }

        // two-bone IK: the wrist goes to the grip, the elbow bends out and down
        readonly Dictionary<Transform, Vector3> shoulderRest = new Dictionary<Transform, Vector3>();
        public bool realTools;   // this rig is your own guard: in a task, its hands hold the task's own tools
        float ArmLen(string S)
        {
            Transform s = Bone("shoulder_" + S), e = Bone("elbow_" + S), w = Bone("wrist_" + S);
            return s == null || e == null || w == null ? 0.6f : (e.position - s.position).magnitude + (w.position - e.position).magnitude;
        }

        void ReachIK(string S, Vector3 grip)
        {
            Transform s = Bone("shoulder_" + S), e = Bone("elbow_" + S), w = Bone("wrist_" + S);
            if (s == null || e == null || w == null) return;
            Vector3 a = s.position;
            float l1 = (e.position - a).magnitude, l2 = (w.position - e.position).magnitude;
            if (l1 < 1e-4f || l2 < 1e-4f) return;
            // your own guard in a close-up: if the hand is out of reach, the shoulder slides towards it (that part is past the camera's near clip)
            if (!shoulderRest.TryGetValue(s, out var rest)) shoulderRest[s] = rest = s.localPosition;
            s.localPosition = rest; a = s.position;
            // the grip is in the palm: the wrist sits a hand's length back from it
            var target = grip - (grip - a).normalized * 0.07f;
            var to = target - a; float d = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + 0.01f, l1 + l2 - 0.002f);
            var dir = to.sqrMagnitude > 1e-6f ? to.normalized : root.forward;
            float side = S == "R" ? 1 : -1;
            var pole = Vector3.ProjectOnPlane(root.right * side * 0.6f - Vector3.up - root.forward * 0.3f, dir);
            if (pole.sqrMagnitude < 1e-6f) pole = Vector3.ProjectOnPlane(-Vector3.up, dir);
            pole.Normalize();
            float x = (l1 * l1 - l2 * l2 + d * d) / (2 * d), h = Mathf.Sqrt(Mathf.Max(0, l1 * l1 - x * x));
            var elbowAt = a + dir * x + pole * h;
            s.rotation = Quaternion.FromToRotation(e.position - a, elbowAt - a) * s.rotation;
            e.rotation = Quaternion.FromToRotation(w.position - e.position, a + dir * d - e.position) * e.rotation;
        }

        // the stand-in tool, lined up with the grip (what other guards and the cameras see; your own task tools are the real ones)
        Vector3 Loc(Vector3 world) => root.InverseTransformPoint(world);
        void GripProps(Hold h)
        {
            PropsOff();
            if ((grip & 8) != 0)
            {
                var dir = (gAim - gR); dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : root.forward;
                Stick(On("screwdriver grip", PrimitiveType.Cylinder, new Color(.95f, .75f, .1f)), Loc(gR - dir * 0.04f), Loc(gR + dir * 0.06f), 0.03f);
                Stick(On("screwdriver shaft", PrimitiveType.Cylinder, new Color(.7f, .72f, .75f)), Loc(gR + dir * 0.06f), Loc(gR + dir * 0.14f), 0.008f);
                return;
            }
            switch (h)
            {
                case Hold.Mop:
                    {
                        var head = new Vector3(gAim.x, root.position.y + 0.03f, gAim.z);
                        var up = (gR - head); up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
                        Stick(On("mop handle", PrimitiveType.Cylinder, new Color(.75f, .6f, .35f)), Loc(head), Loc(gR + up * 0.08f), 0.03f);
                        var hd = On("mop head", PrimitiveType.Cube, new Color(.85f, .85f, .8f));
                        var flat = Vector3.ProjectOnPlane(up, Vector3.up);
                        hd.position = head; hd.rotation = Quaternion.LookRotation(flat.sqrMagnitude > 1e-6f ? flat.normalized : root.forward, Vector3.up);
                        hd.localScale = new Vector3(0.32f, 0.05f, 0.1f);
                        break;
                    }
                case Hold.Scrub: case Hold.Wash:
                    {
                        var sp = On("sponge", PrimitiveType.Cube, new Color(1f, .85f, .2f));
                        sp.position = gR; sp.rotation = root.rotation; sp.localScale = new Vector3(0.1f, 0.05f, 0.07f);
                        break;
                    }
            }
        }

        static void Blend(Dictionary<string, float> P, string k, float v, float w) { P.TryGetValue(k, out var o); P[k] = Mathf.Lerp(o, v, w); }

        // the studio's bones have no rest rotation, so its pose numbers drive them directly. glTF is right-handed and
        // Unity left-handed (the importer mirrors x), so turns about y and z change sign.
        static Quaternion R(float x, float y, float z) =>
            Quaternion.AngleAxis(x * Mathf.Rad2Deg, Vector3.right) * Quaternion.AngleAxis(-y * Mathf.Rad2Deg, Vector3.up) * Quaternion.AngleAxis(-z * Mathf.Rad2Deg, Vector3.forward);

        void Rot(string bone, float x, float y, float z) { var b = Bone(bone); if (b != null) b.localRotation = R(x, y, z); }

        void ApplyPose(Dictionary<string, float> P, float bl)
        {
            float G(string k) => P.TryGetValue(k, out var v) ? v : 0f;
            if (hips != null) { hips.localPosition = new Vector3(-G("hx"), hipY + G("hy"), G("hz")); hips.localRotation = R(G("hrx"), G("hry"), G("hrz")); }
            Rot("spine", G("sx"), G("sy"), G("sz"));
            Rot("neck", G("nx") * 0.35f, G("ny") * 0.35f, G("nz") * 0.35f); Rot("head", G("nx") * 0.65f, G("ny") * 0.65f, G("nz") * 0.65f);
            foreach (var S in new[] { "L", "R" })
            {
                Rot("shoulder_" + S, G("sh" + S + "x"), G("sh" + S + "y"), G("sh" + S + "z"));
                Rot("elbow_" + S, G("el" + S), 0, 0);
                Rot("wrist_" + S, G("wr" + S + "x"), G("wr" + S + "y"), G("wr" + S + "z"));
                Curl(S, G("cu" + S));
                Rot("lid_" + S, Mathf.Lerp(G("lid"), 0.8f, bl), 0, 0);
                Rot("thigh_" + S, G("th" + S + "x"), 0, G("th" + S + "z"));
                Rot("knee_" + S, G("kn" + S), 0, 0);
                Rot("ankle_" + S, G("an" + S + "x"), 0, G("an" + S + "z"));
            }
            if (tailPre != null && tailBase != null)
                for (int k = 0; k < 3; k++) Rot(tailPre + k, tailBase[k] + 0.06f * Mathf.Sin(Time.time * 2f + k) * (0.5f + k * 0.4f), 0, 0.05f * Mathf.Sin(Time.time * 1.3f + k));
        }

        static readonly float[] SPREAD = { -0.06f, 0, 0.04f, 0.09f };
        void Curl(string S, float c)
        {
            float s = S == "L" ? 1 : -1;
            for (int f = 0; f < 4; f++)
                for (int k = 0; k < 3; k++)
                    Rot("finger_" + S + "_" + f + "_" + k, k == 0 ? SPREAD[f] : 0, 0, -s * c * (k == 0 ? 0.85f : 1.05f) * (1 + f * 0.05f));
            Rot("thumb_" + S + "_0", -0.65f, s * c * 0.25f, -s * 0.55f);
            Rot("thumb_" + S + "_1", 0, 0, -s * c * 0.5f);
        }
    }
}
