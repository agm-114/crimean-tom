using System.Reflection.Emit;
using System.Globalization;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace DeckTweaks;

[HarmonyPatch]
internal static class RecoveryParking
{
    private static readonly ConditionalWeakTable<RecoveryPoint, List<Stand>> stands = new();
    private static readonly ConditionalWeakTable<FlightDeck, List<Stand>> deckStands = new();
    private static readonly ConditionalWeakTable<FlightDeckPoint, List<Stand>> runwayParking = new();
    private static readonly ConditionalWeakTable<ClearRunway, Stop> stops = new();

    private class Stop(Vector3[] exitRoute, float speed, float? heading, bool checkExit = false)
    {
        public Vector3[] ExitRoute { get; } = exitRoute;
        public float Speed { get; } = speed;
        public float? Heading { get; } = heading;
        public bool Waiting { get; set; }
        public bool CheckExit { get; } = checkExit;
        public double NextExitCheck { get; set; }
        internal Vector3[] NativeRoute = [];
        internal Vector3 Start;
    }

    internal class Stand(string name, Vector3 position, ParkingSlot? slot, float[] headings, List<Vector3> via, TaxiPath connection, List<DeckClearance.Edge> edges, List<FlightDeckPoint> runway, HashSet<string> allowedAircraft)
    {
        internal RecoveryPoint Recovery => (RecoveryPoint)connection._from;
        public Elevator Lift => (Elevator)connection._to;
        public Vector3 Junction => connection._waypoints[^1];
        private LaunchTask? staged;
        public string Name { get; } = name;
        public Vector3 Position { get; } = position;
        public float? ParkingHeading => slot.HasValue || headings.Length > 0 ? Heading : null;
        public List<Vector3> Via { get; } = via;
        internal ParkingSlot? Bounds => slot;
        internal IEnumerable<float> Headings => headings.Length == 0 ? [0f] : headings;
        internal ParkingCenterline? Centerline;
        internal ElevatorParkingBus? ElevatorBus;
        internal bool TowOnLiftRoute;
        internal bool Closed;
        internal string Zone = "";
        internal int Number;
        internal Dictionary<string, List<StandExit>> Exits = new(StringComparer.OrdinalIgnoreCase);
        internal bool Unloading => staged != null && !Available && !LaunchStaging.Held(staged);
        internal bool OnStand => !Available && Owner != null && (Lift._flightDeck._baseObject.transform.InverseTransformPoint(Owner.transform.position) - ReservedOrigin).sqrMagnitude < 0.003f;
        public ObjectBase? Owner { get; private set; }
        public float Heading { get; private set; }
        public Vector3 ReservedOrigin { get; private set; }
        public Vector3 TaxiTarget
        {
            get
            {
                if (!slot.HasValue) return Position;
                var pivot = Owner!._obp._onGroundPivot;
                return ReservedOrigin + Quaternion.Euler(0, Heading, 0) * new Vector3(pivot.x, 0, pivot.z);
            }
        }
        public void Reserve(ObjectBase aircraft, float heading, Vector3 origin) =>
            (Owner, Heading, ReservedOrigin, staged) = (aircraft, heading, origin, null);
        public bool Accepts(string name, bool helicopter) => allowedAircraft.Count == 0 ||
            allowedAircraft.Contains(name) || (helicopter && allowedAircraft.Contains("Helicopter"));
        public bool ReserveLaunch(LaunchTask task)
        {
            if (!TryPlacement((RecoveryPoint)connection._from, task.Vehicle, out var yaw, out var origin, Lift)) return false;
            Reserve(task.Vehicle, yaw, origin);
            staged = task;
            return true;
        }
        public void ReleaseLaunch(LaunchTask task)
        {
            if (staged == task) (staged, Owner) = (null, null);
        }
        internal bool CanReplace(LaunchTask incoming)
        {
            if (Owner == null || Closed || !Accepts(incoming.VehicleType._fileName, incoming.Vehicle is Helicopter)) return false;
            return DeckClearance.AfterVacating(Lift._flightDeck, Owner,
                () => Headings.Any(yaw => Fits(Recovery, incoming.Vehicle, yaw, out _, Lift)));
        }
        public bool TryPlacement(RecoveryPoint point, ObjectBase obj, out float yaw, out Vector3 origin, FlightDeckPoint? source = null)
        {
            yaw = point._rotation;
            origin = Position;
            if (!Accepts(obj._obp._objectIniName, obj is Helicopter)) return false;
            if (Closed || !Available || runway.Any(p => p.IsBusy || p.IsOccupied || (p is LaunchPoint launch && Lift._flightDeck.FlightDeckTasks.Any(t => t is LaunchTask && t._launchPoint == launch)))) return false;
            if (headings.Length == 0) return Fits(point, obj, yaw, out origin, source ?? point);
            foreach (var candidate in headings)
                if (Fits(point, obj, candidate, out origin, source ?? point)) { yaw = candidate; return true; }
            return false;
        }
        internal (List<Vector3> Points, List<float> Yaws)? PlanTow(ObjectBase obj, Vector3 start, Vector3 target, float yaw, float parked)
        {
            if (!TowOnLiftRoute || ElevatorBus == null) return null;
            // Follow the bends while clear of the neighbours, then crab into the stand at its parking heading.
            foreach (float offset in new[] { 0f, .5f, 1f })
            {
                var knots = ElevatorBus.Route(start, target, tow: true, rowOffset: offset);
                foreach (float fraction in new[] { 0.65f, 0.35f, 0f })
                {
                    List<Vector3> points = [];
                    List<float> yaws = [];
                    var from = start;
                    float length = 0;
                    foreach (var end in knots) { length += Vector3.Distance(from, end); from = end; }
                    from = start;
                    float travelled = 0;
                    foreach (var end in knots)
                    {
                        float leg = Vector3.Distance(from, end);
                        int samples = Mathf.Max(1, Mathf.CeilToInt(leg * DeckClearance.MetersPerUnit / 1.5f));
                        float tangent = Mathf.Atan2(end.x - from.x, end.z - from.z) * Mathf.Rad2Deg;
                        if (Mathf.Abs(Mathf.DeltaAngle(parked, tangent)) > 90) tangent += 180;
                        for (int i = 1; i <= samples; i++)
                        {
                            float t = (float)i / samples;
                            float progress = (travelled + leg * t) / Mathf.Max(length, .0001f);
                            float follow = fraction > 0 ? Mathf.Clamp01((fraction - progress) / .25f) : 0;
                            points.Add(Vector3.Lerp(from, end, t));
                            yaws.Add(Mathf.LerpAngle(parked, tangent, follow));
                        }
                        travelled += leg;
                        from = end;
                    }
                    if (DeckClearance.RouteClear(Lift._flightDeck, obj, start, yaw, points, towHeading: parked, towLegs: yaws, groundPivot: true)) return (points, yaws);
                }
            }
            return null;
        }

