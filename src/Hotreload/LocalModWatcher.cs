using System.Collections.Concurrent;

namespace Hotreload;

internal sealed class LocalModWatcher : IDisposable
{
    private readonly List<FileSystemWatcher> watchers = new();
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".dds", ".tga", ".bmp", ".gif", ".webp" };

    internal ConcurrentQueue<(string FullPath, string RelativePath)> Changes { get; } = new();
    internal ConcurrentQueue<string> Errors { get; } = new();
    internal static bool IsImage(string path) => Images.Contains(Path.GetExtension(path));
    internal static bool HasExtension(string path, string extension) =>
        string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase);

    internal LocalModWatcher(IEnumerable<string> roots)
    {
        foreach (var root in roots)
        {
            FileSystemWatcher? watcher = null;
            try
            {
                watcher = new FileSystemWatcher(root)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
                };
                watcher.Changed += Changed;
                watcher.Created += Changed;
                watcher.Deleted += Changed;
                watcher.Renamed += (_, e) => { Queue(e.OldFullPath); Queue(e.FullPath); };
                watcher.Error += (_, e) => Errors.Enqueue($"{root}: {e.GetException().Message}");
                watcher.EnableRaisingEvents = true;
                watchers.Add(watcher);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                watcher?.Dispose();
                Errors.Enqueue($"{root}: {ex.Message}");
            }

            void Changed(object sender, FileSystemEventArgs e) => Queue(e.FullPath);
            void Queue(string path)
            {
                if (HasExtension(path, ".ini") || HasExtension(path, ".obj") || HasExtension(path, ".mtl") || IsImage(path))
                    Changes.Enqueue((path, Path.GetRelativePath(root, path).Replace('\\', '/')));
            }
        }
    }

    public void Dispose()
    {
        foreach (var watcher in watchers) watcher.Dispose();
        watchers.Clear();
    }
}
