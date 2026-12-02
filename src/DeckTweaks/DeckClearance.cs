using System.Globalization;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace DeckTweaks;

[HarmonyPatch]
internal partial class DeckClearance(IniHandler carrier, bool checkTraffic)
{
    internal const float MetersPerUnit = 67.200066f;
    private static readonly ConditionalWeakTable<FlightDeck, DeckClearance> decks = new();
    private readonly ConditionalWeakTable<ObjectBase, Envelope> profiles = new();
    private readonly ConditionalWeakTable<ObjectBase, Envelope> parkingProfiles = new();
    private readonly ConditionalWeakTable<ObjectBase, Dictionary<float, Envelope>> edgeProfiles = new();
    private readonly Dictionary<TaxiPoint, Taxi> claims = [];
    private readonly Dictionary<Taxi, float> stopped = [];
    private ObjectBase? vacating;
    internal static string? Blocker(FlightDeck deck) => decks.TryGetValue(deck, out var rules) ? rules.obstruction : null;
    internal static bool AfterVacating(FlightDeck deck, ObjectBase occupant, Func<bool> check)
    {
        if (!decks.TryGetValue(deck, out var rules)) return false;
        var previous = rules.vacating;
        rules.vacating = occupant;
        try { return check(); }
        finally { rules.vacating = previous; }
    }
    private bool CheckTraffic { get; } = checkTraffic;

    [HarmonyPostfix, HarmonyPatch(typeof(FlightDeck), nameof(FlightDeck.LoadFromInI))]
    private static void Configure(FlightDeck __instance, IniHandler ini)
    {
        decks.Remove(__instance);
        if (__instance._baseObject is not Vessel) return;
        var traffic = ini.readValue("FlightDeck", "DeckTweaksClearance", false, performLogging: false);
        if (traffic || ini.readValue("FlightDeck", "DeckTweaksRecoveryParking", false, performLogging: false))
            decks.Add(__instance, new DeckClearance(ini, traffic));
    }

    private static Vector4? Read(IniHandler? ini, string section, string key, bool uniform = false)
    {
        var text = ini?.readValue(section, key, "", performLogging: false);
        if (string.IsNullOrWhiteSpace(text)) return null;
        var fields = text!.Split(',');
        if (fields.Length != 4 && !(uniform && fields.Length == 1)) return null;
        var result = Vector4.zero;
        for (var i = 0; i < fields.Length; i++)
        {
            if (!float.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ||
                float.IsNaN(n) || float.IsInfinity(n) || n < 0) return null;
            result[i] = n;
        }
        return fields.Length == 1 ? Vector4.one * result.x : result;
    }

    private class Envelope(Vector4 sides)
    {
        public Vector4 Sides { get; } = sides;
        public float RotorRadius { get; set; }
        public bool Valid => Sides.x + Sides.y > 0 && Sides.z + Sides.w > 0;
    }

