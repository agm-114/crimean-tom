using UnityEngine;
using UnrepRigging.Vertrep;

namespace UnrepRigging;

internal class SuspendedHose
{
    private const int StepsPerLoop = 32;
    private readonly float drop, depth, targetLength, dragPerMetre, diameter;
    private readonly float breakawaySlack;
    private float lastSpan;
    internal float SlackMetres { get; private set; }
    private readonly Fitting[] inlet, outlet;
    private readonly float[] lengths;
    private readonly LoopSwing[] swings;
    private readonly float unit = SeaPower.Utils.heightInMeterToUnity(1);
    private double previousTime;
    private readonly HoseTube[] hooks;
    private readonly HoseTube hose;
    private readonly Vector3[] hook = new Vector3[2], loop = new Vector3[StepsPerLoop + 1];
    private Vector3[] points, priorPoints;
    private int priorCount;
    private float poseInterval;
    private readonly Vector3[] supports;
    private readonly float[] deployedChords;
    private readonly PayoutDeck supplyDeck, receivingDeck;
    internal float CoilLength { get; private set; }
    private int pointCount, fixedPoints;
    private Vector3[]? fallingPoints;
    private float leadLength, deployedLength, recoverable;
    internal float RemainingDrop { get; private set; }
    private WaterborneHose? loose;
    private HoseHullContact? hull;
    internal int HullContacts => hull?.Contacts ?? 0;
    private float[] hookDistance = [], wireDistance = [];
    private Vector3[] guideHooks = [];
    internal bool Received { get; private set; }
    internal Vector3 ReceivingEnd => points[pointCount - 1];
    internal void Hide()
    {
        hose.Visible = false;
        foreach (var hookTube in hooks) hookTube.Visible = false;
    }
    internal float Length => pointCount < 2 ? 0 : Enumerable.Range(1, pointCount - 1).Sum(i => Vector3.Distance(points[i - 1], points[i]));
    internal float BeginRecovery(SeaPower.Vessel supplier, SeaPower.Vessel receiver, float stowedDrop)
    {
        // Snapshot only on release. The stock coil stays on the supplier's deck.
        int leadStart = Mathf.Max(0, inlet.Length - 1);
        leadLength = deployedLength = 0;
        for (int i = leadStart + 1; i < pointCount; i++)
        {
            float segment = Vector3.Distance(points[i - 1], points[i]);
            deployedLength += segment;
            if (i < fixedPoints) leadLength += segment;
        }
        int root = fixedPoints - 1;
        var materialDistance = new float[pointCount];
        for (int i = root + 1; i < pointCount; i++)
            materialDistance[i] = materialDistance[i - 1] + Vector3.Distance(points[i - 1], points[i]);
        loose = new(points, materialDistance, root, pointCount - 1, unit, diameter,
            priorCount == pointCount ? priorPoints : null, poseInterval, supplier.UnityVelocityVector);
        hull = new(supplier, receiver, diameter / 2 + 0.08f * unit, supplyDeck);
        hookDistance = new float[hooks.Length];
        guideHooks = new Vector3[hooks.Length];
        wireDistance = new float[hooks.Length];
        int vertex = root;
        for (int i = 1; i < hooks.Length; i++)
        {
            if (Vector3.Distance(supports[i], supports[i - 1]) > 1e-7f) vertex += StepsPerLoop;
            hookDistance[i] = materialDistance[vertex];
        }
        RemainingDrop = Mathf.Clamp(stowedDrop - drop, 0, loose.Length);
        recoverable = stowedDrop > 0 ? loose.Length - RemainingDrop : deployedLength;
        return recoverable;
    }

