using Newtonsoft.Json;
using UnityEngine;
using UI;

namespace SeaPower.GameBridge;

public class GameBridge : MonoBehaviour
{
    private static readonly ModIdentity ActivityOwner = new("crimean-tom.game-bridge");
    private readonly UiControls controls = new();
    private readonly WorkshopControls workshop = new();
    private readonly string session = Guid.NewGuid().ToString("N");
    private readonly string directory = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "SeaPowerGameBridge");
    private float nextPoll;

    private void Awake()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "session.json"), JsonConvert.SerializeObject(new { session, capabilities = new[] { "load-scenario", "cancel-scenario", "menu", "encyclopedia", "details", "screenshot", "double-click", "workshop-update", "workshop-create", "workshop-preview-images", "workshop-content-only", "player-view", "player-waypoint", "player-standing-orders", "ooda-status", "unrep-check", "keel" } }));
        Debug.Log("[Sea Power Game Bridge] Enabled local command queue. Development use only.");
    }

    private void Update()
    {
        if (Time.realtimeSinceStartup < nextPoll) return;
        nextPoll = Time.realtimeSinceStartup + 0.1f;
        workshop.Tick();
        string request = Path.Combine(directory, "request.json");
        if (!File.Exists(request)) return;
        GameCommand? command = null;
        bool consumed = false;
        try
        {
            if (new FileInfo(request).Length > 16384) throw new ArgumentException("Request too large");
            command = JsonConvert.DeserializeObject<GameCommand>(File.ReadAllText(request));
            File.Delete(request);
            consumed = true;
            if (command == null || !Guid.TryParseExact(command.Request, "N", out _)) return;
            if (command.Session != session || command.Expires < DateTime.UtcNow)
                throw new InvalidOperationException("Expired request or stale game session. Inspect again.");
            if (command.Action is "workshop-update" or "workshop-create" or "workshop-status") Reply(command, workshop.Execute(command));
            else if (command.Action == "screenshot") StartCoroutine(Capture(command));
            else
            {
                if (command.Action is not ("keel" or "inspect" or "details" or "status" or "units" or "unrep-check" or "ooda-status"
                    or "scenario-ready" or "encyclopedia-ready") && !(command.Action == "menu" && command.Text.Length == 0))
                    KeelInterop.EnsureReady();
                using var activity = command.Action is "inspect" or "details" or "status" or "units" or "unrep-check" or "ooda-status"
                    or "scenario-ready" or "encyclopedia-ready" or "keel" ? null
                    : ModActivity.Begin(ActivityOwner, command.ActivityKind, $"{command.Action}: control={command.Id}, index={command.Index}");
                Reply(command, controls.Execute(command));
            }
        }
        catch (Exception exception)
        {
            if (!consumed) File.Delete(request);
            if (command != null && Guid.TryParseExact(command.Request, "N", out _))
                Reply(command, new { error = exception.Message });
            else Debug.LogWarning($"[Sea Power Game Bridge] Rejected request: {exception.Message}");
        }
    }

    private void Reply(GameCommand command, object value)
    {
        string path = Path.Combine(directory, command.Request + ".json");
        File.WriteAllText(path + ".tmp", JsonConvert.SerializeObject(value));
        File.Move(path + ".tmp", path);
    }

    private System.Collections.IEnumerator Capture(GameCommand command)
    {
        yield return new WaitForEndOfFrame();
        Texture2D? texture = null;
        try
        {
            if (command.Expires < DateTime.UtcNow) throw new TimeoutException("Screenshot request expired before a frame rendered.");
            texture = ScreenCapture.CaptureScreenshotAsTexture();
            if (texture == null) throw new InvalidOperationException("The game has no rendered frame to capture.");
            string folder = Path.Combine(directory, "screenshots");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, command.Request + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Reply(command, new { ok = true, action = "screenshot", path, width = texture.width,
                height = texture.height, capturedUtc = DateTime.UtcNow, time = TimeControls.Read(), keel = KeelInterop.Read() });
        }
        catch (Exception error) { Reply(command, new { error = error.Message }); }
        finally { if (texture != null) Destroy(texture); }
    }

    private void OnDestroy()
    {
        workshop.Dispose();
        string path = Path.Combine(directory, "session.json");
        if (File.Exists(path) && File.ReadAllText(path).Contains(session)) File.Delete(path);
    }
}

internal class GameCommand
{
    internal ModActivityKind ActivityKind => Action is "click" or "double-click" or "select" or "expand" or "collapse" or "open" or "set-text" or "set-value"
        ? ModActivityKind.UiInput : ModActivityKind.GameAction;
    public string Session { get; set; } = "";
    public string Request { get; set; } = "";
    public DateTime Expires { get; set; }
    public string Action { get; set; } = "inspect";
    public string Snapshot { get; set; } = "";
    public int Supplier { get; set; }
    public int Receiver { get; set; }
    public int Id { get; set; }
    public int Depth { get; set; } = 8;
    public int Index { get; set; } = -1;
    public string Text { get; set; } = "";
    public string Setting { get; set; } = "";
    public string SettingValue { get; set; } = "";
    public bool Confirm { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string ModDirectory { get; set; } = "";
    public string PreviewDirectory { get; set; } = "";
    public bool ContentOnly { get; set; }
    public string ChangeLog { get; set; } = "";
    public string Visibility { get; set; } = "";
    public ulong[] Dependencies { get; set; } = [];
    public string[] Tags { get; set; } = [];
    public float Speed { get; set; } = 1;
    public float Value { get; set; }
}
