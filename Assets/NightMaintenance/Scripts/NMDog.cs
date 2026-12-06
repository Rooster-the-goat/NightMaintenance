using UnityEngine;

namespace NightMaintenance
{
    // The office dog: everyone's pet, in a corner of the office.
    //  - At the start of each night it trots to a free spot (away from the guards) and curls up there.
    //  - It perks up and growls towards a door (or the window) when an animatronic is right outside it.
    //    With a dog treat tonight it's extra alert: it also warns when one is close in the passages.
    //  - A knocked-out guard in the office gets licked awake faster.
    //  - Press E by it to pet it: 20 s of calm (quieter footsteps). With Dog treats (shop supply) each guard can give it
    //    one treat a night: 40 s of calm, and the extra alertness above.
    //  - Its name, coat and collar are shared by the team and set in the wardrobe (colours cost tickets like a guard's).
    //  - Model: NMCast.dogModel if you set one, else a stand-in dog made of simple shapes. Sounds: dogBark, dogGrowl, dogPant.
    public partial class NMGame
    {
        public static readonly string[] DOG_COATS = { "#c8a070", "#2a2420", "#f0ece4", "#8a5a30", "#9a9aa0", "#d8b048" };
        public static readonly string[] DOG_COLLARS = { "#c02828", "#2858c0", "#28a050", "#e0c020", "#c040c0", "#202020" };
        public const int DOG_TREAT = 4;   // SUPPLIES index (NMShop.cs)

        // the dog's state (the host's; everyone else gets it in the state message)
        [System.NonSerialized] public Vector3 dogPos; [System.NonSerialized] public float dogYaw;
        [System.NonSerialized] public byte dogMode;   // 0 asleep, 1 walking, 2 alert, 3 happy, 4 licking a guard awake
        [System.NonSerialized] public char dogSide = 'L';
        [System.NonSerialized] public bool dogTreated;   // had a treat tonight (extra alert)
        [System.NonSerialized] public byte dogCoat, dogCollar; [System.NonSerialized] public string dogName = "Biscuit";
        [System.NonSerialized] public Vector3 dogBedAt;   // where its bed is tonight
        Vector3 dogTarget, dogVia; bool dogHasVia; float dogHappyT; int dogNightSeen = -1; bool dogPlaced;

        // ---- the team's dog look (the host keeps it) ----
        void LoadDog()
        {
            var s = PlayerPrefs.GetString("nm_dog", "");
            var parts = s.Split('|');
            if (parts.Length == 3) { byte.TryParse(parts[0], out dogCoat); byte.TryParse(parts[1], out dogCollar); if (parts[2].Length > 0) dogName = parts[2]; }
        }
        void SaveDog() => PlayerPrefs.SetString("nm_dog", dogCoat + "|" + dogCollar + "|" + dogName);
        public static string CleanDogName(string n)
        {
            n = (n ?? "").Replace("|", "").Trim();
            if (n.Length > 14) n = n.Substring(0, 14);
            return n.Length == 0 ? "Biscuit" : n;
        }

        void WriteDog(System.IO.BinaryWriter w)
        {
            w.Write(dogPos.x); w.Write(dogPos.y); w.Write(dogPos.z); w.Write(dogYaw); w.Write(dogMode); w.Write((byte)dogSide); w.Write(dogTreated);
            w.Write(dogCoat); w.Write(dogCollar); w.Write(dogName ?? "");
            w.Write(dogBedAt.x); w.Write(dogBedAt.y); w.Write(dogBedAt.z);
        }
        void ReadDog(System.IO.BinaryReader r)
        {
            dogPos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); dogYaw = r.ReadSingle(); dogMode = r.ReadByte(); dogSide = (char)r.ReadByte(); dogTreated = r.ReadBoolean();
            dogCoat = r.ReadByte(); dogCollar = r.ReadByte(); dogName = r.ReadString();
            dogBedAt = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            dogPlaced = true;
        }

        // ---- host: each guard's dog actions (petting, and changing its look from the wardrobe) ----
        void HostDogActions(int i)
        {
            var p = players[i];
            if (p.cPet != p.aPet)
            {
                p.aPet = p.cPet;
                if (dogMode != 4) { dogMode = 3; dogHappyT = 2.2f; var d = p.pos - dogPos; d.y = 0; if (d.sqrMagnitude > 0.01f) dogYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }
                if (p.petTreat && Supplied(DOG_TREAT)) dogTreated = true;
            }
            if (p.cDog != p.aDog)
            {
                p.aDog = p.cDog;
                dogCoat = (byte)(p.dogCoat % DOG_COATS.Length); dogCollar = (byte)(p.dogCollar % DOG_COLLARS.Length); dogName = CleanDogName(p.dogName);
                SaveDog();
            }
        }

