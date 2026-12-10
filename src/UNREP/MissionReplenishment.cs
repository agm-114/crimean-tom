using SeaPower;
using UnityEngine;

namespace UNREP;

internal static class MissionReplenishment
{
    private static IniHandler? loadedMission;

    internal static void QueueOrders()
    {
        var scene = Singleton<SceneCreator>.Instance;
        var ini = scene.MissionIni;
        if (ini == null || ReferenceEquals(ini, loadedMission) || Globals._mainGameViewModel?._isInitialized != true) return;
        loadedMission = ini;
        if (!ini.doesSectionExist("UNREPOrders") || SaveLoadManager.IsASaveFile) return;

        foreach (string key in ini.GetAllKeysOfSection("UNREPOrders"))
        {
            if (!scene.ObjectsByPvKey.TryGetValue(key, out var unit) || unit is not Vessel supplier || !SupplyTransfers.Available(supplier))
            {
                Debug.LogWarning($"[UNREP] Unknown or unavailable supplier {key} in [UNREPOrders].");
                continue;
            }
            var kg = ini.readValue(key, "UNREP_FuelOrderKg", 0f);
            if (kg < 0 || !float.IsFinite(kg))
            {
                Debug.LogWarning($"[UNREP] Invalid UNREP_FuelOrderKg on {key}.");
                continue;
            }
            SupplyPolicy.For(supplier).Enable(supplier, false, true);
            foreach (string receiver in ini.readValue("UNREPOrders", key, "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()))
            {
                if (!scene.ObjectsByPvKey.TryGetValue(receiver, out var target) || target is not Vessel ship || !SupplyTransfers.Available(ship))
                {
                    Debug.LogWarning($"[UNREP] Unknown or unavailable receiver {receiver} for {key}.");
                    continue;
                }
                var job = SupplyTransfers.Plan(supplier, ship);
                string status = SupplyTransfers.Queue(job, kg > 0 ? kg : null);
                Debug.Log($"[UNREP] {key} -> {receiver}: {status}.");
            }
        }
    }

    internal static void Completed(SupplyTransfer job)
    {
        string flag = $"UNREP_Complete_{job.Source._sectionName}_{job.Target._sectionName}";
        if (!Singleton<MissionManager>.Instance._campaignVariables.TryGetValue(flag, out var variable)) return;
        variable._boolValue = true;
        double fuel = job.Supplies.FirstOrDefault(item => item.Stock.Key == "fuel")?.Delivered ?? 0;
        Debug.Log($"[UNREP] {flag}=True at {GameTime.missionElapsedTime:F0}s (fuel delivered {fuel:F1} kg).");
    }
}
