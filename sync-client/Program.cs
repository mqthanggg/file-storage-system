using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace FileStorageApi.SyncClient;

class Program
{
    static async Task Main(string[] args)
    {
        Console.WriteLine("====================================================");
        Console.WriteLine(" FileStorageApi Local Sync Client Daemon (V2)");
        Console.WriteLine(" FastCDC Chunking & 3-Way Engine Active");
        Console.WriteLine("====================================================");

        // 0. Load .env file if present in working directory
        DotNetEnv.Env.Load();

        // Check for DB wipe request via CLI flag or environment variable
        bool shouldWipe = Array.Exists(args, a => a.Equals("--wipe-db", StringComparison.OrdinalIgnoreCase) || a.Equals("--clean", StringComparison.OrdinalIgnoreCase) || a.Equals("-w", StringComparison.OrdinalIgnoreCase))
            || string.Equals(Environment.GetEnvironmentVariable("WIPE_DATABASE"), "true", StringComparison.OrdinalIgnoreCase);

        if (shouldWipe)
        {
            WipeDatabase("sync_client.db");
        }

        // 1. Initialize local SQLite DB schema
        DatabaseInitializer.Initialize();
        Console.WriteLine("[SQLite] Database 'sync_client.db' initialized successfully.");

        string? watchDirArg = Array.Find(args, a => !a.StartsWith("-"));
        string watchDir = !string.IsNullOrEmpty(watchDirArg) ? watchDirArg
            : (Environment.GetEnvironmentVariable("WATCH_DIRECTORY") ?? Path.Combine(Directory.GetCurrentDirectory(), "sync_folder"));

        if (!Directory.Exists(watchDir))
        {
            Directory.CreateDirectory(watchDir);
        }

        Console.WriteLine($"[Config] Watch Directory: {watchDir}");

        string apiBaseUrl = Environment.GetEnvironmentVariable("API_BASE_URL") ?? "http://localhost:5057";
        Console.WriteLine($"[Config] Target API Server URL: {apiBaseUrl}");

        var engine = new SyncEngine(watchDir: watchDir, apiBaseUrl: apiBaseUrl);

        // 2. Perform full 2-Way Sync pass on startup (Cloud -> Local & Local -> Cloud)
        Console.WriteLine($"[Startup] Initiating 2-Way Sync pass for '{watchDir}'...");
        try
        {
            await engine.SyncCloudToLocalAsync(watchDir);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Startup] ⚠️ Sync pass warning: {ex.Message}");
        }

        // 3. Start D2Phap.FileWatcherEx service for instant local file change events
        using var watcher = new FileWatcherService(watchDir, async (filePath) =>
        {
            await engine.ReconcileFileAsync(filePath);
        }, isSuppressed: path => engine.IsPathSuppressed(path));

        watcher.Start();

        // 4. Start background Cloud Polling loop for automatic Cloud -> Local updates & conflict detection
        int pollIntervalSeconds = int.TryParse(Environment.GetEnvironmentVariable("POLL_INTERVAL_SECONDS"), out var parsedSec) ? parsedSec : 5;
        Console.WriteLine($"[Daemon] Background Cloud Polling active (Interval: {pollIntervalSeconds}s).");

        using var cts = new CancellationTokenSource();
        var pollingTask = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(pollIntervalSeconds));
            while (await timer.WaitForNextTickAsync(cts.Token))
            {
                try
                {
                    await engine.SyncCloudToLocalAsync(watchDir);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Polling] ⚠️ Background cloud sync pass error: {ex.Message}");
                }
            }
        }, cts.Token);

        Console.WriteLine("[Daemon] Sync client is running. Press Ctrl+C to exit.");

        var exitEvent = new ManualResetEvent(false);
        Console.CancelKeyPress += (sender, eventArgs) =>
        {
            Console.WriteLine("[Daemon] Shutting down sync client...");
            cts.Cancel();
            eventArgs.Cancel = true;
            exitEvent.Set();
        };

        exitEvent.WaitOne();
    }

    private static void WipeDatabase(string dbFileName = "sync_client.db")
    {
        try
        {
            if (File.Exists(dbFileName))
            {
                File.Delete(dbFileName);
                Console.WriteLine($"[SQLite] 🗑️ Database file '{dbFileName}' wiped on demand.");
            }
            else
            {
                Console.WriteLine($"[SQLite] 🗑️ Database wipe requested, but '{dbFileName}' does not exist.");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SQLite] ⚠️ Failed to wipe database '{dbFileName}': {ex.Message}");
        }
    }
}
