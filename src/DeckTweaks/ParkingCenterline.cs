using SeaPower;
using UnityEngine;

namespace DeckTweaks;

internal class ParkingCenterline(Vector3 start, Vector3 end)
{
    internal static ParkingCenterline? Read(IniHandler ini)
    {
        const string section = "FlightDeck";
        if (!ini.doesKeyExist(section, "ParkingCenterlineStart") || !ini.doesKeyExist(section, "ParkingCenterlineEnd")) return null;
        var a = ini.readValue(section, "ParkingCenterlineStart", Vector3.positiveInfinity);
        var b = ini.readValue(section, "ParkingCenterlineEnd", Vector3.positiveInfinity);
        a.y = b.y = 0;
        float length = (b-a).magnitude;
        return float.IsFinite(length) && length > 0.001f ? new(a,b) : null;
    }

    internal Vector3 Project(Vector3 p)
    {
        var axis = end-start;
        return start + axis * Mathf.Clamp01(Vector3.Dot(p-start,axis)/axis.sqrMagnitude);
    }

    internal List<Vector3> Route(Vector3 from, Vector3 to, float maxBend = float.PositiveInfinity)
    {
        var a = Project(from);
        var b = Project(to);
        a.y = b.y = from.y;
        float run = Vector3.Distance(a,b);
        List<Vector3> points = [];
        void Add(Vector3 p)
        {
            if ((p-(points.Count == 0 ? from : points[^1])).sqrMagnitude > 1e-10f) points.Add(p);
        }
        void Bend(Vector3 entry, Vector3 corner, Vector3 exit)
        {
            Add(entry);
            for (int i = 1; i <= 8; i++)
            {
                float t = i/8f;
                Add(Vector3.Lerp(Vector3.Lerp(entry,corner,t),Vector3.Lerp(corner,exit,t),t));
            }
        }
        if (run > 0.0001f)
        {
            var direction = (b-a)/run;
            float first = (from-a).magnitude, last = (to-b).magnitude;
            float scale = first+last > run ? run/(first+last) : 1;
            first = Mathf.Min(first * scale, maxBend);
            last = Mathf.Min(last * scale, maxBend);
            Bend(Vector3.MoveTowards(a,from,first),a,a+direction*first);
            Bend(b-direction*last,b,Vector3.MoveTowards(b,to,last));
        }
        Add(to);
        return points;
    }
}