    internal SuspendedHose(Transform parent, Material cable, Material rubber, Vector3[] guide, int loops,
        float drop, float hookRadius, float depth, float hoseRadius, float targetLength, float breakawaySlack,
        Fitting supplierHook, Fitting receiverHook, Fitting[] inlet, Fitting[] outlet, HoseSurface? surface)
    {
        this.drop = drop;
        diameter = 2 * hoseRadius;
        this.depth = depth;
        this.targetLength = targetLength;
        this.breakawaySlack = Mathf.Min(breakawaySlack, targetLength * 0.2f);
        // Cylinder drag divided by the mass of a filled hose of the same length.
        const float airDensity = 1.225f, dragCoefficient = 1.2f, filledHoseDensity = 850f;
        dragPerMetre = airDensity * dragCoefficient / (Mathf.PI * filledHoseDensity * (hoseRadius / unit));
        this.inlet = inlet;
        this.outlet = outlet;
        supplyDeck = new(supplierHook, inlet, receiverHook.Position, drop + depth, hoseRadius);
        receivingDeck = new(receiverHook, outlet, supplierHook.Position, drop + depth, hoseRadius);
        lengths = new float[guide.Length];
        supports = new Vector3[loops + 1];
        deployedChords = new float[loops];
        int DeckSteps(Fitting[] path) => path.Length == 0 ? 0 : StepsPerLoop + path.Length - 1;
        points = new Vector3[StepsPerLoop * loops + DeckSteps(inlet) + DeckSteps(outlet) + 1];
        priorPoints = new Vector3[points.Length];
        swings = new LoopSwing[loops];
        previousTime = SeaPower.GameTime.missionElapsedTime;
        hooks = new HoseTube[loops + 1];
        for (int i = 0; i < hooks.Length; i++) hooks[i] = new(parent, cable, 2, hookRadius, drop / unit);
        float textureLength = targetLength > 0 ? targetLength : Vector3.Distance(guide[0], guide[^1]);
        hose = new(parent, rubber, points.Length, hoseRadius, textureLength / (unit * (points.Length - 1)), surface);
    }

    // The hooks begin bunched at the supplier. Each bay keeps its share of the hose as it opens.
    internal bool Draw(Vector3[] guide, float payout, bool returning)
    {
        double now = SeaPower.GameTime.missionElapsedTime;
        float dt = (float)(now - previousTime);
        previousTime = now;
        for (int i = 1; i < guide.Length; i++) lengths[i] = lengths[i - 1] + Vector3.Distance(guide[i - 1], guide[i]);
        float betweenHooks = 0;
        supplyDeck.Refresh();
        receivingDeck.Refresh();
        float travel = lengths[^1] * receivingDeck.TravelFraction(guide[0], guide[^1], drop);
        PlaceSupports(1, false);
        var firstHook = guide[0] + Vector3.down * drop;
        var lastHook = supports[^1];
        var start = inlet.Length > 0 ? inlet[^1].Position : firstHook;
        var end = outlet.Length > 0 ? outlet[^1].Position : lastHook;
        float feed = Vector3.Distance(start, firstHook), tail = Vector3.Distance(lastHook, end);
        CoilLength = DeckLength(inlet) + DeckLength(outlet);
        float suspendedLength = targetLength - CoilLength;
        float slack = suspendedLength - (betweenHooks + feed + tail);
        SlackMetres = slack / unit;
        var across = lastHook - firstHook;
        float span = new Vector2(across.x, across.z).magnitude;
        bool opening = lastSpan > 0 && dt > 0 && span - lastSpan > 0.05f * unit * dt;
        lastSpan = span;
        // During normal return the receiving end has been uncoupled.
        if (!returning && targetLength > 0 && (slack < 0 || Received && opening && slack <= breakawaySlack))
            return false;
        (priorPoints, points) = (points, priorPoints);
        priorCount = pointCount;
        poseInterval = dt;
        float cross = outlet.Length == 0 ? payout : Mathf.Clamp01(payout / 0.86f);
        float lower = outlet.Length == 0 ? 0 : Mathf.InverseLerp(0.86f, 1, payout);
        int at = 0;
        PlaceSupports(cross, true);
        // Give the short deck leads a little slack; the suspended bays carry the rest.
        float leadScale = targetLength > 0 && feed + tail > 0
            ? Mathf.Clamp((suspendedLength - betweenHooks) / (feed + tail), 1, 1.02f) : 1.02f;
        float available = suspendedLength - (feed + tail) * leadScale;
        for (int i = 0; i + 1 < inlet.Length; i++) points[at++] = inlet[i].Position;
        if (inlet.Length > 0) Append(start, supports[0], feed * leadScale);
        fixedPoints = at + 1;
        var wind = WindMetresPerSecond;
        for (int i = 1; i < supports.Length; i++)
        {
            float chord = Vector3.Distance(supports[i - 1], supports[i]);
            if (chord <= 1e-7f) continue;
            float length = betweenHooks > 0 ? available * deployedChords[i - 1] / betweenHooks : 0;
            if (targetLength > 0) SampleLength(supports[i - 1], supports[i], Mathf.Max(chord, length), loop);
            else RiggedLine.SampleCurve(supports[i - 1], supports[i], depth, loop);
            swings[i - 1].Apply(loop, dt, unit, wind, dragPerMetre);
            LimitSag(supports[i - 1], supports[i], supplyDeck, receivingDeck);
            CopySegment();
        }
        if (lower > 0) Append(supports[^1], Vector3.Lerp(supports[^1], end, lower), tail * leadScale * lower);
        if (payout >= 1)
            for (int i = outlet.Length - 2; i >= 0; i--) points[++at] = outlet[i].Position;
        pointCount = at + 1;
        hose.Visible = pointCount > 1;
        if (hose.Visible) hose.Set(points, pointCount);
        Received = payout >= 1;
        return true;

        void PlaceSupports(float progress, bool render)
        {
            int segment = 1;
            Vector3 previous = default;
            for (int i = 0; i < hooks.Length; i++)
            {
                float fraction = Mathf.Max(0, progress - (hooks.Length - 1 - i) / (float)(hooks.Length - 1));
                float distance = travel * fraction;
                // Keep the folded loops side by side with a clear gap between the hoses.
                if (render) distance = Mathf.Max(distance, i * Mathf.Min(3 * diameter, travel / (hooks.Length - 1)));
                while (segment < lengths.Length - 1 && distance > lengths[segment]) segment++;
                float t = Mathf.InverseLerp(lengths[segment - 1], lengths[segment], distance);
                hook[0] = Vector3.Lerp(guide[segment - 1], guide[segment], t);
                hook[1] = hook[0] + Vector3.down * drop;
                supports[i] = hook[1];
                if (!render)
                {
                    if (i > 0)
                    {
                        deployedChords[i - 1] = Vector3.Distance(previous, hook[1]);
                        betweenHooks += deployedChords[i - 1];
                    }
                    previous = hook[1];
                    continue;
                }
                hooks[i].Visible = true;
                hooks[i].Set(hook);
            }
        }

        void Append(Vector3 a, Vector3 b, float length)
        {
            SampleLength(a, b, length, loop);
            CopySegment();
        }
        void CopySegment()
        {
            loop.CopyTo(points, at);
            at += StepsPerLoop;
        }
    }

