using AnchorChain;
using HarmonyLib;

namespace Gunnery;

[ACPlugin("crimean-tom.gunnery", "Gunnery", "0.2.4")]
public class Plugin : IAnchorChainMod
{
    public void TriggerEntryPoint()
    {
        new Harmony("crimean-tom.gunnery").PatchAll(typeof(Plugin).Assembly);
    }
}
