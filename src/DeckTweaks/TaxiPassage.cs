using SeaPower;
using UnityEngine;
using HarmonyLib;

namespace DeckTweaks;

internal partial class DeckClearance
{
    private readonly Dictionary<Taxi, Passage> passages = [];
    private readonly Dictionary<Taxi, double> retryAt = [];
    private string? obstruction;
    private bool blockedByEdge;
    private static readonly System.Reflection.FieldInfo backTaxi =
        AccessTools.Field(typeof(Taxi).Assembly.GetType("SeaPower.GroundTaxiPhysics"), "backTaxi");
    internal static bool Reversing(Taxi taxi) => taxi._motionController != null && backTaxi.DeclaringType.IsInstanceOfType(taxi._motionController)
        ? (bool)backTaxi.GetValue(taxi._motionController) : taxi._isBackwards;
    private readonly List<(Edge Edge, float DeckY, float TopY)> obstacles = ReadObstacles(carrier);

    private readonly struct SweepBox(Vector3 position, float heading, Vector4 sides, int remaining)
    {
        internal readonly Vector3 Position = position;
        internal readonly float Heading = heading;
        internal readonly Vector4 Sides = sides;
        internal readonly int Remaining = remaining;
        internal Rectangle Bounds => new(Position, Heading, Sides);
    }

    private class Passage(List<SweepBox> boxes, List<Vector3> waypoints)
    {
        private int first;
        internal bool Matches(List<Vector3> remaining)
        {
            int index = waypoints.Count - remaining.Count;
            return index >= 0 && remaining.Count > 0 && waypoints[index] == remaining[0] && waypoints[^1] == remaining[^1];
        }

        internal void Advance(int remaining)
        {
            while (first < boxes.Count && boxes[first].Remaining > remaining) first++;
        }

        internal bool Overlaps(float y, Rectangle bounds)
        {
            for (int i = first; i < boxes.Count; i++)
                if (Mathf.Abs(boxes[i].Position.y - y) < 0.05f && boxes[i].Bounds.Overlaps(bounds)) return true;
            return false;
        }
    }

    private static List<(Edge, float, float)> ReadObstacles(IniHandler ini)
    {
        List<(Edge, float, float)> result = [];
        int zones = ini.readValue("FlightDeck", DeckZoneIni.COUNT_KEY, 0, performLogging: false);
        for (int z = 1; z <= zones; z++)
        {
            string section = $"DeckZone{z}";
            int count = ini.readValue(section, "NumberOfPoints", 0, performLogging: false);
            for (int i = 1; i <= count; i++)
            {
                float height = ini.readValue(section, $"Edge{i}Height", 0f, performLogging: false);
                float buffer = ini.readValue(section, $"Edge{i}Buffer", 0f, performLogging: false);
                if (height <= 0 && buffer <= 0) continue;
                var a = ini.readValue(section, $"Point{i}", Vector3.positiveInfinity);
                var b = ini.readValue(section, $"Point{i % count + 1}", Vector3.positiveInfinity);
                if (float.IsFinite(a.sqrMagnitude) && float.IsFinite(b.sqrMagnitude))
                    result.Add((new Edge(a, b, Mathf.Max(0, buffer) / MetersPerUnit), Mathf.Min(a.y, b.y),
                        Mathf.Max(a.y, b.y) + Mathf.Max(0, height) / MetersPerUnit));
            }
        }
        return result;
    }

    internal static float TowYaw(Vector3 delta, float parked)
    {
        var local = Quaternion.Euler(0, -parked, 0) * delta;
        return Mathf.Abs(local.x) <= Mathf.Abs(local.z) ? parked : Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
    }

