using Point = System.Numerics.Vector2;

namespace DeckTweaks;

// Deck-local (X,Z) bounds. These rectangles define the parking surface at runtime.
internal readonly struct ParkingSlot(Point min, Point max)
{
    public Point Min { get; } = min;
    public Point Max { get; } = max;
    public Point Center => (Min + Max) / 2;
    public bool Valid => Max.X > Min.X && Max.Y > Min.Y;

    // Number from the first corner toward the second, even when the axis runs backwards.
    public static ParkingSlot[] DivideBox(Point start, Point end, int count, string axis)
    {
        var size = Point.Abs(end - start);
        if (count <= 0 || !float.IsFinite(size.X) || !float.IsFinite(size.Y) || size.X == 0 || size.Y == 0) return [];
        bool alongX;
        switch (axis.Trim().ToUpperInvariant())
        {
            case "X": alongX = true; break;
            case "Z": alongX = false; break;
            case "": alongX = size.X > size.Y; break;
            default: return [];
        }
        var min = Point.Min(start, end);
        var max = Point.Max(start, end);
        var slots = new ParkingSlot[count];
        float first = alongX ? start.X : start.Y, last = alongX ? end.X : end.Y;
        var a = first;
        for (int i = 0; i < count; i++)
        {
            var b = i + 1 == count ? last : first + (last - first) * ((i + 1f) / count);
            float low = Math.Min(a, b), high = Math.Max(a, b);
            slots[i] = alongX ? new(new(low, min.Y), new(high, max.Y)) : new(new(min.X, low), new(max.X, high));
            a = b;
        }
        return slots;
    }

    public bool TryCenter(float front, float back, float left, float right, float yaw, out Point origin)
    {
        var angle = yaw * MathF.PI / 180;
        var forward = new Point(MathF.Sin(angle), MathF.Cos(angle));
        var starboard = new Point(forward.Y, -forward.X);
        origin = Center - ((front - back) * forward + (right - left) * starboard) / 2;
        var span = Point.Abs(forward) * (front + back) + Point.Abs(starboard) * (left + right);
        var size = Max - Min;
        return Valid && front + back > 0 && left + right > 0 && span.X <= size.X && span.Y <= size.Y;
    }

    // Move the dividers toward the centers of usable rectangles. The order of
    // the authored stands (and therefore their elevator routes) stays intact.
    public static ParkingSlot[] Layout(Point[] seeds, IReadOnlyList<Point> outline, IReadOnlyList<float> buffers)
    {
        var centers = (Point[])seeds.Clone();
        var slots = new ParkingSlot[seeds.Length];
        for (int pass = 0; pass < 6; pass++)
        {
            for (int i = 0; i < centers.Length; i++) slots[i] = Calculate(centers[i], centers, outline, buffers);
            for (int i = 0; i < centers.Length; i++)
                if (slots[i].Valid)
                {
                    var anchor = Point.Clamp(seeds[i], slots[i].Min, slots[i].Max);
                    centers[i] = Point.Lerp(anchor, slots[i].Center, 0.5f);
                }
        }
        return slots;
    }

    // Split each pair across its larger deck-axis separation so rows of
    // rectangular footprints share straight dividers, even around a taper.
    // For each fore/aft span, intersect the zone edges and stand dividers.
    // The harmonic mean rewards usable room in both directions in a tapered bay.
    private static ParkingSlot Calculate(Point seed, IReadOnlyList<Point> neighbors, IReadOnlyList<Point> outline, IReadOnlyList<float> buffers)
    {
        if (outline.Count < 3 || neighbors.Count(p => p == seed) != 1) return default;
        float bottom = outline.Min(p => p.Y), top = outline.Max(p => p.Y);
        float left = outline.Min(p => p.X), right = outline.Max(p => p.X);
        var cuts = new SortedSet<float> { bottom, top, seed.Y };
        for (int i = 1; i < 64; i++) cuts.Add(bottom + (top - bottom) * i / 64);
        var dividers = neighbors.Where(p => p != seed).Select(p =>
        {
            var delta = p - seed;
            var normal = Math.Abs(delta.X) > Math.Abs(delta.Y) ? new Point(delta.X, 0) : new Point(0, delta.Y);
            return (normal, mid: (p + seed) / 2);
        }).ToArray();
        foreach (var (normal, mid) in dividers)
            if (normal.Y != 0) cuts.Add(mid.Y - (seed.X - mid.X) * normal.X / normal.Y);
        for (int i = 0; i < outline.Count; i++)
        {
            var a = outline[i];
            var b = outline[(i + 1) % outline.Count];
            foreach (var z in new[] { a.Y, b.Y })
            {
                cuts.Add(z - buffers[i]);
                cuts.Add(z + buffers[i]);
            }
        }
        var upperCuts = cuts.Where(z => z >= seed.Y && z <= top).ToArray();
        ParkingSlot best = default;
        float bestScore = 0;
        foreach (var lo in cuts)
        {
            if (lo < bottom || lo > seed.Y) continue;
            foreach (var hi in upperCuts)
            {
                if (hi <= lo) continue;
                float xmin = left, xmax = right;
                foreach (var (normal, mid) in dividers)
                {
                    var z = normal.Y >= 0 ? hi : lo;
                    var limit = normal.Y * (mid.Y - z);
                    if (normal.X > 0) xmax = Math.Min(xmax, mid.X + limit / normal.X);
                    else if (normal.X < 0) xmin = Math.Max(xmin, mid.X + limit / normal.X);
                    else if (limit < 0) { xmax = xmin; break; }
                }
                for (int i = 0; i < outline.Count && xmin < xmax; i++)
                {
                    var a = outline[i];
                    var b = outline[(i + 1) % outline.Count];
                    if (a.Y > b.Y) (a, b) = (b, a);
                    var pad = buffers[i];
                    if (b.Y <= lo - pad || a.Y >= hi + pad) continue;
                    float x1 = a.X, x2 = b.X;
                    if (b.Y > a.Y)
                    {
                        var slope = (b.X - a.X) / (b.Y - a.Y);
                        x1 += slope * (Math.Max(a.Y, lo - pad) - a.Y);
                        x2 = a.X + slope * (Math.Min(b.Y, hi + pad) - a.Y);
                    }
                    var near = Math.Min(x1, x2) - pad;
                    var far = Math.Max(x1, x2) + pad;
                    if (far <= seed.X) xmin = Math.Max(xmin, far);
                    else if (near >= seed.X) xmax = Math.Min(xmax, near);
                    else { xmax = xmin; break; }
                }
                if (xmin > seed.X || xmax < seed.X || xmax <= xmin) continue;
                float width = xmax - xmin, depth = hi - lo;
                var score = width * depth / (width + depth);
                if (score <= bestScore) continue;
                bestScore = score;
                best = new ParkingSlot(new Point(xmin, lo), new Point(xmax, hi));
            }
        }
        return best;
    }
}
