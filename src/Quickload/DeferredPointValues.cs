using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using SeaPower;
using SP.Internals;
using Debug = UnityEngine.Debug;
using GameInternals = SP.Internals.Generated.Seapower_Scripts;

namespace Quickload;

[HarmonyPatch]
internal static class DeferredPointValues
{
    private const double FrameBudgetMilliseconds = 8;
    private delegate void ApplyPrice(string folder, string name, SimpleObjectParameters unit, ref int computed, ref int cached);
    private static readonly ApplyPrice apply = GameInternals.SeaPower_PointValueCalculator.Methods.ApplyValues.Info.Bind<ApplyPrice>();
    private static readonly MethodInfo mirrorCosts = GameInternals.SeaPower_UnitMetadataProvider.Methods.MirrorLoadoutUnitCosts.Info;
    private static readonly Action<UnitMetadataProvider> mirror = mirrorCosts.Bind<Action<UnitMetadataProvider>>();
    private static readonly HashSet<SimpleObjectParameters> applied =
        GameInternals.SeaPower_PointValueCalculator.Fields._applied.Info.StaticGetter<HashSet<SimpleObjectParameters>>()();
    private static readonly MethodInfo dump = GameInternals.SeaPower_PointValueDump.Methods.Dump.Info;
    private static readonly MethodInfo dumpAmmo = GameInternals.SeaPower_PointValueAmmoPricer.Methods.DumpCsv.Info;
    private static readonly FieldInfo computedAmmo = GameInternals.SeaPower_PointValueAmmoPricer.Fields._computed.Info;
    private static UnitMetadataProvider? pending;
    private static bool taking;
    internal static bool Running => pending != null;

    internal static void Reset()
    {
        pending = null;
        taking = false;
        PreparedPriceHash.Clear();
        PointValueDisplay.Reset();
    }

    internal static IEnumerator LoadUnitMetadata(IEnumerator native)
    {
        taking = true;
        try { yield return native; }
        finally { taking = false; }
    }

    private static MethodBase TargetMethod() => AccessTools.Method(typeof(UnitMetadataProvider)
        .GetNestedTypes(BindingFlags.NonPublic).Single(type => type.Name.StartsWith("<<OnStart>g__LoadUnitMetadata|", StringComparison.Ordinal)), "MoveNext");

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Defer(IEnumerable<CodeInstruction> code)
    {
        var instructions = code.ToList();
        var ensureValues = GameInternals.SeaPower_PointValueCalculator.Methods.EnsureValues.Info;
        var ensure = instructions.Where(i => i.Calls(ensureValues)).ToArray();
        var sync = instructions.Where(i => i.Calls(mirrorCosts)).ToArray();
        if (ensure.Length != 1 || sync.Length != 1) return instructions;
        ensure[0].operand = AccessTools.Method(typeof(DeferredPointValues), nameof(Queue));
        sync[0].opcode = OpCodes.Call;
        sync[0].operand = AccessTools.Method(typeof(DeferredPointValues), nameof(MirrorWhenReady));
        return instructions;
    }

    private static void Queue(Dictionary<(string, string), (int, SimpleObjectParameters)> units)
    {
        if (taking) pending = Singleton<UnitMetadataProvider>.Instance;
        else PointValueCalculator.EnsureValues(units);
    }

    private static void MirrorWhenReady(UnitMetadataProvider provider)
    {
        if (pending != provider) mirror(provider);
    }

    internal static IEnumerator Recalculate()
    {
        if (pending is not { } provider) yield break;
        var total = Stopwatch.StartNew();
        PointValueTuning.EnsureLoaded();
        PointValueRoleScorers.AaWeaponDebug.Clear();
        PointValueRoleScorers.AirLoadoutDebug.Clear();
        PointValueMissileKinematics.ClearMemo();
        int computed = 0, cached = 0;
        int ammoBefore = (int)computedAmmo.GetValue(null);
        var clock = Stopwatch.StartNew();
        TimeSpan frameWait = TimeSpan.Zero;
        TimeSpan setupTime = total.Elapsed;
        foreach (var (key, (_, unit)) in provider.UnitData)
        {
            if (unit?._ini == null || unit.IsLoadoutUnit || key.Item1 == "biologic" || !applied.Add(unit)) continue;
            try { apply(key.Item1, key.Item2, unit, ref computed, ref cached); }
            catch (Exception error) { Debug.LogWarning($"[Quickload] Could not price {key.Item1}/{key.Item2}: {error.Message}"); }
            if (clock.Elapsed.TotalMilliseconds < FrameBudgetMilliseconds) continue;
            TimeSpan yielded = total.Elapsed;
            yield return null;
            frameWait += total.Elapsed - yielded;
            clock.Restart();
        }
        TimeSpan unitTime = total.Elapsed - setupTime - frameWait;
        foreach (string file in Singleton<FileManager>.Instance.GetFiles("ammunition", "*.ini"))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            if (name.Length == 0 || name.Equals("damage", StringComparison.OrdinalIgnoreCase)) continue;
            try { PointValueAmmoPricer.GetDetail(name); }
            catch (Exception error) { Debug.LogWarning($"[Quickload] Could not price ammunition {name}: {error.Message}"); }
            if (clock.Elapsed.TotalMilliseconds < FrameBudgetMilliseconds) continue;
            TimeSpan yielded = total.Elapsed;
            yield return null;
            frameWait += total.Elapsed - yielded;
            clock.Restart();
        }
        TimeSpan ammoTime = total.Elapsed - setupTime - unitTime - frameWait;
        mirror(provider);
        PointValueCache.Flush();
        pending = null;
        PointValueDisplay.Publish(provider.UnitData);
        Debug.Log($"[Quickload] Reused {PreparedPriceHash.Clear()} verified unit price hashes.");
        TimeSpan publishTime = total.Elapsed - setupTime - unitTime - ammoTime - frameWait;
        Debug.Log($"[Quickload] Pricing breakdown (ms): setup {setupTime.TotalMilliseconds:F0}, units {unitTime.TotalMilliseconds:F0}, ammo {ammoTime.TotalMilliseconds:F0}, publish and flush {publishTime.TotalMilliseconds:F0}, between frames {frameWait.TotalMilliseconds:F0}.");
        Debug.Log($"[Quickload] Point values ready ({computed} recalculated, {cached} from cache).");
        if ((int)computedAmmo.GetValue(null) > ammoBefore) dumpAmmo.Invoke(null, null);
        if (computed > 0) dump.Invoke(null, [provider.UnitData]);
    }
}
