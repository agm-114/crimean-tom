using Ceto;
using UnityEngine;

namespace UnrepRigging;

internal class AsternHose
{
    private enum Stage { Shot, Lowering, Streaming, Hauling, Connected, Released }
    private Stage stage;
    private readonly float unit, capacity, feedRate, shotSeconds;
    private Vector3 lastAnchor, floatingOffset, waterBend;
    private float paid, fall, fallSpeed, shotTime, haul, haulSeconds;
    internal bool Connected => stage == Stage.Connected;
    internal Vector3 Pull { get; private set; } = Vector3.down;

    internal AsternHose(Vector3 anchor, float span, float unit, float seconds, float shotSeconds)
    {
        this.unit = unit;
        this.shotSeconds = shotSeconds;
        lastAnchor = anchor;
        capacity = Mathf.Max(25 * unit, 2 * span + 20 * unit);
        feedRate = seconds > 0 ? capacity / seconds : 20 * unit;
    }

    internal static float Water(Vector3 p) => Ocean.Instance == null ? 0 : Ocean.Instance.QueryWaves(p.x, p.z);
    private static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

    internal void Draw(Fitting stern, Fitting bow, float dt, Vector3[] output, int offset, MessengerLine? line)
    {
        var anchor = stern.Position;
        var target = bow.Position;
        var velocity = Flat(stern.Ship.UnityVelocityVector);
        var motion = Flat(anchor - lastAnchor);
        if ((motion - velocity * dt).magnitude > unit * (5 + 20 * dt))
            motion = velocity * dt; // Camera origin rebased.
        lastAnchor = anchor;
        float drop = Mathf.Max(0, anchor.y - Water(anchor));

        if (stage == Stage.Shot)
        {
            shotTime += dt;
            float ready = Mathf.Min(1.5f, shotSeconds * .25f);
            line?.DrawPickup(anchor, target, anchor, Mathf.Max(0, shotTime - ready), shotSeconds - ready);
            for (int i = offset; i < output.Length; i++) output[i] = anchor;
            if (shotTime < shotSeconds) return;
            stage = Stage.Lowering;
            Debug.Log("[UNREP rigging] Astern pickup line across. Paying out hose.");
        }
        if (stage == Stage.Lowering)
        {
            fallSpeed = Mathf.Min(feedRate, fallSpeed + 9.81f * unit * dt);
            fall = Mathf.Min(drop, fall + fallSpeed * dt);
            for (int i = offset; i < output.Length; i++)
                output[i] = anchor + Vector3.down * fall * ((i - offset) / (float)(output.Length - 1 - offset));
            line?.DrawPickup(anchor, target, output[^1], shotSeconds, shotSeconds);
            if (fall < drop) return;
            paid = drop;
            stage = Stage.Streaming;
            Debug.Log("[UNREP rigging] Astern hose tip reached the water.");
        }

        // A free end drifts in the water while the fairlead travels with the ship.
        // At rest, waves can lift the end but cannot feed hose aft.
        if (stage is Stage.Streaming or Stage.Released)
        {
            float feed = Mathf.Min(feedRate, velocity.magnitude) * dt;
            paid = Mathf.Min(capacity, paid + feed);
            if (velocity.sqrMagnitude > unit * unit * .01f) floatingOffset -= motion;
            floatingOffset = Vector3.ClampMagnitude(floatingOffset, Mathf.Max(0, paid - drop));
        }
        else
        {
            paid = Mathf.MoveTowards(paid, capacity, feedRate * dt);
            if (stage == Stage.Hauling) floatingOffset -= motion;
        }

        var free = anchor + floatingOffset;
        free.y = Water(free);
        float span = Flat(target - anchor).magnitude;
        float bowHeight = Mathf.Max(0, target.y - Water(target));
        if (stage == Stage.Streaming && floatingOffset.magnitude >= 4 * unit && span + drop + bowHeight < capacity)
        {
            haulSeconds = Mathf.Max(4, Vector3.Distance(free, target) / (3 * unit));
            stage = Stage.Hauling;
            Debug.Log("[UNREP rigging] Receiving ship hauling the hose end from the water.");
        }

        var tip = free;
        if (stage is Stage.Hauling or Stage.Connected)
        {
            if (span + drop + bowHeight > capacity)
            {
                // Retain the last horizontal tip location when the receiver outruns the rig.
                floatingOffset = Vector3.Lerp(floatingOffset, Flat(target - anchor), Mathf.SmoothStep(0, 1, haul));
                haul = 0;
                stage = Stage.Released;
                line?.Hide();
                tip = anchor + floatingOffset;
                tip.y = Water(tip);
            }
            else
            {
                haul = Mathf.Min(1, haul + dt / haulSeconds);
                float progress = Mathf.SmoothStep(0, 1, haul);
                tip = Vector3.Lerp(free, target, progress);
                tip.y = Mathf.Lerp(Water(tip), target.y, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.65f, 1, progress)));
                if (haul >= 1) stage = Stage.Connected;
            }
        }

        float lift = Mathf.Max(0, tip.y - Water(tip));
        var chord = Flat(tip - anchor);
        var direction = chord.normalized;
        // Leave a floating bight between the two hanging ends. Only the last few metres rise aboard.
        float allowance = Mathf.Max(0, paid - drop - lift - chord.magnitude);
        float belly = Mathf.Min(.24f * chord.magnitude, Mathf.Sqrt(allowance * chord.magnitude) * .55f)
            * Mathf.SmoothStep(0, 1, haul);
        // Water retards the floating middle along the wake. The bend relaxes as the ships turn or slow.
        var drift = -.5f * (velocity + Flat(bow.Ship.UnityVelocityVector));
        waterBend = Vector3.Lerp(waterBend, Vector3.ClampMagnitude(2 * drift, belly), 1 - Mathf.Exp(-dt));
        float slope = Mathf.Min(chord.magnitude * .20f, velocity.magnitude * .35f);
        var entry = anchor + direction * slope;
        var exit = tip - direction * Mathf.Min(chord.magnitude * .15f, lift * .4f);
        entry.y = Water(entry);
        exit.y = Water(exit);
        float dry = Vector3.Distance(anchor, entry), wet = Flat(exit - entry).magnitude + belly * .5f;
        float rise = Vector3.Distance(exit, tip), total = dry + wet + rise;
        for (int i = offset; i < output.Length; i++)
        {
            float s = total * ((i - offset) / (float)(output.Length - 1 - offset));
            if (s < dry) output[i] = Vector3.Lerp(anchor, entry, s / dry);
            else if (s < dry + wet)
            {
                float t = (s - dry) / wet;
                var p = Vector3.Lerp(entry, exit, t) + waterBend * (4 * t * (1 - t));
                p.y = Water(p);
                output[i] = p;
            }
            else output[i] = Vector3.Lerp(exit, tip, rise > 0 ? (s - dry - wet) / rise : 1);
        }
        output[offset] = anchor;
        output[^1] = tip;
        Pull = (entry - anchor).normalized;
        if (stage is Stage.Streaming or Stage.Hauling)
            line?.DrawPickup(anchor, target, tip, shotTime, shotSeconds);
        else line?.Hide();
    }
}
