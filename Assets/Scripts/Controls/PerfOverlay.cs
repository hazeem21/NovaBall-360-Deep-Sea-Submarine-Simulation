using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// Performance test tool. Drop it on any object. Press F3 to show FPS / frame time (and CPU / GPU time when the
/// platform reports it), then try the quick switches to find WHAT is slow:
///   F4 = render scale 100 / 85 / 70 / 55 %   (FPS jumps up -> the GPU is limited by resolution / pixel cost)
///   F6 = MSAA off / back to the project's value
///   F7 = shadow distance 100 / 50 / 25 %
/// Everything is put back to the project's values when you stop. Remove the object (or untick "Enabled") for release.
public class PerfOverlay : MonoBehaviour
{
    public Key toggleKey = Key.F3;
    public Key renderScaleKey = Key.F4;
    public Key msaaKey = Key.F6;
    public Key shadowKey = Key.F7;

    static readonly float[] Scales = { 1f, 0.85f, 0.7f, 0.55f };
    static readonly float[] ShadowFactors = { 1f, 0.5f, 0.25f };

    bool show;
    int scaleIdx, shadowIdx;
    float timer, accum; int frames;
    string text = "";
    UniversalRenderPipelineAsset urp;
    float origScale, origShadow; int origMsaa;
    readonly FrameTiming[] timings = new FrameTiming[1];

    void Awake()
    {
        urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp != null) { origScale = urp.renderScale; origShadow = urp.shadowDistance; origMsaa = urp.msaaSampleCount; }
    }

    void OnDestroy()   // the asset would otherwise keep the test values after Play mode in the editor
    {
        if (urp != null) { urp.renderScale = origScale; urp.shadowDistance = origShadow; urp.msaaSampleCount = origMsaa; }
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb[toggleKey].wasPressedThisFrame) show = !show;
            if (urp != null)
            {
                if (kb[renderScaleKey].wasPressedThisFrame) { scaleIdx = (scaleIdx + 1) % Scales.Length; urp.renderScale = origScale * Scales[scaleIdx]; }
                if (kb[msaaKey].wasPressedThisFrame) urp.msaaSampleCount = urp.msaaSampleCount > 1 ? 1 : Mathf.Max(1, origMsaa);
                if (kb[shadowKey].wasPressedThisFrame) { shadowIdx = (shadowIdx + 1) % ShadowFactors.Length; urp.shadowDistance = origShadow * ShadowFactors[shadowIdx]; }
            }
        }
        if (!show) return;

        FrameTimingManager.CaptureFrameTimings();
        accum += Time.unscaledDeltaTime; frames++; timer += Time.unscaledDeltaTime;
        if (timer < 0.5f) return;

        double cpu = 0, gpu = 0;
        if (FrameTimingManager.GetLatestTimings(1, timings) > 0) { cpu = timings[0].cpuFrameTime; gpu = timings[0].gpuFrameTime; }
        float ms = accum / frames * 1000f;
        text = "FPS " + (1000f / ms).ToString("F0") + "   frame " + ms.ToString("F1") + " ms"
             + (gpu > 0 ? "\nCPU " + cpu.ToString("F1") + " ms   GPU " + gpu.ToString("F1") + " ms" : "\n(CPU/GPU time not reported here)")
             + (urp != null ? "\nrender scale " + urp.renderScale.ToString("F2") + "   MSAA " + urp.msaaSampleCount + "x   shadows " + urp.shadowDistance.ToString("F0") + " m" : "\n(not URP)");
        timer = 0f; accum = 0f; frames = 0;
    }

    void OnGUI()
    {
        if (!show) return;
        GUI.Box(new Rect(Screen.width * 0.5f - 160, 20, 320, 80), text);
    }
}
