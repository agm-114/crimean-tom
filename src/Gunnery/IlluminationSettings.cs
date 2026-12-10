using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace Gunnery;

internal enum ZoneShape { Sphere, Cylinder, Circle }

internal sealed class IlluminationZone
{
    internal ZoneShape Shape;
    internal float Height, MinSpeed, MaxSpeed;
    private readonly (float Radius, float Intensity, float Speed)[] stops;

    internal IlluminationZone(ZoneShape shape, float height, float[] meters, float[] intensities, float[] speeds)
    {
        Shape = shape;
        Height = height;
        MinSpeed = MaxSpeed = speeds[0];
        stops = new (float, float, float)[meters.Length];
        for (int i = 0; i < meters.Length; i++)
        {
            float speed = speeds.Length == 1 ? speeds[0] : speeds[i];
            stops[i] = (meters[i] * IlluminationSettings.UnitsPerMeter,
                intensities.Length == 1 ? intensities[0] : intensities[i], speed);
            MinSpeed = Math.Min(MinSpeed, speed);
            MaxSpeed = Math.Max(MaxSpeed, speed);
        }
    }

    internal bool TrySample(Vector3 delta, out float intensity, out float idSpeed)
    {
        intensity = 0;
        idSpeed = 1;
        if (Shape == ZoneShape.Cylinder && (delta.y > 0 || delta.y < -Height)) return false;
        if (Shape != ZoneShape.Sphere) delta.y = 0;
        float distance = delta.magnitude;
        if (distance > stops[stops.Length - 1].Radius) return false;
        int low = 0, high = stops.Length - 1;
        while (low < high)
        {
            int mid = low + (high - low) / 2;
            if (stops[mid].Radius < distance) low = mid + 1;
            else high = mid;
        }
        var end = stops[low];
        var start = stops[Math.Max(0, low - 1)];
        float blend = low == 0 ? 0 : (distance - start.Radius) / (end.Radius - start.Radius);
        intensity = Mathf.Lerp(start.Intensity, end.Intensity, blend);
        idSpeed = Mathf.Lerp(start.Speed, end.Speed, blend);
        return true;
    }
}

[HarmonyPatch(typeof(AmmunitionParameters), "loadProjectileParameters")]
internal sealed class IlluminationSettings
{
    internal const float UnitsPerMeter = 0.0148809375f;
    internal static readonly ConditionalWeakTable<AmmunitionParameters, IlluminationSettings> Loaded = new();
    internal string MeshRoot = "", Mesh = "", Material = "";
    internal float MeshScale, Duration, Drift, LightRange, LightIntensity;

    internal float? HeightCeiling, TravelSeconds;
    internal Color LightColor;
    internal readonly List<IlluminationZone> Zones = new();