        private bool Fits(RecoveryPoint point, ObjectBase obj, float yaw, out Vector3 origin, FlightDeckPoint source)
        {
            if (!DeckClearance.FitsStand(point, obj, Position, yaw, edges, slot, out origin)) return false;
            if (Centerline is { } line)
            {
                var start = source is Elevator && obj is Helicopter ? source._positionForHelicopter : source._position;
                if (source is Elevator && ElevatorBus != null) start.y = origin.y;
                var route = source is Elevator && ElevatorBus != null ? ElevatorBus.Route(start, origin, tow: TowOnLiftRoute) : line.Route(start, origin);
                float heading = source is Elevator lift ? lift._spawnRotation : point._rotation;
                if (source is Elevator && TowOnLiftRoute)
                {
                    var pivot = obj._obp._onGroundPivot;
                    var target = origin + Quaternion.Euler(0, yaw, 0) * new Vector3(pivot.x, 0, pivot.z);
                    if (PlanTow(obj, start, target, heading, yaw) == null) return false;
                }
                else if (!DeckClearance.RouteClear(point._flightDeck, obj, start, heading, route)) return false;
            }
            foreach (var other in deckStands.GetOrCreateValue(point._flightDeck))
                if (other != this && !other.Available && DeckClearance.SpotsOverlap(point, obj, origin, yaw, other.Owner!, other.ReservedOrigin, other.Heading)) return false;
            return true;
        }
        public bool Available => Owner == null || Owner.IsDestroyed || (staged == null
            ? !Lift._incomingObjects.Contains(Owner)
            : staged._isCancelled || (!Lift._flightDeck.FlightDeckTasks.Contains(staged) &&
                !Lift._flightDeck._flightDeckTasksToAdd.Contains(staged)));
    }

