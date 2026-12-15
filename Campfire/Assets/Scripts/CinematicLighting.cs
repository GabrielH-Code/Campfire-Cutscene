using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// All lighting of "Last Light", driven by the Timeline time so scrubbing, playback and replay look identical.
//
// Story arc: blue-hour dusk (0-20 s) slowly turning into night -> warm campfire inside a cold blue forest
// (21-37 s) -> rain, the fire dies (37-50 s) -> clear, silver moonlight (50 s - end).
//
// Lights owned by the cinematic scene (always applied, also while editing):
//   Moon        main directional light, cold, soft shadows; also drawn as the moon disc by the procedural sky
//   Afterglow   low warm-rose light from the last of the sunset, dusk only, no shadows
//   FireKey     low point light in the flames, shadows, flickers
//   FireSpill   higher, wider point light that carries the fire light out to the camp props
//   Rim         spot light that only affects Erika (rendering layer), always placed behind her as seen
//               from the active camera, so she separates from the background in every shot
// Grading: Base volume (tonemapping, bloom, split toning) plus Dusk/Fire/Rain/Moon volumes cross-faded by curves.
//
// The environment scene (Campfire) is overridden at runtime only: its directional light is switched off and
// ambient light, fog, sky and reflections follow the story. In the editor this happens only while
// "Tools/Cinematic/Preview Lighting In Editor" is on, and the original values are restored before any save,
// so the environment scene file is never changed.
[ExecuteAlways]
public class CinematicLighting : MonoBehaviour
{
    public const int RimRenderingLayer = 1; // rendering layer bit used by the rim light and Erika

    public PlayableDirector director;

    [Header("Lights")]
    public Light moon;
    public Light afterglow;
    public Light fireKey;
    public Light fireSpill;
    public Light rim;

    [Header("References")]
    [Tooltip("Spawned fire prefabs live under this transform; their own lights are switched off.")]
    public Transform fireAnchor;
    [Tooltip("Erika's chest: the rim light aims here.")]
    public Transform rimTarget;
    [Tooltip("The camera that renders the cinematic (the one with the Cinemachine brain).")]
    public Camera viewCamera;

    [Header("Moon")]
    public AnimationCurve moonIntensity = AnimationCurve.Constant(0f, 1f, 0.5f);
    public Gradient moonColor = new Gradient();

    [Header("Afterglow")]
    public AnimationCurve afterglowIntensity = AnimationCurve.Constant(0f, 1f, 0f);
    public Gradient afterglowColor = new Gradient();

    [Header("Fire")]
    [Tooltip("0 = no fire, 1 = full fire. Time in seconds.")]
    public AnimationCurve fireLight = AnimationCurve.Constant(0f, 1f, 1f);
    public float fireKeyIntensity = 4f;
    public float fireSpillIntensity = 6f;
    [Tooltip("Colour of the fire light by fire strength (left = embers, right = full fire).")]
    public Gradient fireColor = new Gradient();
    [Range(0f, 1f)] public float flickerAmount = 0.3f;
    public float flickerSpeed = 7f;
    public float flickerJitter = 0.04f;

    [Header("Rim light (Erika only)")]
    public AnimationCurve rimIntensity = AnimationCurve.Constant(0f, 1f, 1f);
    public Gradient rimColor = new Gradient();
    public float rimDistance = 2.2f;
    public float rimHeight = 1.6f;
    public float rimSide = 0.9f;

    [Header("Grading volumes (weights over time)")]
    public Volume duskVolume;
    public AnimationCurve duskWeight = AnimationCurve.Constant(0f, 1f, 0f);
    public Volume fireVolume;
    public AnimationCurve fireWeight = AnimationCurve.Constant(0f, 1f, 0f);
    public Volume rainVolume;
    public AnimationCurve rainWeight = AnimationCurve.Constant(0f, 1f, 0f);
    public Volume moonVolume;
    public AnimationCurve moonWeight = AnimationCurve.Constant(0f, 1f, 0f);

    [Header("Environment override (active scene); gradients run over the whole Timeline")]
    public Material skyMaterial;
    public AnimationCurve skyExposure = AnimationCurve.Constant(0f, 1f, 0.3f);
    public Gradient skyTint = new Gradient();
    public Gradient ambientSky = new Gradient();
    public Gradient ambientEquator = new Gradient();
    public Gradient ambientGround = new Gradient();
    public Gradient fogColor = new Gradient();
    public AnimationCurve fogDensity = AnimationCurve.Constant(0f, 1f, 0.015f);
    public AnimationCurve reflectionIntensity = AnimationCurve.Constant(0f, 1f, 0.3f);

    // Editor-only switch (set by the editor menu); in play mode the environment is always overridden
    public static bool PreviewEnvironmentInEditor;
    static readonly List<CinematicLighting> active = new List<CinematicLighting>();

