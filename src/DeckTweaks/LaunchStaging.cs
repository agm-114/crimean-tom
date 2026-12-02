using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using SeapowerUI.ViewModels;
using DeckTweaks.Preparation;
using UnityEngine;

namespace DeckTweaks;

internal enum DeckOrder { Launch, Preparation, FlightDeck, Storage }

[HarmonyPatch]
internal class LaunchStaging
{
    private static readonly ConditionalWeakTable<PendingLaunchTask, LaunchStaging> pending = new();
    private static readonly ConditionalWeakTable<LaunchTask, LaunchStaging> active = new();
    private class Flight(Guid id) { internal Guid Id { get; } = id; }
    private static readonly ConditionalWeakTable<ObjectBase, Flight> flights = new();
    private static readonly AccessTools.FieldRef<StateMachine, Dictionary<IState, List<StateMachine.Transition>>> transitions =
        AccessTools.FieldRefAccess<StateMachine, Dictionary<IState, List<StateMachine.Transition>>>("_transitions");
    [ThreadStatic] private static PendingLaunchTask? spawning;
    [ThreadStatic] internal static LaunchTask? ChoosingPoint;
    [ThreadStatic] private static Dictionary<string, string>? restoring;
    private bool held = true;
    private bool arrived, onLift;
    private StandTaxi? taxi;
    private ContextMenuItem? release;
    private Guid groupId;

    internal static Guid GroupId(FlightDeckTask task) => task switch
    {
        PendingLaunchTask p when pending.TryGetValue(p, out var stage) => stage.groupId,
        PendingLaunchTask p => p._uid,
        LaunchTask or ReturnTask or RecoveryTask when task.Vehicle != null => FlightId(task),
        _ => Guid.Empty
    };

    internal static Guid LaunchFlight(ObjectBase unit) => flights.TryGetValue(unit, out var flight) ? flight.Id : Guid.Empty;
    private static Guid FlightId(FlightDeckTask task) => task is LaunchTask ? LaunchFlight(task.Vehicle) : RecoveryFlight.Identify(task.Vehicle);

    internal static FlightDeckTask[] Group(FlightDeckTask task)
    {
        Guid id = GroupId(task);
        bool recovery = task is ReturnTask or RecoveryTask;
        return id == Guid.Empty ? [] : task._flightDeck.FlightDeckTasks.Where(t =>
            (t is ReturnTask or RecoveryTask) == recovery && GroupId(t) == id).ToArray();
    }

    private static void RefreshStatus(IEnumerable<FlightDeckTask> members)
    {
        foreach (var member in members) member.NotifyPropertyChanged(nameof(FlightDeckTask.FlightDeckTaskLabel));
    }

    internal static bool CanStoreGroup(LaunchTask task) => Group(task).OfType<LaunchTask>()
        .All(member => task._flightDeck.CanForceRecover(member.Vehicle));

    internal static DeckOrder Order(PendingLaunchTask task) => task._stateMachine?.CurrentState is AbortPreparation
        ? DeckOrder.Storage : !task.launchAllowed ? DeckOrder.Preparation
        : pending.TryGetValue(task, out _) ? DeckOrder.FlightDeck : DeckOrder.Launch;

    internal static void SetOrder(PendingLaunchTask task, DeckOrder order, Guid groupId = default)
    {
        if (order == DeckOrder.Storage)
        {
            if (task._stateMachine.CurrentState is AbortPreparation || task.LaunchCount <= 0) return;
            pending.Remove(task);
            task.launchAllowed = false;
            if (TaskPreparation.Find(task) is { } preparation) preparation.BeginAbort(task);
            else task._flightDeck.abortLaunchTask(task._uid);
            return;
        }
        if (task._stateMachine.CurrentState is AbortPreparation) TaskPreparation.Find(task)?.CancelAbort(task);
        pending.Remove(task);
        if (order == DeckOrder.FlightDeck) pending.Add(task, new() { groupId = groupId == Guid.Empty ? task._uid : groupId });
        task.launchAllowed = order != DeckOrder.Preparation;
        if (order == DeckOrder.Preparation && task._stateMachine.CurrentState is HandlePendingLaunchTask)
        {
            // AwaitSpawn leaves its Launch command attached when the game starts spawning.
            var launch = task.Commands.FirstOrDefault(IsLaunchCommand);
            if (launch != null) task.Commands.Remove(launch);
            task._stateMachine.SetStateByName(nameof(HandleAwaitSpawnTask));
        }
    }

