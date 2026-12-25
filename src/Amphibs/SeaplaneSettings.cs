using System.Globalization;
using SeaPower;
using UnityEngine;

namespace Amphibs;

// Resolve optional overrides once, before entering the physics and rendering loops.
internal sealed class SeaplaneSection(IniHandler ini, string name, SeaplaneSection? parent = null)
{
    internal float Number(string key, float fallback, float min, float max)
    {
        float inherited = parent?.Number(key, fallback, min, max) ?? fallback;
        float value = ini.readValue(name, key, inherited, false);
        return float.IsFinite(value) && value >= min && value <= max ? value : inherited;
    }

    internal int SeaState(string key, int fallback = 12)
    {
        int value = ini.readValue(name, key, fallback, false);
        return value is >= 0 and <= 12 ? value : fallback;
    }

    internal bool Flag(string key, bool fallback = true) =>
        ini.readValue(name, key, parent?.Flag(key, fallback) ?? fallback, false);

    internal string Text(string key, string fallback)
    {
        string inherited = parent?.Text(key, fallback) ?? fallback;
        string value = ini.readValue(name, key, inherited, false).Trim();
        return value.Length == 0 ? inherited : value;
    }

    internal Vector3 Point(string key, Vector3 fallback, bool inherit = true)
    {
        Vector3 inherited = inherit && parent != null ? parent.Point(key, fallback) : fallback;
        if (!ini.doesKeyExist(name, key)) return inherited;
        var point = ini.readValue(name, key, inherited, false);
        return Mathf.Abs(point.x) <= 100 && Mathf.Abs(point.y) <= 20 && Mathf.Abs(point.z) <= 100
            ? point : inherited;
    }

    internal Vector3 MirrorNormal()
    {
        string axis = Text("MirrorAxis", "None");
        switch (axis.ToUpperInvariant())
        {
            case "X": return Vector3.right;
            case "Y": return Vector3.up;
            case "Z": return Vector3.forward;
            case "NONE": return Vector3.zero;
            default:
                Debug.LogWarning($"[Amphibs] Invalid MirrorAxis '{axis}' in [{name}]. Using a single float.");
                return Vector3.zero;
        }
    }
}

internal enum WakeSource { Bow, Stern, Float }

internal sealed class WaterContactSettings
{
    internal readonly bool Enabled;
    internal readonly string Prefab, DefaultPrefab;
    internal readonly Vector3 SprayOffset, FoamOffset;
    internal readonly float SprayScale, SpraySpeed, SprayOpacity, SplashSeconds;
    internal readonly float FoamWidth, FoamLifetime, FoamOpacity, FoamExpansion, RippleStrength;

    internal WaterContactSettings(SeaplaneSection section, WakeSource source, float length, Vector3 mirrorNormal = default)
    {
        bool stern = source == WakeSource.Stern;
        bool outrigger = source == WakeSource.Float;
        Enabled = section.Flag("EffectsEnabled");
        DefaultPrefab = stern ? "ships/particles/propwash_v_small" : "ships/particles/bowwave_v_small";
        Prefab = section.Text("SprayPrefab", DefaultPrefab);
        SprayOffset = section.Point("SprayOffsetMeters", stern ? Vector3.back * (length * 0.38f) : Vector3.zero);
        SprayScale = section.Number("SprayScale", outrigger ? 1.15f : 0.85f, 0, 10);
        SpraySpeed = section.Number("SpraySpeedMultiplier", 0.75f, 0, 10);
        SprayOpacity = section.Number("SprayOpacity", stern ? 0.65f : outrigger ? 1 : 0.9f, 0, 1);
        SplashSeconds = section.Number("SplashSeconds", 1.6f, 0, 30);
        FoamOffset = section.Point("FoamOffsetMeters", stern ? Vector3.back * (length * 0.3f) : Vector3.zero);
        if (mirrorNormal != Vector3.zero)
        {
            SprayOffset = Vector3.Reflect(SprayOffset, mirrorNormal);
            FoamOffset = Vector3.Reflect(FoamOffset, mirrorNormal);
        }
        FoamWidth = section.Number("FoamWidthMeters", length * (stern ? 0.98f : outrigger ? 0.5f : 0.644f), 0, 200);
        FoamLifetime = section.Number("FoamLifetimeSeconds", stern ? 9 : outrigger ? 4 : 0, 0, 120);
        FoamOpacity = section.Number("FoamOpacity", 1, 0, 2);
        FoamExpansion = section.Number("FoamExpansionMps", length * 0.06f, 0, 20);
        RippleStrength = section.Number("RippleStrength", 2, 0, 10);
    }
}

internal sealed class SeaplaneSettings
{
    private const float Knots = 0.514444f;
    internal readonly float Offset, HullLength, WakeScale, BowDistance, BowRetreat;
    internal readonly float MaxHeight, ApproachPitch, TouchdownPitch, FlareHeight;
    internal readonly float PlaningPitch, LiftoffPitch, RotationStart, ClimbPitch, PitchRate, BankRate;
    internal readonly float PlaningLift, WaveResponse, WaveScale, WaveSpan, BlendHeight, MaxRoll;
    internal readonly float MaxFloatRoll, MaxFloatPitch, MaxFloatLift, Displacement, TurnStep;
    internal readonly int LandingSeaState, TakeoffSeaState;
    internal readonly WaterContactSettings Bow, Stern;
    internal readonly TipFloat[] Floats;
    internal readonly WaterFlight Flight;

