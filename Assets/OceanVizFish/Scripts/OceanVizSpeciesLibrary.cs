using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every OceanViz animal OceanVizSpawner can spawn while playing, and the spawner's settings.
/// Lives in Assets/OceanVizFish/Resources/OceanVizSpeciesLibrary.asset. The species list is rebuilt by itself from the
/// prefabs in Assets/OceanVizFish/Prefabs every time you press Play or make a build (OceanVizSpeciesLibraryBuilder);
/// the settings at the top are yours to change (select the asset in the Project window).
/// </summary>
[CreateAssetMenu(menuName = "OceanViz Fish/Species Library", fileName = "OceanVizSpeciesLibrary")]
public class OceanVizSpeciesLibrary : ScriptableObject
{
    public const string ResourceName = "OceanVizSpeciesLibrary";
    public const string AssetPath = "Assets/OceanVizFish/Resources/OceanVizSpeciesLibrary.asset";

    [Header("Population (OceanViz: a species added in its UI starts at 25% of its maxPopulation)")]
    [Tooltip("Share of each species' OceanViz maxPopulation that is spawned (OceanViz's starting value is 0.25).")]
    [Range(0.01f, 1f)] public float populationShare = 0.25f;
    [Tooltip("Multiplies every species' number (Tools > OceanViz Fish > Fish Amount). The megalodon is never multiplied.")]
    public float amount = 1f;
    [Tooltip("Most animals around you at once. When the species at your depth would add up to more, each species is " +
             "scaled down by the same share (every species keeps at least one). The megalodons don't count.")]
    public int maxAnimals = 600;
    [Tooltip("Species are added when your depth is inside their real depth range, widened by this many real metres.")]
    public float depthMargin = 25f;

    [Header("Where they swim (OceanViz's boid bounds, around the camera)")]
    [Tooltip("How far around the camera (m, sideways) the animals roam and are spawned.")]
    public float areaRadius = 35f;
    [Tooltip("How far above and below the camera (m) the animals roam (always only at their own species' depths).")]
    public float areaHalfHeight = 10f;
    [Tooltip("An animal left farther than this from the camera, out of view (you moved on fast), is moved back into the " +
             "area, out of view.")]
    public float leftBehindDistance = 90f;
    [Tooltip("The animals swim along with a fast submarine: you never pass them faster than this (m/s). 2 = they stay " +
             "around you, like with The Meg project's slow submarine. 0 = off (a fast submarine leaves them behind).")]
    public float passingSpeed = 2f;

    [Header("The submarine")]
    [Tooltip("How close (m) any animal's body may come to the submarine's hull. They swim around it, dodge sideways when " +
             "it comes at them, and are never inside it.")]
    public float submarineClearance = 1f;

    [Header("Size")]
    [Tooltip("Size of all the animals except the megalodon. 1 = the size set per species, 0.8 = 20% smaller.")]
    [Range(0.2f, 2f)] public float fishSize = 0.8f;
    [Tooltip("How much the animals of one species differ in size while playing. 0 = all exactly " +
             "the same size, 0.15 = about 10% bigger or smaller, 1 = OceanViz's own range (0.4 to 1.6 times).")]
    [Range(0f, 1f)] public float sizeVariation = 0.15f;

    [Header("NavMesh AI")]
    [Tooltip("Every animal finds its way around rock with the seabed NavMesh (baked around the submarine by " +
             "Ocean_NavMesh) when the straight way is blocked.")]
    public bool useNavMesh = true;
    [Tooltip("Seconds between each animal's route checks. Higher = cheaper with many animals.")]
    public float navCheckEvery = 2f;

    [Header("Spawning")]
    [Tooltip("Most animals created per frame (spreads the work, no stutter when many arrive at once).")]
    [Range(1, 100)] public int spawnPerFrame = 12;
    [Tooltip("Seconds between depth checks (which species belong here).")]
    public float checkInterval = 0.5f;

    [Serializable]
    public class Species
    {
        public string name;
        [Tooltip("Make this species bigger or smaller: 1 = normal, 0.5 = half, 2 = double. Yours to change; it is kept.")]
        public float size = 1f;
        public GameObject prefab;
        [Tooltip("Real ocean depth (m) this species lives at.")]
        public float minRealDepth, maxRealDepth = 200f;
        [Tooltip("Stays close to the seabed.")]
        public bool nearBottom;
        [Tooltip("Crawls on the seabed (crabs).")]
        public bool crawler;
        [Tooltip("Your size for this species (FishSizes.json), times the prefab's own scale.")]
        public float scale = 1f;
        [Tooltip("OceanViz's maxPopulation (or, for animals OceanViz doesn't have, how many there are).")]
        public int maxPopulation = 10;
        [Tooltip("Not from OceanViz: this is the number itself, not scaled by Population Share or the Fish Amount.")]
        public bool fixedCount;
        [Tooltip("OceanViz's spawn_clustering: 1 = all spawned on one spot, 0 = spread over the whole area.")]
        [Range(0f, 1f)] public float spawnClustering = 0.8f;
        [Tooltip("OceanViz's scale_min / scale_max: each animal gets a random size in between (relative to the average).")]
        public float scaleMin = 0.45f, scaleMax = 1.85f;
        [Tooltip("The megalodon: roams its own waters (not around the camera) and hunts the submarine (MegalodonChase).")]
        public bool megalodon;
        [HideInInspector] public string chaseSettings;   // MegalodonChase settings saved from the old scene object
        public bool enabled = true;
    }

    public List<Species> species = new List<Species>();

    public static OceanVizSpeciesLibrary Load() => Resources.Load<OceanVizSpeciesLibrary>(ResourceName);
}