    private void LimitSag(Vector3 start, Vector3 end, PayoutDeck supply, PayoutDeck receiver)
    {
        var across = end - start;
        across.y = 0;
        if (across.sqrMagnitude < 1e-12f) return;
        var along = across / across.sqrMagnitude;
        float Sag(Vector3 p) => Mathf.Max(0, Mathf.Lerp(start.y, end.y, Vector3.Dot(p - start, along)) - p.y);

        float trim = 0;
        for (int i = 1; i < StepsPerLoop; i++)
        {
            var p = loop[i];
            float lift = Mathf.Max(supply.LiftToClear(p), receiver.LiftToClear(p));
            if (lift > 0) trim = Mathf.Max(trim, lift / Mathf.Max(1e-7f, Sag(p)));
        }
        if (trim <= 0) return;
        trim = Mathf.Min(trim, 1);
        for (int i = 1; i < StepsPerLoop; i++) loop[i].y += trim * Sag(loop[i]);
    }

    internal void DrawReleased(ReleasePose pose, Vector3 shipVelocity, float age, float recovered,
        Vector3[] originalGuide, Vector3[] guide)
    {
        var rope = loose!;
        float amount = recoverable * recovered;
        float leadRemaining = leadLength > 0 ? Mathf.Clamp01((deployedLength - amount) / leadLength) : 1;
        int leadStart = Mathf.Max(0, inlet.Length - 1);
        var deck = pose.FollowSupplier(points[leadStart]);
        var firstHook = pose.FollowSupplier(points[fixedPoints - 1]);
        rope.Advance(Vector3.Lerp(deck, firstHook, leadRemaining), shipVelocity, age, amount, hull!);
        fallingPoints ??= new Vector3[pointCount];
        for (int i = 0; i < pointCount; i++)
        {
            fallingPoints[i] = i >= fixedPoints ? rope.Along((i - fixedPoints + 1f) / (pointCount - fixedPoints))
                : i <= leadStart ? pose.FollowSupplier(points[i])
                : Vector3.Lerp(deck, pose.FollowSupplier(points[i]), leadRemaining);
        }
        hose.Set(fallingPoints, pointCount);
        var guideRoot = pose.FollowSupplier(originalGuide[0]);
        for (int i = 0; i < hooks.Length; i++)
        {
            var lower = rope.At(hookDistance[i]);
            float extended = Mathf.InverseLerp(0, drop, hookDistance[i] - amount);
            hook[0] = i == 0 ? guideRoot : Vector3.Lerp(guideRoot, lower + Vector3.up * drop, extended);
            hook[1] = Vector3.Lerp(hook[0], lower, Mathf.Clamp01((rope.Length - amount) / drop));
            guideHooks[i] = hook[0];
            hooks[i].Visible = i == 0 || extended > 0;
            if (hooks[i].Visible) hooks[i].Set(hook);
            if (i == 0) continue;
            float stillOut = Mathf.InverseLerp(hookDistance[i - 1], hookDistance[i], amount);
            float freeLength = Vector3.Distance(supports[i - 1], supports[i]) * (1 - stillOut);
            wireDistance[i] = wireDistance[i - 1] + Mathf.Max(freeLength, Vector3.Distance(guideHooks[i - 1], hook[0]));
        }
        int bay = 0;
        float total = wireDistance[^1];
        for (int i = 0; i < guide.Length; i++)
        {
            float distance = total * (i / (float)(guide.Length - 1));
            while (bay == 0 || bay < hooks.Length - 1 && distance > wireDistance[bay])
            {
                bay++;
                SampleLength(guideHooks[bay - 1], guideHooks[bay], wireDistance[bay] - wireDistance[bay - 1], loop);
            }
            var live = MessengerLine.Sample(loop, Mathf.InverseLerp(wireDistance[bay - 1], wireDistance[bay], distance));
            guide[i] = Vector3.Lerp(pose.FollowSupplier(originalGuide[i]), live, Mathf.SmoothStep(0, 1, age));
        }
    }

