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
    internal List<Vector3> Route(Vector3 lift, Vector3 stand, bool returning = false)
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
            int steps = knots.Length == 4 ? 12 : 1;
            for (int j = 1; j <= steps; j++)
            {
                float t = (float)j/steps, u = 1-t;
                var p = knots.Length == 4 ? u*u*u*knots[0]+3*u*u*t*knots[1]+3*u*t*t*knots[2]+t*t*t*knots[3] : knots[1];
                p.y = stand.y;
                path.Add(p);
            }
        }
        path.AddRange(guides[last].Route(path[^1], stand));
        if (returning) path.Reverse();
        path.RemoveAt(0);
        return path;
    }
}