    internal static IEnumerable<(string Name, List<Vector3> Points)> OpenArrivals(FlightDeckTask task)
    {
        var lift = task._elevator;
        if (lift == null || DeckAccess.Closed(lift)) yield break;
        var launch = task as LaunchTask;
        if (launch != null && (!LaunchStaging.Held(launch) || LaunchStaging.AtDestination(launch))) yield break;
        var recovery = task._recoveryPoint;
        FlightDeckPoint? source = launch != null ? lift : recovery;
        if (source == null || DeckAccess.Closed(source)) yield break;
        foreach (var stand in Stands(task._flightDeck))
        {
            if (stand.Lift != lift || stand.Centerline == null || launch == null &&
                (recovery == null || !stands.TryGetValue(recovery, out var connected) || !connected.Contains(stand))) continue;
            if (!stand.TryPlacement(recovery ?? stand.Recovery, task.Vehicle, out var yaw, out var origin, source)) continue;
            var start = source is Elevator && task.Vehicle is Helicopter ? source._positionForHelicopter : source._position;
            start.y = origin.y;
            var path = source is Elevator && stand.ElevatorBus != null
                ? stand.ElevatorBus.Route(start, origin, tow: stand.TowOnLiftRoute)
                : stand.Centerline.Route(start, origin);
            yield return ($"{source._sectionName} → {stand.Name}", [start, .. path]);
        }
    }

    internal static bool OnParkingDetour(ClearRunway taxi) => stops.TryGetValue(taxi, out _);
    internal static bool Enabled(FlightDeck deck) => deckStands.TryGetValue(deck, out _);
    internal static IReadOnlyList<Stand> Stands(FlightDeck deck) => deckStands.TryGetValue(deck, out var slots) ? slots : [];
    internal static bool IsParked(FlightDeck deck, ObjectBase obj) => Stands(deck).Any(s => s.Owner == obj && s.OnStand);
    internal static bool HasSpace(Elevator lift, VehicleTypeOnBoard type) =>
        deckStands.TryGetValue(lift._flightDeck, out var slots) && slots.Any(s => s.Lift == lift && !s.Closed && s.Available &&
            s.Accepts(type._fileName, type._type == VehicleType.Helicopter));
    internal static Stand? ReserveLaunch(LaunchTask task, string? name)
    {
        var candidates = Stands(task._flightDeck).Where(s => s.Lift == task._elevator && (string.IsNullOrEmpty(name) || name == s.Name));
        foreach (var stand in candidates.OrderBy(s => s.Zone).ThenByDescending(s => s.Number))
            if (stand.ReserveLaunch(task)) return stand;
        return null;
    }

    private static bool HasZoneType(IniHandler ini, string section, string type)
    {
        if (string.Equals(ini.readValue(section, "Type", "Deck").Trim(), type, StringComparison.OrdinalIgnoreCase)) return true;
        var key = ini.doesKeyExist(section, "SecondaryTypes") ? "SecondaryTypes" : "SecondryTypes";
        return ini.readValue(section, key, "", performLogging: false).Split(',')
            .Any(value => string.Equals(value.Trim(), type, StringComparison.OrdinalIgnoreCase));
    }

