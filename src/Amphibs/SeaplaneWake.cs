using Ceto;
using SeaPower;
using UnityEngine;

namespace Amphibs;

internal sealed class SeaplaneWake : MonoBehaviour
{
    private Aircraft aircraft = null!;
    private SeaplaneSettings settings = null!;
    private AddWaveOverlay surface = null!;
    private Contact? stern;
    private Contact? bow;
    private readonly List<(TipFloat Float, Contact Contact)> floats = [];
    private float length;
    private float splashTime;
    private float releaseTime;
    private bool released;
    private float lifetime = 2;

    internal void Initialize(Aircraft owner, SeaplaneSettings config)
    {
        aircraft = owner;
        settings = config;
        length = Utils.heightInMeterToUnity(config.HullLength);
        surface = AmphibiousWake.CreateOverlay(transform);
        // Ceto registers the footprint in Start, before our first LateUpdate.
        SizeSurface(0);
        if (config.Flight.Phase == WaterPhase.Runout) splashTime = GameTime.missionSessionTime;
        if (config.Stern.Enabled) stern = Attach(config.Stern, length, WakeSource.Stern);
        if (config.BowDistance > 0 && config.Bow.Enabled) bow = Attach(config.Bow, length, WakeSource.Bow);
        foreach (var tip in config.Floats)
            if (tip.Effects.Enabled) floats.Add((tip, Attach(tip.Effects, tip.Length, WakeSource.Float)));
    }

    private Contact Attach(WaterContactSettings effect, float size, WakeSource source)
    {
        lifetime = Mathf.Max(lifetime, effect.FoamLifetime);
        return new Contact(transform, effect, size, settings.WakeScale, source);
    }

    private void SizeSurface(float wash)
    {
        surface.width = length * (0.68f + wash * 0.95f) * settings.WakeScale;
        surface.height = length * (1.3f + wash * 1.8f);
        surface.transform.localPosition = Vector3.back * (length * (0.06f + wash * 0.42f));
    }

    // One independent source of spray, surface ripples and trailing foam.
    private sealed class Contact
    {
        private readonly Transform root;
        private readonly WaterContactSettings settings;
        private readonly AddWaveOverlay? ripple;
        private readonly AddFoamTrail? trail;
        private readonly List<ParticleSystem> particles = [];
        private readonly float width;
        private readonly bool stern;

        internal Contact(Transform parent, WaterContactSettings effect, float size, float scale, WakeSource source)
        {
            settings = effect;
            stern = source == WakeSource.Stern;
            root = new GameObject($"Water contact ({source})").transform;
            root.SetParent(parent, false);
            float metre = Utils.heightInMeterToUnity(1);
            width = metre * effect.FoamWidth * scale;
            if (effect.SprayScale > 0 && effect.SprayOpacity > 0) CreateSpray(size * scale / (14 * metre));
            if (!stern && width > 0)
            {
                float span = source == WakeSource.Float ? size : size * 0.46f;
                ripple = AmphibiousWake.CreateOverlay(root);
                ripple.width = source == WakeSource.Float ? width * 2.8f : width;
                ripple.height = span * 2;
                ripple.transform.localPosition = effect.FoamOffset * metre + Vector3.back * (span * 0.3f);
            }
            if (effect.FoamLifetime <= 0 || width <= 0 || effect.FoamOpacity <= 0) return;
            trail = new GameObject("Planing foam").AddComponent<AddFoamTrail>();
            trail.transform.SetParent(root, false);
            trail.transform.localPosition = effect.FoamOffset * metre;
            trail.foamTexture = AmphibiousWake.Texture("Ceto_Propwash");
            trail.rotation = AddFoamTrail.ROTATION.RELATIVE;
            trail.mustBeBelowWater = false;
            trail.spacing = 0.1f;
            trail.expansion = effect.FoamExpansion * metre;
            trail.size = Mathf.Max(0.1f, width);
            trail.momentum = trail.spin = trail.duration = trail.alpha = 0;
            trail.jitter = 0.05f;
        }

        private void CreateSpray(float size)
        {
            var loader = Singleton<ResourceLoader>.Instance;
            var prefab = loader.getGameObjectResource(settings.Prefab, true);
            if ((!prefab || !prefab.GetComponentInChildren<ParticleSystem>(true)) && settings.Prefab != settings.DefaultPrefab)
            {
                Debug.LogWarning($"[Amphibs] Missing particle prefab '{settings.Prefab}', using '{settings.DefaultPrefab}'.");
                prefab = loader.getGameObjectResource(settings.DefaultPrefab, true);
            }
            if (!prefab) return;
            var effect = Instantiate(prefab, root, false);
            effect.transform.localPosition = settings.SprayOffset * Utils.heightInMeterToUnity(1);
            effect.transform.localRotation = Quaternion.identity;
            effect.transform.localScale = Vector3.one * (size * settings.SprayScale);
            effect.SetActive(true);
            ParticleUtils.SetAutoDestroyAndCustomWorldSpace(effect, autodestroy: false);
            foreach (var particle in effect.GetComponentsInChildren<ParticleSystem>(true))
            {
                particle.gameObject.layer = 9;
                var main = particle.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.startSpeedMultiplier *= settings.SpraySpeed;
                particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                particles.Add(particle);
            }
        }

