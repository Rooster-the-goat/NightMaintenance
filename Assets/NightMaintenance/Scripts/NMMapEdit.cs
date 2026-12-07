using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // THE IN-GAME MAP EDITOR (main menu > MAP EDITOR). Fly round the empty pizzeria and move things about:
    //  - Fly: hold the RIGHT mouse button to look, WASD to move, SPACE up, CTRL down, SHIFT faster, the WHEEL to zoom.
    //  - Tabs: PROPS · ANIMATRONICS (start spots, patrol points) · TASK SPOTS · FAULTS (panels, fuse boxes, settings) · TASKS.
    //  - Point at something: its name shows. LEFT click picks it, drag to move it along the floor (G: snap to a
    //    25 cm grid). Z / X turn it. F copies a prop / adds a new spot where the mouse points. DELETE removes it.
    //    PAGE UP / DOWN lift / lower a spot's object. CTRL + Z undoes a move. ESC lets go.
    //  - SAVE: in Unity it goes into NMMap.asset; in a build, into nm_map.json. The walls you bump into and the
    //    animatronics' paths are worked out again straight away. DISCARD puts everything back.
    public partial class NMGame
    {
        [System.NonSerialized] public bool mapEdit;
        int meTab, meSel = -1, meHover = -1, meAdd, mePrefab;
        float meYaw, mePitch, meMsgT; string meMsg = "", meBackup = "";
        bool meDrag, meRemoved, meSnap, meFaultsMoved; Vector3 meDragOff; Vector2 meScroll;
        Rect mePanel;
        readonly List<string> meUndo = new List<string>();
        static readonly string[] ME_TABS = { "PROPS", "ANIMATRONICS", "TASK SPOTS", "FAULTS", "TASKS" };
        const int ME_PROPS = 0, ME_BOTS = 1, ME_SPOTS = 2, ME_FAULTS = 3, ME_TASKS = 4;
        int[] MeGroups => meTab == ME_BOTS ? BOT_GROUPS : meTab == ME_SPOTS ? TASK_GROUPS : meTab == ME_FAULTS ? FAULT_GROUPS : null;
        bool MeSpotTab => MeGroups != null;

        void MapEditOpen()
        {
            if (map == null) MapLoad();
            meBackup = map.ToJson();
            CaptureAll(map);   // everything into the map data, as it is now (nothing moves)
            mapEdit = true; meTab = ME_PROPS; meSel = meHover = -1; meDrag = false; meRemoved = false; meFaultsMoved = false; meUndo.Clear();
            var e = camTf.eulerAngles; meYaw = e.y; mePitch = e.x > 180 ? e.x - 360 : e.x;
            MeSay("Hold the RIGHT mouse button to look around · WASD to fly · point at something and click it");
        }

        void MeSay(string s) { meMsg = s; meMsgT = 5f; }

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
                RebuildFaultPanels();
                if (navSurface != null) navSurface.BuildNavMesh();
                builtMapStamp = MapStampNow;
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
                var keep = map; ParseMap(); if (map != keep) map = keep;   // the start spots, fault panels... back too
                if (meFaultsMoved) RebuildFaultPanels();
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
            // typing in a name / message box: the keys are for the box, not for flying (a click off the panel lets go of it)
            if (ms.leftButton.wasPressedThisFrame && !mePanel.Contains(new Vector2(ms.position.ReadValue().x, Screen.height - ms.position.ReadValue().y))) GUIUtility.keyboardControl = 0;
            if (GUIUtility.keyboardControl != 0) { if (Pressed(Key.Escape) || Pressed(Key.Enter)) GUIUtility.keyboardControl = 0; return; }
            // fly
            if (ms.rightButton.isPressed) { var md = ms.delta.ReadValue() * 0.15f; meYaw += md.x; mePitch = Mathf.Clamp(mePitch - md.y, -89f, 89f); }
            var rot = Quaternion.Euler(mePitch, meYaw, 0);
            bool ctrl = Held(Key.LeftCtrl);
            var mv = new Vector3((Held(Key.D) ? 1 : 0) - (Held(Key.A) ? 1 : 0), (Held(Key.Space) ? 1 : 0) - (ctrl ? 1 : 0), (Held(Key.W) ? 1 : 0) - (Held(Key.S) ? 1 : 0));
            float wheel = ms.scroll.ReadValue().y;
            camTf.position += (rot * new Vector3(mv.x, 0, mv.z) + Vector3.up * mv.y) * dt * (Held(Key.LeftShift) ? 14f : 5f) + rot * Vector3.forward * Mathf.Clamp(wheel, -1, 1) * 1.2f;
            camTf.rotation = rot;
            if (Pressed(Key.Escape)) { meSel = -1; meDrag = false; }
            if (Pressed(Key.G)) { meSnap = !meSnap; MeSay(meSnap ? "Snapping to a 25 cm grid" : "Snapping off"); }
            if (ctrl && Pressed(Key.Z)) { MeUndo(); return; }
            if (meTab == ME_TASKS) return;   // (the tasks tab is all buttons)

            var mp = ms.position.ReadValue();
            bool overPanel = mePanel.Contains(new Vector2(mp.x, Screen.height - mp.y));
            var ray = cam.ScreenPointToRay(mp);
            meHover = overPanel || meDrag ? -1 : meTab == ME_PROPS ? MePickProp(ray) : MePickSpot(ray);
            if (meTab == ME_SPOTS) for (int k = 0; k < 5; k++) if (Pressed(DIGITS[k + 1])) { meAdd = k; MeSay("F adds a " + SPOT_NAMES[k] + " where the mouse points"); }

            // pick, then drag along the floor
            if (ms.leftButton.wasPressedThisFrame && !overPanel)
            {
                meSel = meHover;
                meDrag = meSel >= 0;
                if (meDrag) { MeSnapshot(); MeSay(MeName(meSel) + MeKeys()); }
                if (meDrag && MeFloor(ray, MeY(), out var hit)) meDragOff = MePos() - hit; else meDragOff = Vector3.zero;
            }
            if (meDrag && !ms.leftButton.isPressed) { meDrag = false; MeDropped(); }
            if (meDrag && meSel >= 0 && MeFloor(ray, MeY(), out var at)) { var to = at + meDragOff; if (meSnap) to = new Vector3(Mathf.Round(to.x * 4) / 4, to.y, Mathf.Round(to.z * 4) / 4); MeMove(to); }

            if (meSel >= 0 && !ctrl)
            {
                if (Pressed(Key.Z) || Pressed(Key.X)) { MeSnapshot(); MeTurn(Pressed(Key.X) ? 15f : -15f); }
                if (MeSpotTab && (Pressed(Key.PageUp) || Pressed(Key.PageDown))) { MeSnapshot(); map.spots[meSel].d += Vector3.up * (Pressed(Key.PageUp) ? 0.05f : -0.05f); MeDropped(); }
                if (Pressed(Key.Delete) || Pressed(Key.Backspace)) MeDelete();
            }
            if (Pressed(Key.F) && !overPanel)
            {
                if (meTab == ME_PROPS) { if (meSel >= 0) MeCopyProp(meSel); else MeSay("Pick a prop first, then F copies it"); }
                else if (MeFloor(ray, 0, out var p)) MeAddSpot(meTab == ME_BOTS ? 7 : meTab == ME_FAULTS ? 9 : meAdd, p);
            }
        }

        string MeName(int i) => i < 0 ? "" : meTab == ME_PROPS ? (i < map.props.Count ? map.props[i].kind : "") : (i < map.spots.Count ? SpotLabel(map.spots[i]) : "");
        string MeKeys() => meTab == ME_PROPS ? " · drag to move · Z / X turn · F copy · DELETE remove"
                         : " · drag to move" + (map.spots[meSel].group == "home" ? " · Z / X turn" : "") + (SpotHasStand(map.spots[meSel]) ? " · PAGE UP / DOWN lift" : "") + (SpotRemovable(map.spots[meSel]) ? " · DELETE remove" : "");

        // ---- undo (moves, turns, lifts) ----
        void MeSnapshot() { meUndo.Add(map.ToJson()); if (meUndo.Count > 40) meUndo.RemoveAt(0); }
        void MeUndo()
        {
            if (meUndo.Count == 0) { MeSay("Nothing to undo"); return; }
            var pf = map.propPrefabs; JsonUtility.FromJsonOverwrite(meUndo[meUndo.Count - 1], map); map.propPrefabs = pf;
            meUndo.RemoveAt(meUndo.Count - 1);
            for (int i = 0; i < propTfs.Count; i++) MePlaceProp(i);
            ApplyMapHomes();
            if (meTab == ME_FAULTS) { RebuildFaultPanels(); meFaultsMoved = true; }
            meSel = -1; MeSay("Undone");
        }

        // ---- picking ----
        int MePickProp(Ray ray)
        {
            int best = -1; float bestT = 1e9f;
            for (int i = 0; i < map.props.Count && i < propTfs.Count; i++)
            {
                if (propTfs[i] == null) continue;
                var p = map.props[i]; var c = p.pos + Vector3.up * 0.6f;
                float t = Vector3.Dot(c - ray.origin, ray.direction); if (t < 0 || t > 60f) continue;
                float r = Mathf.Max(0.45f, Mathf.Max(p.foot.x, p.foot.y) * 0.5f);
                if ((ray.origin + ray.direction * t - c).magnitude < r && t < bestT) { bestT = t; best = i; }
            }
            return best;
        }

        int MePickSpot(Ray ray)
        {
            int best = -1; float bestT = 1e9f; var gs = MeGroups;
            for (int i = 0; i < map.spots.Count; i++)
            {
                if (System.Array.IndexOf(gs, GroupOf(map.spots[i])) < 0) continue;
                var c = SpotGrab(map.spots[i]) + (map.spots[i].group == "home" || map.spots[i].group == "rack" ? Vector3.up * 0.6f : Vector3.zero);
                float t = Vector3.Dot(c - ray.origin, ray.direction); if (t < 0 || t > 60f) continue;
                float r = map.spots[i].group == "home" ? 0.6f : 0.35f;
                if ((ray.origin + ray.direction * t - c).magnitude < r && t < bestT) { bestT = t; best = i; }
            }
            return best;
        }

        // ---- props ----
        // a prop's object, where the map data has it (the Unity map editor uses these too)
        public void EditorPlaceProp(int i) => MePlaceProp(i);
        void MePlaceProp(int i)
        {
            if (i < 0 || i >= propTfs.Count || i >= map.props.Count || propTfs[i] == null) return;
            var p = map.props[i]; var t = propTfs[i];
            if (p.src == 0) { var turn = Quaternion.Euler(0, p.yaw, 0); t.SetPositionAndRotation(p.pos - turn * p.home, turn); }
            else if (p.src == 1) t.SetPositionAndRotation(p.pos, Quaternion.Euler(0, p.baseYaw + p.yaw, 0));
            else { t.SetPositionAndRotation(p.pos, Quaternion.Euler(0, p.yaw, 0)); t.localScale = p.scale; }
        }
        // ... and the other way round: the map data from where its object is now (the Unity map editor: you moved it)
        public bool PropFromObject(int i)
        {
            if (i < 0 || i >= propTfs.Count || i >= map.props.Count || propTfs[i] == null) return false;
            var p = map.props[i]; var t = propTfs[i];
            float yaw = t.eulerAngles.y; Vector3 pos;
            if (p.src == 0) pos = t.position + Quaternion.Euler(0, yaw, 0) * p.home;
            else { pos = t.position; if (p.src == 1) yaw -= p.baseYaw; }
            yaw = Mathf.Repeat(yaw, 360f);
            bool moved = (pos - p.pos).sqrMagnitude > 1e-6f || Mathf.Abs(Mathf.DeltaAngle(yaw, p.yaw)) > 0.01f || (p.src == 2 && (t.localScale - p.scale).sqrMagnitude > 1e-6f);
            if (!moved) return false;
            p.pos = pos; p.yaw = yaw; if (p.src == 2) p.scale = t.localScale;
            return true;
        }
        // which prop an object belongs to (the Unity map editor: you clicked part of it)
        public int PropOfObject(Transform t)
        {
            for (; t != null; t = t.parent) { int i = propTfs.IndexOf(t); if (i >= 0) return i; }
            return -1;
        }

        // (discarding the first edits, before the props were captured) a piece back where the code put it
        void MeHome(int i)
        {
            if (propTfs[i] == null) return;
            if (i < decor.Count) propTfs[i].SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            else { var c = clutter[i - decor.Count]; propTfs[i].SetPositionAndRotation(c.c, Quaternion.Euler(0, c.yaw, 0)); }
        }

        void MeCopyProp(int i) { int n = PropCopy(i, camTf.right * 0.9f); if (n >= 0) { meSel = n; meUndo.Clear(); MeSay("Copied " + map.props[n].kind + " · drag it where you want it"); } }

        void MeAddPrefab(int slot)
        {
            var ray = cam.ScreenPointToRay(new Vector3(Screen.width / 2f, Screen.height / 2f));
            if (!MeFloor(ray, 0, out var at) || (at - camTf.position).magnitude > 25f) at = camTf.position + Vector3.ProjectOnPlane(camTf.forward, Vector3.up).normalized * 3f;
            int n = PropAddPrefab(slot, at);
            if (n < 0) { MeSay("That slot is empty"); return; }
            meSel = n; meUndo.Clear(); MeSay("Added " + map.props[n].kind + " · drag it where you want it");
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
        void MeAddSpot(int g, Vector3 p)
        {
            var back = Vector3.ProjectOnPlane(-camTf.forward, Vector3.up).normalized;   // you stand on the camera's side of it
            map.spots.Add(NewSpot(g, p, back)); meSel = map.spots.Count - 1; meUndo.Clear();
            if (g == 9) { RebuildFaultPanels(); meFaultsMoved = true; }
            MeSay("Added a " + SPOT_NAMES[g] + " · drag it where you want it");
        }
        // a new spot of group g at p (back: the way you stand from it)
        public static MapSpot NewSpot(int g, Vector3 p, Vector3 back)
        {
            p.y = 0;
            var s = new MapSpot { group = SPOT_GROUPS[g], s = p, d = p };
            if (g == 2) { s.d = p + Vector3.up * 0.02f; s.s = p + back * 0.85f; }        // grime on the floor (lift it onto a wall with PAGE UP)
            else if (g == 3) { s.d = p + Vector3.up * 0.8f; s.s = p + back * 1.2f; }    // a table top
            else if (g == 4) { s.d = p + Vector3.up * 0.05f; s.s = p + back * 0.8f; }   // a part on the floor
            else if (g == 9) { s.d = p + Vector3.up * 1.0f; s.s = p + back * 0.85f; }   // a fuse box on a wall
            return s;
        }

        // ---- the picked thing ----
        float MeY() => meTab == ME_PROPS ? map.props[meSel].pos.y : map.spots[meSel].s.y;
        Vector3 MePos() => meTab == ME_PROPS ? map.props[meSel].pos : map.spots[meSel].s;
        void MeMove(Vector3 to)
        {
            if (meTab == ME_PROPS) { map.props[meSel].pos = to; MePlaceProp(meSel); return; }
            var s = map.spots[meSel]; var dv = to - s.s; s.s += dv; s.d += dv;
            if (s.group == "home") ApplyMapHomes();   // the animatronic walks with it
        }
        void MeTurn(float by)
        {
            if (meTab == ME_PROPS) { map.props[meSel].yaw = Mathf.Repeat(map.props[meSel].yaw + by, 360f); MePlaceProp(meSel); return; }
            var s = map.spots[meSel];
            if (s.group == "home") { s.rot.y = Mathf.Repeat(s.rot.y + by, 360f); ApplyMapHomes(); }
            else if (s.group == "grime") s.rot.y = Mathf.Repeat(s.rot.y + by, 360f);
        }
        void MeDropped()
        {
            if (meTab == ME_FAULTS) { RebuildFaultPanels(); meFaultsMoved = true; }
        }
        void MeDelete()
        {
            if (meTab == ME_PROPS)
            {
                MeSay("Removed " + map.props[meSel].kind); PropDelete(meSel); meRemoved = true;
            }
            else
            {
                if (!SpotRemovable(map.spots[meSel])) { MeSay("That one can be moved, not removed"); return; }
                MeSay("Removed a " + SPOT_NAMES[GroupOf(map.spots[meSel])]); map.spots.RemoveAt(meSel);
                if (meTab == ME_FAULTS) { RebuildFaultPanels(); meFaultsMoved = true; }
            }
            meSel = -1; meDrag = false; meUndo.Clear();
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
            var gs = MeGroups;
            // the spots of this tab: a coloured dot on each (the task spots tab shows the rest faintly)
            for (int i = 0; i < map.spots.Count; i++)
            {
                var sp = map.spots[i]; int g = GroupOf(sp);
                bool mine = gs != null && System.Array.IndexOf(gs, g) >= 0;
                if (!mine && meTab != ME_SPOTS) continue;
                var c = SpotGrab(sp) + (sp.group == "home" || sp.group == "rack" ? Vector3.up * 0.6f : Vector3.zero);
                var v = cam.WorldToScreenPoint(c); if (v.z < 0.2f || v.z > 45f) continue;
                bool on = mine && i == meSel, hov = mine && i == meHover;
                float r = on ? 10 : hov ? 9 : mine ? 6 : 2;
                Fill(new Rect(v.x - r - 1, h - v.y - r - 1, r * 2 + 2, r * 2 + 2), Color.black);
                Fill(new Rect(v.x - r, h - v.y - r, r * 2, r * 2), on ? Color.white : SPOT_COLS[g]);
                if (mine && (v.z < 12f || on || hov)) GUI.Label(new Rect(v.x + 12, h - v.y - 10, 260, 20), SpotLabel(sp), small);
                if (on && SpotHasStand(sp)) { var vs = cam.WorldToScreenPoint(sp.s); if (vs.z > 0.2f) Fill(new Rect(vs.x - 4, h - vs.y - 4, 8, 8), new Color(1f, 1f, 1f, 0.7f)); }
                if (on && sp.group == "home") { var f = cam.WorldToScreenPoint(sp.s + Quaternion.Euler(0, sp.rot.y, 0) * Vector3.forward * 0.9f + Vector3.up * 0.6f); if (f.z > 0.2f) Fill(new Rect(f.x - 3, h - f.y - 3, 6, 6), Color.white); }
            }
            // the picked / pointed-at prop
            if (meTab == ME_PROPS)
                foreach (int i in new[] { meSel, meHover })
                {
                    if (i < 0 || i >= map.props.Count) continue;
                    var v = cam.WorldToScreenPoint(map.props[i].pos + Vector3.up * 1.4f);
                    if (v.z > 0.2f) GUI.Label(new Rect(v.x - 150, h - v.y - 12, 300, 24), (i == meSel ? "▼ " : "") + map.props[i].kind, i == meSel ? big : label);
                }
            if (meHover >= 0 && meHover != meSel && !meDrag) GUI.Label(new Rect(0, h - 74, w, 24), "click: " + MeName(meHover), label.Center());
            if (meMsgT > 0) GUI.Label(new Rect(0, h - 44, w, 28), meMsg, big);
            GUI.Label(new Rect(w - 520, 12, 500, 22), "RIGHT mouse look · WASD fly · SPACE / CTRL up / down · WHEEL zoom · G snap " + (meSnap ? "ON" : "off") + " · CTRL+Z undo", small.Right());

            // the panel
            mePanel = new Rect(12, 12, 380, Mathf.Min(h - 24, meTab == ME_TASKS || meTab == ME_FAULTS ? h - 24 : 460));
            Fill(mePanel, new Color(0, 0, 0, 0.75f));
            GUILayout.BeginArea(new Rect(mePanel.x + 10, mePanel.y + 8, mePanel.width - 20, mePanel.height - 16));
            GUILayout.Label("MAP EDITOR", big);
            int nt = GUILayout.SelectionGrid(meTab, ME_TABS, 3);
            if (nt != meTab) { meTab = nt; meSel = meHover = -1; meDrag = false; meScroll = Vector2.zero; GUIUtility.keyboardControl = 0; }
            GUILayout.Space(6);
            switch (meTab)
            {
                case ME_PROPS: MePropsPanel(); break;
                case ME_BOTS: MeBotsPanel(); break;
                case ME_SPOTS: MeSpotsPanel(); break;
                case ME_FAULTS: MeFaultsPanel(); break;
                default: MeTasksPanel(); break;
            }
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("SAVE", GUILayout.Height(36))) MapEditClose(true);
            if (GUILayout.Button("DISCARD", GUILayout.Height(36))) MapEditClose(false);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void MePicked()
        {
            if (meSel < 0) { GUILayout.Label("Nothing picked. Point at something and click it.", small); return; }
            GUILayout.Label("PICKED: " + MeName(meSel), label);
            GUILayout.BeginHorizontal();
            if (meTab == ME_PROPS || (MeSpotTab && (map.spots[meSel].group == "home" || map.spots[meSel].group == "grime")))
            {
                if (GUILayout.Button("⟲ turn")) { MeSnapshot(); MeTurn(-15f); }
                if (GUILayout.Button("turn ⟳")) { MeSnapshot(); MeTurn(15f); }
            }
            if (meTab == ME_PROPS && GUILayout.Button("copy")) MeCopyProp(meSel);
            if (meSel >= 0 && (meTab == ME_PROPS || SpotRemovable(map.spots[meSel])) && GUILayout.Button("remove")) MeDelete();
            GUILayout.EndHorizontal();
        }

        void MePropsPanel()
        {
            GUILayout.Label("Point at a prop and click it, then drag it. Z / X turn it, F copies it, DELETE removes it.", small);
            GUILayout.Space(4);
            MePicked();
            if (meSel >= 0 && meSel < map.props.Count) map.props[meSel].blocks = GUILayout.Toggle(map.props[meSel].blocks, " blocks the floor (you and the animatronics walk round it)");
            GUILayout.Space(8);
            GUILayout.Label("ADD ONE OF YOUR PROPS", label);
            if (map.propPrefabs.Count == 0) GUILayout.Label("(none yet: add your prefabs in Unity, Night Maintenance > Map Editor > Props > Your prop models)", small);
            else
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("◀", GUILayout.Width(36))) mePrefab = (mePrefab + map.propPrefabs.Count - 1) % map.propPrefabs.Count;
                var pf = map.propPrefabs[Mathf.Clamp(mePrefab, 0, map.propPrefabs.Count - 1)];
                GUILayout.Label(pf != null ? pf.name : "(empty slot)", label, GUILayout.Width(200));
                if (GUILayout.Button("▶", GUILayout.Width(36))) mePrefab = (mePrefab + 1) % map.propPrefabs.Count;
                GUILayout.EndHorizontal();
                if (GUILayout.Button("ADD IT IN FRONT OF ME")) MeAddPrefab(mePrefab);
            }
            GUILayout.Label(map.props.Count + " props in the building", small);
        }

        void MeBotsPanel()
        {
            GUILayout.Label("RED dots: where each animatronic starts the night (drag it, Z / X turn it).\nPINK dots: the places they wander to. F adds one where the mouse points, DELETE removes it. A room with no pink dots is left alone.", small);
            GUILayout.Space(4);
            MePicked();
            int n = 0; foreach (var s in map.spots) if (s.group == "patrol") n++;
            GUILayout.Label(n + " patrol points", small);
        }

        void MeSpotsPanel()
        {
            GUILayout.Label("Each dot is a place a task can appear. Drag it to move it; the small white dot is where you stand. PAGE UP / DOWN lifts it, DELETE removes it.", small);
            GUILayout.Space(4);
            MePicked();
            GUILayout.Space(6);
            GUILayout.Label("F ADDS (or press 1-5):", label);
            for (int g = 0; g < 5; g++)
            {
                int n = 0; foreach (var s in map.spots) if (s.group == SPOT_GROUPS[g]) n++;
                var old = GUI.color; GUI.color = SPOT_COLS[g];
                if (GUILayout.Toggle(meAdd == g, " " + (g + 1) + " · " + SPOT_NAMES[g] + "  (" + n + ")")) meAdd = g;
                GUI.color = old;
            }
            GUILayout.Label("Supply racks (purple) can be moved.", small);
        }

        int meFault = -1;
        void MeFaultsPanel()
        {
            EnsureFaults(map);
            GUILayout.Label("PINK: each fault's own panel (drag it, PAGE UP / DOWN lifts it). BLUE: the hall fuse boxes: F adds one, DELETE removes it.", small);
            MePicked();
            GUILayout.Space(4);
            meScroll = GUILayout.BeginScrollView(meScroll);
            GUILayout.Label("THE FAULTS (click one to change it)", label);
            for (int k = 0; k < map.faults.Count; k++)
            {
                var f = map.faults[k];
                GUILayout.BeginHorizontal();
                f.on = GUILayout.Toggle(f.on, "", GUILayout.Width(20));
                if (GUILayout.Button((meFault == k ? "▼ " : "") + f.name + (k >= F_BUILTIN ? "  (yours)" : ""))) meFault = meFault == k ? -1 : k;
                GUILayout.EndHorizontal();
                if (meFault == k) { MeFaultEdit(k); if (meFault != k) break; }
            }
            GUILayout.Space(4);
            if (GUILayout.Button("ADD A NEW FAULT (its panel where I'm looking)", GUILayout.Height(30)))
            {
                MeLookPoint(out var at, out var back);
                meFault = AddFault(map, at, back); meUndo.Clear();
                RebuildFaultPanels(); meFaultsMoved = true;
                MeSay("Added " + map.faults[meFault].name + " · its panel is the pink dot, drag it where you want it");
            }
            GUILayout.Space(6);
            GUILayout.Label("HOW OFTEN", label);
            GUILayout.BeginHorizontal(); map.faultFirstMin = MeStepF("first after (s)", map.faultFirstMin, 10f, 0, 600, false); GUILayout.EndHorizontal();
            map.faultFirstMax = map.faultFirstMin + 40f;
            GUILayout.BeginHorizontal(); map.faultGapNight1 = MeStepF("gap night 1 (s)", map.faultGapNight1, 10f, 20, 900, false); GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal(); map.faultGapNight6 = MeStepF("gap night 6 (s)", map.faultGapNight6, 10f, 20, 900, false); GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal(); map.faultMaxEarly = MeStep("most at once 1-3", map.faultMaxEarly, 0, 6); GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal(); map.faultMaxLate = MeStep("most at once 4-6", map.faultMaxLate, 0, 6); GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
        }

        // one fault's settings
        void MeFaultEdit(int k)
        {
            var f = map.faults[k];
            var oldPlace = f.place; int oldModel = f.model;
            GUILayout.Label("Name", small); f.name = GUILayout.TextField(f.name ?? "");
            GUILayout.Label("Message when it breaks (empty = the usual)", small); f.breakMsg = GUILayout.TextField(f.breakMsg ?? "");
            GUILayout.Label("Message when it's fixed (empty = the usual)", small); f.fixMsg = GUILayout.TextField(f.fixMsg ?? "");
            f.effect = (FaultFx)MeCycle("does", FX_LABELS, (int)f.effect);
            if (f.effect == FaultFx.PowerDrain) { GUILayout.BeginHorizontal(); f.strength = MeStepF("drain faster", f.strength, 0.05f, 0.05f, 2f, true); GUILayout.EndHorizontal(); }
            if (f.effect == FaultFx.SpoilKitchen) { GUILayout.BeginHorizontal(); f.strength = MeStepF("spoils every (s)", Mathf.Max(5, f.strength), 5f, 5f, 120f, false); GUILayout.EndHorizontal(); }
            GUILayout.BeginHorizontal(); f.autoFix = MeStepF("fixes itself (s)", f.autoFix, 10f, 0, 900, false); GUILayout.Label(f.autoFix <= 0 ? "(never)" : "", small); GUILayout.EndHorizontal();
            f.place = (FaultPlace)MeCycle("fixed at", PLACE_LABELS, (int)f.place);
            bool mon = f.place == FaultPlace.LeftMonitor || f.place == FaultPlace.RightMonitor;
            if (mon) GUILayout.Label("fixed with: the camera relink (on the monitor)", small);
            else f.fixWith = (MinigameKind)MeCycle("fixed with", FIX_LABELS, (int)f.fixWith);
            GUILayout.BeginHorizontal();
            bool byNight = GUILayout.Toggle(f.difficulty < 0, " harder each night", GUILayout.Width(150));
            if (byNight) f.difficulty = -0.05f;
            else f.difficulty = MeStepF("difficulty", Mathf.Max(0, f.difficulty), 0.1f, 0, 1, true);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal(); f.chance = MeStepF("how likely", f.chance, 0.5f, 0, 5, false); GUILayout.EndHorizontal();
            f.who = (FaultWho)MeCycle("who fixes it", WHO_LABELS, (int)f.who);
            f.fuseFixes = GUILayout.Toggle(f.fuseFixes, " a spare fuse fixes it");
            if (!mon)
            {
                var opts = new string[map.propPrefabs.Count + 1]; opts[0] = "the grey fuse box";
                for (int i = 0; i < map.propPrefabs.Count; i++) opts[i + 1] = map.propPrefabs[i] != null ? map.propPrefabs[i].name : "(empty slot)";
                f.model = MeCycle("model", opts, f.model + 1) - 1;
            }
            if (f.place != oldPlace || f.model != oldModel)
            {
                if (f.place == FaultPlace.OwnPanel && !FaultHasPanel(map, k)) { MeLookPoint(out var at, out var back); EnsureFaultPanel(map, k, at, back); MeSay("It has its own panel now: the pink dot, drag it where you want it"); }
                meUndo.Clear(); RebuildFaultPanels(); meFaultsMoved = true;
            }
            GUILayout.BeginHorizontal();
            int si = map.spots.FindIndex(x => x.group == "fault" && x.index == k);
            if (f.place == FaultPlace.OwnPanel && si >= 0 && GUILayout.Button("GO TO ITS PANEL"))
            {
                var sp = map.spots[si]; var to = sp.s - sp.d; to.y = 0;
                camTf.position = sp.d + (to.sqrMagnitude > 1e-4f ? to.normalized : Vector3.back) * 2.2f + Vector3.up * 0.4f;
                var look = Quaternion.LookRotation(sp.d - camTf.position).eulerAngles; meYaw = look.y; mePitch = look.x > 180 ? look.x - 360 : look.x;
            }
            if (k >= F_BUILTIN && GUILayout.Button("REMOVE THIS FAULT"))
            {
                MeSay("Removed " + f.name); RemoveFault(map, k);
                meFault = -1; meSel = -1; meUndo.Clear(); RebuildFaultPanels(); meFaultsMoved = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(8);
        }

        // ◀ name ▶
        int MeCycle(string name, string[] opts, int v)
        {
            if (opts.Length == 0) return v;
            v = Mathf.Clamp(v, 0, opts.Length - 1);
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, small, GUILayout.Width(90));
            if (GUILayout.Button("◀", GUILayout.Width(26))) v = (v + opts.Length - 1) % opts.Length;
            GUILayout.Label(opts[v], small, GUILayout.Width(180));
            if (GUILayout.Button("▶", GUILayout.Width(26))) v = (v + 1) % opts.Length;
            GUILayout.EndHorizontal();
            return v;
        }

        // the floor where the middle of the screen looks (or a few metres ahead), and the way back towards you
        void MeLookPoint(out Vector3 at, out Vector3 back)
        {
            var ray = cam.ScreenPointToRay(new Vector3(Screen.width / 2f, Screen.height / 2f));
            if (!MeFloor(ray, 0, out at) || (at - camTf.position).magnitude > 25f) at = camTf.position + Vector3.ProjectOnPlane(camTf.forward, Vector3.up).normalized * 3f;
            back = Vector3.ProjectOnPlane(-camTf.forward, Vector3.up);
            back = back.sqrMagnitude > 1e-4f ? back.normalized : Vector3.back;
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
                    t.label = GUILayout.TextField(string.IsNullOrEmpty(t.label) ? DefaultJobName(t.type) : t.label, GUILayout.Width(220));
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
                GUILayout.BeginHorizontal(); map.maxJobs = MeStep("most jobs", map.maxJobs, 1, 20); GUILayout.EndHorizontal();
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
            GUILayout.Label(name + " " + v, small, GUILayout.Width(110));
            if (GUILayout.Button("-", GUILayout.Width(26))) v--;
            if (GUILayout.Button("+", GUILayout.Width(26))) v++;
            return Mathf.Clamp(v, lo, hi);
        }
        float MeStepF(string name, float v, float step, float lo, float hi, bool pct)
        {
            GUILayout.Label(name + " " + (pct ? Mathf.RoundToInt(v * 100) + "%" : v.ToString("0.#")), small, GUILayout.Width(120));
            if (GUILayout.Button("-", GUILayout.Width(26))) v -= step;
            if (GUILayout.Button("+", GUILayout.Width(26))) v += step;
            return Mathf.Clamp(Mathf.Round(v * 100f) / 100f, lo, hi);
        }
    }
}
