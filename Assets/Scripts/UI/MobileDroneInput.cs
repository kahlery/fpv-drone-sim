using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Mode-2 style layout: left stick = throttle (vertical, holds position) +
// yaw (horizontal, recenters); right stick = pitch (vertical) + roll
// (horizontal), both recentering.
//
// Keyboard is wired in alongside touch purely for testing in the Editor:
// W/S hold the throttle up/down like the stick does, A/D yaw, arrow keys
// pitch/roll, Space toggles arm. Whichever stick is actively being
// dragged wins for that frame; keyboard only drives an axis the stick
// isn't currently touching.
public class MobileDroneInput : MonoBehaviour
{
    public DroneController drone;
    public Joystick throttleYawStick;
    public Joystick pitchRollStick;
    public Button armButton;
    public Text armButtonLabel;
    public Image armButtonImage;
    public Color disarmedColor = new Color(0.08f, 0.35f, 0.16f, 0.92f);
    public Color armedColor = new Color(0.55f, 0.08f, 0.08f, 0.92f);

    [Header("Keyboard testing (Editor/Desktop only)")]
    public bool enableKeyboard = true;
    public float keyboardThrottleSpeed = 0.7f;

    float throttleValue;

    void Awake()
    {
        if (armButton != null) armButton.onClick.AddListener(ToggleArm);
        UpdateArmLabel();
    }

    void Update()
    {
        if (drone == null) return;

        UpdateThrottle();
        UpdateYawPitchRoll();

        if (enableKeyboard && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            ToggleArm();
    }

    void UpdateThrottle()
    {
        if (throttleYawStick != null && throttleYawStick.IsBeingDragged)
        {
            throttleValue = Mathf.Clamp01((throttleYawStick.Value.y + 1f) * 0.5f);
        }
        else if (enableKeyboard && Keyboard.current != null)
        {
            Keyboard kb = Keyboard.current;
            if (kb.wKey.isPressed) throttleValue = Mathf.Clamp01(throttleValue + keyboardThrottleSpeed * Time.deltaTime);
            if (kb.sKey.isPressed) throttleValue = Mathf.Clamp01(throttleValue - keyboardThrottleSpeed * Time.deltaTime);
        }

        drone.throttle = throttleValue;
    }

    void UpdateYawPitchRoll()
    {
        float yaw = throttleYawStick != null ? throttleYawStick.Value.x : 0f;
        float pitch = pitchRollStick != null ? pitchRollStick.Value.y : 0f;
        float roll = pitchRollStick != null ? pitchRollStick.Value.x : 0f;

        if (enableKeyboard && Keyboard.current != null)
        {
            Keyboard kb = Keyboard.current;
            float kbYaw = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float kbPitch = (kb.upArrowKey.isPressed ? 1f : 0f) - (kb.downArrowKey.isPressed ? 1f : 0f);
            float kbRoll = (kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.leftArrowKey.isPressed ? 1f : 0f);

            if (kbYaw != 0f) yaw = kbYaw;
            if (kbPitch != 0f) pitch = kbPitch;
            if (kbRoll != 0f) roll = kbRoll;
        }

        drone.yaw = yaw;
        drone.pitch = pitch;
        drone.roll = roll;
    }

    void ToggleArm()
    {
        drone.ToggleArmed();
        UpdateArmLabel();
    }

    void UpdateArmLabel()
    {
        if (drone == null) return;
        if (armButtonLabel != null) armButtonLabel.text = drone.armed ? "DISARM" : "ARM";
        if (armButtonImage != null) armButtonImage.color = drone.armed ? armedColor : disarmedColor;
    }
}
