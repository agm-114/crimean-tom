using SeaPower;
using UnityEngine;

namespace UnrepRigging;

internal static class LoadedDeckEdge
{
    // Some fleet packs reference a third-party hull. Measure it in ship space
    // so a mirrored or scaled OBJ gets the same port and starboard as its vessel.
    internal static Fitting Find(Vessel ship, string name, string side)
    {
        int sign = side switch { "Port" => -1, "Starboard" => 1, _ => throw new ArgumentException("Invalid deck side: " + side) };
        var filter = ship.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f =>
            f.sharedMesh != null && f.sharedMesh.isReadable && f.sharedMesh.name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (filter == null) throw new ArgumentException($"Missing readable receiver hull {name}.");
        var matrix = Matrix4x4.Rotate(Quaternion.Inverse(ship.transform.rotation)) *
            Matrix4x4.Translate(-ship.transform.position) * filter.transform.localToWorldMatrix;
        var vertices = filter.sharedMesh.vertices.Select(matrix.MultiplyPoint3x4).ToArray();
        if (vertices.Length == 0) throw new ArgumentException($"Empty receiver hull {name}.");
        float z = Mathf.Lerp(vertices.Min(v => v.z), vertices.Max(v => v.z), .55f);
        var rim = new List<Vector3>();
        var decks = new List<Vector3>();
        var indices = filter.sharedMesh.triangles;
        float unit = Utils.heightInMeterToUnity(1);
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            Vector3? first = null;
            for (int j = 0; j < 3; j++)
            {
                var a = vertices[indices[i + j]];
                var b = vertices[indices[i + (j + 1) % 3]];
                if ((a.z > z) == (b.z > z)) continue;
                var hit = Vector3.Lerp(a, b, (z - a.z) / (b.z - a.z));
                if (hit.y > 0 && sign * hit.x > 0) rim.Add(hit);
                if (first is { } p)
                {
                    float dx = Mathf.Abs(p.x - hit.x);
                    var outer = sign * p.x > sign * hit.x ? p : hit;
                    if (outer.y > 0 && sign * outer.x > 0 && dx > .4f * unit && Mathf.Abs(p.y - hit.y) < .12f * dx)
                        decks.Add(outer);
                }
                first = hit;
            }
        }
        if (rim.Count == 0) throw new ArgumentException($"No {side} deck edge on {name}.");
        var point = (decks.Count > 0 ? decks : rim).OrderByDescending(p => sign * p.x).First();
        return new(ship, null, point);
    }
}
