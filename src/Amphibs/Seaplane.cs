using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace Amphibs;

[HarmonyPatch]
internal sealed class Seaplane
{
    private const string Section = "Amphibs";
    private const string SavedAfloat = "AmphibsAfloat";
    private const float Knots = 0.514444f;
    private static readonly ConditionalWeakTable<Aircraft, Seaplane> Planes = new();
    private readonly Aircraft unit;
    private readonly float offset;
    private readonly float maxHeight;
    private readonly WaterFlight flight;
    private float yaw;
    private float wave;
    private float pitch;
    private float bank;

    internal WaterPhase Phase => flight.Phase;
    internal string Message { get; private set; } = "";

    internal static Seaplane? For(Aircraft unit)
    {
        if (Planes.TryGetValue(unit, out var plane)) return plane;
        var ini = unit._obp?.Simple?._ini;
        if (ini?.doesSectionExist(Section) != true || !ini.readValue(Section, "Seaplane", false)) return null;
        return Planes.GetValue(unit, aircraft => new Seaplane(aircraft, ini));
    }

    private Seaplane(Aircraft aircraft, IniHandler ini)
    {
        unit = aircraft;
        float Read(string key, float fallback, float min, float max)
        {
            float value = ini.readValue(Section, key, fallback);
            return float.IsFinite(value) && value >= min && value <= max ? value : fallback;
        }
        float stall = Mathf.Max(10, unit.Ap._stallSpeed);
        offset = Read("WaterlineOffsetMeters", 1, -5, 15);
        maxHeight = Read("MaxApproachHeightMeters", 300, 10, 1000);
        flight = new WaterFlight(
            Read("TouchdownSpeedKnots", stall * 1.15f, stall, 350) * Knots,
            Read("LiftoffSpeedKnots", stall * 1.25f, stall, 350) * Knots,
            Read("WaterAccelerationMps2", 2, 0.25f, 10),
            Read("WaterDecelerationMps2", 2, 0.25f, 10),
            Read("DescentRateMps", 3, 0.5f, 10),
            Read("ClimbRateMps", 5, 1, 20));
    }

    private static bool Water(GeoPosition point) => TerrainUtils.GetHeightAt(point) < 0;

    private bool ClearRun(float distance)
    {
        if (!float.IsFinite(distance) || distance > 30000 || !Water(unit._geoPosition)) return false;
        float heading = Utils.UnityYawToTrueHeading(yaw, unit._geoPosition);
        for (float metres = 50; metres <= distance + 100; metres += 50)
            if (!Water(unit._geoPosition.GeoOffsetByDistanceOnHeading(metres / 1852f, heading))) return false;
        return true;
    }

    internal bool Available => unit != null && !unit.IsDestroyed && !unit.Disabled && unit._taskforce != null && unit.IsPlayerUnit &&
        unit.AcceptsOrdersFromPlayer && unit._isInFlight && unit.HasControl && !unit.IsLanding &&
        unit.Motioncontroller is FixedWingFlightPhysics && unit.transform.parent == null;

    internal void Command()
    {
        if (!Available) return;
        Message = "";
        switch (Phase)
        {
            case WaterPhase.Flight:
                float altitude = Utils.unityHeightToMeter(unit.transform.position.y) - offset;
                float speed = unit.Motioncontroller.Velocity;
                if (!(altitude > 0 && altitude <= maxHeight) || !(speed > 0))
                {
                    Message = $"Approach between the waterline and {maxHeight:0} m above it.";
                    return;
                }
                yaw = unit.transform.eulerAngles.y;
                if (!ClearRun(flight.LandingDistance(speed, altitude)))
                {
                    Message = "Line up over open water or approach lower and slower.";
                    return;
                }
                pitch = unit.transform.eulerAngles.x;
                bank = unit.transform.eulerAngles.z;
                flight.Land(speed, altitude);
                break;
            case WaterPhase.Afloat:
                if (!ClearRun(flight.TakeoffDistance))
                {
                    Message = "Insufficient open water. Change the takeoff heading.";
                    return;
                }
                flight.TakeOff();
                break;
            default:
                flight.Abort();
                break;
        }
    }

