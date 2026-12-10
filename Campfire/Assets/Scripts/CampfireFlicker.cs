using UnityEngine;

public class CampfireFlicker : MonoBehaviour
{
    [Header("Licht-Referenz")]
    [Tooltip("Falls leer, wird automatisch das Light auf diesem GameObject gesucht.")]
    public Light fireLight;

    [Header("Intensität (Helligkeit)")]
    public float minIntensity = 1.5f;
    public float maxIntensity = 3.0f;

    [Header("Geschwindigkeit & Bewegung")]
    [Tooltip("Wie schnell das Feuer flackert.")]
    public float flickerSpeed = 6.0f;

    [Tooltip("Wie stark sich die Lichtquelle leicht hin und her bewegt (0 = keine Bewegung).")]
    public float positionJitter = 0.05f;

    private float randomOffset;
    private Vector3 initialPosition;

    void Start()
    {
        if (fireLight == null)
        {
            fireLight = GetComponent<Light>();
        }

        
        randomOffset = Random.Range(0f, 100f);
        initialPosition = transform.localPosition;
    }

    void Update()
    {
        if (fireLight == null) return;

        float noise = Mathf.PerlinNoise(randomOffset, Time.time * flickerSpeed);

        // Helligkeit weich anpassen
        fireLight.intensity = Mathf.Lerp(minIntensity, maxIntensity, noise);

      
    }
}