    private static void Postfix(AmmunitionParameters __instance, IniHandler ini)
    {
        const string section = "GunneryIllumination";
        Loaded.Remove(__instance);
        if (!ini.doesSectionExist(section) || !ini.readValue(section, "Enabled", false, false)) return;
        try
        {
            var settings = new IlluminationSettings();
            float Number(string group, string key, float fallback, float min, float max = float.MaxValue)
            {
                float value = ini.readValue(group, key, fallback, false);
                if (float.IsNaN(value) || float.IsInfinity(value) || value < min || value > max)
                    throw new FormatException($"[{group}] {key} is out of range.");
                return value;
            }
            settings.MeshRoot = ini.readValue(section, "MeshRoot", "", false);
            settings.Mesh = ini.readValue(section, "Mesh", "", false);
            settings.Material = ini.readValue(section, "Material", "", false);
            settings.MeshScale = Number(section, "MeshScale", 1, 0.001f);
            if (ini.doesKeyExist(section, "DeploymentHeightMeters"))
                settings.HeightCeiling = Number(section, "DeploymentHeightMeters", 0, 0) * UnitsPerMeter;
            if (ini.doesKeyExist(section, "FlightSeconds"))
                settings.TravelSeconds = Number(section, "FlightSeconds", 5, 0.01f);
            settings.Duration = Number(section, "DurationSeconds", -1, -1);
            if (settings.Duration < 0 && settings.Duration != -1) throw new FormatException("Use -1 for infinite duration.");
            settings.Drift = Number(section, "DownwardDriftMps", 1, 0) * UnitsPerMeter;
            settings.LightRange = Number(section, "LightRangeMeters", 800, 0) * UnitsPerMeter;
            settings.LightIntensity = Number(section, "LightIntensity", 1, 0);
            if (ini.doesKeyExist(section, "LightColor"))
            {
                var rgb = ini.readValue(section, "LightColor", "", false).Split(',');
                if (rgb.Length != 3) throw new FormatException("LightColor requires red,green,blue.");
                float Channel(string text)
                {
                    if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                        || !(value >= 0 && value <= 1)) throw new FormatException("LightColor channels must be 0..1.");
                    return value;
                }
                settings.LightColor = new Color(Channel(rgb[0]), Channel(rgb[1]), Channel(rgb[2]));
            }
            else
                settings.LightColor = new Color(Number(section, "LightRed", 1, 0, 1), Number(section, "LightGreen", 1, 0, 1),
                    Number(section, "LightBlue", 1, 0, 1));

            int defaultCount = ini.doesSectionExist(section + "Zone1") ? 1 : 0;
            int count = ini.readValue(section, "ZoneCount", defaultCount, false);
            if (count < 0 || count > 128) throw new FormatException("Expected ZoneCount 0..128.");
            bool mainZoneEnabled = ini.readValue(section, "MainZoneEnabled", true, false);
            for (int i = mainZoneEnabled ? 0 : 1; i <= count; i++)
            {
                bool isMain = i == 0;
                string group = isMain ? section : section + "Zone" + i;
                string Source(string key) => ini.doesKeyExist(group, key) ? group : section;
                float ZoneNumber(string key, float fallback, float min, float max = float.MaxValue)
                    => Number(Source(key), key, fallback, min, max);

                if (!Enum.TryParse(ini.readValue(Source("Shape"), "Shape", "Circle", false), true, out ZoneShape shape)
                    || !Enum.IsDefined(typeof(ZoneShape), shape)) throw new FormatException($"Unknown shape in [{group}].");

                bool Has(string key) => ini.doesKeyExist(Source(key), key);
                float height = ZoneNumber("HeightMeters", 800, 0) * UnitsPerMeter;
                bool localBands = ini.doesKeyExist(group, "RadiusMeters") || ini.doesKeyExist(group, "EdgeRadiusMeters")
                    || ini.doesKeyExist(group, "OuterRadiusMeters");
                if (ini.doesKeyExist(group, "RadiiMeters") || (!localBands && Has("RadiiMeters")))
                {
                    float[] ReadList(string key, string fallback, float min, float max)
                    {
                        string[] parts = ini.readValue(Source(key), key, fallback, false).Split(',');
                        var values = new float[parts.Length];
                        for (int j = 0; j < parts.Length; j++)
                            if (!float.TryParse(parts[j], NumberStyles.Float, CultureInfo.InvariantCulture, out values[j])
                                || !(values[j] >= min && values[j] <= max))
                                throw new FormatException($"Invalid {key} at position {j + 1}.");
                        return values;
                    }
                    float[] Stats(string listKey, string scalarKey, float min, float max, int countRadii)
                    {
                        if (!ini.doesKeyExist(group, listKey) && ini.doesKeyExist(group, scalarKey))
                            return new[] { ZoneNumber(scalarKey, 1, min, max) };
                        var values = Has(listKey) ? ReadList(listKey, "1", min, max)
                            : new[] { ZoneNumber(scalarKey, 1, min, max) };
                        if (values.Length != 1 && values.Length != countRadii)
                            throw new FormatException($"{listKey} needs one value or one per radius.");
                        return values;
                    }
                    try
                    {
                        var radii = ReadList("RadiiMeters", "", 0, float.MaxValue);
                        for (int j = 1; j < radii.Length; j++)
                            if (radii[j] <= radii[j - 1]) throw new FormatException("RadiiMeters must increase.");
                        if (radii[radii.Length - 1] <= 0) throw new FormatException("The final radius must be positive.");
                        settings.Zones.Add(new IlluminationZone(shape, height, radii,
                            Stats("Intensities", "Intensity", 0, 1, radii.Length),
                            Stats("VisualIDSpeedMultipliers", "VisualIDSpeedMultiplier", 1, 32, radii.Length)));
                    }
                    catch (FormatException ex)
                    {
                        Debug.LogWarning($"[Gunnery] {__instance._ammunitionFileName}: skipping [{group}]. {ex.Message}");
                    }
                    continue;
                }
                bool hasCore = Has("RadiusMeters"), hasEdge = Has("EdgeRadiusMeters");
                if (!hasCore && !hasEdge && shape != ZoneShape.Cylinder)
                {
                    if (!isMain) Debug.LogWarning($"[Gunnery] {__instance._ammunitionFileName}: skipping [{group}]. {shape} needs RadiusMeters.");
                    continue;
                }
                // Edge-only definitions from 0.2.1 interpolate from the center.
                float core = ZoneNumber("RadiusMeters", hasEdge ? 0 : 800, 0);
                float edge = ZoneNumber("EdgeRadiusMeters", core, 0);
                float outer = ZoneNumber("OuterRadiusMeters", edge, 0);
                if (core > edge || edge > outer || outer <= 0)
                {
                    Debug.LogWarning($"[Gunnery] {__instance._ammunitionFileName}: skipping [{group}]. " +
                        "Expected RadiusMeters <= EdgeRadiusMeters <= OuterRadiusMeters and a positive extent.");
                    continue;
                }
                float speed = ZoneNumber("VisualIDSpeedMultiplier", 1, 1, 32);
                float intensity = ZoneNumber("Intensity", 1, 0, 1);
                float edgeIntensity = ZoneNumber("EdgeIntensity", intensity, 0, 1);
                float edgeSpeed = ZoneNumber("EdgeVisualIDSpeedMultiplier", speed, 1, 32);
                settings.Zones.Add(new IlluminationZone(shape, height, new[] { core, edge, outer },
                    new[] { intensity, edgeIntensity, edgeIntensity },
                    new[] { speed, edgeSpeed, edgeSpeed }));
            }
            Loaded.Add(__instance, settings);
        }
        catch (FormatException ex)
        {
            Debug.LogWarning($"[Gunnery] {__instance._ammunitionFileName}: {ex.Message}");
        }
    }
}

[HarmonyPatch(typeof(AmmunitionParameters), nameof(AmmunitionParameters.Create))]
internal static class MagazineIllumination
{
    private static void Postfix(string ammunitionFileName, AmmunitionParameters __result)
    {
        var master = AmmunitionParameters.GetShared(ammunitionFileName);
        if (IlluminationSettings.Loaded.TryGetValue(master, out var settings))
            IlluminationSettings.Loaded.Add(__result, settings);
    }
}
