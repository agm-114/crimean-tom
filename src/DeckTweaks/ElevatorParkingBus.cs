using SeaPower;
using UnityEngine;

namespace DeckTweaks;

internal class ElevatorParkingBus(List<ParkingCenterline> guides, List<Vector3[]> transitions)
{
    internal static ElevatorParkingBus? Read(IniHandler ini, string section)
    {
        string[] keys = ini.readValue(section, "ElevatorParkingBus", "", performLogging: false).Split(',');
        if (keys.Length % 2 == 0 || keys[0].Trim().Length == 0) return null;
        List<ParkingCenterline> guides = [];
        List<Vector3[]> transitions = [];
        for (int i = 0; i < keys.Length; i++)
        {
            bool guide = i % 2 == 0;
            var points = ini.readValue(guide ? "ParkingCenterlineGuides" : "ParkingCenterlineTransitions",
                keys[i].Trim(), new List<Vector3>(), performLogging: false);
            if (points.Count != 2 && (guide || points.Count != 4)) return null;
            if (points.Any(p => !float.IsFinite(p.x) || !float.IsFinite(p.z))) return null;
            if (guide)
            {
                if (points[0].x == points[1].x && points[0].z == points[1].z) return null;
                guides.Add(new(points[0], points[1]));
            }
            else transitions.Add(points.ToArray());
        }
        return new(guides, transitions);
    }

    // Build from the lift every time so returning aircraft retrace the same joins.
    internal List<Vector3> Route(Vector3 lift, Vector3 stand, bool returning = false, bool tow = false, float rowOffset = 0)
    {
        lift.y = stand.y;
        int last = 0;
        for (int i = 1; i < guides.Count; i++)
            if ((guides[i].Project(stand)-stand).sqrMagnitude < (guides[last].Project(stand)-stand).sqrMagnitude) last = i;
        List<Vector3> path = [lift];
        for (int i = 0; i < last; i++)
        {
            var knots = transitions[i];
            var entry = knots[0];
            entry.y = stand.y;
            path.AddRange(guides[i].Route(path[^1], entry));
            foreach (var sample in SampleJoin(knots).Skip(1))
            {
                var p = sample;
                p.y = stand.y;
                path.Add(p);
            }
        }
        if (tow)
        {
            // Clear the elevator opening before moving along the row.
            var entry = guides[last].Project(path[^1]);
            var exit = guides[last].Project(stand);
            var offset = (stand - exit) * rowOffset;
            foreach (var knot in new[] { entry + offset, exit + offset, stand })
            {
                var p = new Vector3(knot.x, stand.y, knot.z);
                if ((p - path[^1]).sqrMagnitude > 1e-10f) path.Add(p);
            }
            path = RoundCorners(path);
        }
        else path.AddRange(guides[last].Route(path[^1], stand));
        if (returning) path.Reverse();
        path.RemoveAt(0);
        return path;
    }

    internal static IEnumerable<Vector3> SampleJoin(IReadOnlyList<Vector3> knots)
    {
        if (knots.Count != 4) return knots;
        return Enumerable.Range(0, 13).Select(i =>
        {
            float t = i / 12f, u = 1 - t;
            return u*u*u*knots[0] + 3*u*u*t*knots[1] + 3*u*t*t*knots[2] + t*t*t*knots[3];
        });
    }

    private static List<Vector3> RoundCorners(List<Vector3> path)
    {
        List<Vector3> rounded = [path[0]];
        for (int i = 1; i + 1 < path.Count; i++)
        {
            var corner = path[i];
            var incoming = path[i - 1] - corner;
            var outgoing = path[i + 1] - corner;
            float radius = Mathf.Min(incoming.magnitude, outgoing.magnitude) * 0.48f;
            var a = corner + incoming.normalized * radius;
            var b = corner + outgoing.normalized * radius;
            rounded.Add(a);
            for (int j = 1; j <= 8; j++)
            {
                float t = j / 8f;
                rounded.Add(Vector3.Lerp(Vector3.Lerp(a, corner, t), Vector3.Lerp(corner, b, t), t));
            }
        }
        if (path.Count > 1) rounded.Add(path[^1]);
        return rounded;
    }
}
