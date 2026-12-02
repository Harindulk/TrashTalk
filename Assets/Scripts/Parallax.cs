using UnityEngine;

// Backdrop layer depth: moves with the camera by `factor` (0 = stays in the world, 1 = glued to the camera like the sky).
public class Parallax : MonoBehaviour
{
    [Range(0f, 1f)] public float factor = 0.3f;
    public bool followY;          // only full-screen washes (sky tint) follow up and down
    public float centerX = 10f;   // camera x where the layer sits at its authored position

    Vector3 home;

    void Awake() => home = transform.position;

    void LateUpdate()
    {
        if (CameraRig.I == null) return;
        Vector3 c = CameraRig.I.transform.position;
        transform.position = home + new Vector3((c.x - centerX) * factor, followY ? c.y * factor : 0f, 0f);
    }
}
