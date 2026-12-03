using SeaPower;
using UnityEngine;

namespace UnrepRigging;

internal class TransferHose
{
    private readonly ShipStation from, to;
    private readonly Vessel supplier, receiver;
    private RiggedLine? rig;
    private double retryAt;
    internal float SeparationNm { get; }
    internal float ForwardOffsetNm { get; }
    internal string SharedRig { get; }
    internal bool SharedRigInUse => SharedRig.Length > 0
        && supplier.GetComponents<RiggedLine>().Any(line => line.SharedRig == SharedRig);
    internal bool BrokeAway => rig != null && rig.Releasing;

    private TransferHose(Vessel supplier, Vessel receiver, int side)
    {
        this.supplier = supplier;
        this.receiver = receiver;
        from = new(supplier, side > 0 ? "UNREPStarboard" : "UNREPPort");
        SharedRig = from.Field("SharedRig").Text();
        string facing = side > 0 ? "Port" : "Starboard";
        var receiving = new ShipStation(receiver, "UNREPReceive" + facing);
        to = receiving.HasFitting ? receiving : new(receiver, "UNREP" + facing);
        if (!from.Field("Fitting").Exists || !to.HasFitting || from.Field("HoseLengthMeters").Number(0) <= 0)
            return;
        float spacing = from.Field("AlongsideSeparationNm").Number((float)UNREP.SupplySettings.StationNm);
        SeparationNm = Mathf.Max(spacing, UNREP.AlongsideClearance.ParallelSeparationNm(supplier, receiver));
        static float Along(Vessel ship, ShipStation station) =>
            Vector3.Dot(station.Guide().Position - ship.transform.position, ship.transform.forward) / 27.559496f;
        ForwardOffsetNm = Along(supplier, from) - Along(receiver, to);
    }

    internal static TransferHose? For(Vessel from, Vessel to, int side)
    {
        try
        {
            var hose = new TransferHose(from, to, side);
            return float.IsFinite(hose.SeparationNm) && hose.SeparationNm > 0 ? hose : null;
        }
        catch (ArgumentException ex)
        {
            Debug.LogWarning($"[UNREP] Invalid hose station: {ex.Message}");
            return null;
        }
    }

    internal bool Connect()
    {
        if (rig == null && GameTime.missionElapsedTime >= retryAt)
        {
            retryAt = GameTime.missionElapsedTime + 3;
            rig = supplier.GetComponents<RiggedLine>().FirstOrDefault(line => line.OnReceiver(receiver))
                ?? MissionRigging.MakeLine(supplier, receiver, from, to, "SuspendedHose");
        }
        return rig != null && rig.Connected;
    }

    internal bool ReturnAlongGuide()
    {
        if (rig == null || rig.Releasing) return true;
        rig.RecoverAlongGuide();
        return false;
    }
}