        // the free spots: the office's corners and the back wall, clear of the desk, doors and window (old coordinates)
        static readonly Vector2[] DOG_SPOTS = { new Vector2(-2.4f, -1.8f), new Vector2(2.45f, -1.2f), new Vector2(-2.4f, 1.9f), new Vector2(2.4f, 1.9f), new Vector2(-1.6f, 2.05f), new Vector2(1.6f, 2.05f), new Vector2(-2.45f, -1.15f) };

        // ---- host: every step (it's in the office the whole time) ----
        void DogStep(float dt)
        {
            if (!dogPlaced) { dogPos = V(-2.4f, 1.9f); dogTarget = dogPos; dogBedAt = dogPos; dogPlaced = true; }
            if (phase == Phase.Night && dogNightSeen != nightId)
            {
                // a new night: trot out from behind the chair to wherever there's space
                dogNightSeen = nightId; dogTreated = false;
                dogPos = V(0, 2.0f);
                var free = new System.Collections.Generic.List<Vector3>();
                foreach (var s in DOG_SPOTS)
                {
                    var at = V(s.x, s.y); bool ok = true;
                    foreach (var q in players) if (q.active && (q.pos - at).magnitude < 1.0f) ok = false;
                    if (ok) free.Add(at);
                }
                dogTarget = free.Count > 0 ? free[Random.Range(0, free.Count)] : V(DOG_SPOTS[0].x, DOG_SPOTS[0].y);
                dogBedAt = dogTarget;
                dogVia = new Vector3(dogTarget.x, dogTarget.y, dogPos.z);   // along the back of the office first, then down the side (clear of the desk)
                dogHasVia = true; dogMode = 1;
            }
            // knocked-out guards in the office get licked awake (a bit faster)
            int licking = -1;
            for (int i = 0; i < MAXP; i++) if (players[i].active && players[i].ko > 0 && InOffice(players[i].pos)) { licking = i; break; }
            if (licking >= 0 && phase == Phase.Night)
            {
                players[licking].ko -= dt * 0.6f;
                var to = players[licking].pos - dogPos; to.y = 0;
                if (to.magnitude > 0.7f) dogPos += to.normalized * Mathf.Min(to.magnitude - 0.7f, 1.6f * dt);
                if (to.sqrMagnitude > 0.01f) dogYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                dogMode = 4; return;
            }
            if (dogMode == 4) { dogMode = 1; dogHasVia = false; }
            // walking to its spot
            if (dogMode == 1)
            {
                var goal = dogHasVia ? dogVia : dogTarget;
                var to = goal - dogPos; to.y = 0;
                if (to.magnitude < 0.05f) { if (dogHasVia) dogHasVia = false; else dogMode = 0; }
                else { dogPos += to.normalized * Mathf.Min(to.magnitude, 1.3f * dt); dogYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg; }
                return;
            }
            if (dogMode == 3) { dogHappyT -= dt; if (dogHappyT <= 0) dogMode = 0; return; }
            // alert: an animatronic right outside (or, after a treat, close in the passages)
            char side = '\0';
            if (phase == Phase.Night)
                foreach (var b in bots)
                {
                    if (!b.Active) continue;
                    if (b.st == "lurk" || b.st == "bang") { side = b.side; break; }
                    if (dogTreated)
                    {
                        if ((b.pos - OfficeDoorPos(true)).magnitude < 7f) { side = 'L'; break; }
                        if ((b.pos - OfficeDoorPos(false)).magnitude < 7f) { side = 'R'; break; }
                    }
                }
            if (side == '\0' && phase == Phase.Night) foreach (var c in crawlers) if (c.woke && c.ai > 0 && c.st == 2) { side = 'V'; break; }   // a crawler at the office vent
            if (side != '\0')
            {
                dogMode = 2; dogSide = side;
                var at = side == 'V' && vents.Count > 0 ? vents[VENT_OFFICE].p : side == 'W' ? WindowPos : OfficeDoorPos(side == 'L'); var d = at - dogPos; d.y = 0;
                if (d.sqrMagnitude > 0.01f) dogYaw = Mathf.MoveTowardsAngle(dogYaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f * dt);
            }
            else if (dogMode == 2) dogMode = 0;
        }

        // ---------------- this guard: petting ----------------
        float calmT, petCD; int treatNight = -1;
        public float NoiseMul => calmT > 0 ? 0.6f : 1f;

