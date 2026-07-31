using System;
using System.IO;

namespace FileStorageApi.SyncClient;

public class FileWatcherEx : IDisposable
{
    private readonly FileSystemWatcher _watcher = new();

    public string FolderPath
    {
        get => _watcher.Path;
        set => _watcher.Path = value;
    }

    public bool IncludeSubdirectories
    {
        get => _watcher.IncludeSubdirectories;
        set => _watcher.IncludeSubdirectories = value;
    }

    public event FileSystemEventHandler? OnChanged;
    public event FileSystemEventHandler? OnCreated;
    public event FileSystemEventHandler? OnDeleted;
    public event RenamedEventHandler? OnRenamed;

    public FileWatcherEx()
    {
        _watcher.NotifyFilter = NotifyFilters.FileName
                              | NotifyFilters.DirectoryName
                              | NotifyFilters.LastWrite
                              | NotifyFilters.Size;

        _watcher.InternalBufferSize = 64 * 1024; // 64KB buffer for high volume events

        _watcher.Changed += (s, e) =>
        {
            Console.WriteLine($"[FileWatcher] ⚡ Detected Change Event | File: {e.FullPath} | Time: {DateTime.Now:HH:mm:ss.fff}");
            OnChanged?.Invoke(this, e);
        };
        _watcher.Created += (s, e) =>
        {
            Console.WriteLine($"[FileWatcher] ✨ Detected Create Event | File: {e.FullPath} | Time: {DateTime.Now:HH:mm:ss.fff}");
            OnCreated?.Invoke(this, e);
        };
        _watcher.Deleted += (s, e) =>
        {
            Console.WriteLine($"[FileWatcher] 🗑️ Detected Delete Event | File: {e.FullPath} | Time: {DateTime.Now:HH:mm:ss.fff}");
            OnDeleted?.Invoke(this, e);
        };
        _watcher.Renamed += (s, e) =>
        {
            Console.WriteLine($"[FileWatcher] 🏷️ Detected Rename Event | Old: {e.OldFullPath} -> New: {e.FullPath} | Time: {DateTime.Now:HH:mm:ss.fff}");
            OnRenamed?.Invoke(this, e);
        };
    }

    public void Start()
    {
        if (Directory.Exists(_watcher.Path))
        {
            _watcher.EnableRaisingEvents = true;
            Console.WriteLine($"[FileWatcher] Started monitoring path: {_watcher.Path}");
        }
        else
        {
            Console.WriteLine($"[FileWatcher] ⚠️ Directory '{_watcher.Path}' does not exist. Watcher not started.");
        }
    }

    public void Stop()
    {
        _watcher.EnableRaisingEvents = false;
        Console.WriteLine($"[FileWatcher] Stopped monitoring path: {_watcher.Path}");
    }

    public void Dispose()
    {
        _watcher.EnableRaisingEvents = false;
        _watcher.Dispose();
    }
}