    [HarmonyPostfix, HarmonyPatch(typeof(FlightDeck), nameof(FlightDeck.LoadFromInI))]
    private static void LoadStandPositions(FlightDeck __instance, IniHandler ini)
    {
        var deck = __instance;
        deckStands.Remove(deck);
        foreach (var point in deck._recoveryPoints) stands.Remove(point);
        foreach (var point in deck._flightDeckPoints) runwayParking.Remove(point);
        if (deck._baseObject is not Vessel ||
            !ini.readValue("FlightDeck", "DeckTweaksRecoveryParking", false, performLogging: false)) return;
        deckStands.GetOrCreateValue(deck);

        var count = ini.readValue("FlightDeck", DeckZoneIni.COUNT_KEY, 0);
        var centerline = ParkingCenterline.Read(ini);
        var defaultPreset = ini.readValue("FlightDeck", "ParkingPreset", "", performLogging: false);
        for (var i = 1; i <= count; i++)
        {
            var section = $"DeckZone{i}";
            if (!HasZoneType(ini, section, "Parking")) continue;
            var zone = new DeckZone();
            var vertices = ini.readValue(section, "NumberOfPoints", 0);
            for (var j = 1; j <= vertices; j++)
                zone.Points.Add(ini.readValue(section, $"Point{j}", Vector3.positiveInfinity));
            if (vertices < 3) continue;
            zone.RecalculateBounds();
            var explicitUsable = ini.doesKeyExist(section, "NumberOfUsablePoints");
            if (explicitUsable)
            {
                var usable = new DeckZone();
                var n = ini.readValue(section, "NumberOfUsablePoints", 0);
                for (var j = 1; j <= n; j++) usable.Points.Add(ini.readValue(section, $"UsablePoint{j}", Vector3.positiveInfinity));
                if (n < 3 || usable.Points.Any(p => !zone.ContainsOrNearXZ(p, 0.0001f))) continue;
                usable.RecalculateBounds();
                zone = usable;
            }
            var preset = ini.readValue(section, "ParkingPreset", defaultPreset, performLogging: false).Trim();
            var alternate = $"{section}.{preset}";
            var layout = preset.Length > 0 && DeclaresStands(ini, alternate) ? alternate : section;
            var elevatorBus = ElevatorParkingBus.Read(ini,section);
            var edges = DeckClearance.ReadEdges(ini, section, zone.Points, layout != section);
            var headings = ReadHeadings(ini, layout, "ParkingHeading", []);
            if (!DeclaresStands(ini, layout))
            {
                var center = zone.Points.Aggregate(Vector3.zero, (sum, p) => sum + p) / zone.Points.Count;
                AddStand(deck, ini, section, layout, zone, "", center, null, headings, edges, centerline, elevatorBus);
                continue;
            }
            var spots = SpotCount(ini, layout);
            if (spots <= 0) continue;
            foreach (var (number, pos, slot, box) in ReadSlots(ini, section, layout, spots, zone, edges))
            {
                var key = $"ParkingSpot{number}";
                var defaults = box > 0 ? ReadHeadings(ini, layout, $"ParkingBox{box}Heading", headings) : headings;
                AddStand(deck, ini, section, layout, zone, key, pos, slot,
                    ReadHeadings(ini, layout, key + "Heading", defaults), edges, centerline, elevatorBus);
            }
        }
    }

    internal static bool DeclaresStands(IniHandler ini, string section) =>
        ini.doesKeyExist(section, "NumberOfParkingSpots") || ini.doesKeyExist(section, "NumberOfParkingBoxes");

    private static int SpotCount(IniHandler ini, string section)
    {
        if (ini.doesKeyExist(section, "NumberOfParkingSpots")) return ini.readValue(section, "NumberOfParkingSpots", 0);
        int boxes = ini.readValue(section, "NumberOfParkingBoxes", 0);
        int spots = 0;
        for (int i = 0; i < boxes; i++)
        {
            int count = ini.readValue(section, $"ParkingBox{i + 1}Spots", 0);
            if (count <= 0 || count > int.MaxValue - spots) return 0;
            spots += count;
        }
        return spots;
    }

