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
    private static readonly AccessTools.FieldRef<StateMachine, Dictionary<IState, List<StateMachine.Transition>>> transitions =
        AccessTools.FieldRefAccess<StateMachine, Dictionary<IState, List<StateMachine.Transition>>>("_transitions");
    [ThreadStatic] private static PendingLaunchTask? spawning;
    [ThreadStatic] internal static LaunchTask? ChoosingPoint;
    [ThreadStatic] private static Dictionary<string, string>? restoring;
    private bool held = true;
    private bool arrived;
    private StandTaxi? taxi;
    private ContextMenuItem? release;
    private Guid groupId;

    internal static Guid GroupId(FlightDeckTask task) => task switch
    {
        PendingLaunchTask p when pending.TryGetValue(p, out var stage) => stage.groupId,
        LaunchTask l when active.TryGetValue(l, out var stage) && stage.held => stage.groupId,
        _ => Guid.Empty
    };

    internal static FlightDeckTask[] Group(FlightDeckTask task)
    {
        Guid id = GroupId(task);
        return id == Guid.Empty ? [] : task._flightDeck.FlightDeckTasks.Where(t => GroupId(t) == id).ToArray();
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
    internal static bool AtDestination(LaunchTask task) => active.TryGetValue(task, out var stage) && stage.arrived;

    private static void MarkArrived(LaunchTask task, string location)
    {
        if (active.TryGetValue(task, out var stage)) stage.arrived = true;
        task.Info = location;
        task.FlightDeckTaskLabel = "On flight deck";
        var leader = Group(task).OfType<LaunchTask>().FirstOrDefault();
        if (leader != null && leader != task) leader.NotifyPropertyChanged(nameof(FlightDeckTask.FlightDeckTaskLabel));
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
        foreach (var member in members) member.NotifyPropertyChanged(nameof(FlightDeckTask.FlightDeckTaskLabel));
    }

    [HarmonyPrefix, HarmonyPatch(typeof(FlightDeckTask), nameof(FlightDeckTask.fixedTickStateMachine))]
    private static void BeforeTick(FlightDeckTask __instance, out LaunchTask? __state)
    {
        __state = ChoosingPoint;
        ChoosingPoint = __instance is LaunchTask launch && active.TryGetValue(launch, out _) ? launch : null;
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(FlightDeckTask), nameof(FlightDeckTask.fixedTickStateMachine))]
    private static void AfterTick(LaunchTask? __state) => ChoosingPoint = __state;

    [HarmonyPrefix, HarmonyPatch(typeof(HandlePendingLaunchTask), nameof(HandlePendingLaunchTask.onUpdate))]
    private static void BeforeSpawn(PendingLaunchTask ____launchTask, out PendingLaunchTask? __state)
    {
        __state = spawning;
        spawning = Order(____launchTask) == DeckOrder.FlightDeck ? ____launchTask : null;
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(HandlePendingLaunchTask), nameof(HandlePendingLaunchTask.onUpdate))]
    private static void AfterSpawn(PendingLaunchTask? __state) => spawning = __state;

    internal static bool NeedsDifferentLift(Elevator lift) => spawning is { } task && task._flightDeck == lift._flightDeck &&
        RecoveryParking.Enabled(task._flightDeck) && !RecoveryParking.HasSpace(lift, task.VehicleType) &&
        task._flightDeck._elevators.Any(other => other != lift && !other.IsBusy && RecoveryParking.HasSpace(other, task.VehicleType)
            && other.getLaunchPoint(task.VehicleType, false, task._loadoutIndex) != null);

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

    private class StandTaxi(LaunchTask task, LaunchStaging stage, string? saved) : Taxi(task, isSlow: true)
    {
        private RecoveryParking.Stand? stand;
        private string? requestedStand = saved?.Split('|').ElementAtOrDefault(1);
        internal string Record => (stage.held ? "hold|" : "release|") + (stand?.Name ?? requestedStand);
        internal StandExit? ExitPath { get; private set; }
        private double nextCheck;
        internal bool CanDepart
        {
            get
            {
                if (stage.held || stand == null || !IsFinished || GameTime.simulationTime < nextCheck) return false;
                nextCheck = GameTime.simulationTime + 1;
                var deck = task._flightDeck;
                var peers = RecoveryParking.Stands(deck).Where(s => s.Zone == stand.Zone && s != stand);
                bool blockedLane = peers.Any(s => s.Number > stand.Number && !s.Available);
                if (peers.Any(s => s.Number > stand.Number && s.Unloading && s.Owner != null &&
                    deck.FlightDeckTasks.OfType<LaunchTask>().Any(l => l.Vehicle == s.Owner &&
                        l._stateMachine.CurrentState is StandTaxi higher && higher.nextCheck == 0)))
                    return Wait("Waiting for parking sequence");
                if (deck.FlightDeckTasks.OfType<LaunchTask>().Any(l => l != task &&
                    l._stateMachine.CurrentState is TaxiToLaunchPoint && l._stateMachine.PreviousState is StandTaxi t &&
                    t.stand?.Zone == stand.Zone)) return Wait("Waiting for departing aircraft");

                bool compatible = false;
                foreach (int index in task._elevator._launchPoints)
                {
                    var point = deck._launchPoints.Find(p => p._sectionName == $"LaunchPoint{index}");
                    if (point == null || point.IsBusy || point.IsOccupied || point.IsBlockedByPoint) continue;
                    var type = task.VehicleType;
                    int loadoutIndex = task._ltp._loadoutIndex;
                    string loadout = type._type == VehicleType.VTOL && loadoutIndex >= 0 && loadoutIndex < type._loadouts.Count
                        ? type._loadouts[loadoutIndex].Name : "";
                    if (!point._allowedTypes.Contains(type._type) ||
                        !point.CheckSupport(type._fileName, type._unitRoles, type._isLarge, type._isVeryLarge, loadout)) continue;
                    compatible = true;
                    var native = deck.FindTaxiRoute(task._elevator, point, false);
                    if (native == null || native.Count == 0) continue;
                    ExitPath = ClearExit(stand, point, native, blockedLane);
                    if (ExitPath == null) continue;
                    task.Info = "Taxiing to " + point._sectionName;
                    Debug.Log($"[Deck Tweaks] {stand.Name} to {point._sectionName}: {(ExitPath.Shortcut ? "shortcut" : "parking lane")}.");
                    task._launchPoint = point;
                    task._taxiRoute = native;
                    point._lastAssigned = GameTime.missionElapsedTime;
                    if (!point._incomingObjects.Contains(task.Vehicle)) point._incomingObjects.Add(task.Vehicle);
                    point._serviceState = FlightDeckPoint.ServiceState.Launching;
                    return true;
                }
                return Wait(!compatible ? "Waiting for compatible launch point" : blockedLane
                    ? "Waiting for parking lane or clear shortcut" : "Waiting for clear taxi route");
            }
        }

        private StandExit? ClearExit(RecoveryParking.Stand origin, LaunchPoint point, List<TaxiPath> native, bool blockedLane)
        {
            if (origin.Centerline is { } line)
            {
                var direct = new StandExit(false);
                direct.Points.AddRange(line.Route(origin.TaxiTarget, point._position));
                if (direct.Points.Count == 0 || blockedLane) return null;
                direct.Reverse.AddRange(Enumerable.Repeat(false, direct.Points.Count));
                return DeckClearance.ExitClear(task, direct) ? direct : null;
            }
            if (origin.Exits.TryGetValue(point._sectionName + "At" + Mathf.RoundToInt(origin.Heading), out var routes))
                return routes.FirstOrDefault(r => (!blockedLane || r.Shortcut) && DeckClearance.ExitClear(task, r));
            if (blockedLane) return null;
            var route = new StandExit(false);
            route.Points.AddRange(origin.Via.AsEnumerable().Reverse());
            route.Points.Add(origin.Junction);
            var lane = native.SelectMany(p => p._to is TaxiPoint ? p._waypoints.Append(p._to._position) : p._waypoints)
                .Append(point._position).ToList();
            int join = Enumerable.Range(0, lane.Count).OrderBy(i => (lane[i] - origin.Junction).sqrMagnitude).First();
            route.Points.AddRange(lane.Skip(join));
            route.Reverse.AddRange(Enumerable.Repeat(false, route.Points.Count));
            return DeckClearance.ExitClear(task, route) ? route : null;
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
            stand ??= RecoveryParking.ReserveLaunch(task, requestedStand);
            if (stand != null) return true;
            var message = $"No free compatible stand from {task._elevator._sectionName}";
            if (task.Info != message)
            {
                task.Info = message;
                Debug.Log($"[Deck Tweaks] {task.Vehicle.DisplayNameShort}: {message}.");
            }
            return false;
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
            if (stand.ElevatorBus is { } bus)
                _waypoints.AddRange(bus.Route(task.Vehicle.transform.localPosition, stand.TaxiTarget));
            else if (stand.Centerline is { } line)
                _waypoints.AddRange(line.Route(task.Vehicle.transform.localPosition, stand.TaxiTarget));
            else _waypoints.AddRange([stand.Junction, .. stand.Via, stand.TaxiTarget]);
            if (_waypoints.Count == 0) _waypoints.Add(stand.TaxiTarget);
            base.onEnter();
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
            base.onFixedUpdate();
            if (!IsFinished) return;
            if (task._elevator._incomingObjects.Contains(task.Vehicle)) task._elevator.ReleaseObject(task.Vehicle);
            if (stage.held)
            {
                if (task.Info != "Parked · " + stand.Name && DeckClearance.FoldsRotors(task.Vehicle)) task.Vehicle.PlayCodeAnim("Wings_Fold");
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
            stand?.ReleaseLaunch(task);
            active.Remove(task);
            base.onExit();
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(TaxiToLaunchPoint), "GetTaxiPath")]
    private static void JoinLaunchRoute(TaxiToLaunchPoint __instance)
    {
        var taxi = __instance;
        if (taxi._flightDeckTask._stateMachine.PreviousState is not StandTaxi { ExitPath: { } path }) return;
        taxi._waypoints.Clear();
        taxi._waypoints.AddRange(path.Points);
        SetGear(taxi,path.Reverse[0]);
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
