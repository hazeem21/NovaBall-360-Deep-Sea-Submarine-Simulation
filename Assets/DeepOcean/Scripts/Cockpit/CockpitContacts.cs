using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The sensor picture for the Sonar Radar and the Marine Scanner: every animal group (OceanViz school) near the
/// submarine, from the real scene, a few times per second.
///   - UNIDENTIFIED until the scanner's sonar ping has touched it (SubmarineSonar) or it has come within visual
///     identification range; then its species is known.
///   - LARGE if its longest animal is longer than "Large Contact Length"; a school with MegalodonChase is a
///     possible MEGALODON.
/// Distances are in scene metres (what the sonar measures). Put it on the dashboard root (the builder does this).
/// </summary>
[DefaultExecutionOrder(-35)]
public class CockpitContacts : MonoBehaviour
{
    public static CockpitContacts Instance { get; private set; }

    public class Contact
    {
        public OceanVizSchool school;
        public string species;
        public Vector3 position;
        public float distance;        // scene metres
        public float bearing;         // degrees, relative to the bow: 0 ahead, 90 starboard (right)
        public float trueBearing;     // degrees from north
        public float relativeHeight;  // + above the submarine
        public float size;            // longest animal (m)
        public int count;             // animals in the group
        public bool identified, large, megalodon;
    }

    [Tooltip("Parent of all the animal groups.")]
    public string animalRoot = "OceanViz_Fish";
    [Tooltip("Groups farther than this (m) are not tracked.")]
    public float trackingRange = 400f;
    [Tooltip("Groups this close (m) are identified by sight (no ping needed).")]
    public float visualIdentificationRange = 35f;
    [Tooltip("A group whose longest animal is longer than this (m) is a LARGE contact.")]
    public float largeContactLength = 15f;
    [Tooltip("Seconds between updates.")]
    public float updateInterval = 0.2f;

    public IReadOnlyList<Contact> Contacts => contacts;
    /// <summary>The nearest possible megalodon being tracked (null = none).</summary>
    public Contact Megalodon { get; private set; }
    public int Version { get; private set; }

    readonly List<Contact> contacts = new List<Contact>();
    readonly List<Contact> spare = new List<Contact>();
    readonly HashSet<OceanVizSchool> identified = new HashSet<OceanVizSchool>();
    OceanVizSchool[] schools;
    readonly Dictionary<OceanVizSchool, bool> isMegalodon = new Dictionary<OceanVizSchool, bool>();
    SubmarineSonar sonar;
    float nextUpdate, nextSearch;

    void Awake() => Instance = this;
    void OnDisable() { if (sonar != null) sonar.PingDetected -= OnPingDetected; if (Instance == this) Instance = null; }

    void Start()
    {
        FindSchools();
        var sub = FindFirstObjectByType<SubmarineController>();
        if (sub != null) sonar = sub.GetComponent<SubmarineSonar>();
        if (sonar != null) sonar.PingDetected += OnPingDetected;
    }

    // The animals come and go while you dive (OceanVizSpawner), so the list is made again every second.
    void FindSchools()
    {
        nextSearch = Time.time + 1f;
        GameObject root = GameObject.Find(animalRoot);
        schools = root != null ? root.GetComponentsInChildren<OceanVizSchool>(true) : new OceanVizSchool[0];
        identified.RemoveWhere(s => s == null);
        foreach (OceanVizSchool s in schools)
            if (!isMegalodon.ContainsKey(s)) isMegalodon[s] = s.GetComponent<MegalodonChase>() != null;
    }

    // The scanner's ping touched these colliders: their groups are now identified.
    void OnPingDetected(List<Collider> hits)
    {
        foreach (Collider c in hits)
        {
            if (c == null) continue;
            var fish = c.GetComponentInParent<OceanVizFish>();
            if (fish != null && fish.School != null) identified.Add(fish.School);
        }
        nextUpdate = 0f;   // show it at once
    }

    void Update()
    {
        if (Time.time >= nextSearch) FindSchools();
        if (Time.time < nextUpdate || schools == null) return;
        nextUpdate = Time.time + updateInterval;
        CockpitTelemetry tel = CockpitTelemetry.Instance;
        Transform sub = tel != null && tel.submarine != null ? tel.submarine.transform : null;
        if (sub == null) return;

        Vector3 origin = sub.position;
        Vector3 fwd = Vector3.ProjectOnPlane(sub.forward, Vector3.up);
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
        fwd.Normalize();

        spare.AddRange(contacts);
        contacts.Clear();
        Megalodon = null;
        float range2 = trackingRange * trackingRange;
        foreach (OceanVizSchool s in schools)
        {
            if (s == null || !s.isActiveAndEnabled || s.Count == 0) continue;
            bool mega = isMegalodon.TryGetValue(s, out bool m) && m;
            // The group's NEAREST animal (a school can be all around you, so its middle says little);
            // a giant is detected by its nearest part, not its middle.
            float size = 0f, dist = float.MaxValue;
            Vector3 c = s.Centre;
            foreach (OceanVizFish f in s.Members)
            {
                if (f == null) continue;
                size = Mathf.Max(size, f.BodyLength);
                float fd = Mathf.Max(0f, Vector3.Distance(f.transform.position, origin) - f.BodyLength * 0.5f);
                if (fd < dist) { dist = fd; c = f.transform.position; }
            }
            if (dist == float.MaxValue) continue;
            Vector3 d = c - origin;
            if (dist * dist > range2) continue;

            if (dist < visualIdentificationRange) identified.Add(s);
            Contact k = spare.Count > 0 ? spare[spare.Count - 1] : new Contact();
            if (spare.Count > 0) spare.RemoveAt(spare.Count - 1);
            Vector3 flat = Vector3.ProjectOnPlane(d, Vector3.up);
            k.school = s;
            k.species = SpeciesName(s.name);
            k.position = c;
            k.distance = dist;
            k.bearing = flat.sqrMagnitude > 0.01f ? Mathf.Repeat(Vector3.SignedAngle(fwd, flat, Vector3.up), 360f) : 0f;
            k.trueBearing = flat.sqrMagnitude > 0.01f ? Mathf.Repeat(Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg, 360f) : 0f;
            k.relativeHeight = d.y;
            k.size = size;
            k.count = s.Count;
            k.megalodon = mega;
            k.large = mega || size >= largeContactLength;
            k.identified = identified.Contains(s);
            contacts.Add(k);
            if (mega && (Megalodon == null || dist < Megalodon.distance)) Megalodon = k;
        }
        contacts.Sort((a, b) => a.distance.CompareTo(b.distance));
        Version++;
    }

    /// <summary>"Cod school 3" -> "Cod", "Blue Shark 2" -> "Blue Shark".</summary>
    public static string SpeciesName(string objectName)
    {
        string n = objectName.Replace("(Clone)", "").Trim();
        int i = n.IndexOf(" school", System.StringComparison.OrdinalIgnoreCase);
        if (i > 0) return n.Substring(0, i);
        int sp = n.LastIndexOf(' ');
        if (sp > 0 && int.TryParse(n.Substring(sp + 1), out _)) return n.Substring(0, sp);
        return n;
    }
}