    private static IEnumerable<(int Number, Vector3 Position, ParkingSlot Slot, int Box)> ReadSlots(
        IniHandler ini, string section, string layout, int spots, DeckZone zone, List<DeckClearance.Edge> edges)
    {
        static System.Numerics.Vector2 XZ(Vector3 p) => new(p.x, p.z);
        bool HasBox(string name) => ini.doesKeyExist(name, "NumberOfParkingBoxes") ||
            ini.doesKeyExist(name, "ParkingBoxStart") || ini.doesKeyExist(name, "ParkingBoxEnd");
        var numbers = Enumerable.Range(1, spots);
        var source = layout;
        if (layout != section && !HasBox(layout) && !numbers.Any(n => ini.doesKeyExist(layout, $"ParkingSpot{n}")))
            source = section;
        if (HasBox(source))
        {
            bool numbered = ini.doesKeyExist(source, "NumberOfParkingBoxes");
            int boxes = numbered ? ini.readValue(source, "NumberOfParkingBoxes", 0) : 1;
            List<(int, Vector3, ParkingSlot, int)> result = [];
            for (int i = 1; i <= boxes && i <= spots; i++)
            {
                string key = numbered ? $"ParkingBox{i}" : "ParkingBox";
                var start = ini.readValue(source, key + "Start", Vector3.positiveInfinity);
                var end = ini.readValue(source, key + "End", Vector3.positiveInfinity);
                int count = numbered ? ini.readValue(source, key + "Spots", 0) : spots;
                var axisSection = ini.doesKeyExist(layout, key + "Axis") ? layout : source;
                var axis = ini.readValue(axisSection, key + "Axis", "", performLogging: false);
                if (count <= 0 || count > spots - result.Count - (boxes - i) ||
                    !float.IsFinite(start.y) || start.y != end.y) break;
                var cells = ParkingSlot.DivideBox(XZ(start), XZ(end), count, axis);
                if (cells.Length == 0) break;
                foreach (var cell in cells)
                    result.Add((result.Count + 1, new Vector3(cell.Center.X, start.y, cell.Center.Y), cell, numbered ? i : 0));
            }
            if (boxes < 1 || boxes > spots || result.Count != spots)
            {
                Debug.LogWarning($"[Deck Tweaks] {layout}: check parking box corners, axes and counts. The boxes must provide {spots} stands.");
                yield break;
            }
            foreach (var stand in result) yield return stand;
            yield break;
        }
        var anchors = numbers.Select(n => (Number: n, Position: ini.readValue(layout, $"ParkingSpot{n}", Vector3.positiveInfinity)))
            .Where(a => float.IsFinite(a.Position.x) && float.IsFinite(a.Position.y) && float.IsFinite(a.Position.z) && zone.ContainsXZ(a.Position)).ToArray();
        var slots = ParkingSlot.Layout(anchors.Select(a => XZ(a.Position)).ToArray(), zone.Points.Select(XZ).ToArray(), edges.Select(e => e.Buffer).ToArray());
        for (int i = 0; i < anchors.Length; i++)
            if (slots[i].Valid) yield return (anchors[i].Number, anchors[i].Position, slots[i], 0);
    }

