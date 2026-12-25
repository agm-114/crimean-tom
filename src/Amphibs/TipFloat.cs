using SeaPower;
using UnityEngine;

namespace Amphibs;

// Local contact point is the bottom of the float, not its centre of mass.
internal sealed class TipFloat
{
    internal readonly Vector3 Offset;
    internal readonly float Length, Immersion, Buoyancy;
    internal readonly WaterContactSettings Effects;

    internal TipFloat(Vector3 metres, float defaultLength, SeaplaneSection section, Vector3 mirrorNormal = default)
    {
        if (mirrorNormal != Vector3.zero) metres = Vector3.Reflect(metres, mirrorNormal);
        Offset = metres * Utils.heightInMeterToUnity(1);
        float length = section.Number("LengthMeters", defaultLength, 0.5f, 50);
        Length = Utils.heightInMeterToUnity(length);
        Immersion = Utils.heightInMeterToUnity(section.Number("FullImmersionMeters", 0.1f, 0.01f, 5));
        Buoyancy = section.Number("Buoyancy", 0.7f, 0, 5);
        Effects = new(section, WakeSource.Float, length, mirrorNormal);
    }

    internal void Support(Vector3 position, Quaternion rotation, ref float lift, ref float pitch, ref float roll)
    {
        var point = position + rotation * Offset;
        float depth = Mathf.Max(0, AmphibiousFlotation.WaterHeight(point) - point.y);
        if (depth == 0 || Buoyancy == 0) return;
        // Project upward support onto the two lever arms. A centre float only adds lift.
        float radius = Mathf.Max(Length * 0.5f, Mathf.Sqrt(Offset.x * Offset.x + Offset.z * Offset.z));
        float angle = Mathf.Atan2(depth, radius) * Mathf.Rad2Deg * Buoyancy * 0.7f;
        roll += angle * Offset.x / radius;
        pitch -= angle * Offset.z / radius;
        // Split support between heave and rotation. Do not multiply lift by the number of samples.
        float leverage = (Offset.x * Offset.x + Offset.z * Offset.z) / (radius * radius);
        lift = Mathf.Max(lift, depth * Buoyancy * (1 - 0.7f * leverage));
    }
}
