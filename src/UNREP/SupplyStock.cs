using System.ComponentModel;

namespace UNREP;

internal class SupplyStock(string key, string category, string name, string location, string unit,
    Func<double> current, Func<double> capacity, Action<double>? change = null, Func<bool>? usable = null,
    bool showWhenEmpty = false) : INotifyPropertyChanged
{
    internal string Key { get; } = key;
    public string Category { get; } = category;
    public string Name { get; } = name;
    public bool IsSummary => this is InventorySummary;
    public object ItemLabel { get; internal set; } = name;
    public virtual string Location { get; } = location;
    internal bool LabelIsLocation { get; set; }
    public string LocationLabel => LabelIsLocation ? "" : Location;
    public string Unit { get; } = unit;
    internal double Current => Math.Max(0, current());
    internal double Capacity => Math.Max(0, capacity());
    internal double Free => Math.Max(0, Capacity - Current);
    internal bool Whole => Unit == "units";
    internal bool CanChange => change != null;
    internal bool ReceiveOnly { get; set; }
    internal bool IsFixedCargo { get; set; }
    internal float RoundPrice { get; set; }
    internal bool IsAmmoPool { get; set; }
    internal bool IsFuelCargo { get; set; }
    private bool ShowWhenEmpty => showWhenEmpty;
    internal Func<bool>? IsEnabled { get; set; }
    internal bool Enabled => IsEnabled?.Invoke() ?? true;
    internal bool Visible => Enabled && (Current > 0 || ShowWhenEmpty);
    internal bool Transferable => Enabled && change != null && double.IsFinite(Current)
        && double.IsFinite(Capacity) && (usable?.Invoke() ?? true);
    public virtual string Amount => double.IsNaN(Capacity) ? $"{Current:N0} {Unit}" : $"{Current:N0} / {Capacity:N0} {Unit}";
    public string Handling => change == null ? "Inventory only" : !Transferable ? "Unavailable" : ReceiveOnly ? "Receive only" : "Transferable";
    internal Func<double>? RatePerHour { get; set; }
    public virtual string Rate => RatePerHour?.Invoke() is double value ? $"{value:+#,0.##;-#,0.##;0} {Unit}/h" : "";
    internal Func<double>? Minimum { get; set; }
    public virtual string Retained => Minimum?.Invoke() is double value && value > 0 ? $"{value:#,0.#########} {Unit}" : "";
    internal void Change(double amount) => change!(amount);
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));

    internal static SupplyStock Stack(SupplyStock[] bins)
    {
        if (bins.Length == 1) return bins[0];
        var first = bins[0];
        var withdrawalOrder = bins.Any(bin => bin.IsFuelCargo)
            ? bins.OrderByDescending(bin => bin.IsFuelCargo).ToArray() : bins;
        void Change(double amount)
        {
            double remaining = Math.Abs(amount);
            var order = amount < 0 ? withdrawalOrder : bins;
            foreach (var bin in order.Where(bin => bin.Transferable))
            {
                double part = Math.Min(remaining, amount < 0 ? bin.Withdrawable : bin.Free);
                if (first.Whole) part = Math.Floor(part);
                if (part <= 0) continue;
                bin.Change(amount < 0 ? -part : part);
                remaining -= part;
                if (remaining <= 0) break;
            }
        }
        return new(first.Key, first.Category, first.Name,
            string.Join(", ", bins.Select(bin => bin.Location).Distinct()), first.Unit,
            () => bins.Sum(bin => bin.Current), () => bins.Sum(bin => bin.Capacity),
            first.CanChange ? Change : null, () => bins.Any(bin => bin.Transferable), bins.Any(bin => bin.ShowWhenEmpty))
        {
            Members = bins,
            IsFixedCargo = bins.All(bin => bin.IsFixedCargo),
            IsEnabled = () => bins.Any(bin => bin.Enabled),
            RatePerHour = bins.Any(bin => bin.RatePerHour != null) ? () => bins.Sum(bin => bin.RatePerHour?.Invoke() ?? 0) : null
        };
    }

    private SupplyStock[]? Members { get; set; }
    internal double Withdrawable => Members?.Sum(bin => bin.Withdrawable)
        ?? (Transferable && !ReceiveOnly ? Current : 0);
}
