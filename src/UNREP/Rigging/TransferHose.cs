using SeaPower;
using UnityEngine;

namespace UnrepRigging;

// A station visit positions the ships using the first pair. Each hose connects and stows independently.
internal class TransferHose
{
    private class Pair(ShipStation outlet, ShipStation inlet)
    {
        internal ShipStation Outlet => outlet;
        internal ShipStation Inlet => inlet;
        internal RiggedLine? Rig { get; private set; }
        private double retryAt;

        internal bool Connect(Vessel supplier, Vessel receiver)
        {
            if (Rig == null && GameTime.missionElapsedTime >= retryAt)
            {
                retryAt = GameTime.missionElapsedTime + 3;
                var existing = supplier.GetComponents<RiggedLine>().FirstOrDefault(line => line.UsesOutlet(outlet.Section));
                if (existing == null) Rig = MissionRigging.MakeLine(supplier, receiver, outlet, inlet, "SuspendedHose");
                else if (existing.Feeds(receiver, inlet.Section) && !existing.Releasing) Rig = existing;
            }
            return Rig != null && Rig.Connected;
        }
    }

    private readonly Vessel supplier, receiver;
    private readonly List<Pair> pairs = [];
    internal float SeparationNm { get; }
    internal float ForwardOffsetNm { get; }
    internal string SharedRig { get; }
    internal bool SharedRigInUse => SharedRig.Length > 0
        && supplier.GetComponents<RiggedLine>().Any(line => line.SharedRig == SharedRig);
    internal bool BrokeAway => pairs.Any(p => p.Rig != null && p.Rig.Releasing);

    private TransferHose(Vessel supplier, Vessel receiver, int side, float stationNm)
    {
        this.supplier = supplier;
        this.receiver = receiver;
        string outgoing = side > 0 ? "Starboard" : "Port", incoming = side > 0 ? "Port" : "Starboard";
        var outlet = new ShipStation(supplier, "UNREP" + outgoing);
        var inlet = new ShipStation(receiver, "UNREPReceive" + incoming);
        if (!inlet.HasFitting) inlet = new(receiver, "UNREP" + incoming);
        SharedRig = outlet.Field("SharedRig").Text();
        if (!CanSupply(outlet) || !inlet.HasFitting) return;
        float spacing = outlet.Field("AlongsideSeparationNm").Number(stationNm);
        SeparationNm = Mathf.Max(spacing, UNREP.AlongsideClearance.ParallelSeparationNm(supplier, receiver));
        static float Along(Vessel ship, ShipStation station) =>
            Vector3.Dot(station.Guide().Position - ship.transform.position, ship.transform.forward) / 27.559496f;
        ForwardOffsetNm = Along(supplier, outlet) - Along(receiver, inlet);
        pairs.Add(new(outlet, inlet));
        for (int i = 2; ; i++)
        {
            var extraOut = new ShipStation(supplier, $"UNREP{outgoing}{i}");
            var extraIn = new ShipStation(receiver, $"UNREPReceive{incoming}{i}");
            if (!CanSupply(extraOut) || !extraIn.HasFitting) break;
            try
            {
                var from = extraOut.Guide().Position;
                var to = extraIn.Guide().Position;
                if (pairs.Any(p => Vector3.Distance(from, p.Outlet.Guide().Position) < Utils.heightInMeterToUnity(1)
                    || Vector3.Distance(to, p.Inlet.Guide().Position) < Utils.heightInMeterToUnity(1))) continue;
                pairs.Add(new(extraOut, extraIn));
            }
            catch (ArgumentException ex) { Debug.LogWarning($"[UNREP] Skipped optional hose {i}: {ex.Message}"); }
        }
    }

    private static bool CanSupply(ShipStation station) => station.Field("Fitting").Exists
        && station.Field("HoseLengthMeters").Number(0) is > 0 and < float.PositiveInfinity;

    internal static TransferHose? For(Vessel from, Vessel to, int side, float stationNm)
    {
        try
        {
            var hose = new TransferHose(from, to, side, stationNm);
            return float.IsFinite(hose.SeparationNm) && hose.SeparationNm > 0 ? hose : null;
        }
        catch (ArgumentException ex)
        {
            Debug.LogWarning($"[UNREP] Invalid hose station: {ex.Message}");
            return null;
        }
    }

    internal int Connect()
    {
        int flowing = 0;
        foreach (var pair in pairs)
        {
            if (!pair.Connect(supplier, receiver)) break;
            flowing++;
        }
        return flowing;
    }

    internal bool ReturnAlongGuide()
    {
        bool stowed = true;
        foreach (var pair in pairs)
        {
            if (pair.Rig == null || pair.Rig.Releasing) continue;
            pair.Rig.RecoverAlongGuide();
            stowed = false;
        }
        return stowed;
    }
}
