using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace FileStorageApi.SyncClient;

public record LocalFileRecord(
    string Id,
    string Path,
    string DisplayName,
    long SizeBytes,
    long MTime,
    string ContentHash,
    int Version,
    bool IsConflict,
    List<string> BlockHashes
);

public record ApiLoginResponse(string Token);

public record ApiDirectoryListingResponse(
    Guid? DirectoryId,
    string? Path,
    string? Name,
    List<ApiDirectoryItem>? Children
);

public record ApiDirectoryItem(
    string? Type,
    Guid? Id,
    string? Name,
    string? Path,
    long? SizeBytes,
    string? ContentType,
    int? Version,
    DateTime? UpdatedAt,
    bool IsConflict = false,
    Guid? ConflictGroupId = null,
    string? OriginalFileName = null,
    ApiConflictVersionItem? LocalVersion = null,
    ApiConflictVersionItem? CloudVersion = null
);

public record ApiConflictVersionItem(
    Guid Id,
    string Name,
    long SizeBytes,
    string ContentType,
    int Version,
    DateTime UpdatedAt
);

public record ApiDownloadResponse(string DownloadUrl);

public record ApiUploadResponse(string UploadUrl, string BlobName);

public record ApiCheckBlocksRequest(List<string> Hashes);

public record ApiCheckBlocksResponse(List<string> MissingHashes, Dictionary<string, string> ExistingBlockIds);

public record ApiRegisterFileBlocksRequest(
    string BlobName,
    List<ApiBlockSequenceItem> Blocks,
    string? Path = null,
    string? FileName = null
);

public record ApiBlockSequenceItem(string Hash, long SizeBytes, string BlobBlockId, int SequenceNumber);

public record ApiNotifyCreatedRequest(
    string BlobName,
    string? FileName,
    long SizeBytes,
    string? ContentType,
    bool IsConflict = false,
    Guid? ConflictGroupId = null,
    string? ConflictType = null,
    string? OriginalFileName = null);

public class SyncEngine
{
    private readonly string _connectionString;
    private readonly string _apiBaseUrl;
    private readonly string _watchDir;
    private readonly HttpClient _httpClient;
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _suppressedPaths = new(StringComparer.OrdinalIgnoreCase);
    private string? _jwtToken;

    public bool IsPathSuppressed(string path)
    {
        string fullPath = Path.GetFullPath(path);
        return _suppressedPaths.ContainsKey(fullPath);
    }

    public void SuppressPath(string path)
    {
        string fullPath = Path.GetFullPath(path);
        _suppressedPaths[fullPath] = 1;
    }

    public void UnsuppressPath(string path)
    {
        string fullPath = Path.GetFullPath(path);
        _suppressedPaths.TryRemove(fullPath, out _);
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public SyncEngine(string watchDir = "sync_folder", string connectionString = "Data Source=sync_client.db", string apiBaseUrl = "http://localhost:5057")
    {
        _watchDir = Path.GetFullPath(watchDir);
        _connectionString = connectionString;
        _apiBaseUrl = apiBaseUrl;
        _httpClient = new HttpClient();
    }

    public async Task EnsureAuthenticatedAsync()
    {
        if (!string.IsNullOrEmpty(_jwtToken)) return;

        string? savedToken = GetSyncState("jwt_token");
        if (!string.IsNullOrEmpty(savedToken))
        {
            _jwtToken = savedToken;
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _jwtToken);

            var testRes = await _httpClient.PostAsync($"{_apiBaseUrl}/v1/api/init", null);
            if (testRes.IsSuccessStatusCode || testRes.StatusCode == System.Net.HttpStatusCode.Conflict)
            {
                string? savedUser = GetSyncState("username") ?? "user";
                Console.WriteLine($"[SyncEngine] 🔑 Restored active session from SQLite for user '{savedUser}'.");
                return;
            }
            Console.WriteLine("[SyncEngine] ⚠️ Saved session expired or invalid. Re-authenticating...");
            _jwtToken = null;
        }

        string? username = Environment.GetEnvironmentVariable("SYNC_USERNAME");
        string? password = Environment.GetEnvironmentVariable("SYNC_PASSWORD");

        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
        {
            if (!Console.IsInputRedirected)
            {
                Console.WriteLine("\n====================================================");
                Console.WriteLine(" FileStorageApi Sync Client Authentication Required");
                Console.WriteLine("====================================================");
                Console.Write("Username: ");
                username = Console.ReadLine()?.Trim();
                Console.Write("Password: ");
                password = ReadPasswordConsole()?.Trim();
                Console.WriteLine();
            }
            else
            {
                username ??= "admin";
                password ??= "admin123";
            }
        }

        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
        {
            Console.WriteLine("[SyncEngine] ❌ Username or password cannot be empty.");
            return;
        }

        Console.WriteLine($"[SyncEngine] 🔐 Authenticating with API server as user '{username}'...");

        try
        {
            var loginRes = await _httpClient.PostAsJsonAsync($"{_apiBaseUrl}/v1/api/auth/login", new { username, password }, JsonOptions);
            if (!loginRes.IsSuccessStatusCode)
            {
                string err = await loginRes.Content.ReadAsStringAsync();
                Console.WriteLine($"[SyncEngine] ❌ Login failed: {err}");
                return;
            }

            var loginData = await loginRes.Content.ReadFromJsonAsync<ApiLoginResponse>(JsonOptions);
            if (loginData != null && !string.IsNullOrEmpty(loginData.Token))
            {
                _jwtToken = loginData.Token;
                _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _jwtToken);
                Console.WriteLine("[SyncEngine] ✅ Authentication successful. Session token acquired.");

                SaveSyncState("jwt_token", _jwtToken);
                SaveSyncState("username", username);

                var initRes = await _httpClient.PostAsync($"{_apiBaseUrl}/v1/api/init", null);
                if (initRes.IsSuccessStatusCode)
                {
                    Console.WriteLine("[SyncEngine] 📦 User storage container initialized.");
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SyncEngine] ⚠️ Authentication request error: {ex.Message}");
        }
    }

