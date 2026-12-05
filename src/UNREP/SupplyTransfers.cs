using System.ComponentModel;
using SeaPower;
using UnityEngine;

namespace UNREP;

internal class UnrepSupply(SupplyTransfer job, SupplyStock stock) : INotifyPropertyChanged
{
    internal SupplyStock Stock { get; } = stock;
    internal double Delivered { get; set; }
    public bool Enabled { get; set; } = true;
    public int Priority => job.Supplies.IndexOf(this) + 1;
    public string Item => Stock.Name;
    public string Amount => $"{(Enabled ? Available : 0):N0} {Stock.Unit}";
    public string DeliveredAmount => $"{Delivered:N0} {Stock.Unit}";
    internal double Space => Math.Max(0, SupplyInventory.Transferable(job.Target, Stock.Key).Sum(item => item.Free)
        - VertrepOperation.IncomingCargo(job.Target, Stock.Key));
    internal double Available => Math.Min(SupplyPolicy.Available(job.Source, Stock), Space);
    internal bool Runnable => Enabled && Stock.Transferable && Available >= (Stock.Whole ? 1 : 0.001);
    public string Status => !Enabled ? "Disabled" : !Stock.Transferable ? "Unavailable"
        : SupplyPolicy.Available(job.Source, Stock) < (Stock.Whole ? 1 : 0.001) ? "Minimum reached"
        : Space < (Stock.Whole ? 1 : 0.001) ? "Receiver full"
        : job.Current == this ? "Transferring" : "Ready";
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Refresh() => PropertyChanged?.Invoke(this, new(""));
}