    // Cover each straight leg and the rotation into it. Angular padding covers the gaps between samples.
    private static IEnumerable<SweepBox> Sweep(Vector3 start, float yaw, IReadOnlyList<Vector3> points, Vector4 sides,
        IReadOnlyList<bool>? reverse, bool backwards = false, float? finalHeading = null, float? towHeading = null, IReadOnlyList<float>? towLegs = null, bool sampleLegs = false)
    {
        float radius = new Vector2(Mathf.Max(sides.x, sides.y), Mathf.Max(sides.z, sides.w)).magnitude;
        for (int i = 0; i <= points.Count; i++)
        {
            bool final = i == points.Count;
            var end = final ? start : points[i];
            var delta = end - start;
            float length = new Vector2(delta.x, delta.z).magnitude;
            bool back = !final && (reverse == null ? backwards : reverse[reverse.Count - points.Count + i]);
            float next = length > 0.0001f ? Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg + (back ? 180 : 0) : final && finalHeading.HasValue ? finalHeading.Value : yaw;
            if (towHeading is float parked) next = final ? parked : towLegs == null ? TowYaw(delta, parked) : towLegs[towLegs.Count - points.Count + i];
            float turn = Mathf.DeltaAngle(yaw, next);
            int steps = Mathf.CeilToInt(Mathf.Abs(turn) / 12);
            if (towLegs != null && length > 0)
            {
                int samples = Mathf.Max(1, Mathf.Max(steps, Mathf.CeilToInt(length * MetersPerUnit / 2)));
                float margin = (length + radius * Mathf.Abs(turn) * Mathf.Deg2Rad) / (2 * samples);
                for (int j = 0; j < samples; j++)
                {
                    float t = (j + .5f) / samples;
                    yield return new(Vector3.Lerp(start, end, t), Mathf.LerpAngle(yaw, next, t), sides + Vector4.one * margin, points.Count - i);
                }
                (start, yaw) = (end, next);
                continue;
            }
            for (int j = 0; j < steps; j++)
            {
                float angle = yaw + turn * (j + 0.5f) / steps;
                float margin = radius * Mathf.Abs(turn) * Mathf.Deg2Rad / (2 * steps);
                yield return new(start, angle, sides + Vector4.one * margin, Math.Max(1, points.Count - i));
            }
            if ((towHeading.HasValue || sampleLegs) && length > 0)
            {
                var local = Quaternion.Euler(0, -next, 0) * delta;
                int stepsAcross = Mathf.Max(1, Mathf.CeilToInt(length * MetersPerUnit));
                var padding = new Vector4(Mathf.Abs(local.z), Mathf.Abs(local.z), Mathf.Abs(local.x), Mathf.Abs(local.x)) / (2 * stepsAcross);
                for (int k = 0; k < stepsAcross; k++)
                    yield return new(Vector3.Lerp(start, end, (k + 0.5f) / stepsAcross), next, sides + padding, points.Count - i);
                (start, yaw) = (end, next);
                continue;
            }
            var swept = sides;
            swept.x += length / 2;
            swept.y += length / 2;
            yield return new((start + end) / 2, next, swept, Math.Max(1, points.Count - i));
            (start, yaw) = (end, next);
        }
    }

    private bool PassageClear(FlightDeck deck, ObjectBase aircraft, IEnumerable<SweepBox> boxes)
    {
        blockedByEdge = false;
        foreach (var box in boxes)
        {
            foreach (var edge in obstacles)
            {
                if (box.Position.y < edge.DeckY - 0.03f || box.Position.y > edge.TopY + 0.03f ||
                    !edge.Edge.Blocks(box.Position, box.Heading, box.Sides)) continue;
                if (aircraft is Helicopter && edge.TopY > edge.DeckY)
                {
                    var cache = edgeProfiles.GetOrCreateValue(aircraft);
                    float ceiling = edge.TopY - edge.DeckY;
                    if (!cache.TryGetValue(ceiling, out var low)) cache[ceiling] = low = Measure(aircraft, false, ceiling);
                    var full = profiles.GetValue(aircraft, Measure);
                    var extra = box.Sides - full.Sides;
                    float margin = Mathf.Max(Mathf.Max(extra.x, extra.y), Mathf.Max(extra.z, extra.w));
                    if (low.Valid && !edge.Edge.Blocks(box.Position, box.Heading, extra + low.Sides) &&
                        (low.RotorRadius <= 0 || !edge.Edge.BlocksDisc(box.Position, low.RotorRadius + margin))) continue;
                }
                blockedByEdge = true;
                obstruction = "deck edge at " + box.Position.ToString("F3");
                return false;
            }
            if (BlockedByTraffic(deck, aircraft, box.Position.y, box.Bounds)) return false;
        }
        return true;
    }

    internal static bool Moving(FlightDeck deck, Taxi taxi) => !decks.TryGetValue(deck, out var rules) ||
        !rules.CheckTraffic || rules.passages.ContainsKey(taxi);

