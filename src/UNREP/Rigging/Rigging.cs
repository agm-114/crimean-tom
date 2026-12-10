using System.Collections;
using HarmonyLib;
using SeaPower;
using UnityEngine;
using UnrepRigging.Vertrep;

namespace UnrepRigging;

[HarmonyPatch(typeof(SceneCreator), "LoadMission")]
internal static class MissionRigging
{
    private static void Postfix(ref IEnumerator __result) => __result = FinishLoad(__result);

    private static IEnumerator FinishLoad(IEnumerator original)
    {
        while (original.MoveNext()) yield return original.Current;
        try { Attach(Singleton<SceneCreator>.Instance); }
        catch (Exception ex) { Debug.LogError($"[UNREP rigging] Could not rig scenario: {ex}"); }
    }

    private static void Attach(SceneCreator scene)
    {
        const string section = "UNREPRigging";
        var ini = scene.MissionIni;
        if (ini?.doesSectionExist(section) != true) return;
        Vessel? Ship(string key) => scene.ObjectsByPvKey.TryGetValue(ini.readValue(section, key, ""), out var ship)
            ? ship as Vessel : null;
        var supplier = Ship("Supplier");
        var receiver = Ship("Receiver");
        if (supplier == null || receiver == null || supplier == receiver)
            throw new InvalidOperationException("Supplier and Receiver must name two different vessel sections.");
        supplier.StartCoroutine(DeployLines(ini, supplier, receiver, ini.readValue(section, "NumberOfLines", 0)));
    }

    private static IEnumerator DeployLines(IniHandler ini, Vessel supplier, Vessel receiver, int count)
    {
        RiggedLine? previousHose = null;
        for (int i = 1; i <= count; i++)
        {
            string key = $"UNREPLine{i}";
            ShipStation Station(Vessel ship, string role) => new(ship,
                ini.readValue(key, role + "Station", ""), ini, key, role);
            string kind = ini.readValue(key, "Type", "");
            bool hose = kind == "SuspendedHose" && ini.readValue(key, "ShowHose", true);
            if (hose && previousHose is not null)
            {
                while (previousHose != null && !previousHose.Connected)
                {
                    if (previousHose.Releasing || previousHose.Returning || receiver == null || receiver.IsDestroyed) yield break;
                    yield return null;
                }
                if (previousHose == null) yield break;
            }
            var rig = MakeLine(supplier, receiver, Station(supplier, "Supplier"), Station(receiver, "Receiver"), kind, ini, key);
            if (!hose) continue;
            if (rig == null) yield break;
            previousHose = rig;
        }
    }