// One station visit serves the receiver's ordered supply plan.
internal class SupplyTransfer(Vessel source, Vessel target)
{
    internal Vessel Source { get; } = source;
    internal Vessel Target { get; } = target;
    internal List<UnrepSupply> Supplies { get; } = [];
    internal AlongsideStation? Station { get; private set; }
    internal UnrepSupply? Current { get; private set; }
    internal bool Finished { get; private set; } = true;
    internal bool HasRun { get; private set; }
    private double? orderedFuelKg;
    private bool ending;
    private string outcome = "Complete";
    private double credit;
    // Ignore residual drift after an all-stop order. Use measured speed, not the telegraph.
    private const float MinimumUnderwayKnots = 0.5f;
    public string State { get; private set; } = "Ready";
    internal void SyncSupplies()
    {
        Supplies.RemoveAll(plan => !plan.Stock.Enabled);
        var keys = SupplyInventory.Read(Target).Where(stock => stock.CanChange).Select(stock => stock.Key).ToHashSet();
        var stocks = SupplyInventory.Read(Source).Where(stock => stock.CanChange && keys.Contains(stock.Key))
            .GroupBy(stock => stock.Key).Select(group => SupplyStock.Stack(group.ToArray()));
        foreach (var stock in stocks)
            if (!Supplies.Any(plan => plan.Stock.Key == stock.Key)) Supplies.Add(new(this, stock));
    }
    internal void Queue(double? fuelKg)
    {
        orderedFuelKg = fuelKg;
        Finished = ending = false;
        HasRun = true;
        Station = null;
        Current = null;
        credit = 0;
        outcome = "Complete";
        Supplies.ForEach(plan => plan.Delivered = 0);
        State = "Queued";
    }
    internal void Cancel()
    {
        if (Finished) return;
        ending = true;
        Station?.Hose?.ReturnAlongGuide();
        outcome = "Cancelled";
        if (Station == null) { Finished = true; State = outcome; }
    }
    internal void Release() { Station?.Release(); Current = null; Finished = true; }
    internal void MoveSupply(UnrepSupply supply, int direction) => SupplyTransfers.Move(Supplies, supply, direction);
    internal void Update(double seconds)
    {
        if (Finished) return;
        if (!SupplyPolicy.For(Source).Unrep) Cancel();
        if (Finished) return;
        if (!SupplyTransfers.Available(Source) || !SupplyTransfers.Available(Target) || Source._taskforce != Target._taskforce)
        { Release(); State = "Ship unavailable"; return; }
        var plan = Supplies.FirstOrDefault(item => item.Runnable && RemainingOrder(item) > 0.000001);
        if (!ending && plan == null)
        {
            ending = true;
            outcome = orderedFuelKg is double kg && !Supplies.Any(item => item.Stock.Key == "fuel" && item.Delivered >= kg - 0.000001)
                ? "Fuel order unfilled" : "Complete";
        }
        bool supplierUnderway = Source._velocityInKnots >= MinimumUnderwayKnots;
        if (!ending && !supplierUnderway && (Station?.Side ?? 0) == 0) { Wait("Waiting for supplier to get underway"); return; }
        Station ??= new(this);
        if (Station.Hose?.BrokeAway == true) { ending = true; outcome = "Hose parted"; }
        bool returning = ending && Station.Hose?.ReturnAlongGuide() == false;
        bool onStation = Station.Update(ending && !returning, seconds);
        if (Station.Released)
        {
            Release();
            State = ending && !Station.Failed ? outcome : Station.State;
            if (State == "Complete" && Supplies.Any(item => item.Delivered > 0)) MissionReplenishment.Completed(this);
            return;
        }
        if (returning) { Wait("Recovering fuel hose"); return; }
        if (!ending && Station.Side != 0 && (!supplierUnderway || Target._velocityInKnots < MinimumUnderwayKnots))
        {
            Station.Hose?.ReturnAlongGuide();
            Wait(supplierUnderway ? "Waiting for receiver to get underway" : "Waiting for supplier to get underway");
            return;
        }
        if (!onStation || ending || plan == null) { Wait(Station.State); return; }
        string blocked = SupplyTransfers.Blocked(Source, Target);
        if (blocked.Length > 0) { Wait(blocked); return; }
        if (Current != plan) credit = 0;
        var stock = plan.Stock;
        int lines = 1;
        if (Station.Hose is { } hose)
        {
            if (stock.Category != "Fuel") hose.ReturnAlongGuide();
            else if ((lines = hose.Connect()) == 0) { Wait("Connecting fuel hose"); return; }
        }
        Current = plan;
        double rate = stock.Unit == "kg" ? SupplySettings.KgPerSecond
            : stock.Unit == "points" ? SupplySettings.PointsPerSecond : SupplySettings.ItemsPerSecond;
        credit += seconds * rate * lines;
        // Native point stores are floats. Sub-point frame increments can round away on a large carrier.
        double budget = stock.Unit == "points" ? Math.Floor(credit) : credit;
        double moved = Math.Min(budget, Math.Min(plan.Available, RemainingOrder(plan)));
        if (stock.Whole) moved = Math.Floor(moved);
        foreach (var destination in SupplyInventory.Transferable(Target, stock.Key))
        {
            double part = Math.Min(moved, destination.Free);
            if (stock.Whole) part = Math.Floor(part);
            if (part <= 0) continue;
            stock.Change(-part);
            destination.Change(part);
            plan.Delivered += part;
            credit -= part;
            moved -= part;
        }
        if (!plan.Runnable) { Current = null; credit = 0; }
        State = lines > 1 ? $"Transferring {stock.Name} ({lines} hoses)" : $"Transferring {stock.Name}";
    }
    private double RemainingOrder(UnrepSupply item)
    {
        if (orderedFuelKg is not double kg) return double.PositiveInfinity;
        return item.Stock.Key == "fuel" ? kg - item.Delivered : 0;
    }

    private void Wait(string reason)
    {
        Current = null;
        credit = 0;
        State = reason;
    }
}

