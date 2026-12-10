using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace Gunnery;

internal sealed class ActiveFlare : MonoBehaviour
{
    private static readonly List<ActiveFlare> Active = new();
    internal static bool Any => Active.Count != 0;
    private IlluminationSettings settings = null!;
    private GeoPosition origin;
    private float floor;
    private double started;

    internal static void Deploy(Projectile shell, IlluminationSettings settings, Vector3 position, float floor)
    {
        var obj = new GameObject("Gunnery illumination");
        obj.transform.SetParent(shell._projectileInstance._object.transform.parent, false);
        obj.transform.position = position;
        var flare = obj.AddComponent<ActiveFlare>();
        flare.settings = settings;
        flare.origin = new GeoPosition(position);
        flare.floor = floor;
        flare.started = Projectile.FlightClock;
        var light = obj.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = settings.LightColor;
        light.range = settings.LightRange;
        light.intensity = settings.LightIntensity;
        light.enabled = settings.LightIntensity > 0 && settings.LightRange > 0;

        var source = shell._projectileInstance._mainMesh;
        var loader = Singleton<ResourceLoader>.Instance;
        Mesh? mesh = settings.Mesh.Length == 0 ? source?.GetComponentInChildren<MeshFilter>(true)?.sharedMesh
            : loader.getMeshResource(settings.MeshRoot, settings.Mesh);
        if (mesh != null)
        {
            var visual = new GameObject("Flare mesh");
            visual.transform.SetParent(obj.transform, false);
            visual.transform.localScale = Vector3.one * settings.MeshScale;
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            visual.AddComponent<MeshRenderer>().sharedMaterial = settings.Material.Length == 0
                ? (source?.GetComponentInChildren<Renderer>(true)?.sharedMaterial ?? shell._projectileInstance._material) : loader.getMaterialResource(settings.Material);
        }
        Active.Add(flare);
        Debug.Log($"[Gunnery] Deployed {shell._pp._ammunitionFileName} illumination " +
            $"at {(position.y - floor) / IlluminationSettings.UnitsPerMeter:F1} m above the aim point, " +
            $"{settings.Zones.Count} zones, RGB {light.color}.");
    }

    private void Update()
    {
        float age = (float)(Projectile.FlightClock - started);
        if (settings.Duration >= 0 && age >= settings.Duration)
        {
            Active.Remove(this);
            Destroy(gameObject);
            return;
        }
        Vector3 position = origin.ToUnity();
        position.y = Mathf.Max(floor, position.y - age * settings.Drift);
        transform.position = position;
    }

    private void OnDestroy() => Active.Remove(this);

    internal static uint ScanMask(float start, float end)
    {
        uint mask = 0;
        foreach (var flare in Active)
        {
            foreach (var zone in flare.settings.Zones)
            {
                int min = Mathf.Max(2, Mathf.FloorToInt(zone.MinSpeed));
                int max = Mathf.CeilToInt(zone.MaxSpeed);
                for (int speed = min; speed <= max; speed++)
                    if (Mathf.FloorToInt(start * speed) != Mathf.FloorToInt(end * speed))
                        mask |= 1u << (speed - 1);
            }
        }
        return mask;
    }

    internal static float At(Vector3 position, out float idSpeed)
    {
        float strongest = 0;
        idSpeed = 1;
        foreach (var flare in Active)
        {
            Vector3 delta = position - flare.transform.position;
            foreach (var zone in flare.settings.Zones)
            {
                if (!zone.TrySample(delta, out float strength, out float speed)) continue;
                if (strength > strongest || (strength == strongest && speed > idSpeed))
                {
                    strongest = strength;
                    idSpeed = speed;
                }
            }
        }
        return strongest;
    }
}
