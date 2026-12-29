using UnityEngine;

public class CameraFollow : MonoBehaviour
{
    [Header("Target")]
    public Transform target;

    [Header("Settings")]
    public float smoothSpeed = 6f;
    public Vector2 offset = Vector2.zero;

    [Header("Bounds (optional — set to 0 to disable)")]
    public bool useBounds = false;
    public float minX, maxX;
    public float minY, maxY;

    private float cameraZ;

    void Start()
    {
        cameraZ = transform.position.z; // preserve Z for 2D
    }

    void LateUpdate()
    {
        if (target == null) return;

        Vector2 desired = (Vector2)target.position + offset;

        if (useBounds)
        {
            desired.x = Mathf.Clamp(desired.x, minX, maxX);
            desired.y = Mathf.Clamp(desired.y, minY, maxY);
        }

        Vector2 smoothed = Vector2.Lerp(
            transform.position,
            desired,
            smoothSpeed * Time.deltaTime);

        transform.position = new Vector3(smoothed.x, smoothed.y, cameraZ);
    }
}