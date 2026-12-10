using Ceto;
using UnityEngine;

namespace UnrepRigging;

// Sample outward from the winch. Hose material slides through this grid as the winch turns.
internal class WaterborneHose
{
    private readonly Vector3[] position, previous, velocity;
    private readonly float[] surface;
    private readonly float spacing, unit, diameter;
    private Vector3 anchor, lastAnchor, lastAnchorVelocity;
    private int last;
    private float paidIn, simulatedAge;
    internal float Length { get; }

    internal WaterborneHose(Vector3[] points, float[] distance, int start, int end, float unit, float diameter,
        Vector3[]? prior, float interval, Vector3 shipVelocity)
    {
        this.unit = unit;
        this.diameter = diameter;
        Length = distance[end];
        int links = Mathf.Clamp(Mathf.CeilToInt(Length / (2 * unit)), 1, 64);
        last = links;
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

    internal Vector3 At(float materialDistance) => anchor + Sample(position, materialDistance - paidIn);
    internal Vector3 Along(float fraction) => anchor + Sample(position, (Length - paidIn) * fraction);

    private Vector3 Sample(Vector3[] values, float distance)
    {
        if (distance <= 0 || last == 0 || spacing == 0) return values[0];
        if (distance >= Length - paidIn) return values[last];
        int i = Mathf.Min((int)(distance / spacing), last - 1);
        float right = Mathf.Min((i + 1) * spacing, Length - paidIn);
        return Vector3.Lerp(values[i], values[i + 1], Mathf.InverseLerp(i * spacing, right, distance));
    }

    private void ReelTo(float amount)
    {
        float advance = amount - paidIn;
        if (advance <= 0 || spacing <= 0) return;
        float remaining = Length - amount;
        int live = Mathf.Clamp(Mathf.CeilToInt(remaining / spacing), 0, last);
        for (int i = 1; i <= live; i++)
        {
            float source = Mathf.Min(i * spacing, remaining) + advance;
            position[i] = Sample(position, source);
            velocity[i] = Sample(velocity, source);
        }
        paidIn = amount;
        last = live;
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
        for (int i = 1; i <= last; i++) velocity[i] += lastAnchorVelocity - shipVelocity;
        lastAnchorVelocity = shipVelocity;
        lastAnchor = anchor;
        simulatedAge = age;
        float start = paidIn;
        float dt = Mathf.Min(elapsed, 0.5f);
        int steps = Mathf.CeilToInt(dt * 30);
        dt /= steps;
        hull.Refresh();
        var ocean = Ocean.Instance;
        for (int i = 1; i <= last; i++)
        {
            var p = anchor + position[i];
            surface[i] = ocean == null ? 0 : ocean.QueryWaves(p.x, p.z);
        }
        for (int s = 1; s <= steps; s++)
        {
            ReelTo(Mathf.Lerp(start, Mathf.Min(amount, Length), (float)s / steps));
            float endLink = Length - paidIn - (last - 1) * spacing;
            for (int i = 1; i <= last; i++)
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
                for (int i = 1; i <= last; i++)
                {
                    bool pinned = i == 1;
                    var delta = position[i] - position[i - 1];
                    float limit = i == last ? endLink : spacing;
                    float length = delta.magnitude;
                    if (length <= limit || length <= 1e-7f) continue;
                    var pull = delta * ((length - limit) / length * (pinned ? 1 : 0.5f));
                    position[i] -= pull;
                    if (!pinned) position[i - 1] += pull;
                }
                if (pass == 3 || pass == 7)
                    for (int i = 1; i <= last; i++)
                        hull.Slide(anchor, ref position[i - 1], ref position[i], i == 1);
            }
            // Slack links can fold under gravity. Only stretched links transmit a pull.
            for (int i = 1; i <= last; i++)
                velocity[i] = Vector3.Lerp(velocity[i], (position[i] - previous[i]) / dt, 0.75f);
        }
    }
}
