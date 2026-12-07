using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // THE IN-GAME MAP EDITOR (main menu > MAP EDITOR). Fly round the empty pizzeria and move things about:
    //  - Fly: hold the RIGHT mouse button to look, WASD to move, SPACE up, CTRL down, SHIFT faster.
    //  - Tabs: PROPS (decor, storage and your own prefabs), TASK SPOTS (where tasks appear), TASKS (the checklist).
    //  - LEFT click picks a prop / spot; drag it to move it along the floor. Z / X turn a prop 15°.
    //    DELETE removes it. F copies a prop, or adds a spot of the chosen kind (1-5) where the mouse points.
    //    PAGE UP / PAGE DOWN lift / lower a spot's object (a part on a shelf, grime on a wall).
    //  - SAVE: in Unity it goes into NMMap.asset; in a build, into nm_map.json. The walls you bump into and the
    //    animatronics' paths are worked out again straight away. DISCARD puts everything back.
    public partial class NMGame
    {
        [System.NonSerialized] public bool mapEdit;
        int meTab, meSel = -1, meAdd, mePrefab;
        float meYaw, mePitch, meMsgT; string meMsg = "", meBackup = "";
        bool meDrag, meRemoved; Vector3 meDragOff; Vector2 meScroll;
        Rect mePanel;
        static readonly string[] ME_TABS = { "PROPS", "TASK SPOTS", "TASKS" };

        void MapEditOpen()
        {
            if (map == null) MapLoad();
            meBackup = map.ToJson();
            if (!map.propsCaptured) CaptureProps(map);   // the first edit: the props as they are now
            if (!map.spotsCaptured) CaptureSpots(map);
            mapEdit = true; meTab = 0; meSel = -1; meDrag = false; meRemoved = false;
            var e = camTf.eulerAngles; meYaw = e.y; mePitch = e.x > 180 ? e.x - 360 : e.x;
            MeSay("MAP EDITOR · hold the right mouse button to look, WASD to fly");
        }

        void MeSay(string s) { meMsg = s; meMsgT = 4f; }

        void MapEditClose(bool save)
        {
            if (save)
            {
#if UNITY_EDITOR
                if (map == mapAsset && mapAsset != null) { UnityEditor.EditorUtility.SetDirty(mapAsset); UnityEditor.AssetDatabase.SaveAssets(); }
#endif
                if (!Application.isEditor)
                {
                    var pf = map.propPrefabs; map.propPrefabs = new List<GameObject>();
                    try { System.IO.File.WriteAllText(MapFile, map.ToJson()); } catch (System.Exception e) { Debug.LogWarning("Night Maintenance: couldn't save the map: " + e.Message); }
                    map.propPrefabs = pf;
                }
                // the floor's blockers and the animatronics' paths, again (the props already stand where you left them)
                var keep = map; ParseMap(); if (map != keep) map = keep;
                BuildBlockers();
                if (navSurface != null) navSurface.BuildNavMesh();
                builtMapStamp = map.Stamp();
                ShowToast("Map saved");
            }
            else
            {
                var pf = map.propPrefabs;
                JsonUtility.FromJsonOverwrite(meBackup, map); map.propPrefabs = pf;
                if (!map.propsCaptured) map.props.Clear();
                if (!meRemoved)   // copies / new props go; everything else back where it was
                {
                    int baseN = map.propsCaptured ? map.props.Count : decor.Count + clutter.Count;
                    for (int i = propTfs.Count - 1; i >= baseN; i--) { if (propTfs[i] != null) Kill(propTfs[i].gameObject); propTfs.RemoveAt(i); }
                    if (map.propsCaptured) for (int i = 0; i < propTfs.Count; i++) MePlaceProp(i);
                    else for (int i = 0; i < propTfs.Count && i < decor.Count + clutter.Count; i++) MeHome(i);
                }
                ShowToast("Map edits thrown away" + (meRemoved ? " · restart the game to see the removed props again" : ""));
            }
            mapEdit = false; meSel = -1;
            ShowMenuCamera();
        }

        // ---- every frame ----
        void MapEditUpdate(float dt)
        {
            RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.52f); RenderSettings.fogDensity = 0.004f;   // see what you're doing
            meMsgT -= dt;
            var ms = Mouse.current; var kb = Keyboard.current; if (ms == null || kb == null) return;
            // fly
            if (ms.rightButton.isPressed) { var md = ms.delta.ReadValue() * 0.15f; meYaw += md.x; mePitch = Mathf.Clamp(mePitch - md.y, -89f, 89f); }
            var rot = Quaternion.Euler(mePitch, meYaw, 0);
            var mv = new Vector3((Held(Key.D) ? 1 : 0) - (Held(Key.A) ? 1 : 0), (Held(Key.Space) ? 1 : 0) - (Held(Key.LeftCtrl) ? 1 : 0), (Held(Key.W) ? 1 : 0) - (Held(Key.S) ? 1 : 0));
            camTf.position += (rot * new Vector3(mv.x, 0, mv.z) + Vector3.up * mv.y) * dt * (Held(Key.LeftShift) ? 14f : 5f);
            camTf.rotation = rot;
            if (Pressed(Key.Escape)) { meSel = -1; meDrag = false; }
            if (meTab == 2) return;   // (the tasks tab is all buttons)

            var mp = ms.position.ReadValue();
            bool overPanel = mePanel.Contains(new Vector2(mp.x, Screen.height - mp.y));
            var ray = cam.ScreenPointToRay(mp);
            if (meTab == 1) for (int k = 0; k < 5; k++) if (Pressed(DIGITS[k + 1])) { meAdd = k; MeSay("Adding: " + SPOT_NAMES[k] + " (F adds one where the mouse points)"); }

            // pick, then drag along the floor
            if (ms.leftButton.wasPressedThisFrame && !overPanel)
            {
                meSel = meTab == 0 ? MePickProp(ray) : MePickSpot(ray);
                meDrag = meSel >= 0;
                if (meDrag && MeFloor(ray, MeY(), out var hit)) meDragOff = MePos() - hit; else meDragOff = Vector3.zero;
            }
            if (!ms.leftButton.isPressed) meDrag = false;
            if (meDrag && meSel >= 0 && MeFloor(ray, MeY(), out var at)) MeMove(at + meDragOff);

            if (meSel >= 0)
            {
                if (meTab == 0 && (Pressed(Key.Z) || Pressed(Key.X))) { map.props[meSel].yaw = Mathf.Repeat(map.props[meSel].yaw + (Pressed(Key.Z) ? -15f : 15f), 360f); MePlaceProp(meSel); }
                if (meTab == 1 && (Pressed(Key.PageUp) || Pressed(Key.PageDown))) map.spots[meSel].d += Vector3.up * (Pressed(Key.PageUp) ? 0.05f : -0.05f);
                if (Pressed(Key.Delete) || Pressed(Key.Backspace)) MeDelete();
            }
            if (Pressed(Key.F) && !overPanel)
            {
                if (meTab == 0 && meSel >= 0) MeCopyProp(meSel);
                else if (meTab == 1 && MeFloor(ray, 0, out var p)) MeAddSpot(meAdd, p);
            }
        }

        // ---- props ----
        int MePickProp(Ray ray)
        {
            int best = -1; float bestT = 1e9f;
            for (int i = 0; i < map.props.Count && i < propTfs.Count; i++)
            {
                if (propTfs[i] == null) continue;
                var p = map.props[i]; var c = p.pos + Vector3.up * 0.6f;
                float t = Vector3.Dot(c - ray.origin, ray.direction); if (t < 0) continue;
                float r = Mathf.Max(0.45f, Mathf.Max(p.foot.x, p.foot.y) * 0.5f);
                if ((ray.origin + ray.direction * t - c).magnitude < r && t < bestT) { bestT = t; best = i; }
            }
            if (best >= 0) MeSay(map.props[best].kind + " · drag to move · Z / X turn · F copy · DELETE remove");
            return best;
        }

        // a prop's object, where the map data has it (the Unity map editor uses these too)
        public void EditorPlaceProp(int i) => MePlaceProp(i);
        void MePlaceProp(int i)
        {
            if (i < 0 || i >= propTfs.Count || i >= map.props.Count || propTfs[i] == null) return;
            var p = map.props[i]; var t = propTfs[i];
            if (p.src == 0) { var turn = Quaternion.Euler(0, p.yaw, 0); t.SetPositionAndRotation(p.pos - turn * p.home, turn); }
            else if (p.src == 1) t.SetPositionAndRotation(p.pos, Quaternion.Euler(0, p.baseYaw + p.yaw, 0));
            else t.SetPositionAndRotation(p.pos, Quaternion.Euler(0, p.yaw, 0));
        }

        // (discarding the first edits, before the props were captured) a piece back where the code put it
        void MeHome(int i)
        {
            if (propTfs[i] == null) return;
            if (i < decor.Count) propTfs[i].SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            else { var c = clutter[i - decor.Count]; propTfs[i].SetPositionAndRotation(c.c, Quaternion.Euler(0, c.yaw, 0)); }
        }

        void MeCopyProp(int i) { int n = PropCopy(i, camTf.right * 0.9f); if (n >= 0) { meSel = n; MeSay("Copied " + map.props[n].kind); } }

        void MeAddPrefab(int slot)
        {
            var ray = cam.ScreenPointToRay(new Vector3(Screen.width / 2f, Screen.height / 2f));
            if (!MeFloor(ray, 0, out var at) || (at - camTf.position).magnitude > 25f) at = camTf.position + Vector3.ProjectOnPlane(camTf.forward, Vector3.up).normalized * 3f;
            int n = PropAddPrefab(slot, at);
            if (n < 0) { MeSay("That slot is empty"); return; }
            meSel = n; MeSay("Added " + map.props[n].kind);
        }

        // ---- the prop list's changes (here and in the Unity map editor): the map data and the objects together ----
        public int PropCopy(int i, Vector3 offset)
        {
            if (i < 0 || i >= map.props.Count || i >= propTfs.Count || propTfs[i] == null) return -1;
            var c = JsonUtility.FromJson<MapProp>(JsonUtility.ToJson(map.props[i]));
            c.pos += new Vector3(offset.x, 0, offset.z);
            var t = Instantiate(propTfs[i].gameObject, propTfs[i].parent).transform; t.name = propTfs[i].name;
            map.props.Add(c); while (propTfs.Count < map.props.Count - 1) propTfs.Add(null); propTfs.Add(t);
            MePlaceProp(map.props.Count - 1);
            return map.props.Count - 1;
        }
        public int PropAddPrefab(int slot, Vector3 at)
        {
            var pf = slot >= 0 && slot < map.propPrefabs.Count ? map.propPrefabs[slot] : null;
            if (pf == null || levelRoot == null) return -1;
            at.y = 0;
            var parent = levelRoot.Find("Furniture"); if (parent == null) parent = levelRoot;
            var t = Instantiate(pf, parent).transform; t.name = pf.name; t.SetPositionAndRotation(at, Quaternion.identity);
            var p = new MapProp { kind = pf.name, src = 2, prefab = slot, pos = at, home = at, scale = t.localScale, foot = MeasureFoot(t) };
            map.props.Add(p); while (propTfs.Count < map.props.Count - 1) propTfs.Add(null); propTfs.Add(t);
            return map.props.Count - 1;
        }
        public void PropDelete(int i)
        {
            if (i < 0 || i >= map.props.Count) return;
            if (i < propTfs.Count) { if (propTfs[i] != null) Kill(propTfs[i].gameObject); propTfs.RemoveAt(i); }
            map.props.RemoveAt(i);
        }

        // ---- spots ----
        int MePickSpot(Ray ray)
        {
            int best = -1; float bestT = 1e9f;
            for (int i = 0; i < map.spots.Count; i++)
            {
                var c = map.spots[i].group == "rack" ? map.spots[i].s + Vector3.up * 0.6f : map.spots[i].d;
                float t = Vector3.Dot(c - ray.origin, ray.direction); if (t < 0) continue;
                if ((ray.origin + ray.direction * t - c).magnitude < 0.35f && t < bestT) { bestT = t; best = i; }
            }
            if (best >= 0) MeSay(MeSpotName(map.spots[best]) + " · drag to move · PAGE UP / DOWN lift it · DELETE remove");
            return best;
        }

        string MeSpotName(MapSpot s)
        {
            if (s.group == "rack") return "SUPPLY RACK · " + RackName(s.index);
            int g = System.Array.IndexOf(SPOT_GROUPS, s.group); return g >= 0 ? SPOT_NAMES[g] : s.group;
        }

        void MeAddSpot(int g, Vector3 p)
        {
            var back = Vector3.ProjectOnPlane(-camTf.forward, Vector3.up).normalized;   // you stand on the camera's side of it
            var s = new MapSpot { group = SPOT_GROUPS[g], s = p, d = p };
            if (g == 2) { s.d = p + Vector3.up * 0.02f; s.s = p + back * 0.85f; }        // grime on the floor (lift it onto a wall with PAGE UP)
            else if (g == 3) { s.d = p + Vector3.up * 0.8f; s.s = p + back * 1.2f; }    // a table top
            else if (g == 4) { s.d = p + Vector3.up * 0.05f; s.s = p + back * 0.8f; }   // a part on the floor
            map.spots.Add(s); meSel = map.spots.Count - 1;
            MeSay("Added " + SPOT_NAMES[g]);
        }

        // ---- the selected thing ----
        float MeY() => meTab == 0 ? map.props[meSel].pos.y : map.spots[meSel].s.y;
        Vector3 MePos() => meTab == 0 ? map.props[meSel].pos : map.spots[meSel].s;
        void MeMove(Vector3 to)
        {
            if (meTab == 0) { map.props[meSel].pos = to; MePlaceProp(meSel); return; }
            var s = map.spots[meSel]; var dv = to - s.s; s.s += dv; s.d += dv;
        }
        void MeDelete()
        {
            if (meTab == 0)
            {
                MeSay("Removed " + map.props[meSel].kind); PropDelete(meSel); meRemoved = true;
            }
            else
            {
                if (map.spots[meSel].group == "rack") { MeSay("The supply racks can be moved, not removed"); return; }
                MeSay("Removed a spot"); map.spots.RemoveAt(meSel);
            }
            meSel = -1; meDrag = false;
        }

        static bool MeFloor(Ray ray, float y, out Vector3 at)
        {
            at = Vector3.zero;
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float t = (y - ray.origin.y) / ray.direction.y; if (t < 0) return false;
            at = ray.origin + ray.direction * t; return true;
        }

        // ================= the screen =================
        void DrawMapEdit(float w, float h)
        {
            // the spots: a coloured tag on each (you see them on every tab, picked one brighter)
            for (int i = 0; i < map.spots.Count; i++)
            {
                var sp = map.spots[i]; var c = sp.group == "rack" ? sp.s + Vector3.up * 0.6f : sp.d;
                var v = cam.WorldToScreenPoint(c); if (v.z < 0.2f || v.z > 40f) continue;
                int g = Mathf.Max(0, System.Array.IndexOf(SPOT_GROUPS, sp.group));
                bool on = meTab == 1 && i == meSel; float r = on ? 9 : meTab == 1 ? 6 : 3;
                Fill(new Rect(v.x - r, h - v.y - r, r * 2, r * 2), on ? Color.white : SPOT_COLS[g]);
                if (meTab == 1 && v.z < 14f) GUI.Label(new Rect(v.x + 9, h - v.y - 10, 220, 20), sp.group == "rack" ? RackName(sp.index) : sp.group, small);
                if (on) { var vs = cam.WorldToScreenPoint(sp.s); if (vs.z > 0.2f) Fill(new Rect(vs.x - 4, h - vs.y - 4, 8, 8), new Color(1f, 1f, 1f, 0.6f)); }
            }
            // the picked prop
            if (meTab == 0 && meSel >= 0 && meSel < map.props.Count)
            {
                var v = cam.WorldToScreenPoint(map.props[meSel].pos + Vector3.up * 1.4f);
                if (v.z > 0.2f) GUI.Label(new Rect(v.x - 120, h - v.y - 12, 240, 24), "▼ " + map.props[meSel].kind, big);
            }
            if (meMsgT > 0) GUI.Label(new Rect(0, h - 44, w, 28), meMsg, big);

            // the panel
            mePanel = new Rect(12, 12, 360, Mathf.Min(h - 24, meTab == 2 ? h - 24 : 420));
            Fill(mePanel, new Color(0, 0, 0, 0.72f));
            GUILayout.BeginArea(new Rect(mePanel.x + 10, mePanel.y + 8, mePanel.width - 20, mePanel.height - 16));
            GUILayout.Label("MAP EDITOR", big);
            int nt = GUILayout.Toolbar(meTab, ME_TABS);
            if (nt != meTab) { meTab = nt; meSel = -1; meDrag = false; }
            GUILayout.Space(6);
            if (meTab == 0) MePropsPanel(); else if (meTab == 1) MeSpotsPanel(); else MeTasksPanel();
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("SAVE", GUILayout.Height(34))) MapEditClose(true);
            if (GUILayout.Button("DISCARD", GUILayout.Height(34))) MapEditClose(false);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void MePropsPanel()
        {
            GUILayout.Label("Click a prop to pick it, drag to move it. Z / X turn it, F copies it, DELETE removes it.", small);
            GUILayout.Label(map.props.Count + " props", small);
            GUILayout.Space(4);
            GUILayout.Label("ADD ONE OF YOUR PROPS", label);
            if (map.propPrefabs.Count == 0) GUILayout.Label("(none yet: add your prefabs in Unity, Night Maintenance > Map Editor > Your prop models)", small);
            else
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("◀", GUILayout.Width(36))) mePrefab = (mePrefab + map.propPrefabs.Count - 1) % map.propPrefabs.Count;
                var pf = map.propPrefabs[Mathf.Clamp(mePrefab, 0, map.propPrefabs.Count - 1)];
                GUILayout.Label(pf != null ? pf.name : "(empty slot)", label, GUILayout.Width(180));
                if (GUILayout.Button("▶", GUILayout.Width(36))) mePrefab = (mePrefab + 1) % map.propPrefabs.Count;
                GUILayout.EndHorizontal();
                if (GUILayout.Button("ADD IN FRONT OF YOU")) MeAddPrefab(mePrefab);
            }
            if (meSel >= 0 && meSel < map.props.Count)
            {
                var p = map.props[meSel];
                GUILayout.Space(6);
                GUILayout.Label("PICKED: " + p.kind + "  ·  turned " + Mathf.RoundToInt(p.yaw) + "°", label);
                p.blocks = GUILayout.Toggle(p.blocks, " blocks the floor (you and the animatronics walk round it)");
            }
        }

        void MeSpotsPanel()
        {
            GUILayout.Label("Each dot is a place a task can appear. Click one to pick it, drag to move it. PAGE UP / DOWN lifts its object, DELETE removes it.", small);
            GUILayout.Space(4);
            GUILayout.Label("ADD (press F where the mouse points)", label);
            for (int g = 0; g < 5; g++)
            {
                int n = 0; foreach (var s in map.spots) if (s.group == SPOT_GROUPS[g]) n++;
                var old = GUI.color; GUI.color = SPOT_COLS[g];
                if (GUILayout.Toggle(meAdd == g, " " + (g + 1) + " · " + SPOT_NAMES[g] + "  (" + n + ")")) meAdd = g;
                GUI.color = old;
            }
            GUILayout.Label("Supply racks (purple) can be moved.", small);
        }

        void MeTasksPanel()
        {
            if (map.tasks.Count == 0)
            {
                GUILayout.Label("Tonight's checklist uses the built-in mix.", label);
                if (GUILayout.Button("USE MY OWN TASK LIST", GUILayout.Height(32))) map.tasks = DefaultTasks();
            }
            else
            {
                meScroll = GUILayout.BeginScrollView(meScroll);
                for (int i = 0; i < map.tasks.Count; i++)
                {
                    var t = map.tasks[i];
                    GUILayout.BeginHorizontal();
                    t.on = GUILayout.Toggle(t.on, "", GUILayout.Width(20));
                    t.label = GUILayout.TextField(string.IsNullOrEmpty(t.label) ? DefaultJobName(t.type) : t.label, GUILayout.Width(200));
                    if (t.label == DefaultJobName(t.type)) t.label = "";
                    if (GUILayout.Button("✕", GUILayout.Width(28))) { map.tasks.RemoveAt(i); GUILayout.EndHorizontal(); break; }
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    t.min = MeStep("min", t.min, 0, 9); t.max = MeStep("max", t.max, 0, 9);
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    t.chance = MeStepF("chance", t.chance, 0.1f, 0, 1, true); t.perNight = MeStepF("+/night", t.perNight, 0.5f, 0, 4, false);
                    GUILayout.EndHorizontal();
                    GUILayout.Space(6);
                }
                GUILayout.Label("ADD A TASK", label);
                foreach (var ty in RULE_TYPES) if (!map.tasks.Exists(x => x.type == ty) && GUILayout.Button(DefaultJobName(ty))) map.tasks.Add(new MapTask { type = ty });
                GUILayout.Space(6);
                GUILayout.Label("CLASSIC NIGHT", label);
                map.maxJobs = MeStep("most jobs", map.maxJobs, 1, 20);
                if (GUILayout.Button("BACK TO THE BUILT-IN MIX")) map.tasks.Clear();
                GUILayout.EndScrollView();
            }
            GUILayout.Space(6);
            GUILayout.Label("THE COOK", label);
            GUILayout.BeginHorizontal(); map.ordersBase = MeStep("orders", map.ordersBase, 1, 20); map.ordersPerNight = MeStep("+/night", map.ordersPerNight, 0, 5); GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal(); map.burritoChance = MeStepF("burrito", map.burritoChance, 0.05f, 0, 1, true); map.nachosChance = MeStepF("nachos", map.nachosChance, 0.05f, 0, 1, true); GUILayout.EndHorizontal();
            if (map.burritoChance + map.nachosChance > 1f) map.nachosChance = 1f - map.burritoChance;
        }

        int MeStep(string name, int v, int lo, int hi)
        {
            GUILayout.Label(name + " " + v, small, GUILayout.Width(80));
            if (GUILayout.Button("-", GUILayout.Width(24))) v--;
            if (GUILayout.Button("+", GUILayout.Width(24))) v++;
            return Mathf.Clamp(v, lo, hi);
        }
        float MeStepF(string name, float v, float step, float lo, float hi, bool pct)
        {
            GUILayout.Label(name + " " + (pct ? Mathf.RoundToInt(v * 100) + "%" : v.ToString("0.#")), small, GUILayout.Width(90));
            if (GUILayout.Button("-", GUILayout.Width(24))) v -= step;
            if (GUILayout.Button("+", GUILayout.Width(24))) v += step;
            return Mathf.Clamp(Mathf.Round(v * 100f) / 100f, lo, hi);
        }
    }
}
