// Post-processing. In URP: a global Volume (bloom for the bioluminescence, ACES tone mapping, vignette) and the
// camera set up for HDR, post-processing and a depth texture (the light shafts need it). In the built-in
// pipeline: the same look via OnRenderImage.
using UnityEngine;
using UnityEngine.Rendering;
#if ABYSS_URP
using UnityEngine.Rendering.Universal;
#endif

namespace AbyssalGarden
{
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    public class UnderwaterPost : MonoBehaviour
    {
        [Range(0, 3)] public float bloom = 1f;
        [Range(0, 1)] public float vignette = .55f;
        public Shader postShader;
        Material mat;
        Camera cam;
#if ABYSS_URP
        Volume volume; VolumeProfile profile; Bloom urpBloom;
#endif

        static bool UsingSRP => GraphicsSettings.currentRenderPipeline != null;

        void OnEnable()
        {
            cam = GetComponent<Camera>();
            cam.allowHDR = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            if (!UsingSRP) cam.depthTextureMode |= DepthTextureMode.Depth;
#if ABYSS_URP
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.requiresDepthTexture = true;
                data.antialiasing = AntialiasingMode.None; // the pipeline asset uses 4x MSAA (thin leaves need it)
                if (volume == null)
                {
                    var go = new GameObject("Underwater Volume") { hideFlags = HideFlags.HideAndDontSave };
                    go.transform.SetParent(transform, false);
                    volume = go.AddComponent<Volume>();
                    volume.isGlobal = true; volume.priority = 10;
                    profile = ScriptableObject.CreateInstance<VolumeProfile>();
                    profile.hideFlags = HideFlags.HideAndDontSave;
                    urpBloom = profile.Add<Bloom>(true);
                    urpBloom.threshold.value = 0.85f; urpBloom.intensity.value = 0.55f; urpBloom.scatter.value = 0.72f;
                    var tm = profile.Add<Tonemapping>(true); tm.mode.value = TonemappingMode.ACES;
                    var vg = profile.Add<Vignette>(true); vg.intensity.value = 0.26f; vg.smoothness.value = 0.55f;
                    var ca = profile.Add<ColorAdjustments>(true); ca.contrast.value = 8; ca.saturation.value = 6; ca.postExposure.value = 0.35f;
                    volume.sharedProfile = profile;
                }
            }
#endif
        }

        void OnDisable()
        {
#if ABYSS_URP
            if (volume != null) DestroyImmediate(volume.gameObject);
            if (profile != null) DestroyImmediate(profile);
            volume = null; profile = null;
#endif
            if (mat != null) DestroyImmediate(mat);
        }

        void Update()
        {
#if ABYSS_URP
            if (urpBloom != null)
            {
                float deep = OceanAtmosphere.Deepness(Layout.DesignY(transform.position.y));
                urpBloom.intensity.value = Mathf.Lerp(0.45f, 1.1f, deep) * bloom;
            }
#endif
        }

        // ---------------------------------------------------------------- built-in pipeline only
        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (UsingSRP) { Graphics.Blit(src, dst); return; }
            if (mat == null)
            {
                if (postShader == null) postShader = Shader.Find("Hidden/Abyssal/Post");
                if (postShader == null) { Graphics.Blit(src, dst); return; }
                mat = new Material(postShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            const int N = 6; var rts = new RenderTexture[N];
            int w = src.width / 2, h = src.height / 2;
            for (int i = 0; i < N; i++) { rts[i] = RenderTexture.GetTemporary(Mathf.Max(w, 1), Mathf.Max(h, 1), 0, RenderTextureFormat.ARGBHalf); w /= 2; h /= 2; }
            Graphics.Blit(src, rts[0], mat, 0);
            for (int i = 1; i < N; i++) Graphics.Blit(rts[i - 1], rts[i], mat, 1);
            for (int i = N - 1; i > 0; i--) Graphics.Blit(rts[i], rts[i - 1], mat, 2);
            float deep = OceanAtmosphere.Deepness(Layout.DesignY(transform.position.y));
            mat.SetVector("_AG_PostParams", new Vector4(Mathf.Lerp(1, 2.2f, deep) * bloom * 4, vignette, 0, 0));
            mat.SetTexture("_AG_Bloom", rts[0]);
            Graphics.Blit(src, dst, mat, 3);
            foreach (var r in rts) RenderTexture.ReleaseTemporary(r);
        }
    }
}
