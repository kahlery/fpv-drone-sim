using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Drives the URP Volume overrides that give footage its "FPV" character:
// vignette, chromatic aberration, barrel lens distortion and motion blur
// that all intensify with speed.
[RequireComponent(typeof(Volume))]
public class DroneCameraFX : MonoBehaviour
{
    public DroneController drone;
    public float speedReference = 16f;

    Vignette vignette;
    ChromaticAberration chromaticAberration;
    LensDistortion lensDistortion;
    MotionBlur motionBlur;

    void Awake()
    {
        Volume volume = GetComponent<Volume>();
        if (volume.profile != null)
            volume.profile = Instantiate(volume.profile);

        VolumeProfile profile = volume.profile;
        if (profile == null) return;

        profile.TryGet(out vignette);
        profile.TryGet(out chromaticAberration);
        profile.TryGet(out lensDistortion);
        profile.TryGet(out motionBlur);
    }

    void Update()
    {
        if (drone == null) return;
        float speedT = Mathf.Clamp01(drone.Speed / speedReference);

        if (vignette != null) vignette.intensity.value = Mathf.Lerp(0.18f, 0.38f, speedT);
        if (chromaticAberration != null) chromaticAberration.intensity.value = Mathf.Lerp(0.03f, 0.3f, speedT);
        if (lensDistortion != null) lensDistortion.intensity.value = Mathf.Lerp(-0.08f, -0.22f, speedT);
        if (motionBlur != null) motionBlur.intensity.value = Mathf.Lerp(0.04f, 0.28f, speedT);
    }
}
