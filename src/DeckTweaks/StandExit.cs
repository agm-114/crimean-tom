using System.Globalization;
using UnityEngine;

namespace DeckTweaks;

internal class StandExit(bool shortcut)
{
    internal bool Shortcut { get; } = shortcut;
    internal List<Vector3> Points { get; } = [];
    internal List<bool> Reverse { get; } = [];

    internal static StandExit? Parse(string text, float height)
    {
        int colon = text.IndexOf(':');
        if (colon < 0 || text[..colon] is not ("Shortcut" or "Lane")) return null;
        var route = new StandExit(text[..colon] == "Shortcut");
        foreach (var curve in text[(colon + 1)..].Split('|'))
        {
            string[] fields = curve.Split([' '], StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 9 || fields[0] is not ("F" or "R")) return null;
            Vector3[] p = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                if (!float.TryParse(fields[1+i*2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) ||
                    !float.TryParse(fields[2+i*2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
                    !float.IsFinite(x) || !float.IsFinite(z)) return null;
                p[i] = new(x,height,z);
            }
            int steps = Mathf.Clamp(Mathf.CeilToInt(((p[1]-p[0]).magnitude + (p[2]-p[1]).magnitude + (p[3]-p[2]).magnitude)*35), 2, 256);
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i/steps, u = 1-t;
                route.Points.Add(u*u*u*p[0]+3*u*u*t*p[1]+3*u*t*t*p[2]+t*t*t*p[3]);
                route.Reverse.Add(fields[0] == "R");
            }
        }
        return route.Points.Count == 0 ? null : route;
    }
}
