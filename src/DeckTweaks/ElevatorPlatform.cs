using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace DeckTweaks;

[HarmonyPatch]
internal class ElevatorPlatform(List<Vector3> vertices)
{
    private static readonly ConditionalWeakTable<Elevator, ElevatorPlatform> platforms = new();
    [HarmonyPostfix, HarmonyPatch(typeof(FlightDeck), nameof(FlightDeck.LoadFromInI))]
    private static void Read(FlightDeck __instance, IniHandler ini)
    {
        foreach (var lift in __instance._elevators) platforms.Remove(lift);
        int count = ini.readValue("FlightDeck", DeckZoneIni.COUNT_KEY, 0, performLogging: false);
        for (int i = 1; i <= count; i++)
        {
            string section = $"DeckZone{i}";
            string name = ini.readValue(section, "Elevator", "", performLogging: false);
            if (__instance._elevators.Find(e => e._sectionName == name) is not { } lift || platforms.TryGetValue(lift, out _)) continue;
            int n = ini.readValue(section, "NumberOfPoints", 0, performLogging: false);
            if (n >= 3) platforms.Add(lift, new(Enumerable.Range(1, n)
                .Select(j => ini.readValue(section, $"Point{j}", Vector3.zero)).ToList()));
        }
    }

    internal static bool OnPlatform(LaunchTask task)
    {
        if (task._elevator is not { } lift || task.Vehicle == null || !task.Vehicle.transform.IsChildOf(task._flightDeck._baseObject.transform)) return false;
        if (!platforms.TryGetValue(lift, out var platform)) return lift.OccupyingObject == task.Vehicle || task._stateMachine.CurrentState is RaiseElevator;
        return platform.Contains(task._flightDeck._baseObject.transform.InverseTransformPoint(task.Vehicle.transform.position));
    }

    private bool Contains(Vector3 point)
    {
        bool inside = false;
        for (int i = 0, j = vertices.Count - 1; i < vertices.Count; j = i++)
        {
            var a = vertices[i];
            var b = vertices[j];
            if ((a.z > point.z) != (b.z > point.z) && point.x < (b.x - a.x) * (point.z - a.z) / (b.z - a.z) + a.x) inside = !inside;
        }
        return inside;
    }
}
