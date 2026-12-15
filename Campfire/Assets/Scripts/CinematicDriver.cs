using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;

// Drives everything that should follow the Timeline time exactly:
// dolly/crane movement, warm/cold post-processing blend, the moonlight and the dying fire.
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

    [Header("Post Processing")]
    public Volume warmVolume;
    public AnimationCurve warmWeight = AnimationCurve.Constant(0f, 1f, 0f);
    public Volume coldVolume;
    public AnimationCurve coldWeight = AnimationCurve.Constant(0f, 1f, 0f);

    [Header("Moonlight")]
    public Light moonLight;
    public AnimationCurve moonIntensity = AnimationCurve.Constant(0f, 1f, 0f);

    [Header("Fire")]
    public Transform fireAnchor;
    public AnimationCurve fireStrength = AnimationCurve.Constant(0f, 1f, 1f);
    public AnimationCurve smokeStrength = AnimationCurve.Constant(0f, 1f, 1f);

    // Original values of each spawned fire, so the curves scale from them
    class FireState
    {
        public ParticleSystem[] systems;
        public float[] rates;
        public float[] sizes;
        public CampfireFlicker[] flickers;
        public float[] minIntensities;
        public float[] maxIntensities;
    }
    readonly Dictionary<GameObject, FireState> fires = new Dictionary<GameObject, FireState>();

    void Update()
    {
        if (director == null)
            return;

        float time = (float)director.time;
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

        if (warmVolume != null)
            warmVolume.weight = warmWeight.Evaluate(time);
        if (coldVolume != null)
            coldVolume.weight = coldWeight.Evaluate(time);
        if (moonLight != null)
            moonLight.intensity = moonIntensity.Evaluate(time);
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
                state.flickers[i].minIntensity = state.minIntensities[i] * flames;
                state.flickers[i].maxIntensity = state.maxIntensities[i] * flames;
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
        fires[fire] = state;
        return state;
    }
}
