using UnityEngine;
using UnityEngine.UI;

public class DroneHUD : MonoBehaviour
{
    public DroneController drone;
    public Text speedText;
    public Text altitudeText;
    public Text headingText;
    public Text batteryText;
    public Text statusText;
    public Image throttleBarFill;
    public RectTransform bankPointer;

    [Header("Analog OSD extras")]
    public Text callsignText;
    public Text timerText;
    public Text cellVoltageText;
    public string callsign = "APEX-1";

    [Header("Battery simulation")]
    public float batteryDrainPerSecondArmed = 0.6f;
    float battery = 100f;
    float flightTimer;
    bool wasArmed;

    static readonly Color OsdGreen = new Color(0.25f, 1f, 0.35f);
    static readonly Color OsdAmber = new Color(1f, 0.75f, 0.2f);
    static readonly Color OsdRed = new Color(1f, 0.3f, 0.25f);

    void Update()
    {
        if (drone == null) return;

        if (drone.armed)
            battery = Mathf.Max(0f, battery - batteryDrainPerSecondArmed * Time.deltaTime);

        // Fixed-width, zero-padded fields so the readouts line up like a
        // real FPV goggle OSD when rendered in the monospace font.
        if (speedText != null) speedText.text = $"SPD {drone.Speed * 3.6f:000} KM/H";
        if (altitudeText != null) altitudeText.text = $"ALT {drone.AltitudeAGL:0000.0} M";
        if (headingText != null) headingText.text = $"HDG {Mathf.RoundToInt(drone.transform.eulerAngles.y):000}";

        if (batteryText != null)
        {
            batteryText.text = $"BAT {battery:000}%";
            batteryText.color = battery <= 15f ? OsdRed : battery <= 35f ? OsdAmber : OsdGreen;
        }
        if (statusText != null)
        {
            statusText.text = drone.armed ? "ARMED" : "DISARMED";
            statusText.color = drone.armed ? OsdRed : OsdGreen;
        }
        if (throttleBarFill != null) throttleBarFill.fillAmount = drone.throttle;

        if (callsignText != null) callsignText.text = $"{callsign} ACRO";

        // Flight timer resets each arm, like a real FC's OSD timer.
        if (drone.armed && !wasArmed) flightTimer = 0f;
        if (drone.armed) flightTimer += Time.deltaTime;
        wasArmed = drone.armed;
        if (timerText != null)
        {
            int mm = Mathf.FloorToInt(flightTimer / 60f);
            int ss = Mathf.FloorToInt(flightTimer % 60f);
            timerText.text = $"{mm:00}:{ss:00}";
        }

        if (cellVoltageText != null)
        {
            float cellVoltage = Mathf.Lerp(3.3f, 4.2f, battery / 100f);
            cellVoltageText.text = $"1S {cellVoltage:0.00}V";
            cellVoltageText.color = cellVoltage <= 3.5f ? OsdRed : cellVoltage <= 3.7f ? OsdAmber : OsdGreen;
        }

        if (bankPointer != null)
        {
            // Same apparent-rotation convention as the pitch ladder: the
            // camera is rigid on the drone, so screen-space rotation is
            // the negative of the drone's own roll.
            float roll = drone.transform.eulerAngles.z;
            roll = roll > 180f ? roll - 360f : roll;
            bankPointer.localRotation = Quaternion.Euler(0f, 0f, -roll);
        }
    }
}
