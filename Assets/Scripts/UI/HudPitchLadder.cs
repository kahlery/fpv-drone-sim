using UnityEngine;

// Fighter-HUD-style pitch ladder: a handful of fixed rungs (0 = true
// horizon, plus climb/dive attitude references) that translate to
// reflect the current pitch and rotate together with roll - a simplified
// stand-in for the F-35 HUD's ladder (no dashed dive rungs).
//
// Each rung is attitude-referenced, not world-referenced: the rung
// labeled +10 is drawn centered exactly when the drone's pitch attitude
// is 10 degrees nose-up, matching how a real ladder works. DroneController
// reports pitch positive-nose-down, while rungs are labeled in the usual
// aviation convention (positive = climb), so the offset combines the two
// directly: (pitchNoseDown + rungAngle) * pixelsPerDegree.
public class HudPitchLadder : MonoBehaviour
{
    [System.Serializable]
    public struct Rung
    {
        public float angle;
        public RectTransform rect;
    }

    public DroneController drone;
    public RectTransform root;
    public Rung[] rungs;
    public float pixelsPerDegree = 3f;

    void Update()
    {
        if (drone == null || root == null) return;

        Vector3 euler = drone.transform.eulerAngles;
        float roll = euler.z > 180f ? euler.z - 360f : euler.z;
        float pitch = euler.x > 180f ? euler.x - 360f : euler.x;

        root.localRotation = Quaternion.Euler(0f, 0f, -roll);

        foreach (Rung rung in rungs)
        {
            if (rung.rect == null) continue;
            float offset = (pitch + rung.angle) * pixelsPerDegree;
            rung.rect.anchoredPosition = new Vector2(0f, offset);
        }
    }
}
