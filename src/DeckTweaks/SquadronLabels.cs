using HarmonyLib;
using SeaPower;

namespace DeckTweaks;

[HarmonyPatch]
internal static class SquadronLabels
{
    [HarmonyPostfix, HarmonyPatch(typeof(PendingLaunchTask), MethodType.Constructor, typeof(FlightDeck),
        typeof(VehicleTypeOnBoard), typeof(Loadout), typeof(Squadron), typeof(string), typeof(LaunchTaskParameters), typeof(float), typeof(bool))]
    private static void Pending(PendingLaunchTask __instance, Squadron squadron) => SetLabel(__instance, squadron);

    [HarmonyPostfix, HarmonyPatch(typeof(LaunchTask), MethodType.Constructor, typeof(FlightDeck), typeof(VehicleTypeOnBoard),
        typeof(ObjectBase), typeof(Elevator), typeof(LaunchTaskParameters))]
    private static void Launch(LaunchTask __instance) =>
        SetLabel(__instance, __instance.VehicleType.Squadrons.ElementAtOrDefault(__instance._ltp._squadronIndex));

    [HarmonyPostfix, HarmonyPatch(typeof(RecoveryTask), MethodType.Constructor, typeof(FlightDeck), typeof(ObjectBase),
        typeof(RecoveryPoint), typeof(Elevator))]
    private static void Recovery(RecoveryTask __instance) => SetLabel(__instance,
        __instance.VehicleType?.Squadrons.FirstOrDefault(s => s._name == __instance.Vehicle._obp._objectVariantReference));

    private static void SetLabel(FlightDeckTask task, Squadron? squadron)
    {
        string StripModel(string? name)
        {
            string label = name?.Trim() ?? "";
            foreach (var model in new[] { task.AircraftType, task.VehicleType?.DisplayName })
            {
                if (string.IsNullOrEmpty(model) || !label.StartsWith(model, StringComparison.OrdinalIgnoreCase)) continue;
                if (label.Length == model.Length) return "";
                if (char.IsWhiteSpace(label[model.Length])) return label[model.Length..].TrimStart();
            }
            return label;
        }
        string label = StripModel(squadron?.ShortName);
        if (label.Length == 0)
        {
            label = StripModel(squadron?.DisplayName ?? task.Squadron);
            int space = label.IndexOf(' ');
            if (space > 0 && char.IsDigit(label[0])) label = label[..space];
        }
        task.Squadron = label;
    }
}