    internal static RiggedLine? MakeLine(Vessel supplier, Vessel receiver, ShipStation from, ShipStation to,
        string kind, IniHandler? ini = null, string key = "UNREP transfer")
    {
        float sag = from.Field("SagMeters", "SagMeters").Number(1);
        float diameter = from.Field("DiameterMeters", "DiameterMeters").Number(0.1f);
        if (kind is not ("Wire" or "Hose" or "SuspendedHose" or "AsternHose") || !Finite(sag) || sag < 0 || !Finite(diameter) || diameter <= 0)
        {
            Debug.LogWarning($"[UNREP rigging] Invalid fittings or line settings in [{key}].");
            return null;
        }
        bool showHose = ini?.readValue(key, "ShowHose", true) ?? true;
        if (kind is ("Hose" or "AsternHose") && !showHose) return null;
        var shared = from.Field("SharedRig").Text();
        if (kind == "SuspendedHose" && shared.Length > 0 &&
            supplier.GetComponents<RiggedLine>().Any(line => line.SharedRig == shared)) return null;
        var cable = Singleton<ResourceLoader>.Instance
            .getGameObjectResource("effects/ships/emitters/Towed_Array_Line_Thin", true)
            ?.GetComponentInChildren<LineRenderer>(true)?.sharedMaterial;
        if (cable == null) return null;
        var rig = supplier.gameObject.AddComponent<RiggedLine>();
        try
        {
            float Seconds(string name, float fallback)
            {
                float value = from.Field(name, name).Number(fallback);
                return Finite(value) && value >= 0 ? value : throw new ArgumentException(name);
            }
            rig.Connect(from, to.Guide(), sag, diameter, kind, cable,
                kind == "Hose" ? 0 : Seconds("CableTravelSeconds", 6), Seconds("HosePayoutSeconds", 10));
            if (kind == "SuspendedHose" && showHose) rig.HangHose(ini, key, from, to, cable);
            if (kind == "Hose" && showHose)
            {
                rig.HideStowedHose(from);
                rig.HideStowedHose(to);
            }
            return rig;
        }
        catch (Exception ex)
        {
            UnityEngine.Object.Destroy(rig);
            Debug.LogWarning($"[UNREP rigging] Skipped [{key}]: {ex.Message}");
            return null;
        }
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}

internal readonly struct Fitting(Vessel ship, Transform? mesh, Vector3 offset)
{
    internal Vessel Ship { get; } = ship;
    internal Vector3 Position => mesh != null ? mesh.TransformPoint(offset) : Ship.transform.position + Ship.transform.rotation * offset;
    internal Fitting At(Vector3 metres) => new(Ship, mesh, metres * Utils.heightInMeterToUnity(1));
    internal Fitting Raised(float metres) => new(Ship, mesh, offset + Vector3.up * Utils.heightInMeterToUnity(metres));
    internal static Fitting Read(Vessel ship, Vector3 metres, string meshName)
    {
        Transform? frame = null;
        if (meshName.Length > 0)
        {
            frame = ship.GetComponentsInChildren<MeshFilter>(true)
                .FirstOrDefault(filter => filter.sharedMesh != null && filter.sharedMesh.name == meshName)?.transform;
            if (frame == null) throw new ArgumentException($"Missing fitting mesh {meshName} on {ship._sectionName}");
        }
        return new(ship, frame, metres * Utils.heightInMeterToUnity(1));
    }
}

internal class RiggedLine : MonoBehaviour
{
    private readonly Vector3[] points = new Vector3[33];
    private Vector3[] display = new Vector3[33];
    private Fitting[] deckPins = [];
    private float bend, bendVelocity;
    private double lastBendTime;
    private const int DeckSteps = 5;
    private Vector3[]? releasedGuide;
    private Quaternion lastRotation;
    private double connectedAt, releasedAt;
    private double? returnStarted;
    private float returnFrom, returnRate;
    private float cableSeconds, payoutSeconds, recoverySpeed, recoverySeconds, stowedDrop;
    private ShipStation? stowedSupplier, stowedReceiver;
    private string? outletSection, inletSection;
    private Fitting supplier, receiver;
    private float sag;
    private AsternHose? asternHose;
    private bool asternConnected;
    private HoseTube? tube;
    private MessengerLine? messenger;
    private Material? ownedMaterial;
    internal string SharedRig { get; private set; } = "";
    private SuspendedHose? hanging;
    private readonly List<Action> restoreStowed = [];
    private static readonly float Unit = Utils.heightInMeterToUnity(1);

    internal void Connect(ShipStation station, Fitting to, float sagMeters,
        float diameterMeters, string kind, Material cable, float cableTravel, float hosePayout)
    {
        var from = supplier = station.Guide();
        if (kind == "SuspendedHose") SharedRig = station.Field("SharedRig").Text();
        receiver = to;
        sag = sagMeters * Unit;
        cableSeconds = cableTravel;
        payoutSeconds = hosePayout;
        connectedAt = GameTime.missionElapsedTime;
        bool astern = kind == "AsternHose";
        var surface = astern || kind == "Hose" ? station.HoseSurface() : null;
        var material = surface?.Material ?? (astern || kind == "Hose" ? HoseTube.RubberMaterial(cable) : cable);
        if (surface == null && material != cable) ownedMaterial = material;
        if (astern)
        {
            asternHose = new(from.Position, Vector3.Distance(from.Position, to.Position), Unit, hosePayout, cableTravel);
            deckPins = station.DeckPath(from);
            display = new Vector3[points.Length + deckPins.Length * DeckSteps];
            lastBendTime = connectedAt;
        }
        float spanMeters = Vector3.Distance(from.Position, to.Position) / Unit;
        tube = new HoseTube(transform, material, display.Length, diameterMeters * Unit / 2, spanMeters / (points.Length - 1), surface);
        if (cableTravel > 0 && kind is ("Wire" or "SuspendedHose" or "AsternHose"))
        {
            messenger = new(transform, cable, points.Length, (astern ? .018f : diameterMeters / 4) * Unit, spanMeters, cableTravel);
            messenger.Hide();
        }
        Draw();
        Debug.Log($"[UNREP rigging] Drew {kind} between {from.Ship._sectionName} and {to.Ship._sectionName}, span {spanMeters:F1} m.");
    }

