using System.Globalization;
using SeaPower;
using UnityEngine;

namespace UNREP;

internal class TransferPositions
{
    internal float StationNm { get; }
    internal float? ForwardNm { get; }
    internal float RendezvousNm { get; }
    internal float BreakawayNm { get; }
    internal float ToleranceNm { get; }

    internal TransferPositions(IniHandler? ini)
    {
        double? Read(string key, double min, double max) =>
            SupplyTuning.ReadNumber(ini, "UNREP", key, max, min, strict: false);
        StationNm = (float)(Read("StationNm", .05, SupplySettings.RangeNm) ?? SupplySettings.StationNm);
        ForwardNm = (float?)Read("AlongsideForwardOffsetNm", -SupplySettings.RangeNm, SupplySettings.RangeNm);
        RendezvousNm = (float)(Read("RendezvousNm", .3, 5) ?? SupplySettings.RendezvousNm);
        BreakawayNm = (float)(Read("BreakawayNm", StationNm * 2, 5) ?? Math.Max(StationNm * 2, SupplySettings.BreakawayNm));
        ToleranceNm = (float)(Read("StationToleranceNm", .005, StationNm / 2) ?? Math.Min(StationNm / 2, SupplySettings.StationToleranceNm));
    }
}

internal class HoldingPattern
{
    private readonly Vector3[] points;
    private readonly float radiusNm, heightFt;
    internal float ArrivalNm { get; }

    internal HoldingPattern(IniHandler? ini)
    {
        double? Read(string key) => SupplyTuning.ReadNumber(ini, "VERTREP", key, float.MaxValue, .001, strict: false);
        radiusNm = (float)(Read("HoldRadiusNm") ?? .5);
        heightFt = (float)(Read("HoldHeightFt") ?? 150 / .3048);
        points = Parse(ini?.readValue("VERTREP", "HoldWaypoints", "", performLogging: false) ?? "");
        ArrivalNm = points.Length switch { 0 => Math.Min(.1f, radiusNm / 5), 1 => 0, _ => .1f };
        for (int i = 0; i < points.Length; i++)
        {
            var delta = points[i] - points[(i + 1) % points.Length];
            float spacing = new Vector3(delta.x, delta.y / 6076.1155f, delta.z).magnitude;
            if (spacing > 0) ArrivalNm = Mathf.Min(ArrivalNm, spacing / 3);
        }
    }

    private static Vector3[] Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        var entries = value.Split('|');
        var result = new Vector3[entries.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            var xyz = entries[i].Split(',');
            if (xyz.Length == 3 && Number(xyz[0], out float x) && Number(xyz[1], out float y)
                && y > 0 && Number(xyz[2], out float z))
            {
                result[i] = new(x, y, z);
                continue;
            }
            Debug.LogWarning("[UNREP] Invalid [VERTREP] HoldWaypoints. Using the ship's holding orbit.");
            return [];
        }
        return result;

        static bool Number(string s, out float n) => float.TryParse(s, NumberStyles.Float,
            CultureInfo.InvariantCulture, out n) && float.IsFinite(n);
    }

    internal int Nearest(Vector3 local)
    {
        int nearest = 0;
        float best = float.PositiveInfinity;
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            var offset = new Vector3(p.x * 27.559496f, Utils.heightInFeetToUnity(p.y), p.z * 27.559496f) - local;
            if (offset.sqrMagnitude >= best) continue;
            nearest = i;
            best = offset.sqrMagnitude;
        }
        return nearest;
    }

    internal Vector3 Next(ref int index, float angle)
    {
        if (points.Length == 0) return new(Mathf.Sin(angle) * radiusNm, heightFt, Mathf.Cos(angle) * radiusNm);
        index = (index + 1) % points.Length;
        return points[index];
    }
}
