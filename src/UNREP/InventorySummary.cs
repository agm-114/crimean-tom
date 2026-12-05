namespace UNREP;

internal class InventorySummary(string key, string name, SupplyStock[] children, bool byLocation = false)
    : SupplyStock(key, "", name, "", "", () => 0, () => 0)
{
    internal SupplyStock[] Children { get; } = children;
    internal bool ByLocation { get; } = byLocation;
    internal SupplyStock[] Stocks { get; } = children.SelectMany(child =>
        child is InventorySummary summary ? summary.Stocks : new[] { child }).ToArray();
    private IEnumerable<SupplyStock> VisibleStocks => Stocks.Where(stock => stock.Visible);

    public override string Location => VisibleStocks.Select(row => row.Location).Distinct().ToArray() switch
    {
        [] => "",
        [var location] => location,
        var locations => $"{locations.Length} locations"
    };

    private string Totals(Func<IGrouping<string, SupplyStock>, string> format) =>
        string.Join("\n", VisibleStocks.GroupBy(stock => stock.Unit).Select(format).Where(label => label.Length > 0));

    public override string Amount => Totals(rows =>
    {
        double amount = rows.Sum(row => row.Current), capacity = rows.Sum(row => row.Capacity);
        return double.IsNaN(capacity) ? $"{amount:N0} {rows.Key}" : $"{amount:N0} / {capacity:N0} {rows.Key}";
    });
    public override string Rate => Totals(rows =>
    {
        double rate = rows.Sum(row => row.RatePerHour?.Invoke() ?? 0);
        return rate == 0 ? "" : $"{rate:+#,0.##;-#,0.##} {rows.Key}/h";
    });
    public override string Retained => Totals(rows =>
    {
        double value = rows.Where(row => row.CanChange).GroupBy(row => row.Key).Sum(g => g.First().Minimum?.Invoke() ?? 0);
        return value > 0 ? $"{value:#,0.#########} {rows.Key}" : "";
    });

    internal static InventorySummary[] Sections(IEnumerable<SupplyStock> stocks)
    {
        var groups = stocks.ToLookup(SupplyLabels.InventoryGroup);
        List<InventorySummary> sections = [];
        foreach (var group in new[] { SupplyGroup.Fuel, SupplyGroup.Supplies, SupplyGroup.Missiles, SupplyGroup.Ballistic, SupplyGroup.Misc })
        {
            var entries = Items(group);
            if (group == SupplyGroup.Misc && groups.Contains(SupplyGroup.Chaff))
                entries.Add(new InventorySummary("Misc/Chaff", "Chaff", Items(SupplyGroup.Chaff).ToArray()));
            if (entries.Count > 0) sections.Add(new(group.ToString(), group.ToString(), entries.ToArray()));
        }
        return sections.ToArray();

        List<SupplyStock> Items(SupplyGroup group)
        {
            List<SupplyStock> entries = [];
            foreach (var item in groups[group].GroupBy(row => (Reference: row.Key.StartsWith("mounted/", StringComparison.Ordinal)
                ? "ammo/" + row.Key.Substring(8) : row.Key, row.Name, row.Unit)))
            {
                var bins = item.ToArray();
                entries.Add(bins.Length == 1 ? bins[0] : new InventorySummary($"{group}/{item.Key.Reference}/{item.Key.Name}",
                    item.Key.Name, bins, byLocation: true));
            }
            return entries;
        }
    }
}
