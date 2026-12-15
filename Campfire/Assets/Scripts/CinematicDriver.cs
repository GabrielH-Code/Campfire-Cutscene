using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;

// Drives everything that should follow the Timeline time exactly:
// dolly/crane movement, moonlight, warm/cold grading, ambient light and the dying fire.
// Because it reads director.time, it works the same when scrubbing, playing and replaying.
[ExecuteAlways]
public class CinematicDriver : MonoBehaviour
{
    [System.Serializable]
    public class DollyMove
    {
        public CinemachineSplineDolly dolly;
        public float start;
        public float duration;
    }

    public PlayableDirector director;
    public DollyMove[] dollyMoves;

    [Header("Lighting over time")]
    public Light moonLight;
    public AnimationCurve moonIntensity = AnimationCurve.Constant(0f, 1f, 0.4f);
    public Volume warmVolume;
    public AnimationCurve warmWeight = AnimationCurve.Constant(0f, 1f, 0f);
    public Volume coldVolume;
    public AnimationCurve coldWeight = AnimationCurve.Constant(0f, 1f, 0f);

    [Header("Ambient light (play mode only)")]
    public Gradient ambientSky;
    public Gradient ambientEquator;
    public Gradient ambientGround;

    [Header("Fire")]
    public Transform fireAnchor;
    public AnimationCurve fireStrength = AnimationCurve.Constant(0f, 1f, 1f);
    public AnimationCurve smokeStrength = AnimationCurve.Constant(0f, 1f, 1f);
    [Tooltip("Multiplies the fire light so it lights up the camp, not only Erika.")]
    public float fireLightBoost = 5f;
    public float fireLightRange = 18f;

    // Original values of each spawned fire, so the curves scale from them
    class FireState
    {
        public ParticleSystem[] systems;
        public float[] rates;
        public float[] sizes;
        public CampfireFlicker[] flickers;
        public float[] minIntensities;
        public float[] maxIntensities;
        public Light[] lights;
    }
    readonly Dictionary<GameObject, FireState> fires = new Dictionary<GameObject, FireState>();

    void Update()
    {
        if (director == null)
            return;

        float time = (float)director.time;
        UpdateLighting(time);
        UpdateFire(time);

        if (dollyMoves != null)
        {
            foreach (DollyMove move in dollyMoves)
            {
                if (move.dolly == null || move.duration <= 0f)
                    continue;
                float progress = Mathf.Clamp01((time - move.start) / move.duration);
                move.dolly.CameraPosition = Mathf.SmoothStep(0f, 1f, progress);
            }
        }

    }

    void UpdateFire(float time)
    {
        if (fireAnchor == null)
            return;
        float flames = Mathf.Clamp01(fireStrength.Evaluate(time));
        float smoke = Mathf.Max(0f, smokeStrength.Evaluate(time));

        foreach (Transform child in fireAnchor)
        {
            if (!child.name.StartsWith("FX_Fire"))
                continue;
            FireState state = GetFireState(child.gameObject);
            for (int i = 0; i < state.systems.Length; i++)
            {
                ParticleSystem system = state.systems[i];
                if (system == null) continue;
                bool isSmoke = system.name.Contains("Smoke");
                float strength = isSmoke ? smoke : flames;
                ParticleSystem.EmissionModule emission = system.emission;
                emission.rateOverTimeMultiplier = state.rates[i] * strength;
                ParticleSystem.MainModule main = system.main;
                main.startSizeMultiplier = state.sizes[i] * (isSmoke ? 1f : Mathf.Lerp(0.35f, 1f, flames));
            }
            for (int i = 0; i < state.flickers.Length; i++)
            {
                if (state.flickers[i] == null) continue;
                state.flickers[i].minIntensity = state.minIntensities[i] * flames * fireLightBoost;
                state.flickers[i].maxIntensity = state.maxIntensities[i] * flames * fireLightBoost;
            }
        }
    }

    FireState GetFireState(GameObject fire)
    {
        if (fires.TryGetValue(fire, out FireState state))
            return state;
        state = new FireState();
        state.systems = fire.GetComponentsInChildren<ParticleSystem>(true);
        state.rates = new float[state.systems.Length];
        state.sizes = new float[state.systems.Length];
        for (int i = 0; i < state.systems.Length; i++)
        {
            state.rates[i] = state.systems[i].emission.rateOverTimeMultiplier;
            state.sizes[i] = state.systems[i].main.startSizeMultiplier;
        }
        state.flickers = fire.GetComponentsInChildren<CampfireFlicker>(true);
        state.minIntensities = new float[state.flickers.Length];
        state.maxIntensities = new float[state.flickers.Length];
        for (int i = 0; i < state.flickers.Length; i++)
        {
            state.minIntensities[i] = state.flickers[i].minIntensity;
            state.maxIntensities[i] = state.flickers[i].maxIntensity;
        }
        state.lights = fire.GetComponentsInChildren<Light>(true);
        foreach (Light light in state.lights)
            light.range = fireLightRange;
        fires[fire] = state;
        return state;
    }

    void UpdateLighting(float time)
    {
        if (moonLight != null)
            moonLight.intensity = moonIntensity.Evaluate(time);
        if (warmVolume != null)
            warmVolume.weight = warmWeight.Evaluate(time);
        if (coldVolume != null)
            coldVolume.weight = coldWeight.Evaluate(time);

        // Ambient light follows the story; only in play mode so the environment scene is never changed while editing
        if (!Application.isPlaying || ambientSky == null)
            return;
        float progress = director.duration > 0 ? time / (float)director.duration : 0f;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ambientSky.Evaluate(progress);
        RenderSettings.ambientEquatorColor = ambientEquator.Evaluate(progress);
        RenderSettings.ambientGroundColor = ambientGround.Evaluate(progress);
    }
}