        bool DogInteract(PlayerState p)
        {
            if (dogRoot == null || (dogShown - p.pos).magnitude > 1.5f) return false;
            bool treat = Supplied(DOG_TREAT) && treatNight != nightId && phase == Phase.Night;
            prompt = petCD > 0 ? DogName + " is happy" : "E · pet " + DogName + (treat ? " and give a treat" : "");
            if (petCD <= 0 && Pressed(UnityEngine.InputSystem.Key.E))
            {
                p.cPet++; p.petTreat = treat;
                if (treat) treatNight = nightId;
                calmT = treat ? 40f : 20f; petCD = 25f;
                ShowToast((treat ? DogName + " loved the treat! " : "Good dog! ") + "You feel calm: quieter footsteps for " + Mathf.RoundToInt(calmT) + "s");
                if (cast != null) OneShotAt(dogShown + Vector3.up * 0.4f, cast.dogPant, 0.8f);
            }
            return true;
        }
        public string DogName => string.IsNullOrEmpty(dogName) ? "Biscuit" : dogName;

        void DogLocalTimers(float dt) { calmT = Mathf.Max(0, calmT - dt); petCD = Mathf.Max(0, petCD - dt); }

        // ---- its bed: wherever it settles tonight (the bed's there before it arrives, so it trots to it) ----
        Transform dogBed;
        void DogBedVisual()
        {
            if (dogBed == null)
            {
                dogBed = new GameObject("Dog bed").transform; dogBed.SetParent(transform, false);
                Color cushion = new Color(0.55f, 0.18f, 0.2f), rim = new Color(0.42f, 0.12f, 0.14f);
                DogPart(PrimitiveType.Cylinder, dogBed, new Vector3(0, 0.04f, 0), new Vector3(0.78f, 0.04f, 0.62f), cushion, "Cushion");
                for (int k = 0; k < 10; k++)   // a soft raised rim, open at the front
                {
                    float a = (k / 10f) * Mathf.PI * 2f; if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, 0)) < 30f) continue;
                    var b = DogPart(PrimitiveType.Capsule, dogBed, new Vector3(Mathf.Sin(a) * 0.36f, 0.1f, Mathf.Cos(a) * 0.29f), new Vector3(0.12f, 0.11f, 0.12f), rim, "Rim");
                    b.localRotation = Quaternion.Euler(0, a * Mathf.Rad2Deg, 90);
                }
                DogPart(PrimitiveType.Cube, dogBed, new Vector3(0.2f, 0.07f, -0.15f), new Vector3(0.1f, 0.03f, 0.06f), new Color(0.95f, 0.9f, 0.8f), "Bone toy").localRotation = Quaternion.Euler(0, 35, 0);
            }
            // the spot it's heading for (or lying on), facing out into the office
            var spot = dogBedAt;
            var into = V(0, 0.4f) - spot; into.y = 0;
            dogBed.SetPositionAndRotation(new Vector3(spot.x, FloorY(spot) + 0.005f, spot.z), Quaternion.LookRotation(into.sqrMagnitude > 0.01f ? into.normalized : Vector3.forward, Vector3.up));
        }

        // ---------------- the dog you see ----------------
        Transform dogRoot, dogBody, dogHead, dogTail, dogCollarTf; readonly Transform[] dogLegs = new Transform[4];
        Transform dogEarL, dogEarR; Vector3 dogShown; float dogShownYaw, dogWalkPh, dogGrowlT; byte dogLastMode; int dogLookKey = -1; bool dogIsModel;

        Transform DogPart(PrimitiveType t, Transform parent, Vector3 lp, Vector3 size, Color c, string name)
        {
            var g = GameObject.CreatePrimitive(t); g.name = name;
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false); g.transform.localPosition = lp; g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = Mat(c);
            return g.transform;
        }

        void BuildDog()
        {
            dogRoot = new GameObject("Office dog").transform; dogRoot.SetParent(transform, false);
            dogShown = dogPos; dogRoot.position = dogPos;
            if (cast != null && cast.dogModel != null) { Instantiate(cast.dogModel, dogRoot); dogIsModel = true; return; }
            var coat = Color.white;
            dogBody = new GameObject("Body").transform; dogBody.SetParent(dogRoot, false);
            var torso = DogPart(PrimitiveType.Capsule, dogBody, Vector3.zero, new Vector3(0.24f, 0.28f, 0.24f), coat, "Torso");
            torso.localRotation = Quaternion.Euler(90, 0, 0);
            dogHead = new GameObject("Head").transform; dogHead.SetParent(dogBody, false); dogHead.localPosition = new Vector3(0, 0.12f, 0.27f);
            DogPart(PrimitiveType.Sphere, dogHead, Vector3.zero, new Vector3(0.17f, 0.16f, 0.18f), coat, "Skull");
            DogPart(PrimitiveType.Cube, dogHead, new Vector3(0, -0.03f, 0.1f), new Vector3(0.08f, 0.07f, 0.1f), coat, "Snout");
            DogPart(PrimitiveType.Sphere, dogHead, new Vector3(0, -0.01f, 0.155f), new Vector3(0.035f, 0.03f, 0.03f), new Color(.08f, .07f, .07f), "Nose");
            DogPart(PrimitiveType.Sphere, dogHead, new Vector3(-0.045f, 0.03f, 0.075f), Vector3.one * 0.025f, new Color(.05f, .04f, .04f), "Eye L");
            DogPart(PrimitiveType.Sphere, dogHead, new Vector3(0.045f, 0.03f, 0.075f), Vector3.one * 0.025f, new Color(.05f, .04f, .04f), "Eye R");
            dogEarL = new GameObject("Ear L").transform; dogEarL.SetParent(dogHead, false); dogEarL.localPosition = new Vector3(-0.06f, 0.07f, -0.02f);
            dogEarR = new GameObject("Ear R").transform; dogEarR.SetParent(dogHead, false); dogEarR.localPosition = new Vector3(0.06f, 0.07f, -0.02f);
            DogPart(PrimitiveType.Cube, dogEarL, new Vector3(0, 0.03f, 0), new Vector3(0.05f, 0.07f, 0.02f), coat, "Flap");
            DogPart(PrimitiveType.Cube, dogEarR, new Vector3(0, 0.03f, 0), new Vector3(0.05f, 0.07f, 0.02f), coat, "Flap");
            dogCollarTf = DogPart(PrimitiveType.Cylinder, dogBody, new Vector3(0, 0.07f, 0.2f), new Vector3(0.15f, 0.015f, 0.15f), Color.red, "Collar");
            dogCollarTf.localRotation = Quaternion.Euler(70, 0, 0);
            DogPart(PrimitiveType.Sphere, dogCollarTf, new Vector3(0, 0, 0.55f), new Vector3(0.18f, 1.6f, 0.18f), new Color(1f, .85f, .2f), "Tag");
            dogTail = new GameObject("Tail").transform; dogTail.SetParent(dogBody, false); dogTail.localPosition = new Vector3(0, 0.06f, -0.25f);
            DogPart(PrimitiveType.Capsule, dogTail, new Vector3(0, 0.06f, -0.03f), new Vector3(0.035f, 0.08f, 0.035f), coat, "Tail").localRotation = Quaternion.Euler(-30, 0, 0);
            for (int k = 0; k < 4; k++)
            {
                dogLegs[k] = new GameObject("Leg " + k).transform; dogLegs[k].SetParent(dogBody, false);
                dogLegs[k].localPosition = new Vector3(k % 2 == 0 ? -0.07f : 0.07f, -0.04f, k < 2 ? 0.15f : -0.15f);
                DogPart(PrimitiveType.Cylinder, dogLegs[k], new Vector3(0, -0.1f, 0), new Vector3(0.055f, 0.1f, 0.055f), coat, "Leg");
            }
        }

        void ColourDog()
        {
            if (dogIsModel || dogRoot == null) return;
            ColorUtility.TryParseHtmlString(DOG_COATS[dogCoat % DOG_COATS.Length], out var coat);
            ColorUtility.TryParseHtmlString(DOG_COLLARS[dogCollar % DOG_COLLARS.Length], out var collar);
            foreach (var r in dogRoot.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.gameObject.name;
                if (n == "Nose" || n.StartsWith("Eye") || n == "Tag") continue;
                r.sharedMaterial = Mat(n == "Collar" ? collar : coat);
            }
        }

        // (from UpdateVisuals) the dog follows the host's state, with its own little animations
        void DogVisuals(float dt)
        {
            if (levelRoot == null) return;
            if (dogRoot == null) BuildDog();
            DogBedVisual();
            int key = dogCoat * 16 + dogCollar;
            if (key != dogLookKey) { dogLookKey = key; ColourDog(); }
            if ((dogShown - dogPos).magnitude > 3f) dogShown = dogPos;
            var before = dogShown;
            dogShown = Vector3.Lerp(dogShown, dogPos, Mathf.Min(1, dt * 8));
            dogShownYaw = Mathf.LerpAngle(dogShownYaw, dogYaw, Mathf.Min(1, dt * 8));
            dogRoot.SetPositionAndRotation(new Vector3(dogShown.x, FloorY(dogShown) + 0.01f, dogShown.z), Quaternion.Euler(0, dogShownYaw, 0));
            float sp = dt > 0 ? (dogShown - before).magnitude / dt : 0;
            dogWalkPh += sp * dt * 14f;
            // sounds: a bark when it first spots something, then low growls
            if (dogMode == 2 && dogLastMode != 2 && cast != null) OneShotAt(dogShown + Vector3.up * 0.4f, cast.dogBark, 0.9f);
            if (dogMode == 2 && (dogGrowlT -= dt) <= 0) { dogGrowlT = Random.Range(2.5f, 4f); if (cast != null) OneShotAt(dogShown + Vector3.up * 0.4f, cast.dogGrowl, 0.8f); }
            if (dogMode == 3 && dogLastMode != 3 && cast != null) OneShotAt(dogShown + Vector3.up * 0.4f, cast.dogPant, 0.7f);
            dogLastMode = dogMode;
            if (dogIsModel || dogBody == null) return;
            float t = Time.time;
            bool lying = dogMode == 0;
            float bodyY = lying ? 0.17f + 0.006f * Mathf.Sin(t * 1.6f) : 0.3f + (dogMode == 3 ? 0.03f * Mathf.Abs(Mathf.Sin(t * 9f)) : 0);
            dogBody.localPosition = Vector3.Lerp(dogBody.localPosition, new Vector3(0, bodyY, 0), Mathf.Min(1, dt * 6));
            dogBody.localRotation = Quaternion.Slerp(dogBody.localRotation, Quaternion.Euler(0, lying ? -10f : 0, lying ? 8f : 0), Mathf.Min(1, dt * 4));
            // head: down on its paws asleep, up and forward when alert, bobbing when licking
            var head = lying ? Quaternion.Euler(25f, 18f, 0) : dogMode == 2 ? Quaternion.Euler(-12f, 0, 0) : dogMode == 4 ? Quaternion.Euler(20f + 15f * Mathf.Sin(t * 10f), 0, 0) : Quaternion.Euler(0, 10f * Mathf.Sin(t * 0.7f), 0);
            dogHead.localRotation = Quaternion.Slerp(dogHead.localRotation, head, Mathf.Min(1, dt * 6));
            dogHead.localPosition = new Vector3(0, lying ? 0.02f : 0.12f, 0.27f);
            float ear = dogMode == 2 ? -15f : lying ? 50f : 25f;
            dogEarL.localRotation = Quaternion.Euler(ear, 0, -20f); dogEarR.localRotation = Quaternion.Euler(ear, 0, 20f);
            // tail: a wag when happy or walking, stiff when alert, still asleep
            float wag = dogMode == 3 || dogMode == 4 ? Mathf.Sin(t * 22f) * 40f : dogMode == 1 ? Mathf.Sin(t * 8f) * 18f : dogMode == 2 ? 0 : Mathf.Sin(t * 0.8f) * 4f;
            dogTail.localRotation = Quaternion.Euler(dogMode == 2 ? -35f : lying ? 40f : -10f, wag, 0);
            for (int k = 0; k < 4; k++)
            {
                float sw = dogMode == 1 || (dogMode == 4 && sp > 0.1f) ? Mathf.Sin(dogWalkPh + (k == 0 || k == 3 ? 0 : Mathf.PI)) * 35f : 0;
                dogLegs[k].localRotation = lying ? Quaternion.Euler(k < 2 ? 80f : -80f, 0, 0) : Quaternion.Euler(sw, 0, 0);
            }
        }

        // the name over its head when you're close, and your calm timer
        void DrawDogHud(float w, float h)
        {
            if (dogRoot != null && camTf != null && (dogShown - camTf.position).magnitude < 5f && ToScreen(dogShown + Vector3.up * (dogMode == 0 ? 0.45f : 0.7f), out var s))
                GUI.Label(new Rect(s.x - 100, s.y - 12, 200, 24), DogName + (dogMode == 2 ? " (growling!)" : dogMode == 0 ? " (asleep)" : ""), Tint(small, dogMode == 2 ? new Color(1f, 0.45f, 0.35f) : new Color(1f, 0.92f, 0.75f)).Center());
            if (calmT > 0) GUI.Label(new Rect(16, h - 120, 400, 22), "Calm · quieter footsteps " + Mathf.CeilToInt(calmT) + "s", Tint(small, new Color(0.6f, 0.9f, 1f)));
        }
    }
}
