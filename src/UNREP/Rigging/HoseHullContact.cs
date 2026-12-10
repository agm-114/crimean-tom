using SeaPower;
using UnityEngine;

namespace UnrepRigging;

internal class HoseHullContact
{
    private readonly MeshCollider[] pieces;
    private readonly Bounds[] bounds;
    private readonly Vector3[] origins;
    private readonly Quaternion[] rotations;
    private readonly CapsuleCollider probe;
    private readonly HullEdge[] edges;
    private readonly PayoutDeck station;
    internal int Contacts { get; private set; }

    internal HoseHullContact(Vessel supplier, Vessel receiver, float radius, PayoutDeck station)
    {
        this.station = station;
        static IEnumerable<MeshCollider> Hull(Vessel ship)
        {
            var parts = ship.VP._meshCollidersNames.Values.Where(c => c != null && c.sharedMesh != null && c.convex).ToArray();
            var hull = parts.Where(c => c.name.IndexOf("hull", StringComparison.OrdinalIgnoreCase) >= 0
                || c.sharedMesh.name.IndexOf("hull", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            return hull.Length > 0 ? hull : parts;
        }
        pieces = Hull(supplier).Concat(Hull(receiver)).Distinct().ToArray();
        edges = [new(supplier, radius), new(receiver, radius)];
        Debug.Log($"[UNREP rigging] Hose contact uses {pieces.Length} collider pieces and {edges.Count(e => e.Available)} visual hulls.");
        bounds = new Bounds[pieces.Length];
        origins = new Vector3[pieces.Length];
        rotations = new Quaternion[pieces.Length];
        probe = new GameObject("UNREP hose contact probe").AddComponent<CapsuleCollider>();
        probe.enabled = false;
        probe.radius = radius;
    }

    internal void Refresh()
    {
        station.Refresh();
        foreach (var edge in edges) edge.Refresh();
        for (int i = 0; i < pieces.Length; i++)
        {
            if (pieces[i] == null) continue;
            var t = pieces[i].transform;
            origins[i] = t.position;
            rotations[i] = t.rotation;
            // The game can disable a collider, which empties Collider.bounds.
            var local = pieces[i].sharedMesh.bounds;
            var e = local.extents;
            static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
            var world = Abs(t.TransformVector(e.x, 0, 0)) + Abs(t.TransformVector(0, e.y, 0)) + Abs(t.TransformVector(0, 0, e.z));
            bounds[i] = new(t.TransformPoint(local.center), world * 2);
        }
    }

    internal void Slide(Vector3 anchor, ref Vector3 a, ref Vector3 b, bool pinned)
    {
        if (station.AboveStationRail(anchor + a) && station.AboveStationRail(anchor + b)) return;
        for (int i = 0; i < pieces.Length; i++)
        {
            if (pieces[i] == null) continue;
            var delta = b - a;
            var centre = anchor + (a + b) * 0.5f;
            float half = delta.magnitude * 0.5f;
            float reach = half + probe.radius;
            if (bounds[i].SqrDistance(centre) > reach * reach) continue;
            probe.height = 2 * reach;
            var rotation = half > 1e-7f ? Quaternion.FromToRotation(Vector3.up, delta) : Quaternion.identity;
            if (!Physics.ComputePenetration(probe, centre, rotation, pieces[i], origins[i], rotations[i],
                    out var normal, out float depth)) continue;
            var push = normal * depth;
            if (!pinned) a += push;
            b += push;
            Contacts++;
        }
        foreach (var edge in edges)
        {
            if (!pinned) a += edge.Correction(anchor + a);
            var end = edge.Correction(anchor + b);
            b += end;
            var mid = edge.Correction(anchor + (a + b) * 0.5f);
            if (!pinned) a += mid;
            b += pinned ? mid * 2 : mid;
            if (end.sqrMagnitude > 0 || mid.sqrMagnitude > 0) Contacts++;
        }
    }

    internal void Destroy() => UnityEngine.Object.Destroy(probe.gameObject);
}
