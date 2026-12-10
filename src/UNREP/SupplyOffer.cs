namespace UNREP;

internal class SupplyOffer(SupplyStock source, SupplyStock delivery, double price)
{
    internal SupplyStock Source { get; } = source;
    internal SupplyStock Delivery { get; } = delivery;
    internal double UnitsAvailable(double balance) => !Source.IsAmmoPool ? balance :
        (double)decimal.Floor((decimal)balance / (decimal)price);

    internal double Move(SupplyStock destination, double requested)
    {
        double units = Math.Min(requested, Math.Min(destination.Free, UnitsAvailable(Source.Withdrawable)));
        if (Delivery.Whole) units = Math.Floor(units);
        if (units <= 0) return 0;
        Source.Change(!Source.IsAmmoPool ? -units : -(double)((decimal)units * (decimal)price));
        destination.Change(units);
        return units;
    }

    internal static IEnumerable<SupplyOffer> Match(List<SupplyStock> sources, List<SupplyStock> destinations,
        Func<string, string> category)
    {
        var direct = sources.Where(s => s.CanChange && !s.IsAmmoPool)
            .ToLookup(s => s.Key, StringComparer.OrdinalIgnoreCase);
        var pools = sources.Where(s => s.IsAmmoPool).ToDictionary(s => s.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var group in destinations.Where(s => s.CanChange && !s.IsAmmoPool)
            .GroupBy(s => s.Key, StringComparer.OrdinalIgnoreCase))
        {
            var destination = group.First();
            var exact = direct[group.Key];
            var fixedCargo = exact.Where(s => s.IsFixedCargo).ToArray();
            if (fixedCargo.Length > 0)
                yield return new(SupplyStock.Stack(fixedCargo), destination, 1);
            else if (pools.Count > 0 && group.Key.StartsWith("ammo/", StringComparison.OrdinalIgnoreCase) &&
                group.FirstOrDefault(s => s.RoundPrice is >= 1e-9f and <= int.MaxValue) is { } round &&
                pools.TryGetValue(category(group.Key[5..]), out var pool))
                yield return new(pool, round, (double)(decimal)round.RoundPrice);
            else if (exact.Any())
                yield return new(SupplyStock.Stack(exact.ToArray()), destination, 1);
        }
    }
}
