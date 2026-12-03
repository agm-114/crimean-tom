using System.Globalization;
using SeaPower;
using UnityEngine;

namespace UnrepRigging;

// Each ship owns its copy so deploying one hose cannot change another ship or station.
internal class StockHoseMask : MonoBehaviour
{
    private MeshFilter filter = null!;
    internal Mesh OriginalMesh => original;
    private Mesh original = null!, copy = null!;
    private int[] indices = [];
    private readonly List<(int First, int Last)[]> active = [];

    internal static Action? Hide(Vessel ship, IniHandler ini, string section, Vector3 fitting, out float hangingDrop)
    {
        string name = ini.readValue(section, "Mesh", "");
        var restores = new List<Action>();
        hangingDrop = 0;
        foreach (var filter in ship.GetComponentsInChildren<MeshFilter>(true))
        {
            var mask = filter.GetComponent<StockHoseMask>();
            var mesh = mask != null && mask.original != null ? mask.original : filter.sharedMesh;
            if (mesh == null || !mesh.name.Equals(name, StringComparison.OrdinalIgnoreCase)
                || !mesh.isReadable || mesh.subMeshCount != 1) continue;

            var indices = mask != null && mask.copy != null ? mask.indices : mesh.GetTriangles(0);
            uint hash = 2166136261;
            foreach (int index in indices) hash = unchecked((hash ^ (uint)index) * 16777619);
            if (!uint.TryParse(ini.readValue(section, "IndexHash", ""), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out uint expected) || hash != expected) continue;
            List<(int First, int Last)> ranges = [];
            foreach (string range in ini.readValue(section, "TriangleRanges", "").Split(','))
            {
                var ends = range.Split('-');
                if (ends.Length != 2 || !int.TryParse(ends[0], out int first) || !int.TryParse(ends[1], out int last)
                    || first < 0 || last < first || last >= indices.Length / 3)
                    throw new ArgumentException($"Invalid triangle range in [{section}]: {range}");
                ranges.Add((first, last));
            }
            mask ??= filter.gameObject.AddComponent<StockHoseMask>();
            if (mask.copy == null)
            {
                mask.filter = filter;
                mask.original = mesh;
                mask.indices = indices;
                mask.copy = Instantiate(mesh);
                mask.copy.name = mesh.name;
                filter.sharedMesh = mask.copy;
            }
            var hidden = ranges.ToArray();
            var vertices = mesh.vertices;
            foreach (var (first, last) in hidden)
                for (int i = first * 3; i < (last + 1) * 3; i++)
                    hangingDrop = Mathf.Max(hangingDrop, Vector3.Dot(ship.transform.up,
                        fitting - filter.transform.TransformPoint(vertices[indices[i]])));
            mask.active.Add(hidden);
            mask.Apply();
            restores.Add(() =>
            {
                if (mask == null) return;
                mask.active.Remove(hidden);
                mask.Apply();
            });
        }
        if (restores.Count == 0)
        {
            Debug.LogWarning($"[UNREP rigging] No matching stock mesh for [{section}] on {ship._sectionName}.");
            return null;
        }
        Debug.Log($"[UNREP rigging] Hid [{section}] on {ship._sectionName}.");
        return () => restores.ForEach(restore => restore());
    }

    private void Apply()
    {
        if (active.Count == 0)
        {
            if (filter != null && filter.sharedMesh == copy) filter.sharedMesh = original;
            Destroy(copy);
            copy = null!;
            return;
        }
        bool[] hidden = new bool[indices.Length / 3];
        foreach (var ranges in active)
            foreach (var (first, last) in ranges) Array.Fill(hidden, true, first, last - first + 1);
        var kept = new List<int>(indices.Length);
        for (int i = 0; i < indices.Length; i++)
            if (!hidden[i / 3]) kept.Add(indices[i]);
        copy.SetTriangles(kept, 0, false);
    }

    private void OnDestroy()
    {
        if (copy != null) Destroy(copy);
    }
}
