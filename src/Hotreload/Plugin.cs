using AnchorChain;
using UnityEngine;

namespace Hotreload;

[ACPlugin("crimean-tom.hotreload", "Hotreload", "0.2.0")]
public sealed class Plugin : IAnchorChainMod
{
    public void TriggerEntryPoint()
    {
        var host = new GameObject("Hotreload");
        UnityEngine.Object.DontDestroyOnLoad(host);
        host.AddComponent<EncyclopediaReload>();
        Debug.Log("[Hotreload] Loaded.");
    }
}
