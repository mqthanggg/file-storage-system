using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace FileStorageApi.SyncClient;

public class FileWatcherService : IDisposable
{
    private readonly FileWatcherEx _watcher = new();
    private readonly Func<string, Task> _onFileChanged;
    private readonly ConcurrentDictionary<string, Timer> _debounceTimers = new();
    private const int DebounceMs = 300;

    private readonly Func<string, bool>? _isSuppressed;

    public FileWatcherService(string watchDirectory, Func<string, Task> onFileChanged, Func<string, bool>? isSuppressed = null)
    {
        _onFileChanged = onFileChanged;
        _isSuppressed = isSuppressed;

        if (!Directory.Exists(watchDirectory))
        {
            Directory.CreateDirectory(watchDirectory);
        }

        _watcher.FolderPath = watchDirectory;
        _watcher.IncludeSubdirectories = true;
        _watcher.OnChanged += (s, e) => HandleEvent(e.FullPath);
        _watcher.OnCreated += (s, e) => HandleEvent(e.FullPath);
        _watcher.OnRenamed += (s, e) => HandleEvent(e.OldFullPath, e.FullPath);
    }

    public void Start()
    {
        _watcher.Start();
        Console.WriteLine($"[FileWatcher] Active monitoring on directory: {_watcher.FolderPath}");
    }

    public void Stop()
    {
        _watcher.Stop();
    }

    private void HandleEvent(string oldPath, string newPath)
    {
        HandleEvent(newPath);
    }

    private void HandleEvent(string fullPath)
    {
        string fileName = Path.GetFileName(fullPath);

        if (_isSuppressed != null && _isSuppressed(fullPath))
        {
            Console.WriteLine($"[FileWatcher] 🙈 Filtered self-initiated write event for: {fileName}");
            return;
        }

        // Ignore temp files and hidden files
        if (fileName.StartsWith("~$") || fileName.EndsWith(".tmp") || fullPath.Contains(".git") || fileName.StartsWith("."))
        {
            Console.WriteLine($"[FileWatcher] 🙈 Filtered temporary/hidden file write: {fileName}");
            return;
        }

        Console.WriteLine($"[FileWatcher] ⏳ Debouncing event for '{fileName}' ({DebounceMs}ms window)...");

        _debounceTimers.AddOrUpdate(
            fullPath,
            path => new Timer(_ => TriggerReconcile(path), null, DebounceMs, Timeout.Infinite),
            (path, existingTimer) =>
            {
                existingTimer.Change(DebounceMs, Timeout.Infinite);
                return existingTimer;
            }
        );
    }

    private void TriggerReconcile(string fullPath)
    {
        if (_debounceTimers.TryRemove(fullPath, out var timer))
        {
            timer.Dispose();
        }

        if (File.Exists(fullPath))
        {
            string fileName = Path.GetFileName(fullPath);
            Console.WriteLine($"[FileWatcher] 🚀 Debounce timer elapsed. Triggering sync reconciliation for: {fileName}");

            Task.Run(async () =>
            {
                try
                {
                    await _onFileChanged(fullPath);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[FileWatcher] ❌ Error reconciling {fullPath}: {ex.Message}");
                }
            });
        }
    }

    public void Dispose()
    {
        _watcher.Stop();
        _watcher.Dispose();
        foreach (var timer in _debounceTimers.Values)
        {
            timer.Dispose();
        }
        _debounceTimers.Clear();
    }
}
