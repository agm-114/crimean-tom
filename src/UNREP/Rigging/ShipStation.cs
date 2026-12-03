using System.Globalization;
using SeaPower;
using UnityEngine;

namespace UnrepRigging;

internal readonly struct IniField(IniHandler? ini, string section, string key)
{
    internal bool Exists => ini?.doesKeyExist(section, key) == true;
    internal string Text(string fallback = "") => ini?.readValue(section, key, fallback) ?? fallback;
    internal float Number(float fallback) => ini?.readValue(section, key, fallback) ?? fallback;
    internal int Count(int fallback) => ini?.readValue(section, key, fallback) ?? fallback;
    internal Vector3 Vector()
    {
        var value = ini?.readValue(section, key, Vector3.positiveInfinity) ?? Vector3.positiveInfinity;
        return float.IsFinite(value.sqrMagnitude) ? value : throw new ArgumentException($"Invalid vector {key} in [{section}].");
    }
}

// A station can be used at either end. Mission overrides belong to the selected end only.
internal class ShipStation(Vessel ship, string section, IniHandler? mission = null, string line = "", string role = "")
{
    private readonly IniHandler? vessel = ship.VP.Simple?._ini;
    private Fitting? loadedDeck;
    internal bool HasFitting => Field("Fitting").Exists || Field("UseLoadedDeckEdge").Exists;

    internal IniField Field(string key, string? scenarioKey = null)
    {
        var local = new IniField(mission, line, scenarioKey ?? role + key);
        return !local.Exists && section.Length > 0 && vessel != null
            ? new IniField(vessel, section, key) : local;
    }

    internal Fitting Guide()
    {
        string mesh = Field("FittingMesh").Text();
        if (Field("Fitting").Exists) return Fitting.Read(ship, Field("Fitting").Vector(), mesh);
        var side = Field("UseLoadedDeckEdge").Text();
        loadedDeck ??= LoadedDeckEdge.Find(ship, mesh, side);
        return loadedDeck.Value.Raised(1.5f);
    }

    internal Fitting[] DeckPath(Fitting frame)
    {
        if (loadedDeck is { } edge) return [edge];
        var deck = Field("DeckFitting");
        var coil = Field("DeckCoil").Text();
        if (!deck.Exists && coil.Length == 0) return [];
        var origin = deck.Vector();
        var path = new List<Fitting> { frame.At(origin) };
        if (coil.Length > 0)
            foreach (var point in coil.Split('|'))
            {
                var xyz = point.Split(',');
                if (xyz.Length != 3) throw new ArgumentException($"Invalid DeckCoil point on {ship._sectionName}.");
                float Coord(int i) => float.TryParse(xyz[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                    && float.IsFinite(v) ? v : throw new ArgumentException($"Invalid DeckCoil coordinate {xyz[i]}.");
                path.Add(frame.At(origin + new Vector3(Coord(0), Coord(1), Coord(2))));
            }
        return path.ToArray();
    }

    internal Action? HideStowed(Vector3 fitting, out float hangingDrop)
    {
        hangingDrop = 0;
        string mask = Field("StowedHose").Text();
        if (mask.Length == 0) return null;
        var ini = mission?.doesSectionExist(mask) == true ? mission : vessel;
        return ini != null && ini.doesSectionExist(mask) ? StockHoseMask.Hide(ship, ini, mask, fitting, out hangingDrop)
            : throw new ArgumentException($"Missing hose mask [{mask}] on {ship._sectionName}.");
    }
}
