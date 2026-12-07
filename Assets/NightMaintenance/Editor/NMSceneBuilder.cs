using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace NightMaintenance.EditorTools
{
    // Builds Assets/NightMaintenance/NightMaintenance.unity: the whole pizzeria, its lights, the NavMesh, the animatronics' stand-ins,
    // the player rig and the NetworkManager, as real objects saved in the scene. Runs once by itself when the
    // scene doesn't exist yet; afterwards use the menu  Night Maintenance > Rebuild Scene  (e.g. after editing MAP).
    [InitializeOnLoad]
    static class NMSceneBuilder
    {
        public const string ScenePath = "Assets/NightMaintenance/NightMaintenance.unity";

        static NMSceneBuilder()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
                if (SessionState.GetBool("nm_scene_asked", false)) return;
                bool exists = System.IO.File.Exists(ScenePath);
                if (exists && System.IO.File.ReadAllText(ScenePath).Contains("sceneVersion: " + NMGame.SCENE_VERSION)) return;
                SessionState.SetBool("nm_scene_asked", true);
                if (exists && !EditorUtility.DisplayDialog("Night Maintenance", "The game's scripts were updated. Rebuild the NightMaintenance scene now?\n\n(Anything you moved by hand inside that scene is reset.)", "Rebuild", "Later")) return;
                Build();
            };
        }

        [MenuItem("Night Maintenance/Open Scene", false, 1)]
        public static void OpenScene()
        {
            if (!System.IO.File.Exists(ScenePath)) { Build(); return; }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Night Maintenance/Rebuild Scene", false, 2)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var go = new GameObject("Night Maintenance");
            var game = go.AddComponent<NMGame>();
            game.EditorSetCast(CastAsset());
            game.EditorSetMap(MapAsset());   // the map editor's edits (NMMapEditorWindow.cs)
            game.EditorBuild();
            EditorUtility.SetDirty(game);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) { Debug.LogError("Night Maintenance: could not save " + ScenePath); return; }
            AssetDatabase.SaveAssets();
            AddToBuild();
            Debug.Log("Night Maintenance: scene built and saved to " + ScenePath + ". Press Play.");
        }

        public const string CastPath = "Assets/NightMaintenance/NMCast.asset";
        public const string MapPath = "Assets/NightMaintenance/NMMap.asset";

        // the map editor's edits: created once, never overwritten by a rebuild
        public static NMMapData MapAsset()
        {
            var m = AssetDatabase.LoadAssetAtPath<NMMapData>(MapPath);
            if (m == null) { m = ScriptableObject.CreateInstance<NMMapData>(); AssetDatabase.CreateAsset(m, MapPath); AssetDatabase.SaveAssets(); }
            return m;
        }

        // your models, names, props and sounds: created once, never overwritten by a rebuild
        static NMCast CastAsset()
        {
            var c = AssetDatabase.LoadAssetAtPath<NMCast>(CastPath);
            if (c == null)
            {
                c = ScriptableObject.CreateInstance<NMCast>();
                AssetDatabase.CreateAsset(c, CastPath);
            }
            var ids = new List<string>();
            foreach (var d in NMGame.BOT_DEFS) ids.Add(d.id);
            foreach (var v in NMGame.VENT_DEFS) ids.Add(v.id);   // the vent crawlers (NMVents.cs)
            if (c.EnsureIds(ids)) EditorUtility.SetDirty(c);
            // once: your props were placed for the old building, so move each one with the room it was in
            if (c.propsLayout < 1)
            {
                foreach (var p in c.props)
                {
                    if (p == null) continue;
                    var to = NMGame.OldToNewLayout(p.position);
                    if ((to - p.position).sqrMagnitude > 1e-4f) Debug.Log("Night Maintenance: moved prop '" + (string.IsNullOrEmpty(p.label) && p.prefab != null ? p.prefab.name : p.label) + "' to the new floor plan: " + p.position + " -> " + to);
                    p.position = to;
                }
                c.propsLayout = 1;
                EditorUtility.SetDirty(c);
            }
            // once: your guard models and their patches, if the slots are empty
            const string G = "Assets/NightMaintenance/Models/Guard/";
            bool dirty = false;
            T Fill<T>(T cur, string path) where T : Object { if (cur != null) return cur; var a = AssetDatabase.LoadAssetAtPath<T>(path); if (a != null) dirty = true; return a; }
            c.guardMale = Fill(c.guardMale, G + "guard_male.glb");
            c.guardFemale = Fill(c.guardFemale, G + "guard_female.glb");
            c.guardCapBadge = Fill(c.guardCapBadge, G + "Decals/capBadge.png");
            c.guardNameTab = Fill(c.guardNameTab, G + "Decals/nameTab.png");
            c.guardShieldPatch = Fill(c.guardShieldPatch, G + "Decals/shieldPatch.png");
            c.guardFlag = Fill(c.guardFlag, G + "Decals/flag.png");
            c.guardIdCard = Fill(c.guardIdCard, G + "Decals/idCard.png");
            c.guardBackText = Fill(c.guardBackText, G + "Decals/backText.png");
            if (dirty) EditorUtility.SetDirty(c);
            AssetDatabase.SaveAssets();
            return c;
        }

        [MenuItem("Night Maintenance/Cast and Props", false, 3)]
        static void SelectCast()
        {
            Selection.activeObject = CastAsset();
            EditorGUIUtility.PingObject(Selection.activeObject);
        }

        // first in the build, so a built game starts in it

        static void AddToBuild()
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            list.RemoveAll(s => s.path == ScenePath);
            list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
