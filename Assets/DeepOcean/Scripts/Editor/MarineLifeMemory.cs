using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EDITOR-ONLY memory of your marine-life settings: Assets/DeepOcean/Settings/MarineLifeMemory.asset
///
/// Whenever you change an animal (its size / depth / speed in the Marine_Life list, or resize / turn its
/// example under Marine_Life/Animal_Templates), the change is remembered here automatically.
/// The Tools > Deep Ocean menu items then REUSE what you set instead of the default sizes – also in a new scene,
/// after deleting an example, or after deleting Marine_Life. So you never have to fix the sizes again.
///
/// To go back to the default size of an animal: delete its entry from this asset (or delete the whole asset).
/// </summary>
public class MarineLifeMemory : ScriptableObject
{
    const string AssetPath = "Assets/DeepOcean/Settings/MarineLifeMemory.asset";

    [Serializable]
    public class Entry
    {
        public GameObject prefab;
        [Tooltip("Your settings for this animal (the template reference is not stored).")]
        public MarineLifeSpawner.Creature settings;

        [Header("Example in the Hierarchy (size and direction)")]
        public bool hasTemplate;
        public Vector3 rootScale = Vector3.one;
        public Quaternion rootRotation = Quaternion.identity;
        public Vector3 modelLocalPosition;
        public Quaternion modelLocalRotation = Quaternion.identity;
        public Vector3 modelLocalScale = Vector3.one;
    }

    public List<Entry> entries = new List<Entry>();

    public Entry Find(GameObject prefab)
    {
        if (prefab == null) return null;
        foreach (Entry e in entries) if (e.prefab == prefab) return e;
        return null;
    }

    public static MarineLifeMemory Load(bool create)
    {
        var memory = AssetDatabase.LoadAssetAtPath<MarineLifeMemory>(AssetPath);
        if (memory == null && create)
        {
            memory = CreateInstance<MarineLifeMemory>();
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AssetPath));
            AssetDatabase.CreateAsset(memory, AssetPath);
        }
        return memory;
    }

    /// <summary>Copies a creature's settings (without the scene-only parts).</summary>
    public static MarineLifeSpawner.Creature Copy(MarineLifeSpawner.Creature c)
    {
        var copy = JsonUtility.FromJson<MarineLifeSpawner.Creature>(JsonUtility.ToJson(c));
        copy.template = null;
        copy.prefab = c.prefab;
        copy.animationClip = c.animationClip;
        return copy;
    }

    /// <summary>Remembers every animal of this spawner (settings + the example's size and direction).</summary>
    public static void Remember(MarineLifeSpawner spawner)
    {
        if (spawner == null || spawner.creatures.Count == 0) return;
        MarineLifeMemory memory = Load(create: true);
        bool changed = false;

        foreach (var c in spawner.creatures)
        {
            if (c.prefab == null) continue;
            Entry e = memory.Find(c.prefab);
            if (e == null) { e = new Entry { prefab = c.prefab }; memory.entries.Add(e); changed = true; }

            string before = JsonUtility.ToJson(e);
            e.settings = Copy(c);
            if (c.template != null)
            {
                Transform root = c.template.transform;
                e.hasTemplate = true;
                e.rootScale = root.localScale;
                e.rootRotation = root.rotation;
                if (root.childCount > 0)
                {
                    Transform model = root.GetChild(0);
                    e.modelLocalPosition = model.localPosition;
                    e.modelLocalRotation = model.localRotation;
                    e.modelLocalScale = model.localScale;
                }
            }
            if (JsonUtility.ToJson(e) != before) changed = true;
        }

        if (changed)
        {
            EditorUtility.SetDirty(memory);
            AssetDatabase.SaveAssetIfDirty(memory);
        }
    }
}

/// <summary>Remembers your changes automatically whenever something in the scene is edited (not while playing).</summary>
[InitializeOnLoad]
static class MarineLifeMemoryWatcher
{
    static bool queued;

    static MarineLifeMemoryWatcher()
    {
        ObjectChangeEvents.changesPublished += (ref ObjectChangeEventStream stream) =>
        {
            if (queued || EditorApplication.isPlayingOrWillChangePlaymode) return;
            queued = true;
            // Wait a moment so a whole drag of the Scale tool only saves once.
            EditorApplication.delayCall += () =>
            {
                queued = false;
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                MarineLifeMemory.Remember(UnityEngine.Object.FindFirstObjectByType<MarineLifeSpawner>(FindObjectsInactive.Include));
            };
        };
    }
}