        internal void Apply(Vector3 position, float contact, float speed, float wash, float age)
        {
            root.position = position;
            float splash = settings.SplashSeconds > 0 ? Mathf.Clamp01(1 - age / settings.SplashSeconds) : 0;
            float intensity = settings.SprayOpacity * wash + splash;
            if (ripple != null)
            {
                ripple.normalTexture.alpha = contact * settings.RippleStrength;
                ripple.foamTexture.alpha = contact * settings.FoamOpacity * (0.35f + intensity);
            }
            if (trail != null)
            {
                float factor = stern ? Mathf.Lerp(0.36f / 0.98f, 1, speed) * Mathf.Sqrt(contact) : 1;
                trail.size = Mathf.Max(0.1f, width * factor);
                trail.duration = contact > 0 && speed > 0.04f ? settings.FoamLifetime : 0;
                trail.alpha = settings.FoamOpacity * wash * (stern ? 1 : contact);
            }
            foreach (var particle in particles)
            {
                var main = particle.main;
                main.startColor = new Color(1, 1, 1, Mathf.Clamp01(intensity * contact));
                if (intensity * contact > 0.06f)
                {
                    if (!particle.isPlaying) particle.Play(false);
                }
                else if (particle.isPlaying) particle.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        internal void Release()
        {
            // Duration controls new foam. Changing alpha would erase patches already on the water.
            if (trail != null) trail.duration = 0;
            if (ripple != null) ripple.normalTexture.alpha = ripple.foamTexture.alpha = 0;
            foreach (var particle in particles)
                particle.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    internal void Release()
    {
        transform.SetParent(null, true);
        released = true;
        releaseTime = GameTime.missionSessionTime;
        surface.heightTexture.alpha = surface.normalTexture.alpha = 0;
        stern?.Release();
        bow?.Release();
        foreach (var (_, contact) in floats) contact.Release();
    }

    private void LateUpdate()
    {
        if (released)
        {
            if (!aircraft || GameTime.missionSessionTime - releaseTime >= lifetime) Destroy(gameObject);
            return;
        }
        var flight = settings.Flight;
        if (!aircraft || aircraft.IsDestroyed || !aircraft._isInFlight || aircraft.IsLanding ||
            aircraft.transform.parent != null || !flight.OnWater)
        {
            Destroy(gameObject);
            return;
        }
        if (GameTime.IsPaused()) return;
        var pose = aircraft.transform;
        var position = pose.position;
        position.y = AmphibiousFlotation.WaterHeight(position);
        transform.SetPositionAndRotation(position, Quaternion.Euler(0, pose.eulerAngles.y, 0));
        float speed = flight.Planing;
        float age = splashTime > 0 ? GameTime.missionSessionTime - splashTime : float.PositiveInfinity;
        float wash = Mathf.Clamp01(speed * 1.3f);
        float load = flight.Phase == WaterPhase.Takeoff ? Mathf.SmoothStep(1, 0.25f, (speed - 0.85f) / 0.15f) : 1;
        SizeSurface(wash);
        surface.heightTexture.alpha = Utils.heightInMeterToUnity(settings.Displacement * (0.16f + wash * 0.84f)) * settings.WakeScale * load;
        surface.normalTexture.alpha = settings.Stern.RippleStrength * (1 + wash) * load;
        stern?.Apply(position, load, speed, wash, age);
        if (bow != null)
        {
            var distance = settings.BowDistance * (1 - settings.BowRetreat * speed);
            var point = position + transform.forward * Utils.heightInMeterToUnity(distance);
            point.y = AmphibiousFlotation.WaterHeight(point);
            bow.Apply(point, load, speed, wash, age);
        }
        foreach (var (tip, contact) in floats)
        {
            var point = pose.position + pose.rotation * tip.Offset;
            float water = AmphibiousFlotation.WaterHeight(point);
            float immersion = Mathf.Clamp01((water - point.y) / tip.Immersion);
            point.y = water;
            contact.Apply(point, immersion, speed, wash, age);
        }
    }
}
