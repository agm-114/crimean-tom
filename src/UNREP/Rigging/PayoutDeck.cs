using UnityEngine;

namespace UnrepRigging;

// Measure the hull once at the station. The clearance follows the ship as it rolls.
internal class PayoutDeck
{
    private readonly Transform ship;
    private readonly float side, height, edge;
    private readonly Fitting fitting;
    private Vector3 origin, up, outward, fittingPosition;
    private static readonly float StationRadius = SeaPower.Utils.heightInMeterToUnity(6);
    private const float Slope = 4;

    internal PayoutDeck(Fitting hook, Fitting[] lead, Vector3 other, float fallbackDrop, float radius)
    {
        ship = hook.Ship.transform;
        fitting = hook;
        side = Vector3.Dot(other - hook.Position, ship.right) < 0 ? -1 : 1;
        Refresh();
        float unit = SeaPower.Utils.heightInMeterToUnity(1);
        Vector3 Local(Vector3 p) => Quaternion.Inverse(ship.rotation) * (p - origin);
        var guide = Local(hook.Position);
        var deck = lead.Length > 0 ? Local(lead[0].Position) : guide - Vector3.up * fallbackDrop;
        var section = new List<Vector2>();
        foreach (var filter in HullEdge.SurfaceMeshes(hook.Ship))
        {
            var mesh = filter.sharedMesh;
            var matrix = Matrix4x4.TRS(origin, ship.rotation, Vector3.one).inverse * filter.transform.localToWorldMatrix;
            var vertices = mesh.vertices.Select(matrix.MultiplyPoint3x4).ToArray();
            var indices = mesh.triangles;
            for (int i = 0; i + 2 < indices.Length; i += 3)
                for (int j = 0; j < 3; j++)
                {
                    var a = vertices[indices[i + j]];
                    var b = vertices[indices[i + (j + 1) % 3]];
                    if ((a.z > guide.z) == (b.z > guide.z)) continue;
                    var p = Vector3.Lerp(a, b, (guide.z - a.z) / (b.z - a.z));
                    if (p.y <= guide.y && side * p.x > 0) section.Add(new(side * p.x, p.y));
                }
        }
        float rim = section.Count > 0 ? section.Max(p => p.x) : hook.Ship.Compartments.getBounds().extents.x;
        float lip = deck.y;
        foreach (var p in section)
            if (p.x >= rim - 2 * unit) lip = Mathf.Max(lip, p.y);
        edge = Mathf.Max(rim, side * deck.x) + radius + .05f * unit;
        height = lip + radius + .05f * unit;
    }

    internal void Refresh()
    {
        origin = ship.position;
        up = ship.up;
        outward = side * ship.right;
        fittingPosition = fitting.Position;
    }

    internal bool AboveStationRail(Vector3 point)
    {
        var offset = point - fittingPosition;
        var horizontal = offset - up * Vector3.Dot(offset, up);
        return horizontal.sqrMagnitude < StationRadius * StationRadius && Vector3.Dot(point - origin, up) > height;
    }

    // A trolley below a raised receiving rail stops outside it. The free end reaches the deck fitting.
    internal float TravelFraction(Vector3 from, Vector3 to, float hookDrop)
    {
        float belowRail = height - Vector3.Dot(to - origin - Vector3.up * hookDrop, up);
        if (belowRail <= 0) return 1;
        float stop = edge + belowRail / Slope;
        float fromX = Vector3.Dot(from - origin, outward), toX = Vector3.Dot(to - origin, outward);
        return fromX > stop && toX < stop ? (fromX - stop) / (fromX - toX) : 1;
    }

    internal float LiftToClear(Vector3 p)
    {
        var offset = p - origin;
        float flat = Vector3.Dot(offset, up) - height;
        float slope = flat + Slope * (Vector3.Dot(offset, outward) - edge);
        if (flat >= 0 || slope >= 0) return 0;
        return Mathf.Min(-flat / Mathf.Max(.01f, up.y), -slope / Mathf.Max(.01f, up.y + Slope * outward.y));
    }
}
