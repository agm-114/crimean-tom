using UnityEngine;

namespace UnrepRigging;

internal readonly struct ReleasePose(Vector3 origin, Quaternion initialRotation, Fitting supplier)
{
    private readonly Vector3 anchor = supplier.Position;
    private readonly Quaternion rotation = supplier.Ship.transform.rotation * Quaternion.Inverse(initialRotation);

    internal Vector3 FollowSupplier(Vector3 point) => anchor + rotation * (point - origin);
}
