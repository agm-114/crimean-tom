using SeaPower;

namespace Gunnery;

public static class Flares
{
    public static bool TrySpawn(Vessel vessel)
    {
        if (vessel == null || vessel._obp?._distressFlareEffect is not { _isAvailable: true } effect)
            return false;

        var compartments = vessel.Compartments;
        return compartments != null && compartments.SpawnFlareEffect(new EffectParameters(effect, vessel.transform));
    }
}