    internal SeaplaneSettings(IniHandler ini, float stallKnots)
    {
        var main = new SeaplaneSection(ini, "Amphibs");
        var hull = new SeaplaneSection(ini, "AmphibsFlotation", main);
        var bow = new SeaplaneSection(ini, "AmphibsBowWave", main);
        var stern = new SeaplaneSection(ini, "AmphibsSternWake", main);
        float length = new SeaplaneSection(ini, "General").Number("Length", 20, 0.1f, 1000);
        float stall = float.IsFinite(stallKnots) ? Mathf.Max(10, stallKnots) : 10;
        int seaState = main.SeaState("MaxSeaState");
        LandingSeaState = main.SeaState("MaxLandingSeaState", seaState);
        TakeoffSeaState = main.SeaState("MaxTakeoffSeaState", seaState);
        MaxHeight = main.Number("MaxApproachHeightMeters", 300, 10, 1000);
        ApproachPitch = main.Number("ApproachPitchDegrees", 0, -20, 20);
        TouchdownPitch = main.Number("TouchdownPitchDegrees", 4, -10, 25);
        FlareHeight = main.Number("FlareHeightMeters", 7, 0.1f, 100);
        PlaningPitch = main.Number("PlaningPitchDegrees", 4, -10, 25);
        LiftoffPitch = main.Number("LiftoffPitchDegrees", 6, -10, 30);
        RotationStart = main.Number("RotationStartFraction", 0.87f, 0, 0.99f);
        Flight = new WaterFlight(
            main.Number("TouchdownSpeedKnots", stall * 1.15f, stall, 350) * Knots,
            main.Number("LiftoffSpeedKnots", stall * 1.25f, stall, 350) * Knots,
            main.Number("WaterAccelerationMps2", 2, 0.25f, 10),
            main.Number("WaterDecelerationMps2", 2, 0.25f, 10),
            main.Number("DescentRateMps", 3, 0.5f, 10),
            main.Number("ClimbRateMps", 5, 1, 20),
            main.Number("FlareSeconds", 3, 0, 30),
            main.Number("RotationSeconds", 1.5f, 0, 30),
            main.Number("HandoffHeightMeters", 30, 10, 1000));
        ClimbPitch = main.Number("ClimbPitchDegrees", Flight.ClimbPitch, 0, 45);

        Offset = hull.Number("WaterlineOffsetMeters", 1, -5, 15);
        HullLength = hull.Number("WaterHullLengthMeters", Mathf.Clamp(length * 0.55f, 3, 60), 2, 100);
        PitchRate = hull.Number("PitchRateDegreesPerSecond", 3, 0.1f, 90);
        BankRate = hull.Number("BankRateDegreesPerSecond", 20, 0.1f, 180);
        TurnStep = hull.Number("TurnStepDegrees", 15, 1, 180);
        PlaningLift = hull.Number("PlaningLiftMeters", Mathf.Min(0.6f, HullLength * 0.024f), 0, 10);
        WaveResponse = hull.Number("WaveResponsePerSecond", 3, 0, 100);
        WaveScale = hull.Number("WaveHeightMultiplier", 1, 0, 5);
        WaveSpan = hull.Number("WaveSampleSpanMeters", HullLength * 0.5f, 0.1f, 200);
        BlendHeight = hull.Number("WaveBlendHeightMeters", 8, 0.1f, 100);
        MaxRoll = hull.Number("MaxRollDegrees", 5, 0, 45);
        MaxFloatRoll = hull.Number("MaxFloatRollDegrees", 4, 0, 30);
        MaxFloatPitch = hull.Number("MaxFloatPitchDegrees", 2, 0, 30);
        MaxFloatLift = hull.Number("MaxFloatLiftMeters", 0.5f, 0, 10);
        WakeScale = hull.Number("WaterWakeScale", 1, 0, 3);
        Displacement = hull.Number("DisplacementMeters", 0.25f, 0, 5);
        BowDistance = bow.Number("WaterBowMeters", HullLength * 0.5f, 0, 100);
        BowRetreat = bow.Number("BowRetreatFraction", 0.48f, 0, 1);
        Bow = new(bow, WakeSource.Bow, HullLength);
        Stern = new(stern, WakeSource.Stern, HullLength);
        Floats = ReadFloats(ini, main).ToArray();
    }

    private IEnumerable<TipFloat> ReadFloats(IniHandler ini, SeaplaneSection main)
    {
        const string prefix = "AmphibsFloat";
        var defaults = new SeaplaneSection(ini, "AmphibsFloatDefaults", main);
        float length = Mathf.Max(0.5f, HullLength * 0.2f);
        foreach (var name in ini.getNamesOfAllSections())
        {
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(name.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int index) ||
                index <= 0) continue;
            var section = new SeaplaneSection(ini, name, defaults);
            if (!section.Flag("Enabled")) continue;
            var point = section.Point("PositionMeters", Vector3.positiveInfinity, inherit: false);
            if (!float.IsFinite(point.x))
            {
                Debug.LogWarning($"[Amphibs] Skipping [{name}] without a valid PositionMeters.");
                continue;
            }
            yield return new TipFloat(point, length, section);
            // A point on the mirror plane must only contribute support and spray once.
            var normal = section.MirrorNormal();
            if (Vector3.Dot(point, normal) != 0)
                yield return new TipFloat(point, length, section, normal);
        }
    }
}