    internal void HangHose(IniHandler? ini, string section, ShipStation from, ShipStation to, Material cable)
    {
        float Metres(string key, float fallback)
        {
            float value = from.Field(key, key).Number(fallback);
            return value > 0 && !float.IsInfinity(value) ? value * Unit : throw new ArgumentException(key);
        }
        int loops = from.Field("HoseLoopCount", "HoseLoopCount").Count(4);
        if (loops is < 1 or > 64) throw new ArgumentOutOfRangeException("HoseLoopCount");
        float drop = Metres("HookLengthMeters", 0.6f), hookRadius = Metres("HookDiameterMeters", 0.06f) / 2;
        float depth = Metres("LoopSagMeters", 1.5f), hoseRadius = Metres("HoseDiameterMeters", 0.3f) / 2;
        float Payout(ShipStation station)
        {
            float metres = station.Field("HoseLengthMeters").Number(0);
            return float.IsFinite(metres) && metres >= 0 ? metres * Unit : throw new ArgumentException("HoseLengthMeters");
        }
        float length = ini?.doesKeyExist(section, "HoseLengthMeters") == true ? Metres("HoseLengthMeters", 0)
            : Payout(from) + (ini == null ? 0 : Payout(to));
        recoverySpeed = Metres("HoseRecoveryMetersPerSecond", 1.5f);
        var inlet = from.DeckPath(supplier);
        var outlet = to.DeckPath(receiver);
        var surface = from.HoseSurface();
        var rubber = surface?.Material ?? HoseTube.RubberMaterial(cable);
        if (surface == null && rubber != cable) ownedMaterial = rubber;
        float slack = from.Field("HoseBreakawaySlackMeters", "HoseBreakawaySlackMeters").Number(10);
        if (!float.IsFinite(slack) || slack < 0) throw new ArgumentException("HoseBreakawaySlackMeters");
        hanging = new SuspendedHose(transform, cable, rubber, points, loops, drop, hookRadius, depth, hoseRadius,
            length, slack * Unit, supplier, receiver, inlet, outlet, surface);
        outletSection = from.Section;
        inletSection = to.Section;
        stowedSupplier = from;
        stowedReceiver = to;
    }

    internal void HideStowedHose(ShipStation station, bool supplierSide = false)
    {
        if (station.HideStowed(supplierSide ? supplier.Position : receiver.Position, out float drop) is not { } restore) return;
        restoreStowed.Add(restore);
        if (supplierSide) stowedDrop = drop;
    }

    internal bool UsesOutlet(string section) => outletSection == section;
    internal bool Feeds(Vessel ship, string inlet) => receiver.Ship == ship && inletSection == inlet;
    internal bool Connected => !Returning && releasedGuide == null && hanging?.Received == true;
    internal bool Returning => returnStarted.HasValue;
    internal bool Releasing => releasedGuide != null;

    internal void RecoverAlongGuide()
    {
        if (Returning || Releasing) return;
        returnStarted = GameTime.missionElapsedTime;
        returnFrom = Mathf.Clamp((float)(returnStarted.Value - connectedAt), 0, cableSeconds + payoutSeconds);
        float travel = (hanging?.Length ?? 0) / Mathf.Max(recoverySpeed, 1e-6f);
        returnRate = travel > 0 && payoutSeconds > 0 ? Mathf.Min(1, payoutSeconds / travel) : 1;
        Debug.Log("[UNREP rigging] Returning hose along the guide.");
    }