    private static int windFrame = -1;
    private static Vector3 windMetresPerSecond;
    private static Vector3 WindMetresPerSecond
    {
        get
        {
            if (windFrame == Time.frameCount) return windMetresPerSecond;
            windFrame = Time.frameCount;
            var weather = SeaPower.Singleton<SeaPower.CloudsManager>.InstanceExists()
                ? SeaPower.Singleton<SeaPower.CloudsManager>.Instance : null;
            windMetresPerSecond = weather == null ? Vector3.zero
                : weather.GetWindDirectionVector() * (weather.GetWindSpeedInKnots() * (1852f / 3600f));
            return windMetresPerSecond;
        }
    }

    private static float DeckLength(Fitting[] path)
    {
        float length = 0;
        for (int i = 1; i < path.Length; i++) length += Vector3.Distance(path[i - 1].Position, path[i].Position);
        return length;
    }

    // For a catenary of length L with endpoint rise h, sinh(u)/u = sqrt(L²-h²)/span.
    // Sampling by arc length gives equal lengths of rubber between neighboring vertices.
    private static void SampleLength(Vector3 start, Vector3 end, double length, Vector3[] result)
    {
        Vector3 delta = end - start;
        double span = new Vector2(delta.x, delta.z).magnitude, rise = delta.y;
        if (length <= delta.magnitude * 1.000001 || span < 1e-6)
        {
            for (int i = 0; i < result.Length; i++) result[i] = Vector3.Lerp(start, end, i / (float)(result.Length - 1));
            return;
        }
        double ratio = Math.Sqrt((length - rise) * (length + rise)) / span;
        double lo = 0, hi = 1;
        while (Math.Sinh(hi) / hi < ratio) hi *= 2;
        for (int i = 0; i < 36; i++)
        {
            double mid = (lo + hi) * 0.5;
            if (Math.Sinh(mid) / mid < ratio) lo = mid;
            else hi = mid;
        }
        double u = (lo + hi) * 0.5, a = span / (2 * u);
        double origin = 0.5 * Math.Log((length + rise) / (length - rise)) - u;
        double s0 = Math.Sinh(origin), c0 = Math.Cosh(origin);
        result[0] = start;
        result[^1] = end;
        for (int i = 1; i < result.Length - 1; i++)
        {
            double s = s0 + length / a * i / (result.Length - 1);
            double c = Math.Sqrt(1 + s * s);
            double asinh = Math.Sign(s) * Math.Log(Math.Abs(s) + c);
            result[i] = start + delta * (float)(a * (asinh - origin) / span);
            result[i].y = start.y + (float)(a * (c - c0));
        }
    }

    internal void Destroy()
    {
        hull?.Destroy();
        foreach (var tube in hooks) tube.Destroy();
        hose.Destroy();
    }
}
