using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace NightMaintenance.EditorTools
{
    // Night Maintenance > Map Editor: move the props and decor, the task spots and the supply racks with handles in the
    // Scene view, add your own props, and set up the night's tasks, all without code. Everything is saved in
    // Assets/NightMaintenance/NMMap.asset (a rebuild never overwrites it).
    //  - PROPS: click a prop's yellow box in the Scene view, then drag its arrows / turn its ring.
    //  - TASK SPOTS: click a dot (coloured by task), then drag its arrows. The small white dot is where you stand.
    //  - TASKS: the checklist's tasks, how many, how often, their names; the cook's orders.
    //  - PLAY: press Play standing where the Scene view is looking, on the night / role you pick.
    // Moves show straight away; REBUILD THE SCENE (or just Play) builds the walls you bump into and the animatronics' paths.
    public class NMMapEditorWindow : EditorWindow
    {
        int tab, sel = -1, addGroup, playNight = 1, playMode, playRole = NMGame.R_ALL;
        Vector2 scroll;
        static readonly string[] TABS = { "Props", "Task spots", "Tasks", "Play" };
        static readonly string[] ROLES = { "Cook", "Security", "Maintenance", "Janitor", "All jobs (classic)", "Pick on the cards" };

        [MenuItem("Night Maintenance/Map Editor", false, 4)]
        static void Open() { GetWindow<NMMapEditorWindow>("Map Editor").Show(); }

        void OnEnable() { SceneView.duringSceneGui += OnScene; }
        void OnDisable() { SceneView.duringSceneGui -= OnScene; }

        static NMGame Game() => Object.FindFirstObjectByType<NMGame>();

        // the scene's game, pointed at the map asset, with the building's numbers worked out
        NMGame Ready(NMMapData data)
        {
            var g = Game(); if (g == null) return null;
            if (g.MapAsset != data) { g.EditorSetMap(data); EditorUtility.SetDirty(g); EditorSceneManager.MarkSceneDirty(g.gameObject.scene); }
            if (g.map != data) g.EditorParse();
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
            int nt = GUILayout.Toolbar(tab, TABS);
            if (nt != tab) { tab = nt; sel = -1; SceneView.RepaintAll(); }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            var so = new SerializedObject(data); so.Update();
            switch (tab)
            {
                case 0: PropsTab(g, data, so); break;
                case 1: SpotsTab(g, data); break;
                case 2: TasksTab(data, so); break;
                case 3: PlayTab(data); break;
            }
            so.ApplyModifiedProperties();
            EditorGUILayout.EndScrollView();
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("Moves show straight away. Rebuild the scene (or just press Play) to update the walls you bump into and the animatronics' paths.", MessageType.None);
            if (GUILayout.Button("REBUILD THE SCENE WITH THESE EDITS", GUILayout.Height(28))) { AssetDatabase.SaveAssets(); NMSceneBuilder.Build(); GUIUtility.ExitGUI(); }
        }

        // ---------------- props ----------------
        void PropsTab(NMGame g, NMMapData data, SerializedObject so)
        {
            if (!data.propsCaptured)
            {
                EditorGUILayout.HelpBox("The props are still placed by the code. Start editing to copy them into the map asset (nothing moves).", MessageType.Info);
                if (GUILayout.Button("START EDITING THE PROPS", GUILayout.Height(30))) { Undo.RecordObject(data, "Capture props"); g.CaptureProps(data); Save(data); }
                return;
            }
            EditorGUILayout.LabelField(data.props.Count + " props. Click a yellow box in the Scene view, then drag its arrows / ring.", EditorStyles.wordWrappedLabel);
            if (sel >= 0 && sel < data.props.Count)
            {
                var p = data.props[sel];
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("PICKED: " + p.kind + (p.src == 2 ? " (your prop)" : p.src == 1 ? " (storage)" : " (decor)"), EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                var pos = EditorGUILayout.Vector3Field("Position", p.pos);
                float yaw = EditorGUILayout.Slider("Turned", p.yaw, 0, 360);
                bool blocks = EditorGUILayout.Toggle(new GUIContent("Blocks the floor", "You and the animatronics walk round it"), p.blocks);
                Vector3 scale = p.src == 2 ? EditorGUILayout.Vector3Field("Scale", p.scale) : p.scale;
                if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(data, "Edit prop"); p.pos = pos; p.yaw = yaw; p.blocks = blocks; p.scale = scale; Moved(g, data, sel); }
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Copy")) { Undo.RecordObject(data, "Copy prop"); sel = g.PropCopy(sel, new Vector3(1f, 0, 0)); Save(data); }
                if (GUILayout.Button("Remove")) { Undo.RecordObject(data, "Remove prop"); g.PropDelete(sel); sel = -1; Save(data); }
                if (GUILayout.Button("Frame it")) { var sv = SceneView.lastActiveSceneView; if (sv != null) sv.LookAt(p.pos + Vector3.up * 0.5f, sv.rotation, 4f); }
                GUILayout.EndHorizontal();
            }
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
                    var sv = SceneView.lastActiveSceneView;
                    sel = g.PropAddPrefab(i, sv != null ? sv.pivot : Vector3.zero);
                    Save(data);
                }
            }
            EditorGUILayout.Space();
            if (GUILayout.Button("Put every prop back where the code places them")
                && EditorUtility.DisplayDialog("Map Editor", "Forget every prop edit (moves, copies, removals and your own props)?", "Forget them", "Cancel"))
            { Undo.RecordObject(data, "Reset props"); data.propsCaptured = false; data.props.Clear(); sel = -1; Save(data); NMSceneBuilder.Build(); GUIUtility.ExitGUI(); }
        }

        // ---------------- task spots ----------------
        void SpotsTab(NMGame g, NMMapData data)
        {
            if (!data.spotsCaptured)
            {
                EditorGUILayout.HelpBox("The task spots are still the code's. Start editing to copy them into the map asset (nothing moves).", MessageType.Info);
                if (GUILayout.Button("START EDITING THE TASK SPOTS", GUILayout.Height(30))) { Undo.RecordObject(data, "Capture spots"); g.CaptureSpots(data); Save(data); }
                return;
            }
            EditorGUILayout.LabelField("Each dot is a place a task can appear (coloured by task). Click one, then drag its arrows. The small white dot is where you stand to do it.", EditorStyles.wordWrappedLabel);
            for (int k = 0; k < 5; k++)
            {
                int n = 0; foreach (var s in data.spots) if (s.group == NMGame.SPOT_GROUPS[k]) n++;
                GUILayout.BeginHorizontal();
                var old = GUI.color; GUI.color = NMGame.SPOT_COLS[k]; GUILayout.Label("■", GUILayout.Width(16)); GUI.color = old;
                GUILayout.Label(NMGame.SPOT_NAMES[k] + "  (" + n + ")", GUILayout.Width(200));
                if (GUILayout.Button("Add one")) { Undo.RecordObject(data, "Add spot"); AddSpot(data, k); }
                GUILayout.EndHorizontal();
            }
            if (sel >= 0 && sel < data.spots.Count)
            {
                var s = data.spots[sel];
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("PICKED: " + (s.group == "rack" ? "supply rack · " + NMGame.RackName(s.index) : s.group), EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                var d = EditorGUILayout.Vector3Field("The thing", s.d);
                var st = EditorGUILayout.Vector3Field("You stand", s.s);
                var r = s.group == "grime" ? EditorGUILayout.Vector3Field("Faces (rotation)", s.rot) : s.rot;
                if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(data, "Edit spot"); s.d = d; s.s = st; s.rot = r; Save(data); }
                GUILayout.BeginHorizontal();
                GUI.enabled = s.group != "rack";
                if (GUILayout.Button("Remove")) { Undo.RecordObject(data, "Remove spot"); data.spots.RemoveAt(sel); sel = -1; Save(data); }
                GUI.enabled = true;
                if (GUILayout.Button("Frame it")) { var sv = SceneView.lastActiveSceneView; if (sv != null) sv.LookAt(s.d, sv.rotation, 3f); }
                GUILayout.EndHorizontal();
            }
            EditorGUILayout.Space();
            if (GUILayout.Button("Put every task spot back where the code places them")
                && EditorUtility.DisplayDialog("Map Editor", "Forget every task spot edit?", "Forget them", "Cancel"))
            { Undo.RecordObject(data, "Reset spots"); data.spotsCaptured = false; data.spots.Clear(); sel = -1; Save(data); }
        }

        void AddSpot(NMMapData data, int k)
        {
            var sv = SceneView.lastActiveSceneView;
            var p = sv != null ? sv.pivot : Vector3.zero; p.y = 0;
            var back = sv != null ? Vector3.ProjectOnPlane(-sv.camera.transform.forward, Vector3.up).normalized : Vector3.back;
            var s = new MapSpot { group = NMGame.SPOT_GROUPS[k], s = p, d = p };
            if (k == 2) { s.d = p + Vector3.up * 0.02f; s.s = p + back * 0.85f; }
            else if (k == 3) { s.d = p + Vector3.up * 0.8f; s.s = p + back * 1.2f; }
            else if (k == 4) { s.d = p + Vector3.up * 0.05f; s.s = p + back * 0.8f; }
            data.spots.Add(s); sel = data.spots.Count - 1; Save(data);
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
                EditorGUILayout.LabelField("Each task: on/off, its checklist name (empty = the usual), the chance it's on tonight's list, how many (min to max), and extra ones each night after night 1. On a role night each task goes to its role.", EditorStyles.wordWrappedLabel);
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
            EditorGUILayout.LabelField("Press Play standing where the Scene view is looking (the point in the middle of it), facing the way it faces.", EditorStyles.wordWrappedLabel);
            playMode = EditorGUILayout.Popup("Start", playMode, new[] { "A night", "A Day Shift" });
            playNight = EditorGUILayout.IntSlider(playMode == 0 ? "Night" : "Day", playNight, 1, playMode == 0 ? 6 : 5);
            if (playMode == 0) playRole = EditorGUILayout.Popup("Role", playRole < 0 ? 5 : playRole, ROLES);
            EditorGUILayout.Space();
            if (GUILayout.Button("▶  PLAY FROM HERE", GUILayout.Height(40)))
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
        }

        // ---------------- the Scene view ----------------
        void OnScene(SceneView sv)
        {
            if (Application.isPlaying) return;
            var g = Game(); if (g == null) return;
            var data = NMSceneBuilder.MapAsset();
            if (tab == 0 && data.propsCaptured) PropHandles(g, data);
            if (tab == 1 && data.spotsCaptured) SpotHandles(data);
        }

        void PropHandles(NMGame g, NMMapData data)
        {
            var cam = SceneView.currentDrawingSceneView.camera.transform.position;
            for (int i = 0; i < data.props.Count; i++)
            {
                var p = data.props[i];
                if ((p.pos - cam).sqrMagnitude > 60f * 60f) continue;
                Handles.color = i == sel ? Color.white : new Color(1f, .85f, .2f, .8f);
                float sz = Mathf.Clamp(Mathf.Max(p.foot.x, p.foot.y) * 0.35f, 0.15f, 0.6f);
                if (Handles.Button(p.pos + Vector3.up * 0.1f, Quaternion.Euler(0, p.yaw, 0), sz, sz, Handles.CubeHandleCap)) { sel = i; Repaint(); }
            }
            if (sel < 0 || sel >= data.props.Count) return;
            var s = data.props[sel];
            Handles.Label(s.pos + Vector3.up * 1.6f, s.kind, EditorStyles.whiteBoldLabel);
            EditorGUI.BeginChangeCheck();
            var np = Handles.PositionHandle(s.pos, Quaternion.identity);
            Handles.color = new Color(1f, .85f, .2f);
            var nr = Handles.Disc(Quaternion.Euler(0, s.yaw, 0), s.pos + Vector3.up * 0.05f, Vector3.up, Mathf.Max(0.6f, Mathf.Max(s.foot.x, s.foot.y) * 0.7f), false, 15f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(data, "Move prop");
                s.pos = new Vector3(np.x, s.pos.y, np.z) + Vector3.up * (np.y - s.pos.y);
                s.yaw = Mathf.Repeat(nr.eulerAngles.y, 360f);
                Moved(g, data, sel);
                Repaint();
            }
        }

        void SpotHandles(NMMapData data)
        {
            for (int i = 0; i < data.spots.Count; i++)
            {
                var s = data.spots[i];
                int k = Mathf.Max(0, System.Array.IndexOf(NMGame.SPOT_GROUPS, s.group));
                var c = s.group == "rack" ? s.s + Vector3.up * 0.6f : s.d;
                Handles.color = i == sel ? Color.white : NMGame.SPOT_COLS[k];
                if (Handles.Button(c, Quaternion.identity, 0.18f, 0.22f, Handles.SphereHandleCap)) { sel = i; Repaint(); }
                if (s.group != "rack" && s.group != "spill" && s.group != "bag") { Handles.color = new Color(1, 1, 1, .5f); Handles.DrawDottedLine(s.s, s.d, 3f); }
            }
            if (sel < 0 || sel >= data.spots.Count) return;
            var sp = data.spots[sel];
            var at = sp.group == "rack" ? sp.s : sp.d;
            Handles.Label(at + Vector3.up * 0.5f, sp.group == "rack" ? NMGame.RackName(sp.index) : sp.group, EditorStyles.whiteBoldLabel);
            EditorGUI.BeginChangeCheck();
            var na = Handles.PositionHandle(at, Quaternion.identity);
            Handles.color = Color.white;
            var ns = sp.group == "rack" || sp.group == "spill" || sp.group == "bag" ? sp.s
                   : Handles.FreeMoveHandle(sp.s, 0.12f, Vector3.zero, Handles.CircleHandleCap);
            var nr = sp.group == "grime" ? Handles.RotationHandle(Quaternion.Euler(sp.rot), sp.d) : Quaternion.Euler(sp.rot);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(data, "Move spot");
                var dv = na - at;
                if (sp.group == "rack" || sp.group == "spill" || sp.group == "bag") { sp.s += dv; sp.d = sp.s; }
                else if (dv.sqrMagnitude > 0) { sp.d += dv; sp.s += new Vector3(dv.x, 0, dv.z); }   // the thing moves, you stand with it
                else sp.s = new Vector3(ns.x, sp.s.y, ns.z);
                if (sp.group == "grime") sp.rot = nr.eulerAngles;
                EditorUtility.SetDirty(data);
                Repaint();
            }
        }

        static void Moved(NMGame g, NMMapData data, int i)
        {
            g.EditorPlaceProp(i);
            EditorUtility.SetDirty(data);
            if (i < g.PropTfs.Count && g.PropTfs[i] != null) { g.PropTfs[i].localScale = data.props[i].src == 2 ? data.props[i].scale : g.PropTfs[i].localScale; EditorUtility.SetDirty(g.PropTfs[i]); }
            EditorSceneManager.MarkSceneDirty(g.gameObject.scene);
        }

        static void Save(NMMapData data) { EditorUtility.SetDirty(data); AssetDatabase.SaveAssets(); SceneView.RepaintAll(); }
    }
}