    private Envelope Measure(ObjectBase aircraft) => Measure(aircraft, false);
    private Envelope ParkingProfile(ObjectBase aircraft) => parkingProfiles.GetValue(aircraft, a => Measure(a, true));
    private static bool RotorPart(string? name) => name != null &&
        (name.IndexOf("rotor", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("blade", StringComparison.OrdinalIgnoreCase) >= 0);

    internal static bool FoldsRotors(ObjectBase aircraft) => aircraft is Helicopter &&
        aircraft._obp._codeAnimations.TryGetValue("Wings_Fold", out var fold) &&
        fold._sequences.Any(s => RotorPart(s._sequenceName) || RotorPart(s._animObject?.name));

    private static bool RotorsStowed(FlightDeck deck, ObjectBase aircraft) =>
        RecoveryParking.IsParked(deck, aircraft) && LaunchStaging.FoldCompleted(aircraft);

    internal static Vector4 ParkingSize(FlightDeck deck, ObjectBase aircraft) => decks.TryGetValue(deck, out var rules)
        ? rules.ParkingProfile(aircraft).Sides : Vector4.zero;

    internal static Vector4 DisplaySize(FlightDeck deck, ObjectBase aircraft) => decks.TryGetValue(deck, out var rules)
        ? (RotorsStowed(deck, aircraft) ? rules.ParkingProfile(aircraft) : rules.profiles.GetValue(aircraft, rules.Measure)).Sides
        : Vector4.zero;

    internal static bool ExitClear(LaunchTask task, StandExit path, LaunchPoint target)
    {
        var aircraft = task.Vehicle;
        var deck = task._flightDeck;
        var pivot = deck._baseObject.transform.InverseTransformPoint(aircraft.transform.TransformPoint(aircraft._obp._onGroundPivot));
        return RouteClear(deck, aircraft, pivot, Heading(deck, aircraft), path.Points, path.Reverse,
            finalHeading: target._rotation, groundPivot: true);
    }

    internal static bool RouteClear(FlightDeck deck, ObjectBase aircraft, Vector3 start, float yaw,
        IReadOnlyList<Vector3> points, IReadOnlyList<bool>? reverse = null, float? towHeading = null, float? finalHeading = null, IReadOnlyList<float>? towLegs = null, bool groundPivot = false, bool backwards = false)
    {
        if (!decks.TryGetValue(deck, out var rules)) return false;
        var profile = rules.profiles.GetValue(aircraft, rules.Measure);
        if (!profile.Valid) return true;
        var sides = groundPivot ? AtGroundPivot(aircraft, profile.Sides) : profile.Sides;
        return rules.PassageClear(deck, aircraft, Sweep(start, yaw, points, sides, reverse, backwards: backwards, finalHeading: finalHeading, towHeading: towHeading, towLegs: towLegs, sampleLegs: aircraft is Helicopter));
    }

    private Envelope Measure(ObjectBase aircraft, bool parking, float ceiling = float.PositiveInfinity)
    {
        var obp = aircraft._obp;
        var ini = Utils.openIniFile("/" + obp._objectIniFolder, "/" + obp._objectIniName + ".ini", logErrors: false);
        var model = "DeckClearance." + obp._objectIniName;
        bool folded = parking && FoldsRotors(aircraft);
        var sides = Read(carrier, model, "Footprint") ?? Read(ini, "DeckClearance", "Footprint");
        var source = "INI";
        float rotorRadius = 0;
        if (sides == null)
        {
            var bounds = new Bounds();
            var hasBounds = false;
            foreach (var group in new[] { obp._meshCollidersParent, obp._systemCollidersParent })
            {
                if (group == null) continue;
                foreach (var collider in group.GetComponentsInChildren<Collider>(true))
                {
                    string part = collider.name + " " + (collider as MeshCollider)?.sharedMesh?.name;
                    if ((folded || !float.IsInfinity(ceiling) && part.IndexOf("tail", StringComparison.OrdinalIgnoreCase) < 0) && RotorPart(part)) continue;
                    Bounds local;
                    switch (collider)
                    {
                        case MeshCollider mesh when mesh.sharedMesh != null: local = mesh.sharedMesh.bounds; break;
                        case BoxCollider box: local = new Bounds(box.center, box.size); break;
                        case SphereCollider sphere: local = new Bounds(sphere.center, Vector3.one * (2 * sphere.radius)); break;
                        case CapsuleCollider capsule:
                            var extent = Vector3.one * (2 * capsule.radius);
                            extent[capsule.direction] = Mathf.Max(capsule.height, extent[capsule.direction]);
                            local = new Bounds(capsule.center, extent);
                            break;
                        default: continue;
                    }
                    var transform = aircraft.transform.worldToLocalMatrix * collider.transform.localToWorldMatrix;
                    var colliderBounds = new Bounds();
                    for (var i = 0; i < 8; i++)
                    {
                        var corner = transform.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? local.min.x : local.max.x,
                            (i & 2) == 0 ? local.min.y : local.max.y, (i & 4) == 0 ? local.min.z : local.max.z));
                        if (i == 0) colliderBounds = new Bounds(corner, Vector3.zero);
                        else colliderBounds.Encapsulate(corner);
                    }
                    if (colliderBounds.min.y - obp._onGroundPivot.y > ceiling) continue;
                    if (hasBounds) bounds.Encapsulate(colliderBounds);
                    else { bounds = colliderBounds; hasBounds = true; }
                }
            }
            var measured = new Vector4(bounds.max.z, -bounds.min.z, -bounds.min.x, bounds.max.x) * MetersPerUnit;
            var radius = aircraft is Helicopter ? ini?.readValue("HelicopterLoading", "RotorRadius", 0f, performLogging: false) ?? 0f : 0f;
            if (measured.x + measured.y > 0 && measured.z + measured.w > 0)
            {
                sides = measured;
                source = "colliders";
            }
            else
            {
                sides = Read(carrier, model, "FallbackFootprint") ?? Read(carrier, "DeckClearance", "FallbackFootprint");
                source = "fallback";
            }
            if (!folded && radius > 0 && !float.IsInfinity(radius) && (float.IsInfinity(ceiling) || RotorBelow(aircraft, ini!, ceiling)))
            {
                if (float.IsInfinity(ceiling)) sides = Vector4.Max(sides ?? Vector4.zero, Vector4.one * radius);
                rotorRadius = radius;
                source += " + rotor";
            }
        }
        var buffer = Read(carrier, model, "Buffer", true) ?? Read(carrier, "DeckClearance", "Buffer", true) ?? Vector4.zero;
        Debug.Log($"[Deck Tweaks] {obp._objectIniName} deck clearance ({source}): {sides} m, buffer {buffer} m.");
        var footprint = sides.GetValueOrDefault();
        return new Envelope(footprint.x + footprint.y > 0 && footprint.z + footprint.w > 0
            ? (footprint + buffer) / MetersPerUnit : Vector4.zero)
            { RotorRadius = rotorRadius <= 0 ? 0 : (rotorRadius + Mathf.Max(Mathf.Max(buffer.x, buffer.y), Mathf.Max(buffer.z, buffer.w))) / MetersPerUnit };
    }

    private static bool RotorBelow(ObjectBase aircraft, IniHandler ini, float height)
    {
        var rotors = ini.Data.FirstOrDefault(s => s.Value.ContainsKey("NumberOfRotors")).Key;
        if (rotors == null) return true;
        var parts = aircraft.GetComponentsInChildren<Transform>(true);
        bool measured = false;
        for (int i = 1; i <= ini.readValue(rotors, "NumberOfRotors", 0); i++)
        {
            if (ini.readValue(rotors, $"Rotor{i}_Type", "Main").Equals("Tail", StringComparison.OrdinalIgnoreCase)) continue;
            var name = ini.readValue(rotors, $"Rotor{i}_Model", "");
            var hub = parts.FirstOrDefault(p => p.name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (hub == null || aircraft.transform.InverseTransformPoint(hub.position).y - aircraft._obp._onGroundPivot.y <= height) return true;
            measured = true;
        }
        return !measured;
    }

    private readonly struct Rectangle(Vector3 position, float yaw, Vector4 sides)
    {
        private readonly Vector2 forward = new(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
        private Vector2 Right => new(forward.y, -forward.x);
        private Vector2 Center => new Vector2(position.x, position.z) + forward * ((sides.x - sides.y) / 2) + Right * ((sides.w - sides.z) / 2);
        private float Radius(Vector2 axis) => (Mathf.Abs(Vector2.Dot(axis, forward)) * (sides.x + sides.y) +
            Mathf.Abs(Vector2.Dot(axis, Right)) * (sides.z + sides.w)) / 2;
        private bool Separated(Rectangle other, Vector2 axis) => Mathf.Abs(Vector2.Dot(other.Center - Center, axis)) >= Radius(axis) + other.Radius(axis);
        public bool Overlaps(Rectangle other) => !Separated(other, forward) && !Separated(other, Right) &&
            !Separated(other, other.forward) && !Separated(other, other.Right);
    }

    private static float Heading(FlightDeck deck, ObjectBase obj) =>
        (Quaternion.Inverse(deck._baseObject.transform.rotation) * obj.transform.rotation).eulerAngles.y;

    private bool Blocked(FlightDeck deck, ObjectBase aircraft, Vector3 target, float heading, bool parking = false)
    {
        var profile = parking ? ParkingProfile(aircraft) : profiles.GetValue(aircraft, Measure);
        return profile.Valid && BlockedByTraffic(deck, aircraft, target.y, new Rectangle(target, heading, profile.Sides));
    }

    private bool BlockedByTraffic(FlightDeck deck, ObjectBase aircraft, float height, Rectangle rect)
    {
        bool Hit(ObjectBase other, Vector3 position, float angle)
        {
            if (other == null || other == aircraft || other == vacating || other.IsDestroyed) return false;
            var size = RotorsStowed(deck, other) ? ParkingProfile(other) : profiles.GetValue(other, Measure);
            if (!size.Valid || !rect.Overlaps(new Rectangle(position, angle, size.Sides))) return false;
            obstruction = other.name;
            return true;
        }
        foreach (var pair in passages)
            if (pair.Key._airVehicle != null && !pair.Key._airVehicle.IsDestroyed && pair.Key._airVehicle != aircraft && pair.Key._airVehicle != vacating &&
                pair.Key._flightDeckTask._stateMachine.CurrentState == pair.Key && pair.Value.Overlaps(height, rect))
            { obstruction = pair.Key._airVehicle.name + " taxi route"; return true; }
        var ship = deck._baseObject.transform;
        foreach (var point in deck._recoveryPoints)
            foreach (var other in point._incomingObjects)
                if (other != null && !other.transform.IsChildOf(ship) && Hit(other, point._position, point._rotation)) return true;
        foreach (var pair in claims)
            if (Targets(pair.Value, pair.Key) && Hit(pair.Value._airVehicle, pair.Key._position, Heading(deck, pair.Value._airVehicle))) return true;
        foreach (var task in deck.FlightDeckTasks)
        {
            var other = task.Vehicle;
            if (other == null || other == aircraft || !other.transform.IsChildOf(ship)) continue;
            var pos = ship.InverseTransformPoint(other.transform.position);
            if (Mathf.Abs(pos.y + other._obp._onGroundPivot.y - height) < 0.05f && Hit(other, pos, Heading(deck, other))) return true;
        }
        return false;
    }

    internal readonly struct Edge(Vector3 start, Vector3 end, float buffer)
    {
        public float Buffer => buffer;
        public bool BlocksDisc(Vector3 center, float radius)
        {
            var p = new Vector2(center.x - start.x, center.z - start.z);
            var d = new Vector2(end.x - start.x, end.z - start.z);
            var closest = d * Mathf.Clamp01(Vector2.Dot(p,d) / Mathf.Max(d.sqrMagnitude, 1e-9f));
            return (p - closest).sqrMagnitude <= (radius + buffer) * (radius + buffer);
        }
        public bool Blocks(Vector3 position, float yaw, Vector4 sides)
        {
            // Compare the directed side clearances in aircraft coordinates. A zero-height edge can still have a setback.

            var inverse = Quaternion.Euler(0, -yaw, 0);
            var a = inverse * (start - position);
            var b = inverse * (end - position);
            float lo = 0, hi = 1;
            return Clip(a.x, b.x - a.x, -sides.z - buffer, sides.w + buffer, ref lo, ref hi) &&
                Clip(a.z, b.z - a.z, -sides.y - buffer, sides.x + buffer, ref lo, ref hi);
        }

        private static bool Clip(float p, float d, float min, float max, ref float lo, ref float hi)
        {
            if (Mathf.Abs(d) < 1e-7f) return p >= min && p <= max;
            var t = (min - p) / d;
            var u = (max - p) / d;
            lo = Mathf.Max(lo, Mathf.Min(t, u));
            hi = Mathf.Min(hi, Mathf.Max(t, u));
            return lo <= hi;
        }
    }

    internal static List<Edge> ReadEdges(IniHandler ini, string section, List<Vector3> vertices, bool presetSpots)
    {
        var edges = new List<Edge>();
        var enforceOutline = presetSpots || RecoveryParking.DeclaresStands(ini, section) || ini.doesKeyExist(section, "NumberOfUsablePoints");
        for (var i = 0; i < vertices.Count; i++)
        {
            var buffer = ini.readValue(section, $"Edge{i + 1}Buffer", 0f, performLogging: false);
            var height = ini.readValue(section, $"Edge{i + 1}Height", 0f, performLogging: false);
            if (enforceOutline || buffer > 0 || height > 0)
                edges.Add(new Edge(vertices[i], vertices[(i + 1) % vertices.Count], Mathf.Max(0, buffer) / MetersPerUnit));
        }
        return edges;
    }

    internal static bool SpotsOverlap(RecoveryPoint point, ObjectBase aircraft, Vector3 position, float yaw, ObjectBase other, Vector3 occupied, float heading)
    {
        if (!decks.TryGetValue(point._flightDeck, out var rules)) return false;
        var a = rules.ParkingProfile(aircraft);
        var b = rules.ParkingProfile(other);
        return a.Valid && b.Valid && new Rectangle(position, yaw, a.Sides).Overlaps(new Rectangle(occupied, heading, b.Sides));
    }

    internal static bool FitsStand(RecoveryPoint point, ObjectBase aircraft, Vector3 position, float yaw, List<Edge> edges, ParkingSlot? slot, out Vector3 origin)
    {
        origin = position;
        if (!decks.TryGetValue(point._flightDeck, out var rules)) return false;
        var size = rules.ParkingProfile(aircraft);
        if (!size.Valid) return false;
        var sides = size.Sides;
        if (slot is { } bounds)
        {
            if (!bounds.TryCenter(sides.x, sides.y, sides.z, sides.w, yaw, out var center)) return false;
            origin = new Vector3(center.X, position.y, center.Y);
        }
        foreach (var edge in edges)
            if (edge.Blocks(origin, yaw, sides)) return false;
        return !rules.Blocked(point._flightDeck, aircraft, origin, yaw, parking: true);
    }

    internal static bool BlocksLanding(RecoveryPoint point, ObjectBase aircraft) =>
        decks.TryGetValue(point._flightDeck, out var rules) && rules.CheckTraffic &&
            rules.Blocked(point._flightDeck, aircraft, point._position, point._rotation);

    private static bool Targets(Taxi taxi, TaxiPoint point) => taxi._airVehicle != null && !taxi._airVehicle.IsDestroyed &&
        taxi._waypoints.Count > 0 && (taxi._waypoints[0] - point._position).sqrMagnitude < 0.000001f;

    [HarmonyPrefix, HarmonyPatch(typeof(Taxi), nameof(Taxi.onFixedUpdate))]
    private static bool CheckTaxiPoint(Taxi __instance)
    {
        var taxi = __instance;
        var deck = taxi._flightDeckTask._flightDeck;
        if (!decks.TryGetValue(deck, out var rules) || !rules.CheckTraffic || taxi._motionController == null) return true;
        var target = deck._taxiPoints.Find(p => Targets(taxi, p));
        bool pointBlocked = target != null && (!rules.claims.TryGetValue(target, out var holder) || holder != taxi) &&
            rules.Blocked(deck, taxi._airVehicle, target._position, Heading(deck, taxi._airVehicle));
        if (pointBlocked || !rules.TryReservePassage(deck, taxi))
        {
            if (!rules.stopped.ContainsKey(taxi))
            {
                rules.stopped.Add(taxi, taxi._motionController.CommandVelocity);
                Debug.Log($"[Deck Tweaks] {taxi._airVehicle.name} waiting for {rules.obstruction} ({taxi.GetType().Name}).");
            }
            taxi._motionController.CommandVelocity = 0;
            return false;
        }
        if (target != null) rules.claims[target] = taxi;
        if (rules.stopped.TryGetValue(taxi, out var speed))
        {
            rules.stopped.Remove(taxi);
            taxi._motionController.CommandVelocity = speed;
        }
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Taxi), nameof(Taxi.onExit))]
    private static void ReleaseTaxi(Taxi __instance)
    {
        if (!decks.TryGetValue(__instance._flightDeckTask._flightDeck, out var rules)) return;
        rules.passages.Remove(__instance);
        rules.retryAt.Remove(__instance);
        rules.stopped.Remove(__instance);
        foreach (var point in rules.claims.Where(p => p.Value == __instance).Select(p => p.Key).ToArray()) rules.claims.Remove(point);
    }
}
