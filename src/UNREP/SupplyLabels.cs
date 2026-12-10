using System.Text.RegularExpressions;
using SeaPower;

namespace UNREP;

internal enum SupplyGroup { Fuel, Supplies, Missiles, Ballistic, Misc, Chaff }

internal static class SupplyLabels
{
    private static readonly Dictionary<string, SupplyGroup> ammoGroups = new(StringComparer.OrdinalIgnoreCase);

    internal static SupplyGroup InventoryGroup(SupplyStock stock)
    {
        int slash = stock.Key.IndexOf('/');
        string kind = slash < 0 ? stock.Key : stock.Key[..slash];
        string reference = slash < 0 ? "" : stock.Key[(slash + 1)..];
        if (kind is "fuel" or "aviation-fuel") return SupplyGroup.Fuel;
        if (kind is "unrep" or "ammo-points") return SupplyGroup.Supplies;
        if (kind == "pool") return reference switch
        {
            "Anti-ship missiles" or "Heavy anti-ship missiles" or "Point-defense missiles"
                or "Area-defense missiles" or "Land-attack missiles" => SupplyGroup.Missiles,
            "Naval gun ammunition" or "Autocannon and CIWS" => SupplyGroup.Ballistic,
            _ => SupplyGroup.Misc
        };
        if (kind == "category") return reference.ToLowerInvariant() switch
        {
            "phoenix" or "harpoon" or "advancedarm" or "ovod" or "sovietadvancedasm" => SupplyGroup.Missiles,
            _ => SupplyGroup.Misc
        };
        if (kind is not ("ammo" or "mounted")) return SupplyGroup.Misc;
        if (ammoGroups.TryGetValue(reference, out var group)) return group;
        var ini = Utils.openIniFile("/ammunition", "/" + reference + ".ini", logErrors: false);
        return ammoGroups[reference] = ini?.readValue("General", "Type", SeaPower.Ammunition.Type.Unknown) switch
        {
            SeaPower.Ammunition.Type.Missile or SeaPower.Ammunition.Type.ASROC => SupplyGroup.Missiles,
            SeaPower.Ammunition.Type.Projectile or SeaPower.Ammunition.Type.RBU or SeaPower.Ammunition.Type.AerialRocket
                or SeaPower.Ammunition.Type.MLRS or SeaPower.Ammunition.Type.Bomb or SeaPower.Ammunition.Type.Cluster => SupplyGroup.Ballistic,
            SeaPower.Ammunition.Type.Chaff => SupplyGroup.Chaff,
            _ => SupplyGroup.Misc
        };
    }
    private static (string Language, bool Nato) locale;
    private static readonly Dictionary<string, string> rounds = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> categories = new(StringComparer.OrdinalIgnoreCase);

    internal static string Ammunition(string reference)
    {
        LoadNames();
        if (rounds.TryGetValue(reference, out var label)) return label;
        return reference.Equals("usn_alq-99", StringComparison.OrdinalIgnoreCase) ? "AN/ALQ-99" : ReferenceLabel(reference);
    }

    internal static string Category(string key)
    {
        LoadNames();
        return categories.TryGetValue(key, out var name) ? name : Words(key);
    }

    private static void LoadNames()
    {
        var current = (Language: Singleton<LanguageResourceHandler>.Instance.Language, Nato: OptionsManager.NatoWeaponNamesEnabled);
        if (locale == current) return;
        rounds.Clear();
        categories.Clear();
        var files = new[] { "en", current.Language }.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(lang => LocalizationLoader.OpenVirtualLocalizationFile("language_" + lang, "ammunition_names", "ammunition_names"))
            .Where(file => file != null).ToArray();
        void ReadRounds(string section)
        {
            foreach (var file in files)
            foreach (var key in file.GetAllKeysOfSection(section))
            {
                var fields = file.readValue(section, key, "").Split(new[] { ',' }, 3);
                string name = fields[0].Trim();
                if (name.Length == 0 || name == "MISSING TEXT") continue;
                string nickname = fields.Length > 1 ? fields[1].Trim() : "";
                rounds[key] = nickname.Length == 0 || name.Equals(nickname, StringComparison.OrdinalIgnoreCase)
                    ? name : $"{name} {nickname}";
            }
        }
        ReadRounds("AmmunitionNames");
        if (current.Nato) ReadRounds("AmmunitionNames_Nato");
        foreach (var group in rounds.ToLookup(pair => pair.Value, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        foreach (var (key, name) in group)
            rounds[key] = $"{name} ({Qualifier(key, name)})";
        foreach (var file in files)
        foreach (var key in file.GetAllKeysOfSection("CategoryNames"))
        {
            string value = file.readValue("CategoryNames", key, "").Trim();
            if (value.Length > 0) categories[key] = value;
        }
        locale = current;
    }

    private static string Qualifier(string key, string name) => key.ToLowerInvariant() switch
    {
        "all_ship_chaff" => "standard ship",
        "all_ship_chaff_early" => "early ship",
        "all_ship_chaff_late" => "late ship",
        "usn_rr144_chaff" => "RR-144",
        "all_air_chaff_standard" => "standard aircraft",
        "all_air_chaff_heavy" => "heavy aircraft",
        var id when id.EndsWith("_air") => "air-launched",
        var id when id.EndsWith("_ship") => "ship-launched",
        _ => ReferenceLabel(string.Join("_", key.Split('_').Where(part =>
            !part.Equals("cal", StringComparison.OrdinalIgnoreCase) && !part.Equals(name, StringComparison.OrdinalIgnoreCase))))
    };

    private static string ReferenceLabel(string value) => string.Join(" ", Words(value).Split(' ').Select(part => part.ToLowerInvariant() switch
    {
        "tank" or "fueltank" => "fuel tank",
        "pod" or "rack" or "aircraft" or "helicopter" or "pilot" or "chaff" or "jammer" or "raft" or "assault" => part.ToLowerInvariant(),
        _ => part.ToUpperInvariant()
    }));

    internal static string Storage(string name) => name?.Trim().ToLowerInvariant() switch
    {
        null or "" or "unrep ammunition cargo" or "tram ammunition cargo" or "vesselsupplysystem" => "Ammunition Hold",
        _ => Location(name!)
    };

    internal static string Location(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Unspecified";
        var tram = Regex.Match(value, @"^TRAMMagazine_WeaponSystem(\d+)$", RegexOptions.IgnoreCase);
        if (tram.Success) return $"Weapon magazine {tram.Groups[1].Value}";
        var magazine = Regex.Match(value, @"^WeaponMagazine[_\s]*(.*?)(?:_(\d+))?$", RegexOptions.IgnoreCase);
        if (magazine.Success)
        {
            string model = Words(magazine.Groups[1].Value);
            string number = magazine.Groups[2].Success ? " " + magazine.Groups[2].Value : "";
            return (model.Length == 0 ? "Magazine" : model + " magazine") + number;
        }
        return Regex.Replace(Words(value), @"\b(Magazine|System)\b", match => match.Value.ToLowerInvariant());
    }

    private static string Words(string value)
    {
        value = value.Replace('_', ' ');
        value = Regex.Replace(value, @"(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
        value = Regex.Replace(value, @"\bMK\s*(?=\d)", "Mk ", RegexOptions.IgnoreCase);
        return Regex.Replace(value, @"\s+", " ").Trim();
    }
}
