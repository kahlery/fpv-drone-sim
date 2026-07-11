using UnityEngine;

public class PropellerSpin : MonoBehaviour
{
    public DroneController drone;
    public float idleSpeed = 400f;
    public float maxSpeed = 2600f;
    public float direction = 1f;

    void Update()
    {
        if (drone == null) return;
        float rpm = drone.armed ? Mathf.Lerp(idleSpeed, maxSpeed, drone.throttle) : 0f;
        transform.Rotate(Vector3.up, direction * rpm * Time.deltaTime, Space.Self);
    }
}