    private static float[] ReadHeadings(IniHandler ini, string section, string key, float[] fallback)
    {
        if (!ini.doesKeyExist(section, key)) return fallback;
        var values = new List<float>();
        foreach (var token in ini.readValue(section, key, "").Split(','))
            if (float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var yaw) && !float.IsNaN(yaw) && !float.IsInfinity(yaw))
                values.Add(yaw);
        return values.Count == 0 ? fallback : values.Distinct().ToArray();
    }

    private static void AddStand(FlightDeck deck, IniHandler ini, string section, string layout, DeckZone zone, string key, Vector3 position, ParkingSlot? slot, float[] headings, List<DeckClearance.Edge> edges, ParkingCenterline? centerline, ElevatorParkingBus? elevatorBus)
    {
        if (!zone.ContainsXZ(position) || float.IsInfinity(position.y) || float.IsNaN(position.y)) return;
        string RouteKey(string suffix) => ini.doesKeyExist(layout, key + suffix) ? key + suffix : suffix;
        var names = ini.readValue(layout, RouteKey("ConnectedTaxiPaths"), "").Split(',')
            .Select(name => name.Trim()).Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
        var paths = new List<TaxiPath>();
        foreach (var name in names)
        {
            var path = deck._taxiPaths.Find(p => string.Equals(p._sectionName, name, StringComparison.OrdinalIgnoreCase));
            if (path?._from is RecoveryPoint point && point._elevators.Count == 1 &&
                path._to == point._elevators[0] && path._waypoints.Count > 0 &&
                deck.FindTaxiRoute(point, path._to, false) is { Count: 1 } native && native[0] == path)
                paths.Add(path);
            else Debug.LogWarning($"[Deck Tweaks] {section} {key}: no direct recovery route for {name}.");
        }
        if (paths.Count == 0) return;
        var lift = (Elevator)paths[0]._to;
        if (paths.Any(p => p._to != lift))
        {
            Debug.LogWarning($"[Deck Tweaks] {section} {key}: a spot's routes must serve the same elevator.");
            return;
        }
        var label = key.Length == 0 ? layout : $"{layout}/{ini.readValue(layout, key + "Name", key)}";
        List<Vector3> via = key.Length == 0 ? [] : ini.readValue(layout, RouteKey("Via"), new List<Vector3>(), performLogging: false);
        List<FlightDeckPoint> runway = [];
        var runwayZone = ini.readValue(section, "BlockedByRunway", HasZoneType(ini, section, "Runway") ? section : "", performLogging: false).Trim();
        if (runwayZone.Length > 0)
        {
            if (!runwayZone.StartsWith("DeckZone", StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(runwayZone.Substring(8), out var zoneId) || zoneId < 1 ||
                zoneId > ini.readValue("FlightDeck", DeckZoneIni.COUNT_KEY, 0) ||
                !HasZoneType(ini, runwayZone, "Runway")) return;
            foreach (var field in new[] { "LaunchPoints", "RecoveryPoints" })
                foreach (var name in ini.readValue(runwayZone, field, "", performLogging: false).Split(',').Select(s => s.Trim()).Where(s => s.Length > 0))
                {
                    var member = deck._flightDeckPoints.FirstOrDefault(p => string.Equals(p._sectionName, name, StringComparison.OrdinalIgnoreCase));
                    if (member == null || (field == "LaunchPoints" ? member is not LaunchPoint : member is not RecoveryPoint)) return;
                    runway.Add(member);
                }
            if (runway.Count == 0) return;
        }
        var allowedAircraft = new HashSet<string>(ini.readValue(section, "ParkingAllowedAircraft", "", performLogging: false)
            .Split(',').Select(s => s.Trim()).Where(s => s.Length > 0), StringComparer.OrdinalIgnoreCase);
        var stand = new Stand(label, position, slot, headings, via, paths[0], edges, runway, allowedAircraft) { Zone = section, Centerline = centerline, ElevatorBus = elevatorBus,
            TowOnLiftRoute = ini.readValue(section, "TowFromElevator", false, performLogging: false) };
        if (key.StartsWith("ParkingSpot")) int.TryParse(key["ParkingSpot".Length..], out stand.Number);
        foreach (var launch in deck._launchPoints)
        foreach (float yaw in stand.Headings)
        {
            var exit = launch._sectionName + "At" + yaw.ToString("0", CultureInfo.InvariantCulture);
            string routeKey = key + "Exit" + exit;
            for (int v = 1; ini.doesKeyExist(layout, routeKey + "Route" + v); v++)
            {
                var route = StandExit.Parse(ini.readValue(layout, routeKey + "Route" + v, ""), position.y);
                if (route == null) continue;
                if (!stand.Exits.TryGetValue(exit, out var options)) stand.Exits[exit] = options = [];
                options.Add(route);
            }
        }
        deckStands.GetOrCreateValue(deck).Add(stand);
        foreach (var member in runway) runwayParking.GetOrCreateValue(member).Add(stand);
        foreach (var path in paths)
        {
            var connected = stands.GetOrCreateValue((RecoveryPoint)path._from);
            connected.Add(stand);
            connected.Sort((a, b) => Travel(a, path).CompareTo(Travel(b, path)));
            Debug.Log($"[Deck Tweaks] Recovery parking: {path._from._sectionName} -> {label} -> {lift._sectionName} via {path._sectionName}.");
        }
    }

    private static float Travel(Stand stand, TaxiPath path)
    {
        var count = path._waypoints.Count;
        var entry = count > 1 ? path._waypoints[count - 2] : path._from._position;
        var exit = path._waypoints[count - 1];
        var via = stand.Via;
        if (via.Count == 0) return Vector3.Distance(entry, stand.Position) + Vector3.Distance(exit, stand.Position);
        var length = Vector3.Distance(entry, via[0]) + Vector3.Distance(exit, via[0]) + 2 * Vector3.Distance(via[via.Count - 1], stand.Position);
        for (var i = 1; i < via.Count; i++) length += 2 * Vector3.Distance(via[i - 1], via[i]);
        return length;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(FlightDeckPoint), nameof(FlightDeckPoint.IsBlockedByPoint), MethodType.Getter)]
    private static void BlockOccupiedRunway(FlightDeckPoint __instance, ref bool __result) =>
        __result |= RunwayReserved(__instance) || (__instance is Elevator lift && LaunchStaging.NeedsDifferentLift(lift)) ||
            (__instance is LaunchPoint && LaunchStaging.ChoosingPoint is { } task && task._flightDeck == __instance._flightDeck &&
                (__instance._incomingObjects.Any(a => a != task.Vehicle) || __instance.IsOccupied && __instance.OccupyingObject != task.Vehicle));

    private static bool RunwayReserved(FlightDeckPoint point) =>
        runwayParking.TryGetValue(point, out var spots) && spots.Any(s => !s.Available && s.Owner != LaunchStaging.ChoosingPoint?.Vehicle);

    // Only the holding-pattern admission check can bypass a busy recovery elevator.
    // Launch scheduling and every other reader of IsBlockedByPoint retain the game's rules.
    [HarmonyTranspiler, HarmonyPatch(typeof(HoldingPattern), "TryGetRecoveryPoint")]
    private static IEnumerable<CodeInstruction> CheckParkingDuringAdmission(IEnumerable<CodeInstruction> instructions)
    {
        var original = AccessTools.PropertyGetter(typeof(FlightDeckPoint), nameof(FlightDeckPoint.IsBlockedByPoint));
        foreach (var instruction in instructions)
        {
            if (!instruction.Calls(original)) { yield return instruction; continue; }
            yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(instruction);
            yield return CodeInstruction.Call(typeof(RecoveryParking), nameof(IsBlockedForArrival));
        }
    }

    private static bool IsBlockedForArrival(RecoveryPoint point, ObjectBase aircraft)
    {
        if (DeckAccess.Closed(point) || point._elevators.Count > 0 && point._elevators.All(DeckAccess.Closed) ||
            RunwayReserved(point) || DeckClearance.BlocksLanding(point, aircraft)) return true;
        if (point._elevators.Count != 1 ||
            !stands.TryGetValue(point, out var connected)) return point.IsBlockedByPoint;

        var lift = point._elevators[0];
        if (point.IsBusy || point.IsOccupied) return true;
        if (lift._incomingObjects.Count == 0) return point.IsBlockedByPoint;
        // These configurations operate the platform or doors before the aircraft can taxi clear.
        if (lift._startsLowered || lift._closeDoorsAfterTaxi) return true;
        return !connected.Any(s => s.TryPlacement(point, aircraft, out _, out _)) || lift._serviceState != FlightDeckPoint.ServiceState.Recovering ||
            point._blockedElevators.Any(e => e != lift && e.IsBusy) ||
            point._blockedLaunchPoints.Any(p => p.IsBusy) || point._blockedRecoveryPoints.Any(p => p.IsBusy);
    }

    // Reserve only after the game has admitted the aircraft and chosen its lift.
    [HarmonyPostfix, HarmonyPatch(typeof(HoldingPattern), "TryGetRecoveryPoint")]
    private static void ReserveStand(ObjectBase objectToReturn, FlightDeck ____flightDeck)
    {
        foreach (var point in ____flightDeck._recoveryPoints)
        {
            if (!stands.TryGetValue(point, out var connected) || !point._incomingObjects.Contains(objectToReturn) ||
                point._elevators[0]._incomingObjects.IndexOf(objectToReturn) < 1 ||
                connected.Any(s => s.Owner == objectToReturn)) continue;
            foreach (var stand in connected)
                if (stand.TryPlacement(point, objectToReturn, out var yaw, out var origin))
                {
                    stand.Reserve(objectToReturn, yaw, origin);
                    break;
                }
            return;
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ClearRunway), nameof(ClearRunway.onEnter))]
    private static void TaxiToStand(ClearRunway __instance)
    {
        var taxi = __instance;
        var lift = taxi._flightDeckTask._elevator;
        if (!stands.TryGetValue(taxi._flightDeckTask._recoveryPoint, out var connected) ||
            lift._incomingObjects.IndexOf(taxi._airVehicle) < 1 || taxi._waypoints.Count == 0) return;
        var stand = connected.Find(s => s.Owner == taxi._airVehicle);
        if (stand == null) return;

        // Use the same authored access lane on the return to the lift staging waypoint.
        var last = taxi._waypoints.Count - 1;
        stops.Remove(taxi);
        var nativeRoute = taxi._waypoints.ToArray();
        Stop stop;
        if (stand.Centerline is { } line)
        {
            // Return to the native elevator handoff so the lift state can take over.
            var exit = stand.ElevatorBus?.Route(taxi._waypoints[last], stand.TaxiTarget, returning: true)
                ?? line.Route(stand.TaxiTarget, taxi._waypoints[last]);
            stop = new([.. exit], taxi._motionController.CommandVelocity, stand.ParkingHeading, checkExit: true);
            taxi._waypoints.Clear();
            taxi._waypoints.AddRange(line.Route(taxi._flightDeckTask._recoveryPoint._position, stand.TaxiTarget));
        }
        else
        {
            stop = new([.. stand.Via.AsEnumerable().Reverse(), taxi._waypoints[last]], taxi._motionController.CommandVelocity, stand.ParkingHeading);
            taxi._waypoints.RemoveAt(last);
            taxi._waypoints.AddRange(stand.Via);
            taxi._waypoints.Add(stand.TaxiTarget);
        }
        if (taxi._waypoints.Count == 0) taxi._waypoints.Add(stand.TaxiTarget);
        stops.Add(taxi, stop);
        stop.NativeRoute = nativeRoute;
        stop.Start = taxi._airVehicle.transform.localPosition;
        taxi._motionController.CommandPosition = taxi._waypoints[0];
        Debug.Log($"[Deck Tweaks] {taxi._airVehicle.name} taxiing to recovery parking {stand.Name} for {lift._sectionName}.");
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ClearRunway), nameof(ClearRunway.onFixedUpdate))]
    private static bool WaitForElevator(ClearRunway __instance)
    {
        var taxi = __instance;
        if (!stops.TryGetValue(taxi, out var stop)) return true;
        var lift = taxi._flightDeckTask._elevator;
        if (!stop.Waiting)
        {
            // The lift can clear while the next arrival is still waiting to enter its parking detour.
            if (lift._incomingObjects.FirstOrDefault(a => a != null && !a.IsDestroyed) == taxi._airVehicle &&
                (!lift.IsOccupied || lift.OccupyingObject == taxi._airVehicle) &&
                (taxi._airVehicle.transform.localPosition - stop.Start).sqrMagnitude < 0.000025f &&
                GameTime.simulationTime >= stop.NextExitCheck)
            {
                stop.NextExitCheck = GameTime.simulationTime + 1;
                if (DeckClearance.Driveable(taxi, stop.NativeRoute))
                {
                    DeckClearance.ClearPassage(lift._flightDeck, taxi);
                    taxi._waypoints.Clear();
                    taxi._waypoints.AddRange(stop.NativeRoute);
                    taxi._motionController.CommandPosition = taxi._waypoints[0];
                    stops.Remove(taxi);
                }
            }
            return true;
        }
        if (stop.Heading is float heading && Mathf.Abs(Mathf.DeltaAngle(taxi._airVehicle.transform.localEulerAngles.y, heading)) >= 0.5f) return false;
        if (lift._incomingObjects.FirstOrDefault(v => v != null && !v.IsDestroyed) != taxi._airVehicle) return false;
        if (lift.IsOccupied && lift.OccupyingObject != taxi._airVehicle) return false;
        if (stop.CheckExit)
        {
            if (GameTime.simulationTime < stop.NextExitCheck) return false;
            stop.NextExitCheck = GameTime.simulationTime + 1;
            if (!DeckClearance.Driveable(taxi, stop.ExitRoute)) return false;
        }
        taxi._waypoints.Clear();
        taxi._waypoints.AddRange(stop.ExitRoute);
        if (stop.ExitRoute.Length > 0)
        {
            taxi._motionController.CommandPosition = stop.ExitRoute[0];
            taxi._motionController.CommandVelocity = stop.Speed;
        }
        stops.Remove(taxi);
        Debug.Log($"[Deck Tweaks] {taxi._airVehicle.name} leaving recovery parking for {lift._sectionName}.");
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ClearRunway), nameof(ClearRunway.onFixedUpdate))]
    private static void ArrivedAtStand(ClearRunway __instance)
    {
        var taxi = __instance;
        if (taxi._waypoints.Count != 0 || !stops.TryGetValue(taxi, out var stop)) return;
        stop.Waiting = true;
        // Keep ClearRunway active until it is our turn. Native Taxi already stopped at the stand.
        taxi._waypoints.Add(taxi._motionController.CommandPosition);
        if (stop.Heading is float heading)
        {
            taxi._motionController.CommandVelocity = 0f;
            taxi._motionController.CommandHeading = heading;
        }
        Debug.Log($"[Deck Tweaks] {taxi._airVehicle.name} waiting in recovery parking.");
    }
}