    internal void Turn(float degrees)
    {
        if (!Available || Phase != WaterPhase.Afloat) return;
        yaw = Mathf.Repeat(yaw + degrees, 360);
        Message = "";
    }

    private void Move(FixedWingFlightPhysics motion)
    {
        float dt = GameTime.fixedDeltaTime;
        if (GameTime.IsPaused() || !float.IsFinite(dt) || dt <= 0) return;
        var transform = unit.transform;
        var position = transform.position;
        var heading = Quaternion.Euler(0, yaw, 0);
        float distance = 0;
        while (dt > 0 && Phase is not (WaterPhase.Flight or WaterPhase.Afloat))
        {
            float step = Math.Min(dt, 0.25f);
            dt -= step;
            float travel = flight.Step(step);
            distance += travel;
            position += heading * Vector3.forward * Utils.heightInMeterToUnity(travel);
            float targetPitch = Phase == WaterPhase.Climb ? -6 : 0;
            pitch = Mathf.MoveTowardsAngle(pitch, targetPitch, 10 * step);
            bank = Mathf.MoveTowardsAngle(bank, 0, 20 * step);
        }
        float blend = 1 - Mathf.Clamp01(flight.Height / 8);
        wave = Mathf.Lerp(wave, AmphibiousFlotation.WaterHeight(position), 1 - Mathf.Exp(-3 * GameTime.fixedDeltaTime));
        position.y = Utils.heightInMeterToUnity(offset + flight.Height) + wave * blend;
        transform.SetPositionAndRotation(position, heading * Quaternion.Euler(pitch, 0, bank));
        motion.SetVelocity(flight.Speed);
        if (distance > 0) unit.UpdateFuelConsumption(distance);
        if (Phase == WaterPhase.Flight)
        {
            unit.DesiredAltitude.Value = Mathf.Max(unit.DesiredAltitude.Value, position.y);
            motion.CommandAltitude = unit.DesiredAltitude.Value;
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(FixedWingFlightPhysics), nameof(FixedWingFlightPhysics.OnFixedUpdate))]
    private static bool Fly(FixedWingFlightPhysics __instance)
    {
        var unit = __instance._aircraft;
        if (unit == null || unit.IsDestroyed || !Planes.TryGetValue(unit, out var plane) ||
            plane.Phase == WaterPhase.Flight || unit.Motioncontroller != __instance) return true;
        if (!unit._isInFlight || unit.IsLanding || unit.transform.parent != null)
        {
            Planes.Remove(unit);
            return true;
        }
        plane.Move(__instance);
        return false;
    }

    // A trough can put the model origin below zero. Keep native crashes for destroyed aircraft.
    [HarmonyPrefix, HarmonyPatch(typeof(ObjectBase), "CheckAircraftOrHelicopterWaterHit")]
    private static bool CheckWater(ObjectBase __instance) =>
        __instance is not Aircraft aircraft || aircraft.IsDestroyed ||
        !Planes.TryGetValue(aircraft, out var plane) || plane.Phase == WaterPhase.Flight ||
        aircraft.Motioncontroller is not FixedWingFlightPhysics || !Water(aircraft._geoPosition);

    [HarmonyPostfix, HarmonyPatch(typeof(Aircraft), nameof(Aircraft.SaveStateToFile))]
    private static void Save(Aircraft __instance, IniHandler ini, string sectionName, bool isCampaignStateSave)
    {
        if (!isCampaignStateSave && !__instance.IsDestroyed && Planes.TryGetValue(__instance, out var plane) &&
            plane.flight.OnWater) ini.writeValue(sectionName, SavedAfloat, "True");
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Aircraft), nameof(Aircraft.LoadStateFromFile))]
    private static void Load(Aircraft __instance, IniHandler ini, string sectionName, bool isCampaignStateSave)
    {
        if (isCampaignStateSave || !ini.readValue(sectionName, SavedAfloat, false) ||
            For(__instance) is not { } plane || !Water(__instance._geoPosition)) return;
        plane.yaw = __instance.transform.eulerAngles.y;
        plane.flight.Stop();
    }
}
