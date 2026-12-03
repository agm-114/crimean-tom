using Ceto;
using UnityEngine;

namespace UnrepRigging;

// Material distances run from the supplier to the free end. Hauling in advances
// the first live node along that coordinate; the remaining links keep their length.
internal class WaterborneHose
{
    private readonly Vector3[] position, previous, velocity;
    private readonly float[] surface;
    private readonly float spacing, unit, diameter;
    private Vector3 anchor, lastAnchor, lastAnchorVelocity;
    private int first = 1;
    private float paidIn, simulatedAge;
    internal float Length { get; }

    internal WaterborneHose(Vector3[] points, float[] distance, int start, int end, float unit, float diameter,
        Vector3[]? prior, float interval, Vector3 shipVelocity)
    {
        this.unit = unit;
        this.diameter = diameter;
        Length = distance[end];
        int links = Mathf.Clamp(Mathf.CeilToInt(Length / (2 * unit)), 1, 64);
        spacing = Length / links;
        position = new Vector3[links + 1];
        previous = new Vector3[links + 1];
        velocity = new Vector3[links + 1];
        surface = new float[links + 1];
        anchor = lastAnchor = points[start];
        lastAnchorVelocity = shipVelocity;
        int j = start;
        for (int i = 1; i <= links; i++)
        {
            float d = i * spacing;
            while (j < end - 1 && distance[j + 1] < d) j++;
            float t = Mathf.InverseLerp(distance[j], distance[j + 1], d);
            position[i] = Vector3.Lerp(points[j], points[j + 1], t) - anchor;
            if (prior != null && interval > 0)
            {
                var old = Vector3.Lerp(prior[j], prior[j + 1], t) - prior[start];
                velocity[i] = (position[i] - old) / interval;
            }
        }
    }

    internal Vector3 At(float d)
    {
        if (d <= paidIn || first >= position.Length || spacing == 0) return anchor;
        int i = Mathf.Clamp(Mathf.CeilToInt(d / spacing), first, position.Length - 1);
        float left = i == first ? paidIn : (i - 1) * spacing;
        return anchor + Vector3.Lerp(i == first ? Vector3.zero : position[i - 1], position[i],
            Mathf.InverseLerp(left, i * spacing, d));
    }

    internal void Advance(Vector3 fitting, Vector3 shipVelocity, float age, float amount, HoseHullContact hull)
    {
        anchor = fitting;
        float elapsed = age - simulatedAge;
        if (elapsed <= 0) return;
        // Use measured fitting motion including roll. Ignore camera-origin rebases.
        var movement = (anchor - lastAnchor) / elapsed;
        if ((movement - shipVelocity).magnitude < 15 * unit) shipVelocity = movement;
        // Nodes are relative to the fitting. Preserve their world velocity when it accelerates.
        for (int i = first; i < position.Length; i++) velocity[i] += lastAnchorVelocity - shipVelocity;
        lastAnchorVelocity = shipVelocity;
        lastAnchor = anchor;
        simulatedAge = age;
        float start = paidIn;
        float dt = Mathf.Min(elapsed, 0.5f);
        int steps = Mathf.CeilToInt(dt * 30);
        dt /= steps;
        hull.Refresh();
        var ocean = Ocean.Instance;
        for (int i = first; i < position.Length; i++)
        {
            var p = anchor + position[i];
            surface[i] = ocean == null ? 0 : ocean.QueryWaves(p.x, p.z);
        }
        for (int s = 1; s <= steps; s++)
        {
            paidIn = Mathf.Lerp(start, Mathf.Min(amount, Length), (float)s / steps);
            first = spacing > 0 ? Mathf.FloorToInt(paidIn / spacing) + 1 : position.Length;
            for (int i = first; i < position.Length; i++)
            {
                previous[i] = position[i];
                float wet = Mathf.Clamp01(0.5f + (surface[i] - anchor.y - position[i].y) / diameter);
                // Immersed hose moves some of the water around it.
                float addedMass = 1 + wet;
                // A floating hose displaces its own weight at 75% immersion.
                velocity[i].y += 9.81f * unit * (wet / 0.75f - 1) * dt / addedMass;
                var throughWater = velocity[i] + shipVelocity;
                float drag = wet * (1.2f + 0.5f * throughWater.magnitude / unit) / addedMass;
                velocity[i] -= throughWater * (drag * dt / (1 + drag * dt));
                position[i] += velocity[i] * dt;
            }
            for (int pass = 0; pass < 8; pass++)
            {
                // Limit hairpins without trying to straighten ordinary slack loops.
                for (int i = first + 2; i < position.Length; i++)
                {
                    var chord = position[i] - position[i - 2];
                    float length = chord.magnitude;
                    if (length <= 1e-7f || length >= spacing * 1.6f) continue;
                    var spread = chord * ((spacing * 1.6f - length) / length * 0.12f);
                    position[i] += spread;
                    position[i - 2] -= spread;
                }
                for (int i = first; i < position.Length; i++)
                {
                    bool pinned = i == first;
                    var delta = position[i] - (pinned ? Vector3.zero : position[i - 1]);
                    float limit = pinned ? i * spacing - paidIn : spacing;
                    float length = delta.magnitude;
                    if (length <= 1e-7f) continue;
                    var pull = delta * ((length - limit) / length * (pinned ? 1 : 0.5f));
                    position[i] -= pull;
                    if (!pinned) position[i - 1] += pull;
                }
                if (pass == 3 || pass == 7)
                    for (int i = first; i < position.Length; i++)
                    {
                        var a = i == first ? Vector3.zero : position[i - 1];
                        hull.Slide(anchor, ref a, ref position[i], i == first);
                        if (i != first) position[i - 1] = a;
                    }
            }
            // Length, bend and hull corrections reposition links. Dampen the
            // correction impulse so paying in one link cannot fling its neighbours.
            for (int i = first; i < position.Length; i++)
                velocity[i] = Vector3.Lerp(velocity[i], (position[i] - previous[i]) / dt, 0.75f);
        }
    }
}
