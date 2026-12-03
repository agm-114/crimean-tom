using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using SeapowerUI.ViewModels;
using DeckTweaks.Preparation;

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
    [ThreadStatic] private static Dictionary<string, string>? restoring;
    private bool held = true;
    private bool arrived, onLift;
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

    [HarmonyPostfix, HarmonyPatch(typeof(FlightDeckTask), nameof(FlightDeckTask.fixedTickStateMachine))]
    private static void UpdateElevatorCount(FlightDeckTask __instance)
    {
        if (__instance is not LaunchTask task || !active.TryGetValue(task, out var stage) || !stage.held) return;
        bool onLift = !stage.arrived && ElevatorPlatform.OnPlatform(task);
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
        if (saved != null && !saved.StartsWith("hold|", StringComparison.Ordinal)) return;
        var states = transitions(task._stateMachine);
        if (states.Keys.OfType<OffsetAtLaunchPoint>().FirstOrDefault() is not { } offset) return;
        var exits = states[offset];
        int index = exits.FindIndex(t => t.To is PreFlightAnim);
        if (index < 0) return;
        LaunchStaging stage = new() { groupId = group == Guid.Empty ? Guid.NewGuid() : group };
        active.Add(task, stage);
        var takeoff = exits[index];
        exits[index] = new(takeoff.To, () =>
        {
            if (!takeoff.Condition()) return false;
            if (stage.held && !stage.arrived) MarkArrived(task, "Holding at " + task._launchPoint._sectionName);
            return !stage.held;
        });
        stage.release = new("Launch", null, new DelegateCommand(_ => stage.Release(task)));
        task.Commands.Add(stage.release);
    }

    private void Release(LaunchTask task)
    {
        held = false;
        active.Remove(task);
        task.Commands.Remove(release);
        task.FlightDeckTaskLabel = "Launching";
        task.Info = "Awaiting launch";
    }

    [HarmonyPostfix, HarmonyPatch(typeof(FlightDeck), nameof(FlightDeck.SaveTask))]
    private static void Save(IniHandler ini, string sectionName, FlightDeckTask task, int index)
    {
        if (task is PendingLaunchTask p && p.LaunchCount > 0 && Order(p) == DeckOrder.FlightDeck)
            ini.Data[sectionName][$"PendingLaunchTask{index - 1}"] += ",DeckTweaksFlightDeck,DeckGroup=" + GroupId(p).ToString("N");
        if (task is LaunchTask launch && active.TryGetValue(launch, out var stage))
            ini.Data[sectionName]["DeckTweaksStage" + launch.Vehicle.UniqueID] = "hold||" + stage.groupId.ToString("N");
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
