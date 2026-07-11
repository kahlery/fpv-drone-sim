using System;
using UnityEngine;

// Acro-style quadcopter flight model. Rotation is driven directly by the
// sticks (rate mode, no self-leveling) via MoveRotation, but translation
// is real physics: thrust is applied along the drone's own up axis, so
// tilting or flipping always redirects motion correctly - there's no
// separate "movement direction" that can fall out of sync with how the
// drone is actually oriented.
[RequireComponent(typeof(Rigidbody))]
public class DroneController : MonoBehaviour
{
    [Header("Input (written by MobileDroneInput)")]
    [Range(0f, 1f)] public float throttle;
    [Range(-1f, 1f)] public float yaw;
    [Range(-1f, 1f)] public float pitch;
    [Range(-1f, 1f)] public float roll;
    public bool armed;

    [Header("Flight tuning")]
    public float yawSpeed = 110f;
    // Acro-style: sticks set rotation speed, not a target angle, so there is
    // no self-leveling. Centering the stick holds whatever attitude the
    // drone is currently at.
    public float pitchRollRate = 220f;
    public float thrustForce = 24f; // Newtons at full throttle; ~0.5 throttle hovers at mass 1.2
    public float airDrag = 0.6f;
    public float disarmedSettleDrag = 1.5f;
    public float disarmedLevelSpeed = 4f;

    [Header("Ground sensing")]
    public LayerMask groundMask = ~0;
    public float groundSkin = 0.05f;

    [Header("Collision response")]
    // Rotation is fully scripted (see FixedUpdate), so it can't naturally
    // weathervane away from a wall the way a physically-torqued body
    // would - the collider just keeps getting driven into the surface
    // every frame the stick holds thrust toward it, and PhysX's overlap
    // recovery alone turns that into visible camera jiggle. This adds a
    // velocity-proportional brake while in contact (working with the
    // solver, not fighting it with a hard clamp) and caps how violently
    // PhysX is allowed to push the collider back out.
    public float contactDamping = 6f;
    public float maxDepenetrationVelocity = 3f;
    public float hardImpactSpeedThreshold = 4f;

    // Raised on a hard collision (impact speed above hardImpactSpeedThreshold),
    // with a 0-1 severity - used to drive momentary FX like an analog
    // signal glitch on hit.
    public event Action<float> HardImpact;

    public float Speed { get; private set; }
    public float AltitudeAGL { get; private set; }

    Rigidbody rb;
    Quaternion headingRotation;
    Quaternion tiltRotation = Quaternion.identity;
    bool touchingSomething;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.useGravity = false;
        rb.linearDamping = airDrag;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.maxDepenetrationVelocity = maxDepenetrationVelocity;
        headingRotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        UpdateAltitude();

        if (!armed)
        {
            SettleToGround(dt);
            return;
        }

        headingRotation *= Quaternion.Euler(0f, yaw * yawSpeed * dt, 0f);

        float pitchRate = pitch * pitchRollRate;
        float rollRate = -roll * pitchRollRate;
        tiltRotation *= Quaternion.Euler(pitchRate * dt, 0f, rollRate * dt);

        Quaternion orientation = headingRotation * tiltRotation;
        rb.MoveRotation(orientation);

        Vector3 thrust = orientation * Vector3.up * (throttle * thrustForce);
        Vector3 gravity = Physics.gravity * rb.mass;
        rb.AddForce(thrust + gravity, ForceMode.Force);

        if (touchingSomething)
            rb.AddForce(-rb.linearVelocity * contactDamping, ForceMode.Acceleration);

        // Resting on the ground is left entirely to the collider/physics
        // solver - a manual velocity clamp here would fight its contact
        // resolution every step and show up as jitter.
        Speed = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude;
    }

    void OnCollisionEnter(Collision collision)
    {
        touchingSomething = true;
        float impactSpeed = collision.relativeVelocity.magnitude;
        if (impactSpeed >= hardImpactSpeedThreshold)
            HardImpact?.Invoke(Mathf.Clamp01(impactSpeed / (hardImpactSpeedThreshold * 3f)));
    }

    void OnCollisionStay(Collision collision) => touchingSomething = true;
    void OnCollisionExit(Collision collision) => touchingSomething = false;

    void SettleToGround(float dt)
    {
        Vector3 v = rb.linearVelocity + Vector3.down * 9.81f * dt;
        v = Vector3.Lerp(v, Vector3.zero, dt * disarmedSettleDrag);
        if (AltitudeAGL <= groundSkin) v.y = Mathf.Max(v.y, 0f);
        rb.linearVelocity = v;
        Speed = rb.linearVelocity.magnitude;

        // motors off: tilt relaxes back to level, heading is kept
        tiltRotation = Quaternion.Slerp(tiltRotation, Quaternion.identity, disarmedLevelSpeed * dt);
        rb.MoveRotation(headingRotation * tiltRotation);
    }

    void UpdateAltitude()
    {
        if (Physics.Raycast(transform.position, Vector3.down, out RaycastHit hit, 500f, groundMask, QueryTriggerInteraction.Ignore))
            AltitudeAGL = hit.distance;
        else
            AltitudeAGL = transform.position.y;
    }

    public void ToggleArmed() => armed = !armed;
}
