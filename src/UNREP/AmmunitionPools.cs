using System.Globalization;
using System.Runtime.CompilerServices;
using SeaPower;

namespace UNREP;

internal static class AmmunitionPools
{
    private const string Section = "UNREPAmmoPools";
    private static readonly Dictionary<string, string> StockCategories = ReadCatalog();
    private static readonly Dictionary<string, string> Categories = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, string> ReadCatalog()
    {
        using var reader = new StreamReader(typeof(AmmunitionPools).Assembly.GetManifestResourceStream("UNREP.ammunition-pools.txt")!);
        Dictionary<string, string> categories = new(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is string line)
        {
            var fields = line.Split('=');
            foreach (string reference in fields[1].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                categories.Add(reference, fields[0]);
        }
        return categories;
    }

    internal static string Category(string reference)
    {
        if (Categories.TryGetValue(reference, out string category)) return category;
        var ini = Utils.openIniFile("/ammunition", "/" + reference + ".ini", logErrors: false);
        string fallback = StockCategories.GetValueOrDefault(reference) ?? "";
        return Categories[reference] = ini?.readValue("General", "UNREPAmmoPool", fallback)?.Trim() ?? fallback;
    }
    private static readonly ConditionalWeakTable<Vessel, List<SupplyStock>> Ships = new();
    internal static List<SupplyStock> For(Vessel ship) => Ships.GetValue(ship, vessel =>
    {
        List<SupplyStock> pools = [];
        var ini = vessel.VP.Simple?._ini;
        if (ini == null || !ini.doesSectionExist(Section)) return pools;
        foreach (string name in ini.GetAllKeysOfSection(Section))
        {
            if (!int.TryParse(ini.readValue(Section, name, ""), out int capacity) || capacity <= 0)
            {
                UnityEngine.Debug.LogWarning($"[UNREP] Invalid ammunition pool {name} on {vessel.VP._objectIniName}.");
                continue;
            }
            decimal balance = capacity;
            pools.Add(new("pool/" + name, "Replenishment cargo", name, "Ammunition Hold", "points",
                () => (double)balance, () => capacity, delta => balance = Math.Clamp(balance + (decimal)delta, 0, capacity),
                showWhenEmpty: true)
            { IsAmmoPool = true });
        }
        return pools;
    });

    internal static void Persist(Vessel ship, IniHandler ini, string section, bool load)
    {
        foreach (var pool in For(ship))
        {
            string key = "UNREP_AmmoPool_" + pool.Name;
            if (!load) ini.writeValue(section, key, pool.Current.ToString("R", CultureInfo.InvariantCulture));
            else if (double.TryParse(ini.readValue(section, key, ""), NumberStyles.Float, CultureInfo.InvariantCulture,
                out double saved) && double.IsFinite(saved))
                pool.Change(Math.Clamp(saved, 0, pool.Capacity) - pool.Current);
        }
        // Native supply-system loading skips zero and may leave the initial stock in its dictionary.
        foreach (var system in ship._obp._supplySystems)
        {
            if (ship.VP.Simple?._ini?.readValue(system._sectionName, "UNREPAmmoByReference", false) != true) continue;
            foreach (var entry in system._accountableAmmunitionCapacity)
            {
                string key = $"UNREP_Fixed_{system._sectionName}_{entry.Key}";
                if (!load) ini.writeValue(section, key, system._accountableAmmunition.GetValueOrDefault(entry.Key));
                else
                {
                    int saved = ini.readValue(section, key, -1);
                    if (saved >= 0) system._accountableAmmunition[entry.Key] = Math.Min(saved, entry.Value);
                }
            }
        }
    }
}
