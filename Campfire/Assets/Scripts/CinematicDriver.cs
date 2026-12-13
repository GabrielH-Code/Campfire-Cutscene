using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;

// Drives everything that should follow the Timeline time exactly:
// dolly/crane movement, warm/cold post-processing blend and the moonlight.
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

    void Update()
    {
        if (director == null)
            return;

        float time = (float)director.time;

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
}
