using UnityEngine;

// Background life: sway from the base (trees, flags), flicker (lamps), two-frame flap (critters), face the way it moves.
// Every motion is small and returns to rest, so it never competes with the gameplay.
public class Ambient : MonoBehaviour
{
    public float swayAngle = 3f;     // degrees either side; 0 = none
    public float swaySpeed = 1.2f;
    public float flicker;            // 0..1 alpha dip for lamps
    public Sprite[] frames;          // flap frames, played in a loop
    public float fps = 8f;
    public bool faceMotion;          // flip X toward the direction of travel (with a Mover)

    SpriteRenderer sr;
    float phase, baseAlpha, lastX;

    void Awake()
    {
        sr = GetComponent<SpriteRenderer>();
        phase = Random.value * 100f; // desync neighbours
        baseAlpha = sr.color.a;
        lastX = transform.position.x;
    }

    void Update()
    {
        float t = Time.time + phase;
        if (swayAngle != 0f) transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * swaySpeed) * swayAngle);
        if (flicker > 0f)
        {
            var c = sr.color;
            c.a = baseAlpha * (1f - flicker * Mathf.PerlinNoise(t * 6f, 0.5f));
            sr.color = c;
        }
        if (frames != null && frames.Length > 0) sr.sprite = frames[(int)(t * fps) % frames.Length];
        if (faceMotion)
        {
            float x = transform.position.x;
            if (Mathf.Abs(x - lastX) > 0.0001f) sr.flipX = x > lastX;
            lastX = x;
        }
    }
}
