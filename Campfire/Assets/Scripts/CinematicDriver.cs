using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;

// Drives everything that should follow the Timeline time exactly:
// dolly/crane movement, the crane's tilt up to the moon, the dying fire particles
// and (through CinematicLighting) all lighting and grading.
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

    [Header("Lighting")]
    [Tooltip("Lights, grading volumes and environment override; evaluated with the same time as everything else.")]
    public CinematicLighting lighting;

    [Header("Crane tilt to the moon")]
    [Tooltip("The crane camera looks at this target; it is moved from the fire up to the moon.")]
    public Transform craneLookTarget;
    public CinemachineSplineDolly craneDolly;
    [Tooltip("What the crane looks at before the tilt (the fire).")]
    public Transform craneStartTarget;
    public float craneTiltStart = 55.5f;
    public float craneTiltDuration = 6f;
    [Tooltip("Degrees the moon sits above the centre of the frame at the end, so the tree tops stay in the bottom of the shot.")]
    public float moonAboveCenter = 14f;

    [Header("Fire particles")]
    public Transform fireAnchor;
    public AnimationCurve fireStrength = AnimationCurve.Constant(0f, 1f, 1f);
    public AnimationCurve smokeStrength = AnimationCurve.Constant(0f, 1f, 1f);

    // Original values of each spawned fire, so the curves scale from them
    class FireState
    {
        public ParticleSystem[] systems;
        public float[] rates;
        public float[] sizes;
    }
    readonly Dictionary<GameObject, FireState> fires = new Dictionary<GameObject, FireState>();

    void Update()
    {
        if (director == null)
            return;
        Evaluate((float)director.time);
    }

    // Applies the state of the cinematic at the given Timeline time
    public void Evaluate(float time)
    {
        UpdateFire(time);
        if (lighting != null)
            lighting.Evaluate(time);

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

        UpdateCraneTilt(time);
    }

    // Turns the crane's view from the camp up over the tree line to the moon.
    // The view direction is interpolated on the sphere (not the target position), eased in and out,
    // so the turn has no sudden jumps in speed.
    void UpdateCraneTilt(float time)
    {
        if (craneLookTarget == null || craneDolly == null || craneDolly.Spline == null || craneStartTarget == null)
            return;
        Light moon = lighting != null ? lighting.moon : null;
        Vector3 camera = craneDolly.Spline.EvaluatePosition(craneDolly.CameraPosition);
        Vector3 toStart = (craneStartTarget.position - camera).normalized;
        Vector3 toMoon = moon != null ? -moon.transform.forward : Vector3.up;
        Vector3 tiltAxis = Vector3.Cross(Vector3.up, toMoon);
        if (tiltAxis.sqrMagnitude > 1e-6f)
            toMoon = Quaternion.AngleAxis(moonAboveCenter, tiltAxis.normalized) * toMoon;
        float progress = craneTiltDuration > 0f ? Mathf.Clamp01((time - craneTiltStart) / craneTiltDuration) : 1f;
        Vector3 direction = Vector3.Slerp(toStart, toMoon, Mathf.SmoothStep(0f, 1f, progress));
        craneLookTarget.position = camera + direction * 30f;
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
        fires[fire] = state;
        return state;
    }
}
