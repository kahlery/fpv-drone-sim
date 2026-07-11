using UnityEngine;
using UnityEngine.UI;

// Simulates a degrading analog FPV video link the way a real 5.8GHz
// analog VTX behaves: link quality falls off with distance from the
// launch point, plus a bit of organic noise. Drives both the screen
// overlay's scanline/static/tearing shader (see AnalogFpvOverlay.shader)
// and the RSSI/LQ OSD readout. A hard collision (DroneController.HardImpact)
// also kicks in a short static burst, echoing the interference real
// analog footage shows on impact.
public class AnalogSignalHUD : MonoBehaviour
{
    public Transform drone;
    public Image overlay;
    public Text rssiText;
    public Text linkQualityText;

    [Header("Range")]
    public float fullSignalRange = 60f;
    public float deadRange = 260f;

    [Header("Noise")]
    public float noiseAmplitude = 0.06f;
    public float noiseFrequency = 0.6f;

    [Header("Impact glitch")]
    public float glitchDecayPerSecond = 2f;

    static readonly int SignalQualityId = Shader.PropertyToID("_SignalQuality");
    static readonly int GlitchBoostId = Shader.PropertyToID("_GlitchBoost");

    static readonly Color RssiGood = new Color(0.25f, 1f, 0.35f);
    static readonly Color RssiWarn = new Color(1f, 0.75f, 0.2f);
    static readonly Color RssiBad = new Color(1f, 0.3f, 0.25f);

    public float SignalQuality01 { get; private set; } = 1f;

    Material overlayMat;
    Vector3 homePosition;
    float noiseSeed;
    float glitchBoost;

    void Awake()
    {
        if (drone != null) homePosition = drone.position;
        if (overlay != null) overlayMat = overlay.material = Instantiate(overlay.material);
        noiseSeed = Random.Range(0f, 100f);
    }

    public void TriggerGlitchBurst(float intensity)
    {
        glitchBoost = Mathf.Max(glitchBoost, intensity);
    }

    void Update()
    {
        float distanceQuality = 1f;
        if (drone != null)
        {
            float dist = Vector3.Distance(drone.position, homePosition);
            distanceQuality = Mathf.Clamp01(1f - Mathf.InverseLerp(fullSignalRange, deadRange, dist));
        }

        float noise = (Mathf.PerlinNoise(Time.time * noiseFrequency, noiseSeed) - 0.5f) * 2f * noiseAmplitude;
        SignalQuality01 = Mathf.Clamp01(distanceQuality + noise);

        glitchBoost = Mathf.MoveTowards(glitchBoost, 0f, glitchDecayPerSecond * Time.deltaTime);

        if (overlayMat != null)
        {
            overlayMat.SetFloat(SignalQualityId, SignalQuality01);
            overlayMat.SetFloat(GlitchBoostId, glitchBoost);
        }

        int rssi = Mathf.RoundToInt(SignalQuality01 * 100f);
        Color rssiColor = rssi <= 25 ? RssiBad : rssi <= 55 ? RssiWarn : RssiGood;

        if (rssiText != null)
        {
            rssiText.text = $"RSSI {rssi:000}%";
            rssiText.color = rssiColor;
        }

        if (linkQualityText != null)
        {
            linkQualityText.text = $"LQ:{rssi:000}";
            linkQualityText.color = rssiColor;
        }
    }
}
