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
    private static readonly ConditionalWeakTable<Aircraft, Seaplane> Planes = new();
    private readonly Aircraft unit;
    private readonly SeaplaneSettings settings;
    private WaterFlight Flight => settings.Flight;
    internal float TurnStep => settings.TurnStep;
    private SeaplaneWake? wake;
    private float roll;
    private float yaw;
    private float wave;
    private float pitch;
    private float bank;

    internal WaterPhase Phase => Flight.Phase;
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
        settings = new SeaplaneSettings(ini, unit.Ap._stallSpeed);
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

    internal string SeaStateWarning
    {
        get
        {
            if (Phase is not (WaterPhase.Flight or WaterPhase.Afloat) ||
                !Singleton<SeaPower.Environment>.InstanceExists()) return "";
            int limit = Phase == WaterPhase.Flight ? settings.LandingSeaState : settings.TakeoffSeaState;
            int sea = Singleton<SeaPower.Environment>.Instance.SeaState;
            return sea > limit ? $"Sea state {sea} exceeds the {(Phase == WaterPhase.Flight ? "landing" : "takeoff")} limit of {limit}." : "";
        }
    }

    internal void Command()
    {
        if (!Available || SeaStateWarning.Length != 0) return;
        Message = "";
        switch (Phase)
        {
            case WaterPhase.Flight:
                float altitude = Utils.unityHeightToMeter(unit.transform.position.y) - settings.Offset;
                float speed = unit.Motioncontroller.Velocity;
                if (!(altitude > 0 && altitude <= settings.MaxHeight) || !(speed > 0))
                {
                    Message = $"Approach between the waterline and {settings.MaxHeight:0} m above it.";
                    return;
                }
                yaw = unit.transform.eulerAngles.y;
                if (!ClearRun(Flight.LandingDistance(speed, altitude)))
                {
                    Message = "Line up over open water or approach lower and slower.";
                    return;
                }
                pitch = unit.transform.eulerAngles.x;
                bank = unit.transform.eulerAngles.z;
                Flight.Land(speed, altitude);
                break;
            case WaterPhase.Afloat:
                if (!ClearRun(Flight.TakeoffDistance))
                {
                    Message = "Insufficient open water. Change the takeoff heading.";
                    return;
                }
                Flight.TakeOff();
                break;
            default:
                Flight.Abort();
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
        while (dt > 0 && Phase != WaterPhase.Flight)
        {
            float step = Math.Min(dt, 0.25f);
            dt -= step;
            float travel = Flight.Step(step);
            distance += travel;
            position += heading * Vector3.forward * Utils.heightInMeterToUnity(travel);
            float targetPitch = Phase switch
            {
                WaterPhase.Approach => -Mathf.SmoothStep(settings.TouchdownPitch, settings.ApproachPitch,
                    Flight.Height / settings.FlareHeight),
                WaterPhase.Takeoff => -Mathf.SmoothStep(settings.PlaningPitch * Flight.Planing, settings.LiftoffPitch,
                    Mathf.InverseLerp(settings.RotationStart, 1, Flight.Planing)),
                WaterPhase.Climb or WaterPhase.Flight => -settings.ClimbPitch,
                _ => -settings.TouchdownPitch * Flight.Planing
            };
            pitch = Mathf.MoveTowardsAngle(pitch, targetPitch, settings.PitchRate * step);
            bank = Mathf.MoveTowardsAngle(bank, 0, settings.BankRate * step);
        }
        float blend = 1 - Mathf.Clamp01(Flight.Height / settings.BlendHeight);
        if (blend > 0)
        {
            float span = Utils.heightInMeterToUnity(settings.WaveSpan * 0.5f);
            var beam = heading * Vector3.right * span;
            float port = AmphibiousFlotation.WaterHeight(position - beam);
            float starboard = AmphibiousFlotation.WaterHeight(position + beam);
            float response = 1 - Mathf.Exp(-settings.WaveResponse * GameTime.fixedDeltaTime);
            wave = Mathf.Lerp(wave, (port + starboard + 2 * AmphibiousFlotation.WaterHeight(position)) / 4, response);
            roll = Mathf.Lerp(roll, Mathf.Clamp(Mathf.Atan2(starboard - port, 2 * span) * Mathf.Rad2Deg, -settings.MaxRoll, settings.MaxRoll), response);
        }
        float rise = settings.PlaningLift * Flight.Planing * Flight.Planing;
        position.y = Utils.heightInMeterToUnity(settings.Offset + Flight.Height + rise * blend) + wave * settings.WaveScale * blend;
        float heel = bank + roll * blend * (1 - Flight.Planing);
        var rotation = heading * Quaternion.Euler(pitch, 0, heel);
        if (settings.Floats.Length > 0 && Flight.OnWater)
        {
            float lift = 0, trim = 0, correction = 0;
            foreach (var tip in settings.Floats)
                tip.Support(position, rotation, ref lift, ref trim, ref correction);
            position.y += Mathf.Min(lift, Utils.heightInMeterToUnity(settings.MaxFloatLift));
            heel += Mathf.Clamp(correction, -settings.MaxFloatRoll, settings.MaxFloatRoll);
            rotation = heading * Quaternion.Euler(pitch + Mathf.Clamp(trim, -settings.MaxFloatPitch, settings.MaxFloatPitch), 0, heel);
        }
        if (!Flight.OnWater && wake != null)
        {
            wake.Release();
            wake = null;
        }
        transform.SetPositionAndRotation(position, rotation);
        if (Flight.OnWater && !wake && settings.WakeScale > 0)
        {
            wake = new GameObject("Seaplane wake").AddComponent<SeaplaneWake>();
            wake.transform.SetParent(transform, false);
            wake.Initialize(unit, settings);
        }
        motion.SetVelocity(Flight.Speed);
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
            plane.Flight.OnWater) ini.writeValue(sectionName, SavedAfloat, "True");
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Aircraft), nameof(Aircraft.LoadStateFromFile))]
    private static void Load(Aircraft __instance, IniHandler ini, string sectionName, bool isCampaignStateSave)
    {
        if (isCampaignStateSave || !ini.readValue(sectionName, SavedAfloat, false) ||
            For(__instance) is not { } plane || !Water(__instance._geoPosition)) return;
        plane.yaw = __instance.transform.eulerAngles.y;
        plane.Flight.Stop();
    }
}
