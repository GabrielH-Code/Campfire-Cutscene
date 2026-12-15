using UnityEngine;
using UnityEngine.UI;

// Slow drift and flicker for out-of-focus light spots on the menu screens.
[RequireComponent(typeof(Image))]
public class BokehDrift : MonoBehaviour
{
    public Vector2 driftAmount = new Vector2(20f, 12f);
    public float driftSpeed = 0.08f;
    public float baseAlpha = 0.5f;
    public float flicker = 0.15f;
    public float flickerSpeed = 1.3f;

    Image image;
    RectTransform rect;
    Vector2 origin;
    float seed;

    void Awake()
    {
        image = GetComponent<Image>();
        rect = (RectTransform)transform;
        origin = rect.anchoredPosition;
        seed = Random.value * 100f;
    }

    void Update()
    {
        float t = Time.unscaledTime;
        rect.anchoredPosition = origin + new Vector2(
            Mathf.Sin((t + seed) * driftSpeed * 2f * Mathf.PI) * driftAmount.x,
            Mathf.Cos((t + seed) * driftSpeed * 1.3f * Mathf.PI) * driftAmount.y);

        // Perlin noise gives an uneven, fire-like flicker
        float noise = Mathf.PerlinNoise(seed, t * flickerSpeed) * 2f - 1f;
        Color color = image.color;
        color.a = Mathf.Clamp01(baseAlpha + noise * flicker);
        image.color = color;
    }
}
