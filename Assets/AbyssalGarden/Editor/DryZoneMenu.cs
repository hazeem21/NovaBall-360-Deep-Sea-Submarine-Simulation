// "Abyssal Garden > Keep Water Out of Building": adds a Dry Zone to every room of the selected building
// (or of the ManaOne research platform when nothing is selected), so you can see and adjust them in the Scene view.
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AbyssalGarden.EditorTools
{
    static class DryZoneMenu
    {
        [MenuItem("Abyssal Garden/Keep Water Out of Building")]
        static void Add()
        {
            var building = Selection.activeGameObject != null ? Selection.activeGameObject : GameObject.Find(DryZone.PlatformName);
            if (building == null)
            {
                EditorUtility.DisplayDialog("Dry zones", "Select the building in the Hierarchy first.", "OK");
                return;
            }
            int added = 0;
            foreach (var t in building.GetComponentsInChildren<Transform>(true))
                if (DryZone.IsRoom(t.gameObject) && t.GetComponent<DryZone>() == null) { Undo.AddComponent<DryZone>(t.gameObject); added++; }
            EditorSceneManager.MarkSceneDirty(building.scene);
            EditorUtility.DisplayDialog("Dry zones",
                added > 0
                    ? $"Added {added} Dry Zones to the rooms of '{building.name}'. Select one to see its box (blue); change Size / Center if it should be bigger or smaller.\n\nPress Ctrl+S to save the scene."
                    : $"No rooms without a Dry Zone found in '{building.name}' (looks for objects named *_Shell, *HullPlatform, *UnderwaterBase). You can also add Abyssal Garden > Dry Zone to any object yourself.",
                "OK");
        }
    }
}