    internal void Disconnect(string reason)
    {
        if (releasedGuide != null) return;
        if (stowedSupplier != null || hanging == null || supplier.Ship == null || receiver.Ship == null)
        {
            Destroy(this);
            return;
        }
        releasedGuide = (Vector3[])display.Clone();
        releasedAt = GameTime.missionElapsedTime;
        recoverySeconds = Mathf.Max(0.1f, hanging.BeginRecovery(supplier.Ship, receiver.Ship, stowedDrop) / recoverySpeed);
        Debug.Log($"[UNREP rigging] {reason} Receiving fitting released. Haul-in takes {recoverySeconds:F1} s after the drop.");
        if (hanging.Received) SpillFuel(hanging.ReceivingEnd);
    }

    private void SpillFuel(Vector3 position)
    {
        var effect = receiver.Ship._obp._oilSlickEffect;
        if (effect?._isAvailable != true) effect = supplier.Ship._obp._oilSlickEffect;
        if (effect?._isAvailable != true) return;
        position.y = 0;
        var slick = Singleton<EffectsManager>.Instance.spawnEffect(new EffectParameters(effect, position));
        if (slick == null || !slick.TryGetComponent<ParticleSystem>(out var particles)) return;
        // Replace the sinking ship's burst on this instance. The next pool user gets the stock settings.
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        // The stock slick binds this frame in Start, after a breakaway can emit its particle.
        if (slick.TryGetComponent<SetCustomWorldLocation>(out _) && GameObject.Find("ParticlesWorldLocation") is { } world)
        {
            main.simulationSpace = ParticleSystemSimulationSpace.Custom;
            main.customSimulationSpace = world.transform;
        }
        var frame = main.simulationSpace switch
        {
            ParticleSystemSimulationSpace.Custom => main.customSimulationSpace,
            ParticleSystemSimulationSpace.Local => particles.transform,
            _ => null
        };
        particles.Emit(new ParticleSystem.EmitParams {
            position = frame == null ? position : frame.InverseTransformPoint(position),
            startSize = Utils.heightInMeterToUnity(10), startLifetime = 60
        }, 1);
    }

