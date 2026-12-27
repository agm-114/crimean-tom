using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using SeaPower;

namespace SeaPower.GameBridge;

internal static class UnrepCheck
{
    internal static object Read(GameCommand command)
    {
        var api = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UNREP.UNREPApi"))
            .FirstOrDefault(t => t?.GetProperty("IsActive")?.GetValue(null) is true)
            ?? throw new InvalidOperationException("Enable UNREP 0.2.23 or later to inspect reloads.");
        if (!Singleton<ObjectsManager>.InstanceExists()) throw new InvalidOperationException("Load a mission first.");
        ObjectBase? Find(int id) => Singleton<ObjectsManager>.Instance._listOfAllObjects
            .FirstOrDefault(unit => unit != null && unit.isUnit() && unit.GetInstanceID() == id);
        if (Find(command.Supplier) is not Vessel supplier)
            throw new ArgumentException("Supplier must be a surface ship ID from units.");
        var receiver = Find(command.Receiver);
        if (receiver is not (Vessel or Submarine) || receiver == supplier || supplier._taskforce != receiver._taskforce)
            throw new ArgumentException("Choose another ship or submarine in the same task force.");

        // Optional dependency. Serialize only the public report, never the live game objects.
        object Query(string method) => api.GetMethod(method, [typeof(Vessel), typeof(ObjectBase)])?.Invoke(null, [supplier, receiver])
            ?? throw new InvalidOperationException($"UNREP does not expose {method}.");
        string blocked = (string)Query("QueueStatus");
        var json = new JsonSerializer { ContractResolver = new CamelCasePropertyNamesContractResolver() };
        json.Converters.Add(new StringEnumConverter());
        return new
        {
            supplier = supplier.getName(), receiver = receiver.getName(), canReplenish = blocked.Length == 0,
            blocked, reloads = JArray.FromObject(Query("CheckReloads"), json)
        };
    }
}