    float time;
    Vector3 fireKeyHome, fireSpillHome;
    bool homesCaptured;
    Material skyInstance;
    readonly List<Light> lightBuffer = new List<Light>();
    readonly List<Behaviour> behaviourBuffer = new List<Behaviour>();

    // Saved environment state, restored when the override ends
    class EnvironmentState
    {
        public AmbientMode ambientMode;
        public Color ambientSky, ambientEquator, ambientGround, ambientLight;
        public float ambientIntensity;
        public bool fog;
        public FogMode fogMode;
        public Color fogColor;
        public float fogDensity;
        public Material skybox;
        public Light sun;
        public float reflectionIntensity;
        public readonly List<Light> disabledLights = new List<Light>();
    }
    EnvironmentState saved;

    public static IReadOnlyList<CinematicLighting> Active => active;

    void OnEnable()
    {
        active.Add(this);
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
    }

    void OnDisable()
    {
        active.Remove(this);
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RestoreEnvironment();
        if (skyInstance != null)
            DestroyImmediate(skyInstance);
    }

    void Update()
    {
        // When a CinematicDriver exists it calls Evaluate itself, in the right order with the fire
        if (director != null && GetComponent<CinematicDriver>() == null)
            Evaluate((float)director.time);
    }

    public void Evaluate(float timelineTime)
    {
        time = timelineTime;
        float duration = director != null && director.duration > 0 ? (float)director.duration : 60f;
        float progress = Mathf.Clamp01(time / duration);

        CaptureHomes();
        UpdateMoonAndSky(progress);
        UpdateFire();
        UpdateRimLight(progress);
        UpdateVolumes();

        if (Application.isPlaying || PreviewEnvironmentInEditor)
            ApplyEnvironment(progress);
        else
            RestoreEnvironment();
    }

    void CaptureHomes()
    {
        if (homesCaptured) return;
        if (fireKey != null) fireKeyHome = fireKey.transform.localPosition;
        if (fireSpill != null) fireSpillHome = fireSpill.transform.localPosition;
        homesCaptured = true;
    }

    void UpdateMoonAndSky(float progress)
    {
        if (moon != null)
        {
            moon.intensity = Mathf.Max(0f, moonIntensity.Evaluate(time));
            moon.color = moonColor.Evaluate(progress);
        }
        if (afterglow != null)
        {
            float glow = Mathf.Max(0f, afterglowIntensity.Evaluate(time));
            afterglow.intensity = glow;
            afterglow.color = afterglowColor.Evaluate(progress);
            afterglow.enabled = glow > 0.001f;
        }
    }

    void UpdateFire()
    {
        float strength = Mathf.Max(0f, fireLight.Evaluate(time));

        // Deterministic flicker from the Timeline time: two noise octaves and a slow breathing
        float n1 = Mathf.PerlinNoise(time * flickerSpeed, 0.37f);
        float n2 = Mathf.PerlinNoise(time * flickerSpeed * 2.7f, 5.1f);
        float breathe = Mathf.Sin(time * 1.3f) * 0.5f + 0.5f;
        float flicker = 1f + flickerAmount * ((n1 - 0.5f) * 1.4f + (n2 - 0.5f) * 0.6f + (breathe - 0.5f) * 0.3f);
        // dying fire flickers more nervously
        float nervous = Mathf.Lerp(1.6f, 1f, Mathf.Clamp01(strength));
        flicker = Mathf.Max(0.2f, 1f + (flicker - 1f) * nervous);

        Color color = fireColor.Evaluate(Mathf.Clamp01(strength));
        if (fireKey != null)
        {
            fireKey.intensity = fireKeyIntensity * strength * flicker;
            fireKey.color = color;
            fireKey.enabled = strength > 0.001f;
            Vector3 jitter = new Vector3(Mathf.PerlinNoise(time * 3.1f, 1.7f) - 0.5f, 0f,
                Mathf.PerlinNoise(time * 2.9f, 8.3f) - 0.5f) * (2f * flickerJitter);
            fireKey.transform.localPosition = fireKeyHome + jitter;
        }
        if (fireSpill != null)
        {
            // the spill light follows the flames more slowly (it stands for the glow of the whole fire)
            float slow = 1f + (Mathf.PerlinNoise(time * flickerSpeed * 0.35f, 3.3f) - 0.5f) * flickerAmount * 0.6f;
            fireSpill.intensity = fireSpillIntensity * strength * slow;
            fireSpill.color = color;
            fireSpill.enabled = strength > 0.001f;
        }

        // The fire prefabs bring their own small light and flicker script; the lights above replace them
        if (fireAnchor != null)
        {
            fireAnchor.GetComponentsInChildren(true, lightBuffer);
            foreach (Light light in lightBuffer)
                if (light != fireKey && light != fireSpill)
                    light.enabled = false;
            fireAnchor.GetComponentsInChildren(true, behaviourBuffer);
            foreach (Behaviour behaviour in behaviourBuffer)
                if (behaviour is CampfireFlicker)
                    behaviour.enabled = false;
        }
    }

