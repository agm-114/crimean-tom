using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace Gunnery;

[HarmonyPatch(typeof(SensorUtils), nameof(SensorUtils.ModifyVisualIdentificationRangeByEnvironmentalConditions))]
internal static class IlluminatedRange
{
    private static void Postfix(ObjectBase targetObject, float nightVisionLevel, Vector3 ownPosition,
        Vector3 targetPosition, float visualIdentificationRange, bool submarineMastsDetection,
        bool useIrLevels, bool ignoreClouds, ref float __result)
    {
        if (useIrLevels || targetObject == null || !ActiveFlare.Any) return;
        float strength = ActiveFlare.At(targetPosition, out _);
        if (strength <= 0) return;
        // This native branch applies weather and sea state without applying the sky-light factor.
        float daylight = SensorUtils.ModifyVisualIdentificationRangeByEnvironmentalConditions(targetObject,
            nightVisionLevel, ownPosition, targetPosition, visualIdentificationRange, submarineMastsDetection,
            useIrLevels: true, ignoreClouds: ignoreClouds);
        __result = Mathf.Max(__result, strength * daylight);
    }
}

[HarmonyPatch(typeof(SensorSystemsLink), nameof(SensorSystemsLink.OnUpdate))]
internal sealed class IlluminatedScan
{
    private static readonly ConditionalWeakTable<SensorSystemsLink, IlluminatedScan> Sweeps = new();
    private float previous = -1;
    private long cycle;

    // A fractional rate gets an extra slot in the corresponding fraction of full scan cycles.
    internal static int ScanSlots(float speed, long cycle)
    {
        int whole = Mathf.FloorToInt(speed);
        double fraction = speed - whole;
        return whole + (int)(System.Math.Floor((cycle + 1) * fraction) - System.Math.Floor(cycle * fraction));
    }

    private static void Postfix(SensorSystemsLink __instance, float percentageAlong,
        List<SensorSystemVisual> ____visualSystems, Dictionary<object, float> ____updateTimes)
    {
        if (!ActiveFlare.Any || GameTime.missionSessionTime < 3f)
        {
            Sweeps.Remove(__instance);
            return;
        }
        var sweep = Sweeps.GetOrCreateValue(__instance);
        float from = sweep.previous;
        sweep.previous = percentageAlong;
        if (from < 0 || from == percentageAlong) return;
        if (from > percentageAlong)
        {
            from -= 1;
            sweep.cycle++;
        }
        foreach (var sensor in ____visualSystems)
        {
            if (!sensor.CanProduceContacts || sensor._systemType != BaseSystem.SystemType.SensorVisual ||
                !____updateTimes.TryGetValue(sensor, out float offset)) continue;
            float start = from - offset, end = percentageAlong - offset;
            if (Mathf.FloorToInt(start) != Mathf.FloorToInt(end)) continue; // Native full scan.
            uint due = ActiveFlare.ScanMask(start, end);
            if (due == 0) continue;
            foreach (var target in Singleton<ObjectsManager>.Instance._listOfAllObjects)
            {
                if (target == null || sensor._identifiedObjects.Contains(target)) continue;
                ActiveFlare.At(target.transform.position, out float speed);
                int slots = ScanSlots(speed, sweep.cycle + (end < 0 ? -1 : 0));
                if (slots <= 1 ||
                    (due & (1u << (slots - 1))) == 0) continue;
                bool known = sensor._detectedObjects.Contains(target);
                int count = sensor._detectedObjects.Count;
                sensor.CheckObjectDetection(target);
                if (known && sensor._detectedObjects.Count > count) sensor._detectedObjects.RemoveAt(count);
            }
        }
    }
}
