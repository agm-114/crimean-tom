using System.Collections.Generic;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace Gunnery;

internal sealed class IlluminationFlight
{
    private static readonly ConditionalWeakTable<Projectile, IlluminationFlight> Flights = new();
    private readonly IlluminationSettings settings;
    private readonly GeoPosition start, aim;
    private readonly double firedAt;
    private readonly float duration, rise;
    private readonly Vector3 launchDirection;

    [HarmonyPatch(typeof(WeaponSystemGun), "AlignTurret")]
    private static class FlareMount
    {
        // The game has already applied its lead and dispersion here. Its normal mount slew runs next.
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var aim = AccessTools.Field(typeof(WeaponSystemGun), nameof(WeaponSystemGun._projectileAimGeoPosition));
            bool patched = false;
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode != OpCodes.Stfld || !Equals(instruction.operand, aim)) continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldarg_2);
                yield return new CodeInstruction(OpCodes.Ldarg_S, (byte)4);
                yield return CodeInstruction.Call(typeof(FlareMount), nameof(AlignFlare));
                patched = true;
            }
            if (!patched) throw new System.MissingFieldException("Flare alignment hook missing.");
        }

        private static void AlignFlare(WeaponSystemGun gun, bool fixedAngle, Vector3 targetVelocity)
        {
            var ammo = gun._ammoForEngage?._ap;
            if (ammo == null || !IlluminationSettings.Loaded.TryGetValue(ammo, out var settings)) return;
            if (settings.TravelSeconds is float duration)
            {
                gun._projectileAimGeoPosition = gun._projectileAimGeoPosition.OffsetByGridVector(
                    targetVelocity * (duration - (float)gun._projectileToTargetTime));
                gun._projectileToTargetTime = duration;
            }
            Vector3 heading = gun._projectileAimGeoPosition.ToUnity() - gun._mountObject.transform.position;
            heading.y = 0;
            if (heading.sqrMagnitude < 0.000001f) heading = Vector3.ProjectOnPlane(gun._mountObject.transform.forward, Vector3.up);
            float pitch = fixedAngle ? gun._vwp._fixVerticalLaunchAngle : gun._vwp._elevationArc.y;
            // Keep a horizontal component so the game's mount can still resolve azimuth at 90 degrees.
            float angle = Mathf.Clamp(pitch, -89.999f, 89.999f) * Mathf.Deg2Rad;
            gun._solutionVector = (heading.normalized * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle))
                * gun._solutionVector.magnitude;
        }
    }

    private IlluminationFlight(Projectile shell, Vector3 position, IlluminationSettings settings, Vector3 direction, float gamePeak)
    {
        this.settings = settings;
        start = new GeoPosition(position);
        aim = shell._projectileAimGeoPosition;
        firedAt = Projectile.FlightClock;
        duration = Mathf.Max(0.01f, (float)shell._toTargetTime);
        rise = Mathf.Max(0, gamePeak - position.y);
        launchDirection = direction.normalized;
    }

    [HarmonyPatch(typeof(Projectile), nameof(Projectile.fire))]
    private static class Launch
    {
        private static void Postfix(Projectile __instance, Vector3 startPosition, Vector3 direction, float ____maxHeight)
        {
            Flights.Remove(__instance);
            if (IlluminationSettings.Loaded.TryGetValue(__instance._pp, out var settings))
                Flights.Add(__instance, new IlluminationFlight(__instance, startPosition, settings, direction, ____maxHeight));
        }
    }

    [HarmonyPatch(typeof(Projectile), nameof(Projectile.MoveProjectile))]
    private static class Travel
    {
        private static bool Prefix(Projectile __instance, ref Vector3 ____currentPos, ref Vector3 ____lastPos,
            ref Vector3 ____newPos, ref Projectile.State ____state, ref bool ____createBlastzone)
        {
            if (!Flights.TryGetValue(__instance, out var flight)) return true;
            float t = Mathf.Clamp01((float)(Projectile.FlightClock - flight.firedAt) / flight.duration);
            Vector3 origin = flight.start.ToUnity(), target = flight.aim.ToUnity();
            float peak = origin.y + flight.rise;
            if (flight.settings.HeightCeiling is float ceiling) peak = Mathf.Min(peak, target.y + ceiling);
            var end = new Vector3(target.x, peak, target.z);
            // A cubic visual arc leaves the muzzle along the barrel and levels out at release.
            float handle = Vector3.Distance(origin, end) / 3f;
            if (flight.launchDirection.y > 0)
                handle = Mathf.Min(handle, Mathf.Max(0, peak - origin.y) / flight.launchDirection.y);
            Vector3 first = origin + flight.launchDirection * handle;
            Vector3 second = Vector3.Lerp(origin, end, 0.67f);
            second.y = peak;
            Vector3 a = Vector3.Lerp(origin, first, t), b = Vector3.Lerp(first, second, t), c = Vector3.Lerp(second, end, t);
            Vector3 left = Vector3.Lerp(a, b, t), right = Vector3.Lerp(b, c, t);
            Vector3 position = Vector3.Lerp(left, right, t);
            var model = __instance._projectileInstance._object.transform;
            ____lastPos = ____currentPos;
            ____currentPos = ____newPos = position;
            Vector3 tangent = right - left;
            model.position = position;
            if (tangent.sqrMagnitude > 0.000001f) model.forward = tangent;
            if (t < 1) return false;

            Flights.Remove(__instance);
            ____createBlastzone = false;
            ____state = Projectile.State.ToBeDestroyed;
            ActiveFlare.Deploy(__instance, flight.settings, position, Mathf.Min(position.y, target.y));
            return false;
        }
    }
}