    void UpdateRimLight(float progress)
    {
        if (rim == null) return;
        rim.intensity = Mathf.Max(0f, rimIntensity.Evaluate(time));
        rim.color = rimColor.Evaluate(progress);
        rim.enabled = rim.intensity > 0.001f && rimTarget != null && rimTarget.gameObject.activeInHierarchy;
        if (viewCamera != null)
            PlaceRim(viewCamera.transform.position);
    }

    // Puts the rim light behind Erika, opposite the camera, above and a little to the side
    void PlaceRim(Vector3 cameraPosition)
    {
        if (rim == null || rimTarget == null) return;
        Vector3 target = rimTarget.position;
        Vector3 away = target - cameraPosition;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f) away = Vector3.forward;
        away.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, away);
        Vector3 position = target + away * rimDistance + Vector3.up * rimHeight + side * rimSide;
        rim.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
    }

    void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (camera == viewCamera)
            PlaceRim(camera.transform.position);
    }

    void UpdateVolumes()
    {
        if (duskVolume != null) duskVolume.weight = Mathf.Clamp01(duskWeight.Evaluate(time));
        if (fireVolume != null) fireVolume.weight = Mathf.Clamp01(fireWeight.Evaluate(time));
        if (rainVolume != null) rainVolume.weight = Mathf.Clamp01(rainWeight.Evaluate(time));
        if (moonVolume != null) moonVolume.weight = Mathf.Clamp01(moonWeight.Evaluate(time));
    }

    // ---------- Environment scene override ----------

    void ApplyEnvironment(float progress)
    {
        if (saved == null)
            SaveEnvironment();

        // The environment's own directional light (it points upward) must not light the cinematic
        foreach (Light light in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
        {
            if (light.type != LightType.Directional || light.gameObject.scene == gameObject.scene || !light.enabled)
                continue;
            light.enabled = false;
            saved.disabledLights.Add(light);
        }

        RenderSettings.sun = moon;
        if (skyMaterial != null)
        {
            if (skyInstance == null)
            {
                skyInstance = new Material(skyMaterial) { name = skyMaterial.name + " (Cinematic)", hideFlags = HideFlags.DontSave };
            }
            skyInstance.SetFloat("_Exposure", Mathf.Max(0f, skyExposure.Evaluate(time)));
            skyInstance.SetColor("_SkyTint", skyTint.Evaluate(progress));
            RenderSettings.skybox = skyInstance;
        }

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.ambientSkyColor = ambientSky.Evaluate(progress);
        RenderSettings.ambientEquatorColor = ambientEquator.Evaluate(progress);
        RenderSettings.ambientGroundColor = ambientGround.Evaluate(progress);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = fogColor.Evaluate(progress);
        RenderSettings.fogDensity = Mathf.Max(0f, fogDensity.Evaluate(time));

        RenderSettings.reflectionIntensity = Mathf.Max(0f, reflectionIntensity.Evaluate(time));
    }

    void SaveEnvironment()
    {
        saved = new EnvironmentState
        {
            ambientMode = RenderSettings.ambientMode,
            ambientSky = RenderSettings.ambientSkyColor,
            ambientEquator = RenderSettings.ambientEquatorColor,
            ambientGround = RenderSettings.ambientGroundColor,
            ambientLight = RenderSettings.ambientLight,
            ambientIntensity = RenderSettings.ambientIntensity,
            fog = RenderSettings.fog,
            fogMode = RenderSettings.fogMode,
            fogColor = RenderSettings.fogColor,
            fogDensity = RenderSettings.fogDensity,
            skybox = RenderSettings.skybox,
            sun = RenderSettings.sun,
            reflectionIntensity = RenderSettings.reflectionIntensity,
        };
    }

    // Puts the environment scene back exactly as it was (called before saving in the editor and when disabled)
    public void RestoreEnvironment()
    {
        if (saved == null) return;
        foreach (Light light in saved.disabledLights)
            if (light != null)
                light.enabled = true;
        RenderSettings.ambientMode = saved.ambientMode;
        RenderSettings.ambientSkyColor = saved.ambientSky;
        RenderSettings.ambientEquatorColor = saved.ambientEquator;
        RenderSettings.ambientGroundColor = saved.ambientGround;
        RenderSettings.ambientLight = saved.ambientLight;
        RenderSettings.ambientIntensity = saved.ambientIntensity;
        RenderSettings.fog = saved.fog;
        RenderSettings.fogMode = saved.fogMode;
        RenderSettings.fogColor = saved.fogColor;
        RenderSettings.fogDensity = saved.fogDensity;
        RenderSettings.skybox = saved.skybox;
        RenderSettings.sun = saved.sun;
        RenderSettings.reflectionIntensity = saved.reflectionIntensity;
        saved = null;
    }

    public static void RestoreAll()
    {
        foreach (CinematicLighting lighting in active)
            lighting.RestoreEnvironment();
    }
}
