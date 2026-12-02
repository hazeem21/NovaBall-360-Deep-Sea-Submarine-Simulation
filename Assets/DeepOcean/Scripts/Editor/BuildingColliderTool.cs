using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EDITOR-ONLY one-click tool:  Tools > Deep Ocean > Add Building Colliders
///
/// Makes an imported building (e.g. the ManaOne research centre) SOLID, so the submarine, the megalodon
/// and the fish bump into it instead of passing through. It adds a Mesh Collider to every visible part,
/// following the real shape of the walls, hull, pillars, glass and crane.
///
/// No Rigidbody is added: the building never moves, and static colliders are all the physics needs.
/// The submarine's look-ahead check (SubmarineController) then slides it along the walls like it does on rock.
///
/// Skipped (to keep it cheap on the Quest): small light-fitting meshes (*_Lighting), LOD1 copies,
/// text, the crane cable, and the furniture / equipment inside the rooms.
///
/// Works on the selected object(s); with nothing selected it uses ManaOne_Marine_Research_Xcentre.
/// It also adds Ocean Dry Zones to the building (if missing), so no sea or kelp shows inside the rooms.
/// Parts that already have a collider are left alone, so running it twice is safe. Undo with Ctrl+Z.
/// </summary>
public static class BuildingColliderTool
{
    const string DefaultBuilding = "ManaOne_Marine_Research_Xcentre";

    static readonly string[] Skip =
    {
        "_Lighting", "_LOD1", "Text", "Cable", "_Furniture", "_Equipment",
    };

    [MenuItem("Tools/Deep Ocean/Add Building Colliders")]
    static void AddColliders()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Building Colliders",
                "Stop Play mode first: anything added while playing is thrown away when you stop.", "OK");
            return;
        }

        GameObject[] roots = Selection.gameObjects;
        if (roots.Length == 0)
        {
            var building = GameObject.Find(DefaultBuilding);
            if (building == null)
            {
                EditorUtility.DisplayDialog("Building Colliders",
                    $"Select the building in the Hierarchy first (could not find '{DefaultBuilding}').", "OK");
                return;
            }
            roots = new[] { building };
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        int added = 0, skipped = 0, existing = 0;

        int dryAdded = 0;
        foreach (var root in roots)
        {
            // Keep the sea (and kelp) out of the rooms too.
            if (root.GetComponent<OceanDryZones>() == null)
            {
                Undo.AddComponent<OceanDryZones>(root);
                dryAdded++;
            }

            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                if (Skip.Any(s => mf.name.Contains(s))) { skipped++; continue; }
                if (mf.GetComponent<Collider>() != null) { existing++; continue; }

                var mc = Undo.AddComponent<MeshCollider>(mf.gameObject);
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;   // follow the real shape (hollow rooms, arches, gaps between pillars)
                added++;
            }
        }

        Undo.CollapseUndoOperations(group);
        Undo.SetCurrentGroupName("Add Building Colliders");

        Debug.Log((dryAdded > 0 ? "Building Colliders: added Ocean Dry Zones. " : "Building Colliders: Ocean Dry Zones already on the building. ") +
                  $"Added {added} Mesh Colliders, skipped {skipped} small/interior parts, " +
                  $"{existing} already had a collider. Save the scene to keep them.");
        EditorSceneManagerMarkDirty(roots);
        EditorUtility.DisplayDialog("Building Colliders",
            (dryAdded > 0 ? "Added Ocean Dry Zones (no water inside the rooms).\n" : "") +
            $"Added {added} Mesh Colliders.\nSkipped {skipped} small or interior parts.\n{existing} parts already had a collider.\n\nSave the scene to keep them (Ctrl+S).",
            "OK");
    }

    static void EditorSceneManagerMarkDirty(GameObject[] roots)
    {
        foreach (var r in roots)
            if (r.scene.IsValid()) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(r.scene);
    }

    [MenuItem("Tools/Deep Ocean/Remove Building Colliders")]
    static void RemoveColliders()
    {
        GameObject[] roots = Selection.gameObjects;
        if (roots.Length == 0)
        {
            var building = GameObject.Find(DefaultBuilding);
            if (building == null) { EditorUtility.DisplayDialog("Building Colliders", "Select the building first.", "OK"); return; }
            roots = new[] { building };
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        int removed = 0;
        foreach (var root in roots)
            foreach (var mc in root.GetComponentsInChildren<MeshCollider>(true))
            {
                Undo.DestroyObjectImmediate(mc);
                removed++;
            }
        Undo.CollapseUndoOperations(group);
        Debug.Log($"Building Colliders: removed {removed} Mesh Colliders.");
    }
}