    internal static bool CanTow(FlightDeck deck, Taxi taxi) =>
        decks.TryGetValue(deck, out var rules) && (!rules.CheckTraffic || rules.TryReservePassage(deck, taxi));

    internal static bool Driveable(Taxi taxi, IReadOnlyList<Vector3> points)
    {
        var deck = taxi._flightDeckTask._flightDeck;
        var obj = taxi._airVehicle;
        var pivot = deck._baseObject.transform.InverseTransformPoint(obj.transform.TransformPoint(obj._obp._onGroundPivot));
        if (!decks.TryGetValue(deck, out var rules)) return true;
        var profile = rules.profiles.GetValue(obj, rules.Measure);
        return !profile.Valid || rules.PassageClear(deck, obj, Sweep(pivot, Heading(deck, obj), points,
            AtGroundPivot(obj, profile.Sides), null, backwards: Reversing(taxi), sampleLegs: obj is Helicopter));
    }

    internal static void ClearPassage(FlightDeck deck, Taxi taxi)
    {
        if (decks.TryGetValue(deck, out var rules)) rules.passages.Remove(taxi);
    }

    private static Vector4 AtGroundPivot(ObjectBase aircraft, Vector4 sides)
    {
        var pivot = aircraft._obp._onGroundPivot;
        return sides + new Vector4(-pivot.z, pivot.z, pivot.x, -pivot.x);
    }

    private bool TryReservePassage(FlightDeck deck, Taxi taxi)
    {
        var route = taxi._waypoints;
        if (route.Count == 0)
        {
            passages.Remove(taxi);
            return true;
        }
        if (passages.TryGetValue(taxi, out var passage) && passage.Matches(route))
        {
            passage.Advance(route.Count);
            return true;
        }
        passages.Remove(taxi);
        if (retryAt.TryGetValue(taxi, out double retry) && GameTime.simulationTime < retry) return false;
        var aircraft = taxi._airVehicle;
        var profile = profiles.GetValue(aircraft, Measure);
        if (!profile.Valid) return true;
        float yaw = Heading(deck, aircraft);
        var pivot = aircraft._obp._onGroundPivot;
        var start = deck._baseObject.transform.InverseTransformPoint(aircraft.transform.TransformPoint(pivot));
        var sides = AtGroundPivot(aircraft, profile.Sides);
        float? heading = taxi is TaxiToLaunchPoint ? taxi._flightDeckTask._launchPoint?._rotation :
            RecoveryParking.Stands(deck).FirstOrDefault(s => s.Owner == aircraft && (s.TaxiTarget - route[^1]).sqrMagnitude < 0.0001f)?.ParkingHeading;
        var boxes = Sweep(start, yaw, route, sides, LaunchStaging.RouteGear(taxi),
            Reversing(taxi), heading, LaunchStaging.TowHeading(taxi), LaunchStaging.TowLegs(taxi), aircraft is Helicopter).ToList();
        if (!PassageClear(deck, aircraft, boxes) && !TryRecoveryLane())
        {
            retryAt[taxi] = GameTime.simulationTime + 0.5;
            return false;
        }
        retryAt.Remove(taxi);
        passages[taxi] = new(boxes, [.. route]);
        Debug.Log($"[Deck Tweaks] {aircraft.name} reserved {route.Count} taxi waypoints ({taxi.GetType().Name}).");
        return true;

        bool TryRecoveryLane()
        {
            if (taxi is not ClearRunway recovery || RecoveryParking.OnParkingDetour(recovery) ||
                !blockedByEdge) return false;
            var point = taxi._flightDeckTask._recoveryPoint;
            var line = RecoveryParking.Stands(deck).FirstOrDefault(s => s.Lift == taxi._flightDeckTask._elevator && s.Centerline != null)?.Centerline;
            if (line == null || (point._position - start).sqrMagnitude > .01f) return false;
            foreach (float bend in new[] { .18f, .1f, .05f })
            {
                var alternative = line.Route(start, route[^1], bend);
                if (alternative.Count == 0) continue;
                var sweep = Sweep(start, yaw, alternative, sides, null, backwards: Reversing(taxi), sampleLegs: aircraft is Helicopter).ToList();
                if (!PassageClear(deck, aircraft, sweep)) continue;
                boxes = sweep;
                route.Clear();
                route.AddRange(alternative);
                taxi._motionController.CommandPosition = route[0];
                return true;
            }
            return false;
        }
    }
}
