using UnityEngine;

namespace UnrepRigging;

// One damped pendulum per bay. Swing the catenary about the line through its two hooks.
internal struct LoopSwing
{
    private Vector3 pivot, velocity;
    private float angle, angularSpeed;
    private bool initialized, hasVelocity;

    internal void Apply(Vector3[] curve, float dt, float unitsPerMetre, Vector3 wind, float dragPerMetre)
    {
        var centre = (curve[0] + curve[^1]) * 0.5f;
        var travel = (centre - pivot) / unitsPerMetre;
        pivot = centre;
        if (!initialized || dt < 0 || dt > 1 || travel.magnitude > 1 + 40 * dt)
        {
            initialized = true;
            hasVelocity = false;
            angle = angularSpeed = 0;
            return;
        }

        var axis = (curve[^1] - curve[0]).normalized;
        var tangent = Vector3.Cross(axis, Vector3.down);
        float gravity = 9.81f * tangent.magnitude;
        var side = tangent.normalized;
        // Perpendicular distance from the chord to the middle of the hanging span.
        float radius = Vector3.Cross(curve[curve.Length / 2] - centre, axis).magnitude / unitsPerMetre;
        if (radius < 0.02f || gravity < 0.01f)
        {
            angle = angularSpeed = 0;
            hasVelocity = false;
            return;
        }
        if (dt > 0)
        {
            var observed = travel / dt;
            if (!hasVelocity) velocity = observed;
            hasVelocity = true;
            var filtered = Vector3.Lerp(velocity, observed, 1 - Mathf.Exp(-dt / 0.2f));
            float acceleration = Vector3.Dot(filtered - velocity, side) / dt;
            velocity = filtered;
            // Only cross-flow in the swing direction can turn the loop about its hooks.
            float crossFlow = Vector3.Dot(wind - velocity, side) - angularSpeed * radius;
            float drag = dragPerMetre * Mathf.Abs(crossFlow) * crossFlow;
            float drive = Mathf.Clamp(drag - acceleration, -gravity, gravity);
            float damping = 0.8f * Mathf.Sqrt(gravity / radius);
            int steps = Mathf.CeilToInt(dt * 120);
            float step = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                angularSpeed += ((drive * Mathf.Cos(angle) - gravity * Mathf.Sin(angle)) / radius
                    - damping * angularSpeed) * step;
                angle += angularSpeed * step;
            }
        }

        var rotation = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis);
        for (int i = 1; i < curve.Length - 1; i++)
            curve[i] = centre + rotation * (curve[i] - centre);
    }
}
