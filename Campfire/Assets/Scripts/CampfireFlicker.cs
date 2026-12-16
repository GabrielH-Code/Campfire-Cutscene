using UnityEngine;

public class CampfireFlicker : MonoBehaviour
{
    [Header("Light Reference")]
    [Tooltip("If left empty, automatically searches for a Light component on this GameObject.")]
    public Light fireLight;

    [Header("Intensity (Brightness)")]
    public float minIntensity = 1.5f;
    public float maxIntensity = 3.0f;

    [Header("Speed & Movement")]
    [Tooltip("How fast the fire flickers.")]
    public float flickerSpeed = 6.0f;

    [Tooltip("How much the light source subtly moves back and forth (0 = no movement).")]
    public float positionJitter = 0.05f;

    private float randomOffset;
    private Vector3 initialPosition;

    void Start()
    {
        if (fireLight == null)
        {
            fireLight = GetComponent<Light>();
        }

        // Generate random starting offset for Perlin noise and store initial position
        randomOffset = Random.Range(0f, 100f);
        initialPosition = transform.localPosition;
    }

    void Update()
    {
        if (fireLight == null) return;

        float noise = Mathf.PerlinNoise(randomOffset, Time.time * flickerSpeed);

        // Smoothly adjust light intensity
        fireLight.intensity = Mathf.Lerp(minIntensity, maxIntensity, noise);
    }
}