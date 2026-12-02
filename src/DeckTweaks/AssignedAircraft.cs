using System.Reflection;
using HarmonyLib;
using SeapowerUI.ViewModels;

namespace DeckTweaks;

[HarmonyPatch]
internal static class AssignedAircraft
{
    private static IEnumerable<MethodBase> TargetMethods() =>
        new[] { nameof(FlightDeckViewModel.Launch), nameof(FlightDeckViewModel.Ready), nameof(FlightDeckViewModel.UpdateFlightDeck) }
            .Select(name => AccessTools.Method(typeof(FlightDeckViewModel), name));

    private static void Prefix(FlightDeckViewModel __instance, out int __state) => __state = __instance.Assigned;

    private static void Postfix(FlightDeckViewModel __instance, int __state)
    {
        if (__state <= 0) return;
        int count = __instance.AssignedVariants is { Count: > 0 } choices ? Math.Min(__state, choices[^1]) : 0;
        if (__instance.Assigned != count) __instance.Assigned = count;
    }
}
