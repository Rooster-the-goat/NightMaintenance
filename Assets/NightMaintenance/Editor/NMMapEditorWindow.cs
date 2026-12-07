using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace NightMaintenance.EditorTools
{
    // Night Maintenance > Map Editor: move the props and decor, the animatronics, the task spots and the fault panels in
    // the Scene view, add your own props, and set up the night's tasks and faults, all without code. Everything is
    // saved in Assets/NightMaintenance/NMMap.asset (a rebuild never overwrites it).
    //  - PROPS and the animatronics' START SPOTS: just click the thing in the Scene view and use Unity's own Move (W)
    //    and Rotate (E) tools. Clicking any part of a prop picks the whole prop.
    //  - Patrol points, task spots, fault panels: coloured dots. Click one, drag its arrows. The white circle is
    //    where you stand to do it. ◀ ▶ in the window jump from one to the next.
    //  - PLAY: press Play standing where the Scene view is looking, on the night / role you pick.
    // Moves show straight away; REBUILD (or just Play) builds the walls you bump into and the animatronics' paths.
    public class NMMapEditorWindow : EditorWindow
    {
        int tab, sel = -1, addGroup, playNight = 1, playMode, playRole = NMGame.R_ALL, pickedBot = -1;
        int[] cycle = new int[10];
        Vector2 scroll;
        bool faultsDirty; int faultOpen = -1;
        static readonly string[] TABS = { "Props", "Animatronics", "Task spots", "Faults", "Tasks", "Play" };
        const int T_PROPS = 0, T_BOTS = 1, T_SPOTS = 2, T_FAULTS = 3, T_TASKS = 4, T_PLAY = 5;
        static readonly string[] ROLES = { "Cook", "Security", "Maintenance", "Janitor", "All jobs (classic)", "Pick on the cards" };

        [MenuItem("Night Maintenance/Map Editor", false, 4)]
        static void Open() { GetWindow<NMMapEditorWindow>("Map Editor").Show(); }

        void OnEnable() { SceneView.duringSceneGui += OnScene; Selection.selectionChanged += OnSelection; }
        void OnDisable() { SceneView.duringSceneGui -= OnScene; Selection.selectionChanged -= OnSelection; }

        static NMGame Game() => Object.FindFirstObjectByType<NMGame>();
        int[] Groups => tab == T_BOTS ? NMGame.BOT_GROUPS : tab == T_SPOTS ? NMGame.TASK_GROUPS : tab == T_FAULTS ? NMGame.FAULT_GROUPS : null;

        // the scene's game, pointed at the map asset, with the building's numbers worked out, and everything captured
        NMGame Ready(NMMapData data)
        {
            var g = Game(); if (g == null) return null;
            if (g.MapAsset != data) { g.EditorSetMap(data); EditorUtility.SetDirty(g); EditorSceneManager.MarkSceneDirty(g.gameObject.scene); }
            if (g.map != data) g.EditorParse();
            if (data.faults == null || data.faults.Count < NMGame.F_BUILTIN) { Undo.RecordObject(data, "Map editor"); g.EnsureFaults(data); Save(data); }   // (the built-in six, as a list you can change)
            if (!(data.propsCaptured && data.spotsCaptured && data.botsCaptured && data.faultsCaptured))
            {
                if (!data.propsCaptured || !data.botsCaptured || !data.faultsCaptured || !data.spotsCaptured) g.EditorParse();
                Undo.RecordObject(data, "Map editor");
                g.CaptureAll(data); Save(data);   // (nothing moves: it's the map as it is)
            }
            return g;
        }

        void OnGUI()
        {
            var data = NMSceneBuilder.MapAsset();
            var g = Game();
            if (g == null || Application.isPlaying)
            {
                EditorGUILayout.HelpBox(Application.isPlaying ? "Stop playing to edit the map in Unity (or use MAP EDITOR on the game's main menu)." : "Open the Night Maintenance scene first.", MessageType.Info);
                if (!Application.isPlaying && GUILayout.Button("Open the scene")) NMSceneBuilder.OpenScene();
                return;
            }
            g = Ready(data);
            SyncObjects(g, data);
            int nt = GUILayout.Toolbar(tab, TABS);
            if (nt != tab) { tab = nt; sel = -1; SceneView.RepaintAll(); }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            var so = new SerializedObject(data); so.Update();
            switch (tab)
            {
                case T_PROPS: PropsTab(g, data, so); break;
                case T_BOTS: BotsTab(g, data); break;
                case T_SPOTS: SpotsTab(g, data); break;
                case T_FAULTS: FaultsTab(g, data, so); break;
                case T_TASKS: TasksTab(data, so); break;
                case T_PLAY: PlayTab(data); break;
            }
            so.ApplyModifiedProperties();
            EditorGUILayout.EndScrollView();
            EditorGUILayout.Space();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Rebuild the scene", "Builds the walls you bump into and the animatronics' paths for these edits (Play does it too)"), GUILayout.Height(26))) { AssetDatabase.SaveAssets(); NMSceneBuilder.Build(); GUIUtility.ExitGUI(); }
            if (GUILayout.Button("▶ Play from here", GUILayout.Height(26))) PlayFromHere(data);
            GUILayout.EndHorizontal();
        }

        void Header(string text) { EditorGUILayout.Space(4); EditorGUILayout.LabelField(text, EditorStyles.wordWrappedLabel); EditorGUILayout.Space(4); }

        // ---------------- props: Unity's own tools on the real objects ----------------
        // clicking part of a prop picks the whole prop (so Move / Rotate move all of it)
        void OnSelection()
        {
            if (Application.isPlaying || tab != T_PROPS && tab != T_BOTS) return;
            var g = Game(); var t = Selection.activeTransform; if (g == null || t == null) return;
            if (tab == T_PROPS)
            {
                int i = g.PropOfObject(t);
                if (i >= 0) { sel = i; if (Selection.activeTransform != g.PropTfs[i]) Selection.activeTransform = g.PropTfs[i]; Repaint(); }
            }
            else
            {
                var bot = BotObjectOf(g, t);
                if (bot != null) { pickedBot = BotIndex(bot.name); if (Selection.activeTransform != bot) Selection.activeTransform = bot; Repaint(); }
            }
        }

        // the map data from the objects you moved (and the props you deleted in the scene)
        void SyncObjects(NMGame g, NMMapData data)
        {
            bool dirty = false;
            for (int i = Mathf.Min(data.props.Count, g.PropTfs.Count) - 1; i >= 0; i--)
            {
                if (g.PropTfs[i] == null && i < g.PropTfs.Count) { Undo.RecordObject(data, "Remove prop"); data.props.RemoveAt(i); g.PropTfs.RemoveAt(i); dirty = true; continue; }   // deleted in the scene
                if (g.PropFromObject(i)) dirty = true;
            }
            // the animatronics' start spots, from their models
            var root = BotsRoot(g);
            if (root != null)
                foreach (Transform b in root)
                {
                    int bi = BotIndex(b.name); if (bi < 0) continue;
                    var s = data.spots.Find(x => x.group == "home" && x.index == bi); if (s == null) continue;
                    var p = new Vector3(b.position.x, 0, b.position.z); float yaw = Mathf.Repeat(b.eulerAngles.y, 360f);
                    if ((p - s.s).sqrMagnitude > 1e-6f || Mathf.Abs(Mathf.DeltaAngle(yaw, s.rot.y)) > 0.01f) { s.s = s.d = p; s.rot = new Vector3(0, yaw, 0); dirty = true; }
                }
            if (dirty) { EditorUtility.SetDirty(data); EditorSceneManager.MarkSceneDirty(g.gameObject.scene); }
        }

        void PropsTab(NMGame g, NMMapData data, SerializedObject so)
        {
            Header("Click any prop in the Scene view and move it with Unity's Move (W) and Rotate (E) tools. Delete it with the Delete key, or copy it below. " + data.props.Count + " props.");
            if (sel >= 0 && sel < data.props.Count)
            {
                var p = data.props[sel];
                EditorGUILayout.LabelField("PICKED: " + p.kind + (p.src == 2 ? " (your prop)" : p.src == 1 ? " (storage)" : " (decor)"), EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                bool blocks = EditorGUILayout.Toggle(new GUIContent("Blocks the floor", "You and the animatronics walk round it"), p.blocks);
                if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(data, "Edit prop"); p.blocks = blocks; Save(data); }
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Copy")) { Undo.RecordObject(data, "Copy prop"); sel = g.PropCopy(sel, new Vector3(1f, 0, 0)); Pick(g, sel); Save(data); }
                if (GUILayout.Button("Remove")) { Undo.RecordObject(data, "Remove prop"); g.PropDelete(sel); sel = -1; Save(data); }
                if (GUILayout.Button("Frame it")) Frame(p.pos + Vector3.up * 0.5f, 4f);
                GUILayout.EndHorizontal();
            }
            else EditorGUILayout.HelpBox("Nothing picked: click a prop in the Scene view.", MessageType.None);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("YOUR PROP MODELS", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(so.FindProperty("propPrefabs"), new GUIContent("Prefabs"), true);
            so.ApplyModifiedProperties();
            for (int i = 0; i < data.propPrefabs.Count; i++)
            {
                var pf = data.propPrefabs[i]; if (pf == null) continue;
                if (GUILayout.Button("Add " + pf.name + " where the Scene view is looking"))
                {
                    Undo.RecordObject(data, "Add prop");
                    sel = g.PropAddPrefab(i, ViewPoint()); Pick(g, sel);
                    Save(data);
                }
            }
            EditorGUILayout.Space();
            if (GUILayout.Button("Put every prop back where the code places them")
                && EditorUtility.DisplayDialog("Map Editor", "Forget every prop edit (moves, copies, removals and your own props)?", "Forget them", "Cancel"))
            { Undo.RecordObject(data, "Reset props"); data.propsCaptured = false; data.props.Clear(); sel = -1; Save(data); NMSceneBuilder.Build(); GUIUtility.ExitGUI(); }
        }

        void Pick(NMGame g, int i) { if (i >= 0 && i < g.PropTfs.Count && g.PropTfs[i] != null) { Selection.activeTransform = g.PropTfs[i]; Frame(g.PropTfs[i].position, 4f); } }

        // ---------------- animatronics ----------------
        static Transform BotsRoot(NMGame g) { var lr = g.transform.Find("Pizzeria"); return lr != null ? lr.Find("Animatronics") : null; }
        static int BotIndex(string id) { for (int i = 0; i < NMGame.BOT_DEFS.Length; i++) if (NMGame.BOT_DEFS[i].id == id) return i; return -1; }
        static Transform BotObjectOf(NMGame g, Transform t)
        {
            var root = BotsRoot(g); if (root == null) return null;
            for (; t != null; t = t.parent) if (t.parent == root) return t;
            return null;
        }

        void BotsTab(NMGame g, NMMapData data)
        {
            Header("START SPOTS: click an animatronic in the Scene view and move / turn it with Unity's Move (W) and Rotate (E) tools.\nPATROL POINTS (pink dots): the places they wander to. Click one and drag its arrows. A room with no patrol points is left alone.");
            var root = BotsRoot(g);
            EditorGUILayout.LabelField("THE ANIMATRONICS", EditorStyles.boldLabel);
            for (int i = 0; i < NMGame.BOT_DEFS.Length; i++)
            {
                var t = root != null ? root.Find(NMGame.BOT_DEFS[i].id) : null;
                GUILayout.BeginHorizontal();
                GUILayout.Label((i == pickedBot ? "▶ " : "   ") + NMGame.BOT_DEFS[i].id, GUILayout.Width(140));
                GUI.enabled = t != null;
                if (GUILayout.Button("Pick")) { pickedBot = i; Selection.activeTransform = t; Frame(t.position + Vector3.up, 5f); }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
            EditorGUILayout.Space();
            SpotGroupRows(g, data, new[] { 7 });
            SpotPicked(g, data);
        }

        // ---------------- spots: task spots, patrol points, fault panels ----------------
        void SpotsTab(NMGame g, NMMapData data)
        {
            Header("Each dot is a place a task can appear. Click one in the Scene view and drag its arrows; the white circle is where you stand to do it. ◀ ▶ jump between them.");
            SpotGroupRows(g, data, new[] { 0, 1, 2, 3, 4, 5 });
            SpotPicked(g, data);
        }

        void FaultsTab(NMGame g, NMMapData data, SerializedObject so)
        {
            Header("Every fault: what it does while it's broken and how it's fixed. Click one to open it. The tick switches it on / off.\nPINK dots in the Scene view: each fault's own panel. BLUE dots: the hall fuse boxes (a 'hall fuse box' fault breaks at one of them). Click a dot and drag its arrows.");
            bool rebuild = false;
            EditorGUILayout.LabelField("THE FAULTS", EditorStyles.boldLabel);
            for (int k = 0; k < data.faults.Count; k++)
            {
                var f = data.faults[k];
                GUILayout.BeginHorizontal();
                EditorGUI.BeginChangeCheck();
                bool on = EditorGUILayout.Toggle(f.on, GUILayout.Width(18));
                if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(data, "Fault on / off"); f.on = on; Save(data); }
                bool open = faultOpen == k;
                if (GUILayout.Button((open ? "▼ " : "▶ ") + f.name + (k >= NMGame.F_BUILTIN ? "   (yours)" : ""), EditorStyles.label)) faultOpen = open ? -1 : k;
                GUILayout.EndHorizontal();
                if (open)
                {
                    if (FaultEditor(g, data, k)) rebuild = true;
                    if (faultOpen != k) break;   // (it was removed)
                }
            }
            EditorGUILayout.Space(4);
            if (GUILayout.Button("+ Add a new fault (its panel where the Scene view is looking)", GUILayout.Height(26)))
            {
                Undo.RecordObject(data, "Add fault");
                faultOpen = g.AddFault(data, ViewPoint(), ViewBack());
                Save(data); rebuild = true;
            }
            EditorGUILayout.LabelField("A panel's model comes from Props > Your prop models (its pivot at the middle of the box, its front facing +Z).", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space();
            SpotGroupRows(g, data, new[] { 8, 9 });
            SpotPicked(g, data);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("HOW OFTEN", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(so.FindProperty("faultFirstMin"), new GUIContent("First fault after (s, from)"));
            EditorGUILayout.PropertyField(so.FindProperty("faultFirstMax"), new GUIContent("First fault after (s, to)"));
            EditorGUILayout.PropertyField(so.FindProperty("faultGapNight1"), new GUIContent("Seconds between, night 1"));
            EditorGUILayout.PropertyField(so.FindProperty("faultGapNight6"), new GUIContent("Seconds between, night 6"));
            EditorGUILayout.PropertyField(so.FindProperty("faultMaxEarly"), new GUIContent("Most at once, nights 1-3"));
            EditorGUILayout.PropertyField(so.FindProperty("faultMaxLate"), new GUIContent("Most at once, nights 4-6"));
            if (rebuild) { g.RebuildFaultPanels(); SceneView.RepaintAll(); }
        }

        // one fault's settings (true: its panel needs building again)
        bool FaultEditor(NMGame g, NMMapData data, int k)
        {
            var f = data.faults[k];
            var n = JsonUtility.FromJson<MapFault>(JsonUtility.ToJson(f));   // edit a copy, so Undo gets the change in one go
            bool rebuild = false;
            EditorGUI.indentLevel++;
            EditorGUI.BeginChangeCheck();
            n.name = EditorGUILayout.TextField("Name", n.name);
            n.chance = EditorGUILayout.Slider(new GUIContent("How likely", "Next to the others: 2 = twice as likely as a 1, 0 = never"), n.chance, 0, 5);
            n.breakMsg = EditorGUILayout.TextField(new GUIContent("Message when it breaks", "Empty = 'FAULT · name · fix it at its panel'"), n.breakMsg);
            n.fixMsg = EditorGUILayout.TextField(new GUIContent("Message when it's fixed", "Empty = 'Fixed · name'"), n.fixMsg);
            EditorGUILayout.Space(2);
            n.effect = (FaultFx)EditorGUILayout.Popup("What it does", (int)n.effect, NMGame.FX_LABELS);
            if (n.effect == FaultFx.PowerDrain) n.strength = EditorGUILayout.Slider(new GUIContent("How much faster", "0.2 = 20% faster"), n.strength, 0.05f, 2f);
            if (n.effect == FaultFx.SpoilKitchen) n.strength = EditorGUILayout.Slider(new GUIContent("One spoils every (s)"), Mathf.Max(5, n.strength), 5f, 120f);
            if (n.effect == FaultFx.LightsOut || n.effect == FaultFx.LightsFlicker) EditorGUILayout.LabelField(" ", "(the room its panel / fuse box is in)", EditorStyles.miniLabel);
            n.autoFix = Mathf.Max(0, EditorGUILayout.FloatField(new GUIContent("Fixes itself after (s)", "0 = only when someone fixes it"), n.autoFix));
            EditorGUILayout.Space(2);
            n.place = (FaultPlace)EditorGUILayout.Popup("Fixed at", (int)n.place, NMGame.PLACE_LABELS);
            bool mon = n.place == FaultPlace.LeftMonitor || n.place == FaultPlace.RightMonitor;
            if (mon) EditorGUILayout.LabelField("Fixed with", "the camera relink (on the monitor)");
            else n.fixWith = (MinigameKind)EditorGUILayout.Popup("Fixed with", (int)n.fixWith, NMGame.FIX_LABELS);
            bool byNight = EditorGUILayout.Toggle(new GUIContent("Harder each night", "Off: the same difficulty every night"), n.difficulty < 0);
            if (byNight) n.difficulty = -0.05f;
            else n.difficulty = EditorGUILayout.Slider("Difficulty", Mathf.Max(0, n.difficulty), 0, 1);
            n.fuseFixes = EditorGUILayout.Toggle(new GUIContent("A spare fuse fixes it", "R at its panel swaps one in"), n.fuseFixes);
            n.who = (FaultWho)EditorGUILayout.Popup(new GUIContent("Who fixes it", "On a role night (anyone can on a classic night)"), (int)n.who, System.Array.ConvertAll(NMGame.WHO_LABELS, x => new GUIContent(x)));
            if (!mon)
            {
                var opts = new string[data.propPrefabs.Count + 1]; opts[0] = "The grey fuse box";
                for (int i = 0; i < data.propPrefabs.Count; i++) opts[i + 1] = (i + 1) + ". " + (data.propPrefabs[i] != null ? data.propPrefabs[i].name : "(empty slot)");
                n.model = EditorGUILayout.Popup(new GUIContent("Panel model", n.place == FaultPlace.AnyFuseBox ? "The hall fuse boxes use the first fuse-box fault's model" : "From Props > Your prop models"), Mathf.Clamp(n.model + 1, 0, opts.Length - 1), System.Array.ConvertAll(opts, x => new GUIContent(x))) - 1;
            }
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(data, "Edit fault");
                rebuild = n.place != f.place || n.model != f.model;
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(n), f);
                if (f.place == FaultPlace.OwnPanel && !g.FaultHasPanel(data, k)) { g.EnsureFaultPanel(data, k, ViewPoint(), ViewBack()); rebuild = true; }
                Save(data);
            }
            GUILayout.BeginHorizontal();
            GUILayout.Space(EditorGUI.indentLevel * 15);
            int si = data.spots.FindIndex(x => x.group == "fault" && x.index == k);
            GUI.enabled = f.place == FaultPlace.OwnPanel && si >= 0;
            if (GUILayout.Button("Find its panel")) PickSpot(data, si);
            GUI.enabled = true;
            if (k < NMGame.F_BUILTIN)
            {
                if (GUILayout.Button("Back to how it was"))
                {
                    Undo.RecordObject(data, "Reset fault");
                    var d = NMGame.DefaultFaults()[k]; d.on = f.on;
                    data.faults[k] = d; Save(data); rebuild = true;
                }
            }
            else if (GUILayout.Button("Remove this fault") && EditorUtility.DisplayDialog("Map Editor", "Remove the fault '" + f.name + "' and its panel?", "Remove it", "Cancel"))
            {
                Undo.RecordObject(data, "Remove fault");
                g.RemoveFault(data, k); faultOpen = -1; sel = -1; Save(data); rebuild = true;
            }
            GUILayout.EndHorizontal();
            EditorGUI.indentLevel--;
            EditorGUILayout.Space(4);
            return rebuild;
        }

        // a row per kind of spot: its colour, how many, ◀ ▶ to jump through them, and Add
        void SpotGroupRows(NMGame g, NMMapData data, int[] groups)
        {
            foreach (int k in groups)
            {
                var list = new List<int>(); for (int i = 0; i < data.spots.Count; i++) if (NMGame.GroupOf(data.spots[i]) == k && data.spots[i].group == NMGame.SPOT_GROUPS[k]) list.Add(i);
                GUILayout.BeginHorizontal();
                var old = GUI.color; GUI.color = NMGame.SPOT_COLS[k]; GUILayout.Label("●", GUILayout.Width(16)); GUI.color = old;
                GUILayout.Label(NMGame.SPOT_NAMES[k] + "  (" + list.Count + ")", GUILayout.Width(190));
                GUI.enabled = list.Count > 0;
                if (GUILayout.Button("◀", GUILayout.Width(26))) { cycle[k] = (cycle[k] + list.Count - 1) % list.Count; PickSpot(data, list[cycle[k]]); }
                if (GUILayout.Button("▶", GUILayout.Width(26))) { cycle[k] = (cycle[k] + 1) % list.Count; PickSpot(data, list[cycle[k]]); }
                GUI.enabled = k != 5 && k != 6 && k != 8;   // (racks, start spots and the door / fan panels are fixed in number)
                if (GUILayout.Button("Add", GUILayout.Width(44)))
                {
                    Undo.RecordObject(data, "Add spot");
                    data.spots.Add(NMGame.NewSpot(k, ViewPoint(), ViewBack())); sel = data.spots.Count - 1;
                    if (k == 9) g.RebuildFaultPanels();
                    Save(data);
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
        }

        void PickSpot(NMMapData data, int i) { sel = i; Frame(NMGame.SpotGrab(data.spots[i]) + Vector3.up * 0.4f, 3.5f); SceneView.RepaintAll(); }

        void SpotPicked(NMGame g, NMMapData data)
        {
            var gs = Groups;
            if (sel < 0 || sel >= data.spots.Count || gs == null || System.Array.IndexOf(gs, NMGame.GroupOf(data.spots[sel])) < 0) { EditorGUILayout.HelpBox("Nothing picked: click a dot in the Scene view, or use ◀ ▶.", MessageType.None); return; }
            var s = data.spots[sel];
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("PICKED: " + g.SpotLabel(s), EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            bool stand = NMGame.SpotHasStand(s);
            var d = stand ? EditorGUILayout.Vector3Field("The thing", s.d) : s.d;
            var st = EditorGUILayout.Vector3Field(stand ? "You stand" : "Where", s.s);
            var r = s.group == "grime" ? EditorGUILayout.Vector3Field("Faces (rotation)", s.rot) : s.rot;
            if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(data, "Edit spot"); s.d = stand ? d : st; s.s = st; s.rot = r; Save(data); if (tab == T_FAULTS) g.RebuildFaultPanels(); }
            GUILayout.BeginHorizontal();
            GUI.enabled = NMGame.SpotRemovable(s);
            if (GUILayout.Button("Remove")) { Undo.RecordObject(data, "Remove spot"); data.spots.RemoveAt(sel); sel = -1; Save(data); if (tab == T_FAULTS) g.RebuildFaultPanels(); }
            GUI.enabled = true;
            if (GUILayout.Button("Frame it")) Frame(NMGame.SpotGrab(s) + Vector3.up * 0.4f, 3.5f);
            GUILayout.EndHorizontal();
        }

        // ---------------- tasks ----------------
        void TasksTab(NMMapData data, SerializedObject so)
        {
            if (data.tasks.Count == 0)
            {
                EditorGUILayout.HelpBox("The night's checklist uses the built-in mix. Make your own list to choose which tasks come up, how many, and their names.", MessageType.Info);
                if (GUILayout.Button("MAKE MY OWN TASK LIST (starts from the built-in mix)", GUILayout.Height(30))) { Undo.RecordObject(data, "Tasks"); data.tasks = NMGame.DefaultTasks(); Save(data); }
            }
            else
            {
                Header("Each task: on/off, its checklist name (empty = the usual), the chance it's on tonight's list, how many (min to max), and extra ones each night after night 1. On a role night each task goes to its role.");
                EditorGUILayout.PropertyField(so.FindProperty("tasks"), true);
                EditorGUILayout.PropertyField(so.FindProperty("maxJobs"), new GUIContent("Most jobs (classic night)"));
                if (GUILayout.Button("Back to the built-in mix")) { Undo.RecordObject(data, "Tasks"); data.tasks.Clear(); Save(data); }
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("THE COOK", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(so.FindProperty("ordersBase"), new GUIContent("Orders on night 1"));
            EditorGUILayout.PropertyField(so.FindProperty("ordersPerNight"), new GUIContent("More each night"));
            EditorGUILayout.PropertyField(so.FindProperty("burritoChance"), new GUIContent("Burrito chance"));
            EditorGUILayout.PropertyField(so.FindProperty("nachosChance"), new GUIContent("Nachos chance"));
        }

        // ---------------- play from here ----------------
        void PlayTab(NMMapData data)
        {
            Header("Press Play standing where the Scene view is looking (the point in the middle of it), facing the way it faces. No role cards, no free roam.");
            playMode = EditorGUILayout.Popup("Start", playMode, new[] { "A night", "A Day Shift" });
            playNight = EditorGUILayout.IntSlider(playMode == 0 ? "Night" : "Day", playNight, 1, playMode == 0 ? 6 : 5);
            if (playMode == 0) playRole = EditorGUILayout.Popup("Role", playRole < 0 ? 5 : playRole, ROLES);
            EditorGUILayout.Space();
            if (GUILayout.Button("▶  PLAY FROM HERE", GUILayout.Height(40))) PlayFromHere(data);
        }

        void PlayFromHere(NMMapData data)
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv == null) { ShowNotification(new GUIContent("Open a Scene view first")); return; }
            var pos = sv.pivot; pos.y = 0.1f;
            var pf = new NMGame.PlayFrom { pos = pos, yaw = sv.rotation.eulerAngles.y, mode = playMode, night = playNight, role = playMode == 0 && playRole < 5 ? playRole : -1 };
            EditorPrefs.SetString(NMGame.PLAY_FROM_KEY, JsonUtility.ToJson(pf));
            Save(data);
            EditorSceneManager.SaveOpenScenes();
            EditorApplication.isPlaying = true;
        }

        // ---------------- the Scene view ----------------
        void OnScene(SceneView sv)
        {
            if (Application.isPlaying) return;
            var g = Game(); if (g == null) return;
            var data = NMSceneBuilder.MapAsset();
            if (tab == T_PROPS && sel >= 0 && sel < data.props.Count) { Handles.color = new Color(1f, .85f, .2f); Handles.Label(data.props[sel].pos + Vector3.up * 1.8f, data.props[sel].kind, EditorStyles.whiteBoldLabel); }
            if (tab == T_BOTS && pickedBot >= 0)
            {
                var s = data.spots.Find(x => x.group == "home" && x.index == pickedBot);
                if (s != null) { Handles.color = NMGame.SPOT_COLS[6]; Handles.ArrowHandleCap(0, s.s + Vector3.up * 0.1f, Quaternion.Euler(0, s.rot.y, 0), 1.2f, EventType.Repaint); Handles.Label(s.s + Vector3.up * 2.2f, g.SpotLabel(s), EditorStyles.whiteBoldLabel); }
            }
            var gs = Groups;
            if (gs != null) SpotHandles(g, data, gs, sv);
            // after a drag ends: the data from what moved, and the fault panels rebuilt
            if (Event.current.type == EventType.MouseUp)
            {
                SyncObjects(g, data);
                if (faultsDirty) { faultsDirty = false; g.RebuildFaultPanels(); }
                Repaint();
            }
        }

        void SpotHandles(NMGame g, NMMapData data, int[] gs, SceneView sv)
        {
            var camPos = sv.camera.transform.position;
            for (int i = 0; i < data.spots.Count; i++)
            {
                var s = data.spots[i]; int k = NMGame.GroupOf(s);
                if (System.Array.IndexOf(gs, k) < 0 || s.group != NMGame.SPOT_GROUPS[k] || s.group == "home") continue;   // (start spots: the models themselves)
                var c = NMGame.SpotGrab(s) + (s.group == "rack" ? Vector3.up * 0.6f : Vector3.zero);
                float dist = (c - camPos).magnitude; if (dist > 70f) continue;
                Handles.color = i == sel ? Color.white : NMGame.SPOT_COLS[k];
                float size = HandleUtility.GetHandleSize(c) * 0.12f;
                if (Handles.Button(c, Quaternion.identity, size, size * 1.3f, Handles.SphereHandleCap)) { sel = i; Repaint(); }
                if (dist < 14f || i == sel) Handles.Label(c + Vector3.up * 0.35f, g.SpotLabel(s), EditorStyles.miniBoldLabel);
                if (NMGame.SpotHasStand(s)) { Handles.color = new Color(1, 1, 1, .5f); Handles.DrawDottedLine(s.s, s.d, 3f); }
            }
            if (sel < 0 || sel >= data.spots.Count) return;
            var sp = data.spots[sel]; if (System.Array.IndexOf(gs, NMGame.GroupOf(sp)) < 0 || sp.group == "home") return;
            var at = NMGame.SpotGrab(sp);
            EditorGUI.BeginChangeCheck();
            var na = Handles.PositionHandle(at, Quaternion.identity);
            Handles.color = Color.white;
            bool stand = NMGame.SpotHasStand(sp);
            var ns = stand ? Handles.FreeMoveHandle(sp.s, HandleUtility.GetHandleSize(sp.s) * 0.08f, Vector3.zero, Handles.CircleHandleCap) : sp.s;
            var nr = sp.group == "grime" ? Handles.RotationHandle(Quaternion.Euler(sp.rot), sp.d) : Quaternion.Euler(sp.rot);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(data, "Move spot");
                var dv = na - at;
                if (!stand) { sp.s += dv; sp.d = sp.s; }
                else if (dv.sqrMagnitude > 0) { sp.d += dv; sp.s += new Vector3(dv.x, 0, dv.z); }   // the thing moves, you stand with it
                else sp.s = new Vector3(ns.x, sp.s.y, ns.z);
                if (sp.group == "grime") sp.rot = nr.eulerAngles;
                if (tab == T_FAULTS) faultsDirty = true;
                EditorUtility.SetDirty(data);
                Repaint();
            }
        }

        // ---------------- helpers ----------------
        static Vector3 ViewPoint() { var sv = SceneView.lastActiveSceneView; var p = sv != null ? sv.pivot : Vector3.zero; p.y = 0; return p; }
        static Vector3 ViewBack() { var sv = SceneView.lastActiveSceneView; var b = sv != null ? Vector3.ProjectOnPlane(-sv.camera.transform.forward, Vector3.up) : Vector3.back; return b.sqrMagnitude > 1e-4f ? b.normalized : Vector3.back; }
        static void Frame(Vector3 at, float size) { var sv = SceneView.lastActiveSceneView; if (sv != null) sv.LookAt(at, sv.rotation, size); }
        static void Save(NMMapData data) { EditorUtility.SetDirty(data); AssetDatabase.SaveAssets(); SceneView.RepaintAll(); }
    }
}
