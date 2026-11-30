using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// VISIBLE LIGHT BEAMS for the submarine's lamps (URP).
///
/// URP cannot show light "in the water" by itself (no volumetric light), so a lamp only lights the
/// surfaces it hits – in open deep water that means you see nothing. This adds a soft glowing cone in front
/// of each lamp, like a torch in murky water, using the "DeepOcean/URP Light Beam" shader:
///   - the 2 main headlights: long, brighter beams;
///   - the 16 flood lights: short, faint beams (the glow around the hull you see in real submersible footage).
/// The beams switch on/off and dim together with the lamps (L, K, - / =).
///
/// Attach to Submarine_Rig (next to Submarine Controller).
/// (Named differently from the "HeadlightBeams" script in Assets/Scripts, which needs shaders that are not in this project.)
/// </summary>
[RequireComponent(typeof(SubmarineController))]
public class SubmarineHeadlightBeams : MonoBehaviour
{
    [Header("Main headlights")]
    [Tooltip("Length of each visible headlight beam (m).")]
    public float beamLength = 25f;
    [Tooltip("Headlight beam brightness.")]
    [Range(0f, 2f)] public float beamIntensity = 0.25f;
    [Tooltip("Beam width compared with the light's spot angle (1 = same).")]
    [Range(0.3f, 1.2f)] public float widthScale = 0.75f;

    [Header("Flood lights")]
    [Tooltip("Give the 16 flood lights short, faint beams too.")]
    public bool floodLightBeams = true;
    public float floodBeamLength = 7f;
    [Range(0f, 1f)] public float floodBeamIntensity = 0.08f;

    [Header("Colour")]
    public Color beamColor = new Color(0.78f, 0.9f, 1f);

    // Direct reference so the shader is included in builds (filled in automatically in the editor).
    [SerializeField, HideInInspector] Shader beamShader;
    void OnValidate() { if (beamShader == null) beamShader = Shader.Find("DeepOcean/URP Light Beam"); }

    SubmarineController submarine;
    readonly List<(Light light, GameObject beam, bool flood)> beams = new List<(Light, GameObject, bool)>();
    Material headMat, floodMat;

    void Start()
    {
        submarine = GetComponent<SubmarineController>();
        Shader shader = beamShader != null ? beamShader : Shader.Find("DeepOcean/URP Light Beam");
        if (shader == null) { Debug.LogWarning("[SubmarineHeadlightBeams] 'DeepOcean/URP Light Beam' shader not found."); enabled = false; return; }
        headMat = new Material(shader);
        floodMat = new Material(shader);

        foreach (Light light in GetComponentsInChildren<Light>(true))
        {
            if (light.type != LightType.Spot) continue;
            if (light.name.Contains("Headlight"))
                beams.Add((light, CreateBeam(light, beamLength, headMat), false));
            else if (floodLightBeams && light.name.StartsWith("Aux_"))
                beams.Add((light, CreateBeam(light, floodBeamLength, floodMat), true));
        }
        if (beams.Count == 0) Debug.LogWarning("[SubmarineHeadlightBeams] No spot lights found.");
    }

    GameObject CreateBeam(Light light, float length, Material mat)
    {
        var go = new GameObject("Light_Beam");
        go.transform.SetParent(light.transform, false);   // a spot light shines along its own +Z
        float halfAngle = light.spotAngle * 0.5f * widthScale * Mathf.Deg2Rad;
        go.AddComponent<MeshFilter>().sharedMesh = BuildCone(0.06f, Mathf.Tan(halfAngle) * length, length, 24);
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go;
    }

    /// <summary>Open cone along +Z: radius r0 at the lamp, r1 at the end. uv.y = 0 at the lamp, 1 at the end.</summary>
    static Mesh BuildCone(float r0, float r1, float length, int segments)
    {
        var verts = new Vector3[(segments + 1) * 2];
        var normals = new Vector3[verts.Length];
        var uvs = new Vector2[verts.Length];
        float slope = (r1 - r0) / length;
        for (int i = 0; i <= segments; i++)
        {
            float a = i / (float)segments * Mathf.PI * 2f;
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            Vector3 n = new Vector3(c, s, -slope).normalized;
            verts[i * 2] = new Vector3(c * r0, s * r0, 0f);
            verts[i * 2 + 1] = new Vector3(c * r1, s * r1, length);
            normals[i * 2] = normals[i * 2 + 1] = n;
            uvs[i * 2] = new Vector2(i / (float)segments, 0f);
            uvs[i * 2 + 1] = new Vector2(i / (float)segments, 1f);
        }
        var tris = new int[segments * 6];
        for (int i = 0; i < segments; i++)
        {
            int v = i * 2;
            tris[i * 6 + 0] = v;     tris[i * 6 + 1] = v + 1; tris[i * 6 + 2] = v + 2;
            tris[i * 6 + 3] = v + 2; tris[i * 6 + 4] = v + 1; tris[i * 6 + 5] = v + 3;
        }
        var mesh = new Mesh { name = "Light Beam" };
        mesh.vertices = verts; mesh.normals = normals; mesh.uv = uvs; mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    void LateUpdate()
    {
        if (headMat == null) return;
        float b = Mathf.Max(0f, submarine.headlightBrightness);
        headMat.SetColor("_BeamColor", beamColor);
        headMat.SetFloat("_Intensity", beamIntensity * b);
        floodMat.SetColor("_BeamColor", beamColor);
        floodMat.SetFloat("_Intensity", floodBeamIntensity * b);

        // Each beam follows its own lamp (on/off), so L, K and the brightness keys all work.
        foreach (var (light, beam, flood) in beams)
            if (beam != null) beam.SetActive(light != null && light.enabled && light.gameObject.activeInHierarchy);
    }
}
