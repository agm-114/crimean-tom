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
    internal float CoordinateScale => key.EndsWith("Uu", StringComparison.Ordinal) ? 1 / Utils.heightInMeterToUnity(1) : 1;
    internal Vector3 Vector()
    {
        var value = ini?.readValue(section, key, Vector3.positiveInfinity) ?? Vector3.positiveInfinity;
        return float.IsFinite(value.sqrMagnitude) ? value * CoordinateScale : throw new ArgumentException($"Invalid vector {key} in [{section}].");
    }
}

// A station can be used at either end. Mission overrides belong to the selected end only.
internal class ShipStation(Vessel ship, string section, IniHandler? mission = null, string line = "", string role = "")
{
    private readonly IniHandler? vessel = ship.VP.Simple?._ini;
    private readonly string shared = section.Length > 0 ? ship.VP.Simple?._ini?.readValue(section, "SharedRig", "") ?? "" : "";
    private Fitting? loadedDeck;
    internal string Section => section;
    internal bool HasFitting => Field("Fitting").Exists || Field("UseLoadedDeckEdge").Exists;

    internal Vertrep.HoseSurface? HoseSurface()
    {
        string name = Field("HoseMaterialMesh").Text();
        if (name.Length == 0) return null;
        var filter = ship.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.sharedMesh != null && f.sharedMesh.name == name);
        var renderer = filter?.GetComponent<Renderer>();
        var mesh = filter?.GetComponent<StockHoseMask>()?.OriginalMesh ?? filter?.sharedMesh;
        int triangle = Field("HoseMaterialTriangle").Count(-1);
        if (renderer == null || renderer.sharedMaterial == null || mesh == null || !mesh.isReadable || mesh.subMeshCount != 1 || triangle < 0 ||
            triangle >= mesh.GetIndexCount(0) / 3)
        {
            Debug.LogWarning($"[UNREP rigging] Invalid hose material triangle on {name} in [{section}]. Using the default rubber.");
            return null;
        }

        var indices = mesh.GetTriangles(0);
        int a = indices[triangle * 3], b = indices[triangle * 3 + 1], c = indices[triangle * 3 + 2];
        Vector2 Center(Vector2[] coords) => coords.Length == 0 ? Vector2.zero : (coords[a] + coords[b] + coords[c]) / 3f;
        var colors = mesh.colors32;
        Color color = colors.Length == 0 ? Color.white : ((Color)colors[a] + colors[b] + colors[c]) / 3f;
        return new(renderer, Center(mesh.uv), Center(mesh.uv2), color);
    }

    internal IniField Field(string key, string? scenarioKey = null)
    {
        IniField Select(IniHandler? file, string group, string name)
        {
            var field = new IniField(file, group, name);
            // Extensions made for older releases can override a shipped uu fitting by its original key.
            return key is ("Fitting" or "DeckFitting" or "DeckCoil") && !field.Exists
                ? new IniField(file, group, name + "Uu") : field;
        }
        var local = Select(mission, line, scenarioKey ?? role + key);
        if (local.Exists || section.Length == 0 || vessel == null) return local;
        var field = Select(vessel, section, key);
        return field.Exists || shared.Length == 0 ? field : Select(vessel, shared, key);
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
        var coilField = Field("DeckCoil");
        var coil = coilField.Text();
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
                path.Add(frame.At(origin + new Vector3(Coord(0), Coord(1), Coord(2)) * coilField.CoordinateScale));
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