internal static class SupplyTransfers
{
    internal static readonly List<SupplyTransfer> Jobs = [];
    private static float previous = float.NaN;
    private static ObjectsManager? world;
    internal static bool Available(Vessel? ship) => ship != null && ship._obp != null && !ship.IsDestroyed
        && ship.IsPlayerUnit && ship.AcceptsOrdersFromPlayer;
    internal static string Blocked(Vessel source, Vessel target)
    {
        if (!source.SupplyAllowed.Value || !target.SupplyAllowed.Value) return "Supply disabled";
        if (Vector3.Distance(source.transform.position, target.transform.position) > SupplySettings.RangeNm * 27.559496)
            return "Waiting for range";
        if (Math.Abs(source._velocityInKnots) > SupplySettings.MaxSpeed || Math.Abs(target._velocityInKnots) > SupplySettings.MaxSpeed)
            return "Waiting for speed";
        return "";
    }
    internal static SupplyTransfer Plan(Vessel source, Vessel target)
    {
        var plan = Jobs.FirstOrDefault(job => job.Source == source && job.Target == target);
        if (plan == null) { plan = new(source, target); Jobs.Add(plan); }
        plan.SyncSupplies();
        return plan;
    }
    internal static string QueueBlocked(SupplyTransfer job)
    {
        if (!Available(job.Source) || !Available(job.Target) || job.Source == job.Target || job.Source._taskforce != job.Target._taskforce)
            return "Ship unavailable";
        if (!SupplyPolicy.For(job.Source).Unrep) return "UNREP disabled";
        if (job.Source.IsFormationWingman) return "Supplier must lead formation";
        if (!job.Source.SupplyAllowed.Value || !job.Target.SupplyAllowed.Value) return "Supply disabled";
        if (!SupplySettings.AllowConcurrentUnrepAndVertrep
            && (VertrepOperation.Uses(job.Source) || VertrepOperation.Uses(job.Target))) return "Ship busy with VERTREP";
        if (Jobs.Any(other => other != job && !other.Finished
            && (other.Target == job.Source || other.Source == job.Target || other.Target == job.Target))) return "Ship busy with UNREP";
        return job.Supplies.Any(plan => plan.Runnable) ? "" : "No enabled transfers available";
    }
    internal static string Queue(SupplyTransfer job, double? fuelKg = null)
    {
        if (!job.Finished) return "Already queued";
        string blocked = QueueBlocked(job);
        if (blocked.Length > 0) return blocked;
        Jobs.Remove(job);
        Jobs.Add(job);
        job.Queue(fuelKg);
        return "Ship queued";
    }
    internal static void Move<T>(List<T> items, T item, int direction, Func<T, bool>? included = null)
    {
        var queue = included == null ? items : items.Where(included).ToList();
        int index = queue.IndexOf(item), next = index + direction;
        if (index < 0 || next < 0 || next >= queue.Count) return;
        int first = included == null ? index : items.IndexOf(item);
        int second = included == null ? next : items.IndexOf(queue[next]);
        (items[first], items[second]) = (items[second], items[first]);
    }
    internal static void MoveShip(SupplyTransfer job, int direction) =>
        Move(Jobs, job, direction, item => item.Source == job.Source && !item.Finished);
    internal static void Update()
    {
        var current = Singleton<ObjectsManager>.InstanceExists() ? Singleton<ObjectsManager>.Instance : null;
        float now = GameTime.missionSessionTime;
        if (world != current || current == null || !float.IsNaN(previous) && now < previous)
        { foreach (var job in Jobs) job.Release(); Jobs.Clear(); VertrepOperation.Clear(); SupplySpeedLimits.Update(); world = current; previous = now; return; }
        double seconds = float.IsNaN(previous) ? 0 : Math.Max(0, now - previous);
        previous = now;
        if (seconds > 0) MissionReplenishment.QueueOrders();
        foreach (var job in Jobs) job.Update(seconds);
        VertrepOperation.Update(seconds);
        SupplySpeedLimits.Update();
    }
}