    private void LateUpdate()
    {
        if (tube == null) return;
        if (supplier.Ship == null || supplier.Ship.IsDestroyed ||
            (releasedGuide == null && (receiver.Ship == null || receiver.Ship.IsDestroyed))) Destroy(this);
        else
        {
            try { Draw(); }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UNREP rigging] Could not animate rig: {ex.Message}");
                Destroy(this);
            }
        }
    }

    private void Draw()
    {
        double now = GameTime.missionElapsedTime;
        if (asternHose != null)
        {
            DrawAstern(asternHose, now);
            return;
        }
        if (releasedGuide != null)
        {
            float time = (float)(now - releasedAt);
            float winchTime = Mathf.Max(0, time - 3);
            const float ramp = 2;
            float paidInTime = winchTime < ramp ? 0.5f * winchTime * winchTime / ramp : winchTime - ramp * 0.5f;
            float recovered = Mathf.Clamp01(paidInTime / recoverySeconds);
            var pose = new ReleasePose(releasedGuide[0], lastRotation, supplier);
            hanging!.DrawReleased(pose, supplier.Ship.UnityVelocityVector, time, recovered, releasedGuide, display);
            tube!.Set(display);
            if (recovered >= 1)
            {
                Debug.Log($"[UNREP rigging] Hose stowed with {hanging.RemainingDrop / Unit:F1} m hanging. Hull contact corrections: {hanging.HullContacts}.");
                Destroy(this);
            }
            return;
        }

        float elapsed = (float)(now - connectedAt);
        if (returnStarted is double began)
        {
            float time = (float)(now - began);
            float wind = Mathf.Max(0, returnFrom - cableSeconds);
            float windSeconds = wind / returnRate;
            elapsed = time < windSeconds ? returnFrom - time * returnRate : Mathf.Min(returnFrom, cableSeconds) - (time - windSeconds);
            if (elapsed <= 0)
            {
                Debug.Log("[UNREP rigging] Hose and guide stowed.");
                Destroy(this);
                return;
            }
        }
        var start = supplier.Position;
        var end = receiver.Position;
        SampleCurve(start, end, sag, points);
        if (elapsed < cableSeconds)
        {
            float progress = Mathf.Clamp01(elapsed / cableSeconds);
            if (Returning && hanging != null)
            {
                hanging.Hide();
                RestoreStowedHoses();
            }
            if (Returning && returnFrom >= cableSeconds)
            {
                for (int i = 0; i < display.Length; i++)
                    display[i] = MessengerLine.Sample(points, progress * i / (display.Length - 1));
                tube!.Visible = progress > 0;
            }
            else if (messenger != null)
                tube!.Visible = messenger.Draw(points, display, progress);
        }
        else
        {
            float payout = payoutSeconds == 0 ? 1 : Mathf.Clamp01((elapsed - cableSeconds) / payoutSeconds);
            if (hanging != null && payout > 0)
            {
                if (!hanging.Draw(points, payout, Returning))
                {
                    Disconnect($"Hose at breakaway limit ({hanging.SlackMetres:F1} m slack).");
                    return;
                }
                if (stowedSupplier != null)
                {
                    HideStowedHose(stowedSupplier, true);
                    stowedSupplier = null;
                    Debug.Log("[UNREP rigging] Guide across. Paying out hose.");
                }
                if (hanging.Received && stowedReceiver != null)
                {
                    HideStowedHose(stowedReceiver);
                    stowedReceiver = null;
                    Debug.Log($"[UNREP rigging] Hose connected at receiver: {hanging.Length / Unit:F1} m, including {hanging.CoilLength / Unit:F1} m on deck.");
                }
            }
            messenger?.Hide();
            points.CopyTo(display, 0);
            tube!.Visible = true;
        }
        lastRotation = supplier.Ship.transform.rotation;
        if (tube!.Visible) tube.Set(display);
    }

    private void DrawAstern(AsternHose hose, double now)
    {
        float elapsed = Mathf.Max(0, (float)(now - lastBendTime));
        float dt = Mathf.Min(elapsed, .1f);
        lastBendTime = now;
        var right = supplier.Ship.transform.right;
        float load = Vector3.Dot(hose.Pull + Vector3.down, right);
        if (dt > 0) bend = Mathf.SmoothDamp(bend, Mathf.Clamp(load, -1, 1), ref bendVelocity, .35f, Mathf.Infinity, dt);
        int at = 0;
        for (int i = 0; i < deckPins.Length; i++)
        {
            var a = deckPins[i].Position;
            var b = i + 1 < deckPins.Length ? deckPins[i + 1].Position : supplier.Position;
            var lateral = Vector3.Cross(supplier.Ship.transform.up, b - a).normalized;
            float travel = Mathf.Min(.12f * Unit, .12f * Vector3.Distance(a, b)) * bend * Vector3.Dot(lateral, right);
            for (int j = 0; j < DeckSteps; j++)
            {
                float t = j / (float)DeckSteps;
                display[at++] = Vector3.Lerp(a, b, t) + lateral * (4 * t * (1 - t) * travel);
            }
        }
        hose.Draw(supplier, receiver, elapsed, display, at, messenger);
        tube!.Visible = true;
        tube.Set(display);
        if (!hose.Connected || asternConnected) return;
        float span = Vector3.Distance(supplier.Position, receiver.Position);
        asternConnected = true;
        Debug.Log($"[UNREP rigging] Astern hose reached the receiving bow. Span {span / Unit:F1} m.");
    }

    internal static void SampleCurve(Vector3 start, Vector3 end, float sag, Vector3[] result)
    {
        var delta = end - start;
        float span = new Vector2(delta.x, delta.z).magnitude;
        double a = 0, x0 = 0;
        bool curved = sag > 0 && TransferMath.CatenaryFit(span, Math.Abs(delta.y), sag, out a, out x0);
        float low = Math.Min(start.y, end.y);
        result[0] = start;
        result[^1] = end;
        for (int i = 1; i < result.Length - 1; i++)
        {
            float t = i / (float)(result.Length - 1);
            result[i] = start + t * delta;
            if (curved) result[i].y = low + (float)TransferMath.CatenaryY(span * (delta.y >= 0 ? t : 1 - t), a, x0, sag);
        }
    }

    private void RestoreStowedHoses()
    {
        restoreStowed.ForEach(restore => restore());
        restoreStowed.Clear();
    }

    private void OnDestroy()
    {
        messenger?.Destroy();
        tube?.Destroy();
        hanging?.Destroy();
        RestoreStowedHoses();
        if (ownedMaterial != null) Destroy(ownedMaterial);
    }
}