    internal static bool IsLaunchCommand(ContextMenuItem command) => command is FlightDeckLaunchToggleCommand ||
        Equals(command.Label, Singleton<LanguageResourceHandler>.Instance.getText("Windows", "Launch"));

    internal static bool Held(LaunchTask task) => active.TryGetValue(task, out var stage) && stage.held;
    internal static bool OnLift(LaunchTask task) => active.TryGetValue(task, out var stage) && stage.onLift && !stage.arrived;
    internal static bool AtDestination(LaunchTask task) => active.TryGetValue(task, out var stage) && stage.arrived;

    private static void MarkArrived(LaunchTask task, string location)
    {
        if (active.TryGetValue(task, out var stage)) stage.arrived = true;
        task.Info = location;
        task.FlightDeckTaskLabel = "On flight deck";
        RefreshStatus(Group(task));
    }
    internal static void OrderParked(LaunchTask task, DeckOrder order)
    {
        if (!Held(task) || order == DeckOrder.FlightDeck || (order == DeckOrder.Storage && !CanStoreGroup(task))) return;
        var members = Group(task);
        foreach (var member in members)
        {
            if (member is PendingLaunchTask p) SetOrder(p, order);
            else if (member is LaunchTask l && active.TryGetValue(l, out var stage))
            {
                if (order == DeckOrder.Launch) stage.Release(l);
                else if (order == DeckOrder.Storage && l._flightDeck.TryForceRecover(l.Vehicle))
                {
                    active.Remove(l);
                    l.Commands.Remove(stage.release);
                }
            }
        }
        RefreshStatus(members);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(FlightDeckTask), nameof(FlightDeckTask.fixedTickStateMachine))]
    private static void BeforeTick(FlightDeckTask __instance, out LaunchTask? __state)
    {
        __state = ChoosingPoint;
        ChoosingPoint = __instance is LaunchTask launch && active.TryGetValue(launch, out _) ? launch : null;
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(FlightDeckTask), nameof(FlightDeckTask.fixedTickStateMachine))]
    private static void AfterTick(FlightDeckTask __instance, LaunchTask? __state)
    {
        ChoosingPoint = __state;
        if (__instance is not LaunchTask task || !active.TryGetValue(task, out var stage) || !stage.held) return;
        bool onLift = !stage.arrived && FlightDeckLayout.OnPlatform(task);
        if (onLift == stage.onLift) return;
        stage.onLift = onLift;
        RefreshStatus(Group(task));
    }

    [HarmonyPrefix, HarmonyPatch(typeof(HandlePendingLaunchTask), nameof(HandlePendingLaunchTask.onUpdate))]
    private static void BeforeSpawn(PendingLaunchTask ____launchTask, out PendingLaunchTask? __state)
    {
        __state = spawning;
        spawning = ____launchTask;
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(HandlePendingLaunchTask), nameof(HandlePendingLaunchTask.onUpdate))]
    private static void AfterSpawn(PendingLaunchTask? __state) => spawning = __state;

    internal static bool NeedsDifferentLift(Elevator lift) => spawning is { } task && task._flightDeck == lift._flightDeck &&
        Order(task) == DeckOrder.FlightDeck && RecoveryParking.Enabled(task._flightDeck) && !RecoveryParking.HasSpace(lift, task.VehicleType) &&
        (!DeckSettings.StageOnPads || !DeckAccess.AllowHeloLift(lift, task.VehicleType._type) && task._flightDeck._elevators.Any(other => other != lift && !other.IsBusy && RecoveryParking.HasSpace(other, task.VehicleType)
            && other.getLaunchPoint(task.VehicleType, false, task._loadoutIndex) != null));

    [HarmonyPostfix, HarmonyPatch(typeof(LaunchTask), MethodType.Constructor,
        typeof(FlightDeck), typeof(VehicleTypeOnBoard), typeof(ObjectBase), typeof(Elevator), typeof(LaunchTaskParameters))]
    private static void Created(LaunchTask __instance)
    {
        var task = __instance;
        string? saved = null;
        if (spawning?._ltp != task._ltp && (restoring == null ||
            !restoring.TryGetValue("DeckTweaksStage" + task.Vehicle.UniqueID, out saved))) return;
        Guid group = spawning != null ? GroupId(spawning) : Guid.Empty;
        if (saved != null) Guid.TryParse(saved.Split('|').ElementAtOrDefault(2), out group);
        if (group != Guid.Empty)
        {
            flights.Remove(task.Vehicle);
            flights.Add(task.Vehicle, new(group));
        }
        if (saved == null && (spawning == null || Order(spawning) != DeckOrder.FlightDeck)) return;
        LaunchStaging stage = new() { held = saved == null || saved.StartsWith("hold|", StringComparison.Ordinal),
            groupId = group == Guid.Empty ? Guid.NewGuid() : group };
        active.Add(task, stage);
        var states = transitions(task._stateMachine);
        if (RecoveryParking.Enabled(task._flightDeck))
        {
            var raise = states.Keys.OfType<RaiseElevator>().Single();
            var launchTaxi = states.Keys.OfType<TaxiToLaunchPoint>().Single();
            stage.taxi = new StandTaxi(task, stage, saved);
            // Take this branch before the native lift-to-launch-point transition.
            foreach (var transition in states[raise].Where(t => t.To == launchTaxi).ToArray())
            {
                int index = states[raise].IndexOf(transition);
                states[raise][index] = new(launchTaxi, () => transition.Condition() &&
                    (!stage.held || DeckSettings.StageOnPads && !stage.taxi.WaitForStandSwap()));
            }
            states[raise].Insert(0, new(stage.taxi, () => stage.held && raise.IsFinished && stage.taxi.TryReserve()));
            task.At(stage.taxi, launchTaxi, () => stage.taxi.CanDepart);
        }
        // An aircraft that cannot reserve a stand taxis to a launch point and holds there.
        {
            var offset = states.Keys.OfType<OffsetAtLaunchPoint>().Single();
            var takeoff = states[offset].Single();
            states[offset][0] = new(takeoff.To, () =>
            {
                if (!takeoff.Condition()) return false;
                if (stage.held && task.Info != "Holding at " + task._launchPoint._sectionName)
                {
                    MarkArrived(task, "Holding at " + task._launchPoint._sectionName);
                }
                return !stage.held;
            });
        }
        if (stage.held)
        {
            ContextMenuItem release = new("Launch", null, new DelegateCommand(_ => stage.Release(task)));
            task.Commands.Add(release);
            stage.release = release;
        }
        else if (stage.taxi == null) active.Remove(task);
    }

    private void Release(LaunchTask task)
    {
        held = false;
        task.Commands.Remove(release);
        task.FlightDeckTaskLabel = "Launching";
        task.Info = "Awaiting launch";
        if (task._stateMachine.CurrentState != taxi) active.Remove(task);
    }

    internal static bool FoldCompleted(ObjectBase aircraft) =>
        aircraft.GetCodeAnimationByName("Wings_Fold") is { } fold &&
        folded.TryGetValue(aircraft, out _) && !fold.isPlaying();

    private static readonly ConditionalWeakTable<ObjectBase, object> folded = new();

    internal static IReadOnlyList<bool>? RouteGear(Taxi taxi) =>
        taxi is TaxiToLaunchPoint && taxi._flightDeckTask._stateMachine.PreviousState is StandTaxi { ExitPath: { } path }
            ? path.Reverse : null;

    internal static IEnumerable<(string Name, List<Vector3> Points)> OpenStandExits(FlightDeckTask task)
    {
        if (task._stateMachine.CurrentState is not StandTaxi taxi) yield break;
        foreach (var (point, _, exit) in taxi.OpenExits())
            yield return (point._sectionName, exit.Points);
    }

    internal static float? TowHeading(Taxi taxi) => taxi is StandTaxi standTaxi ? standTaxi.TowHeading : null;

    internal static IReadOnlyList<float>? TowLegs(Taxi taxi) => (taxi as StandTaxi)?.TowYaws;

    private class StandTaxi(LaunchTask task, LaunchStaging order, string? saved) : Taxi(task, isSlow: true)
    {
        private readonly LaunchStaging stage = order;
        private RecoveryParking.Stand? stand;
        internal float? TowHeading => stand?.TowOnLiftRoute == true ? stand.ParkingHeading : null;
        internal List<float>? TowYaws;
        private float towSpeed;
        private Vector3 legStart;
        private float legStartYaw;
        private string? requestedStand = saved?.Split('|').ElementAtOrDefault(1);
        internal string Record => (stage.held ? "hold|" : "release|") + (stand?.Name ?? requestedStand);
        internal StandExit? ExitPath { get; private set; }
        private double nextCheck;
        private StandTaxi? movingOut;
        private StandTaxi? makingRoomFor;
        private double checkSwapAt;
        private double checkStandAt;

        internal bool WaitForStandSwap()
        {
            if (!FlightDeckLayout.OnPlatform(task)) return false;
            if (movingOut != null)
            {
                if (movingOut.makingRoomFor == this && movingOut.stage.held &&
                    movingOut.IsActive() && GameTime.simulationTime < checkSwapAt) return true;
                movingOut.makingRoomFor = null;
                movingOut = null;
            }
            if (GameTime.simulationTime < checkSwapAt) return true;
            checkSwapAt = GameTime.simulationTime + 1;
            var peers = task._flightDeck.FlightDeckTasks.OfType<LaunchTask>().Where(t => t._elevator == task._elevator && Held(t)).ToArray();
            if (!peers.Any(t => t != task && t._launchPoint != null)) return false;
            List<string> unavailable = [];
            foreach (var candidate in peers.Select(t => t._stateMachine.CurrentState).OfType<StandTaxi>()
                .Where(t => t.stage.arrived && t.makingRoomFor == null && t.stand!.Accepts(task.VehicleType._fileName, task.Vehicle is Helicopter))
                .OrderBy(t => (t.stand!.Position - task._elevator._position).sqrMagnitude))
            {
                bool exit = candidate.OpenExits().Any();
                if (!exit || !candidate.stand!.CanReplace(task))
                {
                    unavailable.Add($"{candidate.stand!.Number}: {(exit ? "inbound" : "outbound")} · {DeckClearance.Blocker(task._flightDeck)}");
                    continue;
                }
                movingOut = candidate;
                candidate.makingRoomFor = this;
                checkSwapAt = GameTime.simulationTime + 30;
                Debug.Log($"[Deck Tweaks] Moving {candidate.stand!.Name} to a holding pad for {task.Vehicle.name}.");
                return true;
            }
            foreach (var pad in SupportedPads(task))
            {
                var lanes = task._flightDeck.FindTaxiRoute(task._elevator, pad, false);
                if (lanes is { Count: > 0 } && TryPadRoute(task, pad, NativePath(lanes, pad), lanes[0]._isBackwards, out _)) return false;
            }
            Wait(unavailable.Count > 0 ? "Waiting for deck clearance (" + string.Join(", ", unavailable) + ")" : "Waiting for a clear launch point");
            return true;
        }

        private bool IsActive() => !task._isCancelled && task._flightDeck.FlightDeckTasks.Contains(task);
        internal bool CanDepart
        {
            get
            {
                if (stage.held && (makingRoomFor == null || !makingRoomFor.stage.held || !makingRoomFor.IsActive() || !DeckSettings.StageOnPads) ||
                    stand == null || !IsFinished || GameTime.simulationTime < nextCheck) return false;
                nextCheck = GameTime.simulationTime + 1;
                var deck = task._flightDeck;
                var peers = RecoveryParking.Stands(deck).Where(s => s.Zone == stand.Zone && s != stand);
                bool blockedLane = peers.Any(s => s.Number > stand.Number && !s.Available);
                if (peers.Any(s => s.Number > stand.Number && s.Unloading && s.Owner != null &&
                    deck.FlightDeckTasks.OfType<LaunchTask>().Any(l => l.Vehicle == s.Owner &&
                        l._stateMachine.CurrentState is StandTaxi higher && higher.nextCheck == 0)))
                    return Wait("Waiting for parking sequence");
                foreach (var (point, native, exit) in OpenExits())
                {
                    ExitPath = exit;
                    stage.arrived = false;
                    task.Info = "Taxiing to " + point._sectionName;
                    Debug.Log($"[Deck Tweaks] {stand.Name} to {point._sectionName}: {(ExitPath.Shortcut ? "shortcut" : "parking lane")}.");
                    task._launchPoint = point;
                    task._taxiRoute = native;
                    point._lastAssigned = GameTime.missionElapsedTime;
                    if (!point._incomingObjects.Contains(task.Vehicle)) point._incomingObjects.Add(task.Vehicle);
                    point._serviceState = FlightDeckPoint.ServiceState.Launching;
                    return true;
                }
                return Wait(blockedLane
                    ? "Waiting for parking lane or clear shortcut" : "Waiting for clear taxi route");
            }
        }

        internal IEnumerable<(LaunchPoint Point, List<TaxiPath> Native, StandExit Path)> OpenExits()
        {
            if (stand == null || !IsFinished) yield break;
            var deck = task._flightDeck;
            bool blockedLane = RecoveryParking.Stands(deck).Any(s => s.Zone == stand.Zone && s.Number > stand.Number && !s.Available);
            foreach (var point in SupportedPads(task).OrderBy(p => (p._position - stand.Position).sqrMagnitude))
            {
                var native = deck.FindTaxiRoute(task._elevator, point, false);
                if (native is { Count: > 0 } && ClearExit(stand, point, native, blockedLane) is { } exit)
                    yield return (point, native, exit);
            }
        }

        private StandExit? ClearExit(RecoveryParking.Stand origin, LaunchPoint point, List<TaxiPath> native, bool blockedLane)
        {
            if (origin.Centerline is { } line)
            {
                var start = origin.TaxiTarget;
                var projection = line.Project(start);
                projection.y = start.y;
                foreach (float fraction in new[] { .25f, 0f, .5f })
                {
                    var entry = Vector3.Lerp(projection, start, fraction);
                    var option = new StandExit(false);
                    option.Points.Add(entry);
                    option.Points.AddRange(line.Route(entry, point._position));
                    option.Reverse.AddRange(Enumerable.Repeat(false, option.Points.Count));
                    if (DeckClearance.ExitClear(task, option, point)) return option;
                    // A sternward leg can be backed into a forward-facing pad.
                    for (int i = 1; i < option.Points.Count; i++)
                    {
                        var delta = option.Points[i] - option.Points[i - 1];
                        float course = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
                        option.Reverse[i] = Mathf.Abs(Mathf.DeltaAngle(course, point._rotation)) > 90;
                    }
                    if (DeckClearance.ExitClear(task, option, point)) return option;
                }
                return null;
            }
            if (origin.Exits.TryGetValue(point._sectionName + "At" + Mathf.RoundToInt(origin.Heading), out var routes))
                return routes.FirstOrDefault(r => (!blockedLane || r.Shortcut) && DeckClearance.ExitClear(task, r, point));
            if (blockedLane) return null;
            var route = new StandExit(false);
            route.Points.AddRange(origin.Via.AsEnumerable().Reverse());
            route.Points.Add(origin.Junction);
            var lane = native.SelectMany(p => p._to is TaxiPoint ? p._waypoints.Append(p._to._position) : p._waypoints)
                .Append(point._position).ToList();
            int join = Enumerable.Range(0, lane.Count).OrderBy(i => (lane[i] - origin.Junction).sqrMagnitude).First();
            route.Points.AddRange(lane.Skip(join));
            route.Reverse.AddRange(Enumerable.Repeat(false, route.Points.Count));
            return DeckClearance.ExitClear(task, route, point) ? route : null;
        }

        private bool Wait(string info)
        {
            if (task.Info != info)
            {
                task.Info = info;
                Debug.Log($"[Deck Tweaks] {stand?.Name}: {info}.");
            }
            return false;
        }

        internal bool TryReserve()
        {
            if (stand == null && GameTime.simulationTime >= checkStandAt)
            {
                checkStandAt = GameTime.simulationTime + .5;
                stand = RecoveryParking.ReserveLaunch(task, requestedStand);
            }
            return stand != null;
        }

        public override void onEnter()
        {
            task.Vehicle._flightDeckState = nameof(StandTaxi);
            task._forceRecoveryPhase = FlightDeckTask.ForceRecoveryPhase.LaunchDeck;
            task.Vehicle.transform.SetParent(task._flightDeck._baseObject.transform, true);
            task.Vehicle.SetCodeAnimsForTaxi();
            if (task.Vehicle is Aircraft plane) plane.ImmediateStartEngines();
            TryEnterStand();
        }

        private void TryEnterStand()
        {
            if (!TryReserve() || stand == null)
            {
                task.Info = "Waiting for a compatible parking stand";
                return;
            }
            requestedStand = null;
            if (TowHeading is float parkingYaw)
            {
                var vehicle = task.Vehicle;
                var start = task._flightDeck._baseObject.transform.InverseTransformPoint(vehicle.transform.TransformPoint(vehicle._obp._onGroundPivot));
                start.y = stand.TaxiTarget.y;
                var tow = stand.PlanTow(vehicle, start, stand.TaxiTarget, vehicle.transform.localEulerAngles.y, parkingYaw);
                if (!tow.HasValue) { stand.ReleaseLaunch(task); stand = null; return; }
                TowYaws = tow.Value.Yaws;
                _waypoints.AddRange(tow.Value.Points);
            }
            else if (stand.ElevatorBus is { } bus)
                _waypoints.AddRange(bus.Route(task.Vehicle.transform.localPosition, stand.TaxiTarget, tow: TowHeading.HasValue));
            else if (stand.Centerline is { } line)
                _waypoints.AddRange(line.Route(task.Vehicle.transform.localPosition, stand.TaxiTarget));
            else _waypoints.AddRange([stand.Junction, .. stand.Via, stand.TaxiTarget]);
            if (_waypoints.Count == 0) _waypoints.Add(stand.TaxiTarget);
            base.onEnter();
            legStart = task._flightDeck._baseObject.transform.InverseTransformPoint(task.Vehicle.transform.TransformPoint(task.Vehicle._obp._onGroundPivot));
            legStartYaw = task.Vehicle.transform.localEulerAngles.y;
            towSpeed = Mathf.Max(0.514444f, _motionController.CommandVelocity) / DeckClearance.MetersPerUnit;
            task.Vehicle._flightDeckState = nameof(StandTaxi);
            task.Info = "Taxiing · " + stand.Name;
        }

        public override void onFixedUpdate()
        {
            if (stand == null)
            {
                if (stage.held || !string.IsNullOrEmpty(requestedStand)) TryEnterStand();
                return;
            }
            if (TowHeading is float heading && _waypoints.Count > 0)
            {
                _motionController.CommandVelocity = 0;
                if (!DeckClearance.CanTow(task._flightDeck, this)) return;
                var pivot = task._flightDeck._baseObject.transform.InverseTransformPoint(
                    task.Vehicle.transform.TransformPoint(task.Vehicle._obp._onGroundPivot));
                var target = _waypoints[0];
                target.y = pivot.y;
                float legHeading = TowYaws![TowYaws.Count - _waypoints.Count];
                legStart.y = pivot.y;
                float distance = Vector3.Distance(legStart, target);
                float turn = Mathf.Abs(Mathf.DeltaAngle(legStartYaw, legHeading));
                float speed = Mathf.Min(towSpeed, distance * 25 / Mathf.Max(.01f, turn));
                var next = Vector3.MoveTowards(pivot, target, speed * GameTime.fixedDeltaTime);
                float fraction = distance > .00001f ? Mathf.Clamp01(Vector3.Distance(legStart, next) / distance) : 1;
                float yaw = Mathf.LerpAngle(legStartYaw, legHeading, fraction);
                var model = task.Vehicle.transform;
                model.localRotation = Quaternion.AngleAxis(Mathf.DeltaAngle(model.localEulerAngles.y, yaw), Vector3.up) * model.localRotation;
                _motionController.CommandHeading = yaw;
                model.localPosition += next - task._flightDeck._baseObject.transform.InverseTransformPoint(model.TransformPoint(task.Vehicle._obp._onGroundPivot));
                if (next == target)
                {
                    _waypoints.RemoveAt(0);
                    legStart = target;
                    legStartYaw = legHeading;
                }
            }
            else base.onFixedUpdate();
            if (!IsFinished) return;
            DeckClearance.ClearPassage(task._flightDeck, this);
            if (task._elevator._incomingObjects.Contains(task.Vehicle)) task._elevator.ReleaseObject(task.Vehicle);
            if (stage.held)
            {
                if (task.Info != "Parked · " + stand.Name && DeckClearance.FoldsRotors(task.Vehicle))
                {
                    task.Vehicle.PlayCodeAnim("Wings_Fold");
                    folded.GetOrCreateValue(task.Vehicle);
                }
                _motionController.CommandVelocity = 0;
                if (stand.ParkingHeading is float yaw) _motionController.CommandHeading = yaw;
                if (task.Info != "Parked · " + stand.Name)
                {
                    MarkArrived(task, "Parked · " + stand.Name);
                    Debug.Log($"[Deck Tweaks] {task.Vehicle.DisplayNameShort} parked at {stand.Name}.");
                }
            }
        }

        public override void onExit()
        {
            folded.Remove(task.Vehicle);
            stand?.ReleaseLaunch(task);
            if (!stage.held) active.Remove(task);
            base.onExit();
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(TaxiToLaunchPoint), "GetTaxiPath")]
    private static void JoinLaunchRoute(TaxiToLaunchPoint __instance)
    {
        var taxi = __instance;
        if (taxi._flightDeckTask._stateMachine.PreviousState is not StandTaxi { ExitPath: { } path })
        {
            if (taxi._flightDeckTask is LaunchTask launch && RecoveryParking.Enabled(launch._flightDeck) &&
                ChoosePadRoute(launch, taxi._waypoints) is { } detour)
            {
                if (taxi._waypoints.SequenceEqual(detour.Points) && DeckClearance.Reversing(taxi) == detour.Reverse) return;
                taxi._waypoints.Clear();
                taxi._waypoints.AddRange(detour.Points);
                SetGear(taxi, detour.Reverse);
            }
            return;
        }
        taxi._waypoints.Clear();
        taxi._waypoints.AddRange(path.Points);
        SetGear(taxi,path.Reverse[0]);
    }

    private static IEnumerable<LaunchPoint> SupportedPads(LaunchTask task)
    {
        var deck = task._flightDeck;
        foreach (var point in task._elevator._launchPoints.Select(i => deck._launchPoints.ElementAtOrDefault(i - 1))
            .Where(p => p != null).OrderBy(p => p._lastAssigned))
        {
            if (point == null || point.IsBusy || point.IsOccupied || point.IsBlockedByPoint) continue;
            var type = task.VehicleType;
            int loadoutIndex = task._ltp._loadoutIndex;
            string loadout = type._type == VehicleType.VTOL && loadoutIndex >= 0 && loadoutIndex < type._loadouts.Count
                ? type._loadouts[loadoutIndex].Name : "";
            if (!point._allowedTypes.Contains(type._type) ||
                !point.CheckSupport(type._fileName, type._unitRoles, type._isLarge, type._isVeryLarge, loadout)) continue;
            yield return point;
        }
    }

    private class PadRoute(List<Vector3> points, bool reverse)
    {
        public List<Vector3> Points { get; } = points;
        public bool Reverse { get; } = reverse;
    }

    private static PadRoute? ChoosePadRoute(LaunchTask launch, List<Vector3> native)
    {
        var deck = launch._flightDeck;
        var pad = launch._launchPoint;
        if (pad == null || native.Count == 0) return null;
        bool clear = TryPadRoute(launch, pad, native, launch._taxiRoute?.FirstOrDefault()?._isBackwards ?? false, out var original);
        bool leaveNearPadOpen = Held(launch) && deck.FlightDeckTasks.OfType<PendingLaunchTask>()
            .Any(p => p.LaunchCount > 0 && GroupId(p) == GroupId(launch));
        if (clear && !leaveNearPadOpen) return original;
        foreach (var alternative in SupportedPads(launch).OrderByDescending(p => (p._position - launch._elevator._position).sqrMagnitude))
        {
            if (alternative == pad || clear && (alternative._position - launch._elevator._position).sqrMagnitude <=
                (pad._position - launch._elevator._position).sqrMagnitude) continue;
            var lanes = deck.FindTaxiRoute(launch._elevator, alternative, false);
            if (lanes is not { Count: > 0 } || !TryPadRoute(launch, alternative, NativePath(lanes, alternative), lanes[0]._isBackwards, out var chosen)) continue;
            pad.ReleaseObject(launch.Vehicle);
            launch._launchPoint = alternative;
            launch._taxiRoute = lanes;
            launch._taxiQueueAllowed = lanes.Any(l => l._allowQueue);
            launch._taxiQueueClearance = lanes.Where(l => l._allowQueue).Select(l => l._queueClearance).DefaultIfEmpty().Max();
            alternative._incomingObjects.Add(launch.Vehicle);
            alternative._lastAssigned = GameTime.missionElapsedTime;
            alternative._serviceState = FlightDeckPoint.ServiceState.Launching;
            return chosen;
        }
        return clear ? original : null;
    }

    private static List<Vector3> NativePath(List<TaxiPath> lanes, LaunchPoint pad) =>
        lanes.SelectMany(l => l._to is TaxiPoint ? l._waypoints.Append(l._to._position) : l._waypoints).Append(pad._position).ToList();

    private static bool TryPadRoute(LaunchTask launch, LaunchPoint pad, List<Vector3> native, bool preferredReverse, out PadRoute? chosen)
    {
        var deck = launch._flightDeck;
        var line = RecoveryParking.Stands(deck).FirstOrDefault(s => s.Lift == launch._elevator && s.Centerline != null)?.Centerline;
        var vehicle = launch.Vehicle;
        var start = deck._baseObject.transform.InverseTransformPoint(vehicle.transform.TransformPoint(vehicle._obp._onGroundPivot));
        float yaw = (Quaternion.Inverse(deck._baseObject.transform.rotation) * vehicle.transform.rotation).eulerAngles.y;
        PadRoute? Check(List<Vector3> points)
        {
            foreach (bool reverse in new[] { preferredReverse, !preferredReverse })
                if (DeckClearance.RouteClear(deck, vehicle, start, yaw, points, finalHeading: pad._rotation, groundPivot: true, backwards: reverse))
                    return new([.. points], reverse);
            return null;
        }
        chosen = Check(native);
        if (chosen != null || line == null) return chosen != null;
        var projection = line.Project(start);
        projection.y = start.y;
        foreach (float distance in new[] { .075f, 0f })
        {
            var approach = Vector3.MoveTowards(projection, start, distance);
            chosen = Check([approach, .. line.Route(approach, pad._position)]);
            if (chosen != null) return true;
        }
        return false;
    }

    private static void SetGear(TaxiToLaunchPoint taxi, bool reverse)
    {
        taxi._isSlow = true;
        taxi._isBackwards = reverse;
        if (taxi._airVehicle is Aircraft plane) taxi._motionController = plane.SetTaxiPhysicsModel(taxi._flightDeckTask._flightDeck,reverse,true);
        else if (taxi._airVehicle is Helicopter helo) taxi._motionController = helo.SetTaxiPhysicsModel(taxi._flightDeckTask._flightDeck,reverse,true);
        taxi._motionController.CommandPosition = taxi._waypoints[0];
    }

    [HarmonyPrefix, HarmonyPatch(typeof(TaxiToLaunchPoint), nameof(TaxiToLaunchPoint.onFixedUpdate))]
    private static void SwitchExitGear(TaxiToLaunchPoint __instance)
    {
        var taxi = __instance;
        if (taxi._waypoints.Count == 0 || taxi._flightDeckTask._stateMachine.PreviousState is not StandTaxi { ExitPath: { } path }) return;
        int index = path.Points.Count - taxi._waypoints.Count;
        if (index >= 0 && path.Reverse[index] != taxi._isBackwards) SetGear(taxi,path.Reverse[index]);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(FlightDeck), nameof(FlightDeck.SaveTask))]
    private static void Save(IniHandler ini, string sectionName, FlightDeckTask task, int index)
    {
        if (task is PendingLaunchTask p && p.LaunchCount > 0 && Order(p) == DeckOrder.FlightDeck)
            ini.Data[sectionName][$"PendingLaunchTask{index - 1}"] += ",DeckTweaksFlightDeck,DeckGroup=" + GroupId(p).ToString("N");
        if (task is LaunchTask launch && active.TryGetValue(launch, out var stage))
            ini.Data[sectionName]["DeckTweaksStage" + launch.Vehicle.UniqueID] =
                (stage.taxi != null && launch._stateMachine.CurrentState == stage.taxi ? stage.taxi.Record : stage.held ? "hold|" : "release|")
                + "|" + stage.groupId.ToString("N");
    }

    [HarmonyPrefix, HarmonyPatch(typeof(FlightDeck), nameof(FlightDeck.LoadStateFromFile))]
    private static void BeforeLoad(IniHandler ini, string sectionName, out Dictionary<string, string>? __state)
    {
        __state = restoring;
        ini.Data.TryGetValue(sectionName, out restoring);
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(FlightDeck), nameof(FlightDeck.LoadStateFromFile))]
    private static void AfterLoad(Dictionary<string, string>? __state) => restoring = __state;
}
