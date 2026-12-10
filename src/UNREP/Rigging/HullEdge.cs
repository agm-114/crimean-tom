using SeaPower;
using UnityEngine;

namespace UnrepRigging;

// Damage colliders can end inboard of the visible plating. Sample the hull and
// weather-deck mesh along their length to capture the outer lip as well.
internal class HullEdge
{
    private struct Slice
    {
        internal float Port, Starboard, Bottom, PortTop, StarboardTop;
    }
    private readonly Slice[] slices = new Slice[128];
    private readonly Transform ship;
    private readonly float stern, bow, margin;
    private Matrix4x4 local, world;
    internal bool Available { get; }

    internal HullEdge(Vessel vessel, float radius)
    {
        ship = vessel.transform;
        Refresh();
        margin = local.MultiplyVector(ship.right * radius).magnitude;
        var meshes = SurfaceMeshes(vessel)
            .Select(f =>
            {
                var matrix = local * f.transform.localToWorldMatrix;
                return (Points: f.sharedMesh.vertices.Select(matrix.MultiplyPoint3x4).ToArray(), Indices: f.sharedMesh.triangles);
            }).ToArray();
        if (meshes.Length == 0 || meshes.All(m => m.Points.Length == 0)) return;
        stern = meshes.SelectMany(m => m.Points).Min(p => p.z);
        bow = meshes.SelectMany(m => m.Points).Max(p => p.z);
        if (bow <= stern) return;
        for (int i = 0; i < slices.Length; i++)
            slices[i] = new() { Port = float.PositiveInfinity, Starboard = float.NegativeInfinity,
                Bottom = float.PositiveInfinity, PortTop = float.NegativeInfinity, StarboardTop = float.NegativeInfinity };
        // Find beam first, then find deck height only at the outer edge.
        float rim = local.MultiplyVector(ship.right * Utils.heightInMeterToUnity(0.9f)).magnitude;
        for (int pass = 0; pass < 2; pass++)
            foreach (var mesh in meshes)
                for (int i = 0; i + 2 < mesh.Indices.Length; i += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        var a = mesh.Points[mesh.Indices[i + e]];
                        var b = mesh.Points[mesh.Indices[i + (e + 1) % 3]];
                        if (a.z > b.z) (a, b) = (b, a);
                        int lo = Index(a.z), hi = Index(b.z);
                        Include(lo, a);
                        Include(hi, b);
                        for (int j = lo; j <= hi && lo != hi; j++)
                        {
                            float z = stern + (j + 0.5f) * (bow - stern) / slices.Length;
                            Include(j, Vector3.Lerp(a, b, Mathf.InverseLerp(a.z, b.z, z)));
                        }

                        void Include(int j, Vector3 p)
                        {
                            ref var s = ref slices[j];
                            if (pass == 0)
                            {
                                s.Port = Mathf.Min(s.Port, p.x);
                                s.Starboard = Mathf.Max(s.Starboard, p.x);
                                s.Bottom = Mathf.Min(s.Bottom, p.y);
                            }
                            else
                            {
                                if (p.x <= s.Port + rim) s.PortTop = Mathf.Max(s.PortTop, p.y);
                                if (p.x >= s.Starboard - rim) s.StarboardTop = Mathf.Max(s.StarboardTop, p.y);
                            }
                        }
                    }
        Available = true;
    }

    internal static IEnumerable<MeshFilter> SurfaceMeshes(Vessel vessel)
    {
        var ini = vessel.VP.Simple?._ini;
        var models = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in new[] { ini?.readValue("Models", "ResourcesMesh", "", performLogging: false),
            ini?.readValue("Models", "AssetBundleMesh", "", performLogging: false), Path.GetFileNameWithoutExtension(vessel.VP._objectIniName) })
            if (!string.IsNullOrWhiteSpace(name))
            {
                models.Add(name);
                models.Add(name + "_deck");
            }
        return vessel.GetComponentsInChildren<MeshFilter>(true)
            .Where(f => f.sharedMesh != null && f.sharedMesh.isReadable && models.Contains(f.sharedMesh.name));
    }

    private int Index(float z) => Mathf.Clamp((int)((z - stern) / (bow - stern) * slices.Length), 0, slices.Length - 1);
    internal void Refresh()
    {
        if (ship == null) return;
        local = ship.worldToLocalMatrix;
        world = ship.localToWorldMatrix;
    }

    internal Vector3 Correction(Vector3 point)
    {
        if (!Available || ship == null) return Vector3.zero;
        var p = local.MultiplyPoint3x4(point);
        if (p.z <= stern || p.z >= bow) return Vector3.zero;
        ref var s = ref slices[Index(p.z)];
        bool port = p.x < (s.Port + s.Starboard) * 0.5f;
        float across = port ? s.Port - margin - p.x : s.Starboard + margin - p.x;
        float up = (port ? s.PortTop : s.StarboardTop) + margin - p.y;
        if (up <= 0 || p.y < s.Bottom - margin || (port ? across >= 0 : across <= 0)) return Vector3.zero;
        return world.MultiplyVector(up < Mathf.Abs(across) ? Vector3.up * up : Vector3.right * across);
    }
}