    private string? GetSyncState(string key)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT value FROM sync_state WHERE key = @key";
        cmd.Parameters.AddWithValue("@key", key);
        var result = cmd.ExecuteScalar();
        return result?.ToString();
    }

    private void SaveSyncState(string key, string value)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO sync_state (key, value) VALUES (@key, @value)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;
        ";
        cmd.Parameters.AddWithValue("@key", key);
        cmd.Parameters.AddWithValue("@value", value);
        cmd.ExecuteNonQuery();
    }

    private static string ReadPasswordConsole()
    {
        string pass = "";
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                break;
            }
            if (key.Key == ConsoleKey.Backspace)
            {
                if (pass.Length > 0)
                {
                    pass = pass.Substring(0, pass.Length - 1);
                    Console.Write("\b \b");
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                pass += key.KeyChar;
                Console.Write("*");
            }
        }
        return pass;
    }

    public async Task SyncCloudToLocalAsync(string watchDir)
    {
        await _syncLock.WaitAsync();
        try
        {
            await EnsureAuthenticatedAsync();

            Console.WriteLine($"\n==================================================================");
            Console.WriteLine($"[SyncEngine] 🌐 Initiating full 2-Way Sync pass for Watch Dir: '{watchDir}'");
            Console.WriteLine($"==================================================================");

            var visitedLocalPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            await RecursiveCloudSyncAsync(watchDir, "/", visitedLocalPaths);

            if (Directory.Exists(watchDir))
            {
                var localFiles = Directory.GetFiles(watchDir, "*", SearchOption.AllDirectories);
                foreach (var localFile in localFiles)
                {
                    if (!visitedLocalPaths.Contains(localFile))
                    {
                        if (IsConflictFile(localFile))
                        {
                            Console.WriteLine($"[SyncEngine] 🧹 Removing stale local conflict file '{localFile}'.");
                            File.Delete(localFile);
                            RemoveCachedFileRecord(localFile);
                        }
                        else
                        {
                            await DoReconcileFileAsync(localFile);
                        }
                    }
                }
            }
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task RecursiveCloudSyncAsync(string watchDir, string cloudPath, HashSet<string> visitedLocalPaths)
    {
        try
        {
            var res = await _httpClient.GetAsync($"{_apiBaseUrl}/v1/api/directory?path={Uri.EscapeDataString(cloudPath)}");
            if (!res.IsSuccessStatusCode) return;

            var listing = await res.Content.ReadFromJsonAsync<ApiDirectoryListingResponse>(JsonOptions);
            if (listing?.Children == null) return;

            var subDirs = listing.Children.Where(c => !string.IsNullOrEmpty(c.Name) && "directory".Equals(c.Type, StringComparison.OrdinalIgnoreCase));
            foreach (var subDir in subDirs)
            {
                string subCloudPath = cloudPath == "/" ? $"/{subDir.Name}" : $"{cloudPath}/{subDir.Name}";
                string relativeDirPath = subCloudPath.TrimStart('/');
                string localDirPath = Path.Combine(watchDir, relativeDirPath.Replace('/', Path.DirectorySeparatorChar));

                if (!Directory.Exists(localDirPath))
                {
                    Directory.CreateDirectory(localDirPath);
                    Console.WriteLine($"[SyncEngine] 📁 Created missing local folder: '{localDirPath}'");
                }

                await RecursiveCloudSyncAsync(watchDir, subCloudPath, visitedLocalPaths);
            }

            var files = listing.Children.Where(c => !string.IsNullOrEmpty(c.Name) && "file".Equals(c.Type, StringComparison.OrdinalIgnoreCase));
            foreach (var fileItem in files)
            {
                string fileCloudPath = cloudPath == "/" ? $"/{fileItem.Name}" : $"{cloudPath}/{fileItem.Name}";
                string relativeFilePath = fileCloudPath.TrimStart('/');
                string localFilePath = Path.Combine(watchDir, relativeFilePath.Replace('/', Path.DirectorySeparatorChar));

                visitedLocalPaths.Add(localFilePath);

                if (!File.Exists(localFilePath))
                {
                    Console.WriteLine($"[SyncEngine] ☁️ Cloud file '{fileCloudPath}' missing on local disk. Triggering 1-Way Download...");
                    await PerformDownloadAsync(localFilePath, relativeFilePath);
                }
                else
                {
                    await DoReconcileFileAsync(localFilePath, relativeFilePath);
                }
            }

            var conflictPairs = listing.Children.Where(c =>
                "conflict_pair".Equals(c.Type, StringComparison.OrdinalIgnoreCase));
            foreach (var conflictPair in conflictPairs)
            {
                foreach (var version in new[] { conflictPair.LocalVersion, conflictPair.CloudVersion })
                {
                    if (version == null || string.IsNullOrWhiteSpace(version.Name)) continue;

                    string relativeConflictPath = cloudPath == "/"
                        ? version.Name
                        : $"{cloudPath.TrimStart('/')}/{version.Name}";
                    string localConflictPath = Path.Combine(watchDir, relativeConflictPath.Replace('/', Path.DirectorySeparatorChar));
                    visitedLocalPaths.Add(localConflictPath);

                    if (!File.Exists(localConflictPath))
                    {
                        Console.WriteLine($"[SyncEngine] ☁️ Conflict version '{relativeConflictPath}' missing locally. Downloading it...");
                        await PerformDownloadAsync(localConflictPath, relativeConflictPath);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SyncEngine] ⚠️ Error during cloud directory listing for '{cloudPath}': {ex.Message}");
        }
    }

    public async Task ReconcileFileAsync(string filePath, string? relativeCloudPath = null)
    {
        await _syncLock.WaitAsync();
        try
        {
            await DoReconcileFileAsync(filePath, relativeCloudPath);
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task DoReconcileFileAsync(string filePath, string? relativeCloudPath = null)
    {
        await EnsureAuthenticatedAsync();

        if (Directory.Exists(filePath))
        {
            await EnsureDirectoryOnCloudAsync(filePath);
            return;
        }

        if (!File.Exists(filePath))
        {
            if (!string.IsNullOrEmpty(relativeCloudPath))
            {
                await PerformDownloadAsync(filePath, relativeCloudPath);
            }
            return;
        }

        var fileInfo = new FileInfo(filePath);
        long mtime = new DateTimeOffset(fileInfo.LastWriteTimeUtc).ToUnixTimeSeconds();
        long size = fileInfo.Length;
        string relativePath = relativeCloudPath ?? Path.GetRelativePath(_watchDir, filePath).Replace('\\', '/').TrimStart('/');

        Console.WriteLine("\n------------------------------------------------------------------");
        Console.WriteLine($"[SyncEngine] 🔄 Starting 3-Way Reconciliation for file: '{relativePath}'");
        Console.WriteLine($"[SyncEngine] 📊 File Metadata | Size: {size} bytes | MTime: {mtime} ({fileInfo.LastWriteTimeUtc:yyyy-MM-dd HH:mm:ss} UTC)");

        var (cachedRecord, cachedBlocks) = GetCachedFileRecord(filePath);
        List<CdcChunk> chunks;
        List<string> localHashes;

        if (cachedRecord != null && cachedRecord.MTime == mtime && cachedRecord.SizeBytes == size)
        {
            Console.WriteLine($"[SyncEngine] 🎯 SQLite Cache HIT for '{relativePath}'. Reusing {cachedBlocks.Count} cached FastCDC block hashes.");
            localHashes = cachedBlocks;
            chunks = localHashes.Select((h, i) => new CdcChunk(i, 0, h, Array.Empty<byte>())).ToList();
        }
        else
        {
            Console.WriteLine($"[SyncEngine] ⚡ FastCDC rolling hash chunking for '{relativePath}'...");
            chunks = FastCdcEngine.ChunkFile(filePath);
            localHashes = chunks.Select(c => c.HashHex).ToList();

            string fullContentHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("", localHashes))));
            string fileId = cachedRecord?.Id ?? Guid.NewGuid().ToString();
            SaveCachedFileRecord(fileId, filePath, fileInfo.Name, size, mtime, fullContentHash, chunks, cachedRecord?.IsConflict ?? false);
            Console.WriteLine($"[SyncEngine] 💾 Updated SQLite local cache record for '{relativePath}'.");
        }

        Console.WriteLine($"[SyncEngine] 🌐 Fetching Cloud block sequence from API server for path '/{relativePath}'...");
        var cloudHashes = await FetchCloudBlockHashesAsync(relativePath);

        if (cloudHashes == null || cloudHashes.Count == 0)
        {
            Console.WriteLine($"[SyncEngine] ➕ Cloud sequence empty or file is NEW. Decision: 1-WAY DELTA UPLOAD (all {chunks.Count} block(s)).");
            await PerformDeltaUploadAsync(filePath, relativePath, chunks, 0);
            return;
        }

        Console.WriteLine($"[SyncEngine] 📋 Cloud Block Sequence retrieved: {cloudHashes.Count} block(s).");

        // 3-Way Reconciliation Comparison Logic
        bool isLocalEqualCloud = localHashes.SequenceEqual(cloudHashes);
        if (isLocalEqualCloud)
        {
            Console.WriteLine($"[SyncEngine] ✅ UNCHANGED: '{relativePath}' matches Cloud state 100% across all {localHashes.Count} blocks.");
            Console.WriteLine("------------------------------------------------------------------\n");
            return;
        }

        bool isBaseAvailable = cachedBlocks.Count > 0;
        bool isLocalEqualBase = isBaseAvailable && localHashes.SequenceEqual(cachedBlocks);
        bool isCloudEqualBase = isBaseAvailable && cloudHashes.SequenceEqual(cachedBlocks);

        if (!isBaseAvailable || isLocalEqualBase)
        {
            Console.WriteLine($"[SyncEngine] 📥 Action Decision: 1-WAY DOWNLOAD. Local unchanged relative to Base; Cloud has newer block sequence. Downloading Cloud version...");
            await PerformDownloadAsync(filePath, relativePath);
        }
        else if (isCloudEqualBase)
        {
            Console.WriteLine($"[SyncEngine] 📤 Action Decision: 1-WAY DELTA UPLOAD. Cloud unchanged relative to Base; Local has newer edits. Uploading local changes...");
            await PerformDeltaUploadAsync(filePath, relativePath, chunks, 0, isExistingCloudFile: true);
        }
        else
        {
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string ext = Path.GetExtension(filePath);
            string nameWithoutExt = Path.GetFileNameWithoutExtension(filePath);
            string dir = Path.GetDirectoryName(filePath) ?? ".";
            string originalFileName = Path.GetFileName(filePath);
            Guid conflictGroupId = Guid.NewGuid();
            string localConflictName = $"{nameWithoutExt} (Conflict LOCAL-{timestamp}){ext}";
            string cloudConflictName = $"{nameWithoutExt} (Conflict CLOUD-{timestamp}){ext}";
            string localConflictPath = Path.Combine(dir, localConflictName);
            string cloudConflictPath = Path.Combine(dir, cloudConflictName);

            Console.WriteLine($"[SyncEngine] 🚨 Action Decision: TRUE CONFLICT DETECTED! Both Local and Cloud were modified independently relative to Base state.");
            Console.WriteLine($"[SyncEngine] 🔀 Generating conflict pair: '{localConflictName}' and '{cloudConflictName}'...");

            SuppressPath(localConflictPath);
            try
            {
                File.Copy(filePath, localConflictPath, true);
            }
            finally
            {
                UnsuppressPath(localConflictPath);
            }
            var cloudBytes = await FetchFileBytesAsync(relativePath);
            if (cloudBytes == null)
            {
                Console.WriteLine("[SyncEngine] ❌ Could not download the cloud version needed to create the conflict pair.");
                return;
            }

            SuppressPath(localConflictPath);
            SuppressPath(cloudConflictPath);
            try
            {
                await File.WriteAllBytesAsync(cloudConflictPath, cloudBytes);
            }
            finally
            {
                UnsuppressPath(cloudConflictPath);
            }

            string localConflictRelativePath = Path.GetRelativePath(_watchDir, localConflictPath).Replace('\\', '/').TrimStart('/');
            string cloudConflictRelativePath = Path.GetRelativePath(_watchDir, cloudConflictPath).Replace('\\', '/').TrimStart('/');
            var cloudChunks = FastCdcEngine.ChunkFile(cloudConflictPath);

            SaveCachedFileRecord(Guid.NewGuid().ToString(), localConflictPath, localConflictName, size, mtime, "", chunks, isConflict: true);
            SaveCachedFileRecord(Guid.NewGuid().ToString(), cloudConflictPath, cloudConflictName, cloudBytes.Length,
                new DateTimeOffset(File.GetLastWriteTimeUtc(cloudConflictPath)).ToUnixTimeSeconds(), "", cloudChunks, isConflict: true);

            await PerformDeltaUploadAsync(localConflictPath, localConflictRelativePath, chunks, 0,
                conflictGroupId: conflictGroupId, conflictType: "LOCAL", originalFileName: originalFileName);
            await PerformDeltaUploadAsync(cloudConflictPath, cloudConflictRelativePath, cloudChunks, 0,
                conflictGroupId: conflictGroupId, conflictType: "CLOUD", originalFileName: originalFileName);

            await WriteDownloadedFileAsync(filePath, cloudBytes, relativePath);
        }
        Console.WriteLine("------------------------------------------------------------------\n");
    }

    private (LocalFileRecord? Record, List<string> Blocks) GetCachedFileRecord(string filePath)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT id, path, display_name, size_bytes, mtime, content_hash, version, is_conflict FROM local_files WHERE path = @path";
        cmd.Parameters.AddWithValue("@path", filePath);

        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return (null, new List<string>());

        var record = new LocalFileRecord(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetInt64(3),
            reader.GetInt64(4),
            reader.GetString(5),
            reader.GetInt32(6),
            reader.GetInt32(7) == 1,
            new List<string>()
        );

        using var blockCmd = connection.CreateCommand();
        blockCmd.CommandText = "SELECT block_hash FROM local_blocks WHERE file_id = @fileId ORDER BY sequence_number ASC";
        blockCmd.Parameters.AddWithValue("@fileId", record.Id);

        var blocks = new List<string>();
        using var blockReader = blockCmd.ExecuteReader();
        while (blockReader.Read())
        {
            blocks.Add(blockReader.GetString(0));
        }

        return (record, blocks);
    }

    private void SaveCachedFileRecord(string id, string filePath, string displayName, long sizeBytes, long mtime, string contentHash, List<CdcChunk> chunks, bool isConflict = false)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using (var checkCmd = connection.CreateCommand())
        {
            checkCmd.CommandText = "SELECT id FROM local_files WHERE path = @path";
            checkCmd.Parameters.AddWithValue("@path", filePath);
            var existingId = checkCmd.ExecuteScalar()?.ToString();
            if (!string.IsNullOrEmpty(existingId))
            {
                id = existingId;
            }
        }

        using var transaction = connection.BeginTransaction();

        using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = @"
            INSERT INTO local_files (id, path, display_name, size_bytes, mtime, content_hash, version, is_conflict, updated_at)
            VALUES (@id, @path, @name, @size, @mtime, @hash, 1, @isConflict, @updatedAt)
            ON CONFLICT(path) DO UPDATE SET
                size_bytes = excluded.size_bytes,
                mtime = excluded.mtime,
                content_hash = excluded.content_hash,
                is_conflict = excluded.is_conflict,
                version = version + 1,
                updated_at = excluded.updated_at;
        ";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@path", filePath);
        cmd.Parameters.AddWithValue("@name", displayName);
        cmd.Parameters.AddWithValue("@size", sizeBytes);
        cmd.Parameters.AddWithValue("@mtime", mtime);
        cmd.Parameters.AddWithValue("@hash", contentHash);
        cmd.Parameters.AddWithValue("@isConflict", isConflict ? 1 : 0);
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();

        using var delCmd = connection.CreateCommand();
        delCmd.Transaction = transaction;
        delCmd.CommandText = "DELETE FROM local_blocks WHERE file_id = @fileId";
        delCmd.Parameters.AddWithValue("@fileId", id);
        delCmd.ExecuteNonQuery();

        for (int i = 0; i < chunks.Count; i++)
        {
            using var bCmd = connection.CreateCommand();
            bCmd.Transaction = transaction;
            bCmd.CommandText = @"
                INSERT INTO local_blocks (file_id, block_hash, offset_bytes, size_bytes, sequence_number)
                VALUES (@fileId, @hash, @offset, @size, @seq);
            ";
            bCmd.Parameters.AddWithValue("@fileId", id);
            bCmd.Parameters.AddWithValue("@hash", chunks[i].HashHex);
            bCmd.Parameters.AddWithValue("@offset", chunks[i].Offset);
            bCmd.Parameters.AddWithValue("@size", chunks[i].Size);
            bCmd.Parameters.AddWithValue("@seq", i);
            bCmd.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private async Task<List<string>?> FetchCloudBlockHashesAsync(string relativePath)
    {
        try
        {
            var res = await _httpClient.GetAsync($"{_apiBaseUrl}/v1/api/blocks/file?path=/{Uri.EscapeDataString(relativePath)}");
            if (res.IsSuccessStatusCode)
            {
                var hashes = await res.Content.ReadFromJsonAsync<List<string>>(JsonOptions);
                return hashes;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SyncEngine] ⚠️ Fetching cloud block sequence failed or API server unreachable: {ex.Message}");
        }
        return null;
    }

    private async Task PerformDeltaUploadAsync(
        string filePath,
        string relativePath,
        List<CdcChunk> chunks,
        int fromIndex,
        bool isExistingCloudFile = false,
        Guid? conflictGroupId = null,
        string? conflictType = null,
        string? originalFileName = null)
    {
        try
        {
            await EnsureAuthenticatedAsync();

            string cleanPath = relativePath.Replace('\\', '/').TrimStart('/');
            int lastSlash = cleanPath.LastIndexOf('/');
            string dirPath = lastSlash >= 0 ? "/" + cleanPath.Substring(0, lastSlash) : "/";
            string fileName = lastSlash >= 0 ? cleanPath.Substring(lastSlash + 1) : cleanPath;

            var fileInfo = new FileInfo(filePath);
            long totalSizeBytes = fileInfo.Length;

            if (dirPath != "/")
            {
                string parentLocalDir = Path.GetDirectoryName(filePath) ?? _watchDir;
                await EnsureDirectoryOnCloudAsync(parentLocalDir);
            }

            Console.WriteLine($"[SyncEngine] 📤 Requesting upload SAS URL for '{cleanPath}'...");
            ApiUploadResponse? uploadData = null;

            if (isExistingCloudFile)
            {
                string fullCloudFilePath = dirPath == "/" ? $"/{fileName}" : $"{dirPath}/{fileName}";
                var rewriteRes = await _httpClient.PutAsJsonAsync($"{_apiBaseUrl}/v1/api/file", new { path = fullCloudFilePath, isRewriting = true, version = 1 }, JsonOptions);
                if (!rewriteRes.IsSuccessStatusCode)
                {
                    string err = await rewriteRes.Content.ReadAsStringAsync();
                    Console.WriteLine($"[SyncEngine] ❌ Rewrite URL request failed: {err}");
                    return;
                }
                uploadData = await rewriteRes.Content.ReadFromJsonAsync<ApiUploadResponse>(JsonOptions);
            }
            else
            {
                var uploadRes = await _httpClient.PostAsJsonAsync($"{_apiBaseUrl}/v1/api/files", new
                {
                    path = dirPath,
                    fileName,
                    contentType = "application/octet-stream",
                    isConflict = conflictGroupId != null,
                    conflictGroupId,
                    conflictType,
                    originalFileName
                }, JsonOptions);
                if (!uploadRes.IsSuccessStatusCode)
                {
                    string err = await uploadRes.Content.ReadAsStringAsync();
                    Console.WriteLine($"[SyncEngine] ❌ Upload SAS URL request failed: {err}");
                    return;
                }
                uploadData = await uploadRes.Content.ReadFromJsonAsync<ApiUploadResponse>(JsonOptions);
            }

            if (uploadData == null || string.IsNullOrEmpty(uploadData.UploadUrl))
            {
                Console.WriteLine($"[SyncEngine] ❌ Invalid upload SAS URL response for '{cleanPath}'.");
                return;
            }

            var hashes = chunks.Select(c => c.HashHex).ToList();
            var checkRes = await _httpClient.PostAsJsonAsync($"{_apiBaseUrl}/v1/api/blocks/check", new ApiCheckBlocksRequest(hashes), JsonOptions);
            HashSet<string> missingHashes = new(StringComparer.OrdinalIgnoreCase);

            if (checkRes.IsSuccessStatusCode)
            {
                var checkData = await checkRes.Content.ReadFromJsonAsync<ApiCheckBlocksResponse>(JsonOptions);
                if (checkData?.MissingHashes != null)
                {
                    missingHashes = new HashSet<string>(checkData.MissingHashes, StringComparer.OrdinalIgnoreCase);
                    Console.WriteLine($"[SyncEngine] 🔍 Block check: {hashes.Count - missingHashes.Count} block(s) deduplicated, {missingHashes.Count} block(s) missing.");
                }
            }

            var blockIdsXml = new List<string>();
            for (int i = 0; i < chunks.Count; i++)
            {
                var chunk = chunks[i];
                string base64BlockId = Convert.ToBase64String(Encoding.UTF8.GetBytes(chunk.HashHex.Substring(0, 32)));
                blockIdsXml.Add(base64BlockId);

                // Azure maintains uncommitted blocks per target blob URL. A
                // server-side deduplication hit does not make that block
                // available to this blob's block list, so every block in the
                // final sequence must be Put Block'ed here.
                byte[] blockBytes = chunk.Data;
                if (blockBytes.Length == 0 && File.Exists(filePath))
                {
                    using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    fs.Seek(chunk.Offset, SeekOrigin.Begin);
                    blockBytes = new byte[chunk.Size];
                    await fs.ReadExactlyAsync(blockBytes);
                }

                string blockUrl = $"{uploadData.UploadUrl}&comp=block&blockid={Uri.EscapeDataString(base64BlockId)}";
                using var content = new ByteArrayContent(blockBytes);
                var putBlockRes = await _httpClient.PutAsync(blockUrl, content);
                if (!putBlockRes.IsSuccessStatusCode)
                {
                    string err = await putBlockRes.Content.ReadAsStringAsync();
                    Console.WriteLine($"[SyncEngine] ❌ Block upload failed for index {i} ({chunk.HashHex.Substring(0, 12)}...): {err}");
                    return;
                }
                Console.WriteLine($"[SyncEngine] ⚡ Uploaded Block [{i + 1}/{chunks.Count}] ({blockBytes.Length} bytes) | Base64 ID: {base64BlockId}");
            }

            var xmlBuilder = new StringBuilder();
            xmlBuilder.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            xmlBuilder.AppendLine("<BlockList>");
            foreach (var bId in blockIdsXml)
            {
                xmlBuilder.AppendLine($"  <Latest>{bId}</Latest>");
            }
            xmlBuilder.AppendLine("</BlockList>");

            string blockListUrl = $"{uploadData.UploadUrl}&comp=blocklist";
            using var xmlContent = new StringContent(xmlBuilder.ToString(), Encoding.UTF8, "application/xml");
            var putBlockListRes = await _httpClient.PutAsync(blockListUrl, xmlContent);
            if (!putBlockListRes.IsSuccessStatusCode)
            {
                string err = await putBlockListRes.Content.ReadAsStringAsync();
                Console.WriteLine($"[SyncEngine] ❌ Commit BlockList failed: {err}");
                return;
            }
            Console.WriteLine($"[SyncEngine] 📋 Committed BlockList XML across {chunks.Count} block(s).");

            // The FileItem must exist before file_blocks can be associated with
            // it. This is especially important for newly uploaded files.
            var notifyRes = await _httpClient.PostAsJsonAsync(
                $"{_apiBaseUrl}/v1/api/files/notify-created",
                new ApiNotifyCreatedRequest(
                    uploadData.BlobName,
                    fileName,
                    totalSizeBytes,
                    "application/octet-stream",
                    conflictGroupId != null,
                    conflictGroupId,
                    conflictType,
                    originalFileName),
                JsonOptions);
            if (!notifyRes.IsSuccessStatusCode)
            {
                string err = await notifyRes.Content.ReadAsStringAsync();
                Console.WriteLine($"[SyncEngine] ❌ File metadata registration failed: {err}");
                return;
            }

            var sequenceItems = chunks.Select((c, idx) => new ApiBlockSequenceItem(c.HashHex, c.Size, blockIdsXml[idx], idx)).ToList();
            var registerRes = await _httpClient.PostAsJsonAsync(
                $"{_apiBaseUrl}/v1/api/blocks/register",
                new ApiRegisterFileBlocksRequest(uploadData.BlobName, sequenceItems, $"/{cleanPath}", fileName),
                JsonOptions);
            if (!registerRes.IsSuccessStatusCode)
            {
                string err = await registerRes.Content.ReadAsStringAsync();
                Console.WriteLine($"[SyncEngine] ❌ File block sequence registration failed: {err}");
                return;
            }

            Console.WriteLine($"[SyncEngine] 🎉 Upload & Cloud registration complete for '{cleanPath}'.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SyncEngine] ❌ Delta upload failed for '{relativePath}': {ex.Message}");
        }
    }

    private async Task PerformDownloadAsync(string filePath, string relativePath)
    {
        string fullPath = Path.GetFullPath(filePath);
        SuppressPath(fullPath);
        try
        {
            await EnsureAuthenticatedAsync();

            string cleanPath = relativePath.Replace('\\', '/');
            int lastSlash = cleanPath.LastIndexOf('/');
            string dirPath = lastSlash >= 0 ? "/" + cleanPath.Substring(0, lastSlash) : "/";
            string fileName = lastSlash >= 0 ? cleanPath.Substring(lastSlash + 1) : cleanPath;

            Console.WriteLine($"[SyncEngine] 📥 Requesting download SAS URL for '{cleanPath}'...");
            var res = await _httpClient.GetAsync($"{_apiBaseUrl}/v1/api/file?path={Uri.EscapeDataString(dirPath)}&name={Uri.EscapeDataString(fileName)}");

            if (!res.IsSuccessStatusCode)
            {
                string err = await res.Content.ReadAsStringAsync();
                Console.WriteLine($"[SyncEngine] ❌ Download URL request failed: {err}");
                return;
            }

            var downloadData = await res.Content.ReadFromJsonAsync<ApiDownloadResponse>(JsonOptions);
            if (downloadData == null || string.IsNullOrEmpty(downloadData.DownloadUrl))
            {
                Console.WriteLine($"[SyncEngine] ❌ Invalid download response for '{cleanPath}'.");
                return;
            }

            Console.WriteLine($"[SyncEngine] ⬇️ Downloading content bytes from storage for '{cleanPath}'...");
            var bytes = await _httpClient.GetByteArrayAsync(downloadData.DownloadUrl);

            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var writeTimeUtc = DateTime.UtcNow;
            await File.WriteAllBytesAsync(filePath, bytes);
            File.SetLastWriteTimeUtc(filePath, writeTimeUtc);
            Console.WriteLine($"[SyncEngine] 💾 Saved downloaded file ({bytes.Length} bytes) to '{filePath}'.");

            long mtime = new DateTimeOffset(writeTimeUtc).ToUnixTimeSeconds();
            var chunks = FastCdcEngine.ChunkFile(filePath);
            var hashes = chunks.Select(c => c.HashHex).ToList();
            string fullContentHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("", hashes))));

            SaveCachedFileRecord(Guid.NewGuid().ToString(), filePath, fileName, bytes.Length, mtime, fullContentHash, chunks);
            Console.WriteLine($"[SyncEngine] ✅ Download & SQLite sync complete for '{cleanPath}'.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SyncEngine] ❌ Failed to download '{relativePath}': {ex.Message}");
        }
        finally
        {
            _ = Task.Delay(1500).ContinueWith(_ => UnsuppressPath(fullPath));
        }
    }

    private async Task<byte[]?> FetchFileBytesAsync(string relativePath)
    {
        try
        {
            string cleanPath = relativePath.Replace('\\', '/').TrimStart('/');
            int lastSlash = cleanPath.LastIndexOf('/');
            string dirPath = lastSlash >= 0 ? "/" + cleanPath[..lastSlash] : "/";
            string fileName = lastSlash >= 0 ? cleanPath[(lastSlash + 1)..] : cleanPath;
            var res = await _httpClient.GetAsync(
                $"{_apiBaseUrl}/v1/api/file?path={Uri.EscapeDataString(dirPath)}&name={Uri.EscapeDataString(fileName)}");
            if (!res.IsSuccessStatusCode) return null;

            var download = await res.Content.ReadFromJsonAsync<ApiDownloadResponse>(JsonOptions);
            return download == null ? null : await _httpClient.GetByteArrayAsync(download.DownloadUrl);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SyncEngine] ⚠️ Could not fetch cloud bytes for '{relativePath}': {ex.Message}");
            return null;
        }
    }

    private async Task WriteDownloadedFileAsync(string filePath, byte[] bytes, string relativePath)
    {
        string fullPath = Path.GetFullPath(filePath);
        SuppressPath(fullPath);
        try
        {
            string? dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var writeTimeUtc = DateTime.UtcNow;
            await File.WriteAllBytesAsync(fullPath, bytes);
            File.SetLastWriteTimeUtc(fullPath, writeTimeUtc);

            var chunks = FastCdcEngine.ChunkFile(fullPath);
            var hashes = chunks.Select(c => c.HashHex).ToList();
            string contentHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("", hashes))));
            SaveCachedFileRecord(Guid.NewGuid().ToString(), fullPath, Path.GetFileName(fullPath), bytes.Length,
                new DateTimeOffset(writeTimeUtc).ToUnixTimeSeconds(), contentHash, chunks);
            Console.WriteLine($"[SyncEngine] 💾 Restored cloud version to '{relativePath}'.");
        }
        finally
        {
            UnsuppressPath(fullPath);
        }
    }

    private static bool IsConflictFile(string path) =>
        Path.GetFileName(path).Contains(" (Conflict ", StringComparison.OrdinalIgnoreCase);

    private void RemoveCachedFileRecord(string filePath)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM local_files WHERE path = @path";
        command.Parameters.AddWithValue("@path", filePath);
        command.ExecuteNonQuery();
    }

    public async Task EnsureDirectoryOnCloudAsync(string localDirPath)
    {
        try
        {
            await EnsureAuthenticatedAsync();

            string relativePath = Path.GetRelativePath(_watchDir, localDirPath).Replace('\\', '/').TrimStart('/');
            if (string.IsNullOrEmpty(relativePath) || relativePath == ".") return;

            int lastSlash = relativePath.LastIndexOf('/');
            string parentPath = lastSlash >= 0 ? "/" + relativePath.Substring(0, lastSlash) : "/";
            string folderName = lastSlash >= 0 ? relativePath.Substring(lastSlash + 1) : relativePath;

            var res = await _httpClient.PostAsJsonAsync($"{_apiBaseUrl}/v1/api/directory", new { path = parentPath, name = folderName }, JsonOptions);
            if (res.IsSuccessStatusCode)
            {
                Console.WriteLine($"[SyncEngine] 📁 Ensured Cloud directory '{relativePath}' ({parentPath}/{folderName}).");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SyncEngine] ⚠️ Directory cloud sync warning: {ex.Message}");
        }
    }
}
