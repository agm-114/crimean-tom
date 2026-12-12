using SeaPower;
using SeaPower.AircraftEditor;
using UnityEngine;

namespace Hotreload;

public sealed class EncyclopediaReload : MonoBehaviour
{
    private const float DebounceSeconds = 0.4f;
    private readonly Dictionary<string, string> pending = new(StringComparer.OrdinalIgnoreCase);
    private LocalModWatcher? watcher;
    private IniHandler? mission;
    private string previewUnit = "";
    private float reloadAfter;
    private float retryUntil;

    private void Update()
    {
        if (!Singleton<GameMain>.InstanceExists() || !Singleton<GameMain>.Instance._initialized
            || Singleton<GameMain>.Instance._closing || !Singleton<FileManager>.InstanceExists())
        {
            OnDisable();
            return;
        }

        var activeMission = Singleton<SceneCreator>.InstanceExists() ? Singleton<SceneCreator>.Instance.MissionIni : null;
        if (mission != activeMission)
        {
            OnDisable();
            mission = activeMission;
            if (!Globals._inMuseum && mission != null)
                previewUnit = mission.readValue("Hotreload", "PreviewUnit", "", performLogging: false).Trim();
        }
        if (!Globals._inMuseum && previewUnit.Length == 0) return;

        var files = Singleton<FileManager>.Instance;
        if (watcher == null)
        {
            var roots = files.Directories.Where(dir => dir.IsSettingsMod && dir.IsChecked && !dir.IsSteam)
                .Select(dir => dir.DirectoryInfo.FullName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            watcher = new LocalModWatcher(roots, Path.Combine(Application.streamingAssetsPath, "original"));
            Debug.Log($"[Hotreload] Watching {roots.Length} local mod folders and original INIs for {(Globals._inMuseum ? "Encyclopedia" : previewUnit)}.");
        }
        while (watcher.Errors.TryDequeue(out var error)) Debug.LogWarning($"[Hotreload] Watcher: {error}");
        var now = Time.realtimeSinceStartup;
        while (watcher.Changes.TryDequeue(out var change))
        {
            pending[change.FullPath] = change.RelativePath;
            reloadAfter = now + DebounceSeconds;
            retryUntil = now + 3f;
        }
        if (pending.Count == 0 || now < reloadAfter || !Singleton<RenderPosition>.InstanceExists()
            || !Singleton<ResourceLoader>.InstanceExists() || !Singleton<LoadScreen>.InstanceExists()
            || Singleton<LoadScreen>.Instance.cameraObject.enabled) return;
        var render = Singleton<RenderPosition>.Instance;
        var unit = render.SelectedObject;
        if (unit == null || unit._obp == null || unit is not (Aircraft or Helicopter or Vessel or Submarine or LandUnit)) return;
        if (!Globals._inMuseum && !string.Equals(unit.getObjectIniName(), previewUnit, StringComparison.OrdinalIgnoreCase)) return;
        if (pending.Keys.Any(IsBeingWritten))
        {
            if (now < retryUntil) { reloadAfter = now + DebounceSeconds; return; }
            Debug.LogWarning("[Hotreload] File still locked. Save again to retry.");
            pending.Clear();
            return;
        }
        try { Reload(files, render, unit); }
        catch (Exception ex) { Debug.LogWarning($"[Hotreload] Reload failed: {ex}"); }
        finally { pending.Clear(); }
    }

    private void Reload(FileManager files, RenderPosition render, ObjectBase unit)
    {
        var changed = new HashSet<string>(pending.Values, StringComparer.OrdinalIgnoreCase);
        bool iniChanged = changed.Any(path => LocalModWatcher.HasExtension(path, ".ini"));
        if (iniChanged)
        {
            IniHandler.invalidateModifierRegistry();
            IniHandler.invalidateCache();
        }
        else files.InvalidateFileIndex();
        string name = unit.getObjectIniName();
        if (!files.FileExists($"{unit._obp._objectIniFolder}/{name}.ini"))
        {
            Debug.LogWarning($"[Hotreload] Missing INI for {name}.");
            return;
        }

        bool imageChanged = changed.Any(LocalModWatcher.IsImage);
        bool objDependencyChanged = imageChanged || changed.Any(path => LocalModWatcher.HasExtension(path, ".mtl"));
        Singleton<ResourceLoader>.Instance.PurgeFileBackedResources(key =>
        {
            string path = ResourcePath(key);
            if (changed.Contains(path) || (objDependencyChanged && LocalModWatcher.HasExtension(path, ".obj"))) return true;
            if (!imageChanged || !LocalModWatcher.HasExtension(path, ".ini")) return false;
            var material = Utils.openIniFile("", path, logErrors: false);
            return material != null && material.doesSectionExist("Textures")
                && material.GetSectionKeyValues("Textures").Any(texture => changed.Contains(ResourcePath(texture.Value)));
        });
        SpawnTemplateCache.Remove(name);
        if (changed.Any(path => path.StartsWith("language_", StringComparison.OrdinalIgnoreCase)
            && path.IndexOf("/aircraft_names/", StringComparison.OrdinalIgnoreCase) >= 0)) AircraftEditorCaches.RefreshNames();
        unit.ReloadUnit();
        var replacement = render.SelectedObject;
        if (replacement == null || replacement == unit || replacement.getObjectIniName() != name)
        {
            Debug.LogWarning($"[Hotreload] Could not rebuild {name}. Check the edited assets.");
            return;
        }

        Debug.Log($"[Hotreload] Reloaded {name} ({replacement._obp._loadoutVariant}) after {changed.Count} file change(s).");
        if (replacement is Aircraft or Helicopter)
            foreach (var station in replacement._obp._weaponSystems.OfType<WeaponSystemHardpoint>())
                foreach (var store in station._weapons)
                    if (store != null)
                        Debug.Log($"[Hotreload] {station._sectionName} {store._ap._ammunitionFileName} at {replacement.transform.InverseTransformPoint(store.transform.position).ToString("F4")}");
    }

    private static string ResourcePath(string path) => path.Split(',')[0].Replace('\\', '/').TrimStart('/');
    private static bool IsBeingWritten(string path)
    {
        try { using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read); return false; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    private void OnDisable()
    {
        watcher?.Dispose();
        watcher = null;
        mission = null;
        previewUnit = "";
        pending.Clear();
    }
}
