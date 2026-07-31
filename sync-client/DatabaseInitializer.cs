using System;
using Microsoft.Data.Sqlite;

namespace FileStorageApi.SyncClient;

public static class DatabaseInitializer
{
    private const string ConnectionString = "Data Source=sync_client.db";

    public static string GetConnectionString() => ConnectionString;

    public static void Initialize()
    {
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = @"
            PRAGMA foreign_keys = ON;

            CREATE TABLE IF NOT EXISTS local_files (
                id TEXT PRIMARY KEY,
                path TEXT NOT NULL UNIQUE,
                display_name TEXT NOT NULL,
                size_bytes INTEGER NOT NULL,
                mtime INTEGER NOT NULL,
                content_hash TEXT NOT NULL,
                version INTEGER NOT NULL DEFAULT 1,
                is_conflict INTEGER NOT NULL DEFAULT 0,
                updated_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS local_blocks (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                file_id TEXT NOT NULL,
                block_hash TEXT NOT NULL,
                offset_bytes INTEGER NOT NULL,
                size_bytes INTEGER NOT NULL,
                sequence_number INTEGER NOT NULL,
                FOREIGN KEY(file_id) REFERENCES local_files(id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS sync_state (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
        ";
        command.ExecuteNonQuery();
    }
}
