using UnityEngine;

// FPV "feel": FOV pumps up with speed for a sense of velocity, and the
// camera picks up a gentle handheld-GoPro wobble from motor vibration.
[RequireComponent(typeof(Camera))]
public class DroneCameraRig : MonoBehaviour
{
    public DroneController drone;
    public float baseFov = 95f;
    public float maxFov = 112f;
    public float fovSpeedReference = 16f;
    public float fovLerpSpeed = 3f;

    [Header("Vibration")]
    public float shakeAmplitudePosition = 0.004f;
    public float shakeAmplitudeRotation = 0.25f;
    public float shakeFrequency = 7f;
    public float shakeSmoothSpeed = 12f; // how fast the offset chases the noise target; keeps it smooth at any frame rate

    Camera cam;
    Vector3 basePosition;
    Quaternion baseRotation;
    float noiseSeedX, noiseSeedY, noiseSeedZ;
    Vector3 currentPosOffset;
    Vector3 currentRotOffset;

    void Awake()
    {
        cam = GetComponent<Camera>();
        cam.fieldOfView = baseFov;
        basePosition = transform.localPosition;
        baseRotation = transform.localRotation;
        noiseSeedX = Random.Range(0f, 100f);
        noiseSeedY = Random.Range(0f, 100f);
        noiseSeedZ = Random.Range(0f, 100f);
    }

    void LateUpdate()
    {
        if (drone == null) return;

        float speedT = Mathf.Clamp01(drone.Speed / fovSpeedReference);
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, Mathf.Lerp(baseFov, maxFov, speedT), Time.deltaTime * fovLerpSpeed);

        // No shake at all when idle/disarmed; ramps in with throttle once flying.
        float shakeT = drone.armed ? drone.throttle : 0f;
        float t = Time.time * shakeFrequency;

        Vector3 posNoise = new Vector3(
            Mathf.PerlinNoise(t, noiseSeedX) - 0.5f,
            Mathf.PerlinNoise(t, noiseSeedY) - 0.5f,
            Mathf.PerlinNoise(t, noiseSeedZ) - 0.5f) * 2f;

        Vector3 rotNoise = new Vector3(
            Mathf.PerlinNoise(t, noiseSeedY + 10f) - 0.5f,
            Mathf.PerlinNoise(t, noiseSeedZ + 10f) - 0.5f,
            Mathf.PerlinNoise(t, noiseSeedX + 10f) - 0.5f) * 2f;

        float smooth = 1f - Mathf.Exp(-shakeSmoothSpeed * Time.deltaTime);
        currentPosOffset = Vector3.Lerp(currentPosOffset, posNoise * shakeAmplitudePosition * shakeT, smooth);
        currentRotOffset = Vector3.Lerp(currentRotOffset, rotNoise * shakeAmplitudeRotation * shakeT, smooth);

        transform.localPosition = basePosition + currentPosOffset;
        transform.localRotation = baseRotation * Quaternion.Euler(currentRotOffset);
    }
}
