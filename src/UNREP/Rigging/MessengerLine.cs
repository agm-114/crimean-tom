using UnityEngine;
using UnrepRigging.Vertrep;

namespace UnrepRigging;

internal class MessengerLine
{
    private readonly Vector3[] messenger;
    private readonly Vector3[] splice = new Vector3[2];
    private readonly float spliceLength, catchAt;
    private readonly HoseTube tube, binding;
    private readonly Material rope;

    internal MessengerLine(Transform parent, Material cable, int count, float radius, float spanMetres, float seconds)
    {
        messenger = new Vector3[count];
        catchAt = Mathf.Min(.32f, .64f / seconds);
        rope = new(cable) { name = "UNREP messenger rope" };
        if (rope.HasProperty("_Color")) rope.SetColor("_Color", new(.73f, .58f, .36f, cable.GetColor("_Color").a));
        if (rope.HasProperty("_SpecInt")) rope.SetFloat("_SpecInt", .3f);
        tube = new(parent, rope, count, radius, spanMetres / (count - 1));
        spliceLength = 28 * radius;
        binding = new(parent, rope, splice.Length, 3.5f * radius, spliceLength / SeaPower.Utils.heightInMeterToUnity(1));
    }

    internal bool Draw(Vector3[] tensioned, Vector3[] support, float progress)
    {
        var start = tensioned[0];
        var end = tensioned[^1];
        float span = Vector3.Distance(start, end);
        float arch = Mathf.Min(span * .08f, SeaPower.Utils.heightInMeterToUnity(5));
        float flight = Mathf.Clamp01(progress / catchAt);
        float tip = flight * (1.2f - .2f * flight);
        float haul = Mathf.InverseLerp(catchAt, 1, progress);
        const float takeUp = .85f;
        float join = EaseArrival(Mathf.Min(1, haul / takeUp), .20f);
        float tension = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(takeUp, 1, haul));
        float belly = Mathf.Min(span * .075f, SeaPower.Utils.heightInMeterToUnity(4.5f)) * join * (1 - tension);
        float swing = 4 * join * (1 - join);
        float dip = Mathf.Min(span * .07f, SeaPower.Utils.heightInMeterToUnity(4)) * swing;
        float waterClearance = SeaPower.Utils.heightInMeterToUnity(.3f);
        dip = Mathf.Min(dip, Mathf.Max(0, Curve(join).y - waterClearance));
        for (int i = 0; i < messenger.Length; i++)
        {
            float t = i / (float)(messenger.Length - 1);
            // The heavier wire hangs below the messenger. Both ends meet at the moving splice.
            if (join > 0)
            {
                var p = Curve(join * t);
                float drop = dip * t + belly * (4 * t * (1 - t));
                support[i] = p - Vector3.up * Mathf.Min(drop, Mathf.Max(0, p.y - waterClearance));
            }
            messenger[i] = Curve(Mathf.Lerp(join, tip, t)) - Vector3.up * (dip * (1 - t));
        }
        tube.Visible = tip > 0 && join < 1;
        if (tube.Visible) tube.Set(messenger);
        binding.Visible = join > 0 && join < 1;
        if (binding.Visible)
        {
            splice[0] = support[^1];
            splice[1] = Vector3.MoveTowards(splice[0], support[^2],
                Mathf.Min(spliceLength, Vector3.Distance(start, splice[0])));
            binding.Set(splice);
        }
        return join > 0;

        Vector3 Curve(float t)
        {
            var settled = Sample(tensioned, t);
            // Tension reaches the receiving end first and travels back along the messenger.
            float settle = Mathf.Clamp01((haul - .24f * (1 - t)) / .44f);
            if (settle >= 1) return settled;
            var arc = Vector3.Lerp(start, end, t) + Vector3.up * (4 * t * (1 - t) * arch);
            float lift = (1 - Mathf.SmoothStep(0, 1, settle)) * Mathf.Cos(Mathf.PI * settle);
            return Vector3.LerpUnclamped(settled, arc, lift * Mathf.Exp(-4 * (tip - t)));
        }
    }

    // Constant travel speed, then constant deceleration to rest at the fitting.
    private static float EaseArrival(float time, float brakingFraction)
    {
        float distance = 1 - brakingFraction / 2;
        if (time <= 1 - brakingFraction) return time / distance;
        float remaining = 1 - time;
        return 1 - remaining * remaining / (2 * brakingFraction * distance);
    }

    internal static Vector3 Sample(Vector3[] curve, float t)
    {
        float at = Mathf.Clamp01(t) * (curve.Length - 1);
        int i = Mathf.Min((int)at, curve.Length - 2);
        return Vector3.Lerp(curve[i], curve[i + 1], at - i);
    }

    internal void Hide() => binding.Visible = tube.Visible = false;

    internal void DrawPickup(Vector3 stern, Vector3 bow, Vector3 hoseEnd, float elapsed, float seconds)
    {
        float flightTime = Mathf.Min(.64f, .32f * seconds);
        float flight = flightTime > 0 ? Mathf.Clamp01(elapsed / flightTime) : 1;
        float settle = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(flightTime, seconds, elapsed));
        var tail = Vector3.Lerp(stern, hoseEnd, settle);
        float span = Vector3.Distance(tail, bow);
        for (int i = 0; i < messenger.Length; i++)
        {
            float t = flight * (i / (float)(messenger.Length - 1));
            var p = Vector3.Lerp(tail, bow, t);
            float arc = 4 * t * (1 - t);
            float airborne = p.y + arc * Mathf.Min(span * .11f, SeaPower.Utils.heightInMeterToUnity(5));
            float floating = Mathf.Max(AsternHose.Water(p), p.y - arc * span * .75f);
            p.y = Mathf.Lerp(airborne, floating, settle);
            messenger[i] = p;
        }
        binding.Visible = false;
        tube.Visible = flight > 0 && span > SeaPower.Utils.heightInMeterToUnity(.15f);
        if (tube.Visible) tube.Set(messenger);
    }
    internal void Destroy()
    {
        binding.Destroy();
        tube.Destroy();
        UnityEngine.Object.Destroy(rope);
    }
}
