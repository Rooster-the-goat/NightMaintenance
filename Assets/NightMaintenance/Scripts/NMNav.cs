using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace NightMaintenance
{
    // The animatronics' NavMesh (package com.unity.ai.navigation). It's baked from the building's colliders when
    // the scene is built, and saved to Assets/NightMaintenance/Generated/NavMesh.asset. The office floor is marked
    // Not Walkable, so animatronics never path inside it: they stop in the doorways or at the window, as before.
    public partial class NMGame
    {
        [SerializeField] NavMeshSurface navSurface;

        void BuildNavSurface()
        {
            navSurface = levelRoot.gameObject.AddComponent<NavMeshSurface>();
            navSurface.collectObjects = CollectObjects.Children;
            navSurface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            navSurface.agentTypeID = 0;

            var o = rooms[officeRoom];
            var vol = new GameObject("Office (not walkable)");
            vol.transform.SetParent(levelRoot, false);
            vol.transform.position = new Vector3(o.center.x, 1.5f, o.center.z);
            var mv = vol.AddComponent<NavMeshModifierVolume>();
            mv.size = new Vector3(o.x1 - o.x0 + 0.2f, 4f, o.z1 - o.z0 + 0.2f);
            mv.center = Vector3.zero;
            mv.area = NavMesh.GetAreaFromName("Not Walkable");

            navSurface.BuildNavMesh();
#if UNITY_EDITOR
            if (!Application.isPlaying && navSurface.navMeshData != null)
            {
                const string dir = "Assets/NightMaintenance/Generated";
                if (!UnityEditor.AssetDatabase.IsValidFolder(dir)) UnityEditor.AssetDatabase.CreateFolder("Assets/NightMaintenance", "Generated");
                const string path = dir + "/NavMesh.asset";
                UnityEditor.AssetDatabase.DeleteAsset(path);
                UnityEditor.AssetDatabase.CreateAsset(navSurface.navMeshData, path);
            }
#endif
        }

        // at play time: make sure there is a NavMesh (e.g. the scene was rebuilt in memory because it was out of date)
        void EnsureNavMesh()
        {
            if (navSurface == null && levelRoot != null) navSurface = levelRoot.GetComponent<NavMeshSurface>();
            if (navSurface == null) { Debug.LogWarning("Night Maintenance: no NavMeshSurface - use Night Maintenance > Rebuild Scene."); return; }
            if (navSurface.navMeshData == null) navSurface.BuildNavMesh();
            else navSurface.AddData();   // usually already added by the surface's OnEnable; harmless if so

        }
    }
}
