using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Helpers
{
    public static class SqliteDbHelper
    {
        private static string GetConnectionString(string dbPath)
        {
            // Kích hoạt WAL (Write-Ahead Logging) và Shared Cache cho đa người dùng đồng thời
            return $"Data Source={dbPath};Cache=Shared;Mode=ReadWriteCreate;";
        }

        private static SqliteConnection OpenConnection(string dbPath)
        {
            var conn = new SqliteConnection(GetConnectionString(dbPath));
            conn.Open();
            
            // Thiết lập SQLite Pragma để đạt hiệu năng ghi đồng thời và an toàn tối đa
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
                cmd.ExecuteNonQuery();
            }
            return conn;
        }

        private static string GetStringSafe(SqliteDataReader reader, int index)
        {
            return reader.IsDBNull(index) ? string.Empty : reader.GetString(index);
        }

        public static void InitializeDatabase(string dbPath)
        {
            try
            {
                string? dir = Path.GetDirectoryName(dbPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                using var conn = OpenConnection(dbPath);
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    CREATE TABLE IF NOT EXISTS tasks (
                        id INTEGER PRIMARY KEY,
                        year INTEGER,
                        folder TEXT,
                        title TEXT,
                        group_id TEXT,
                        category TEXT,
                        status TEXT,
                        author TEXT,
                        start_date TEXT,
                        due_date TEXT,
                        deadline TEXT,
                        pending_reason TEXT,
                        content TEXT,
                        created_at TEXT,
                        edited_at TEXT,
                        is_private INTEGER,
                        shared_with TEXT,
                        target_user TEXT,
                        history TEXT,
                        final_report TEXT
                    );";
                cmd.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SqliteDbHelper] Lỗi khởi tạo DB: {ex.Message}");
            }
        }

        public static List<TaskItem> LoadTasks(string dbPath)
        {
            var tasks = new List<TaskItem>();
            try
            {
                InitializeDatabase(dbPath);
                using var conn = OpenConnection(dbPath);
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT * FROM tasks;";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    var task = new TaskItem
                    {
                        Id = reader.IsDBNull(0) ? 0 : reader.GetInt32(0),
                        Year = reader.IsDBNull(1) ? 0 : reader.GetInt32(1),
                        Folder = GetStringSafe(reader, 2),
                        Title = GetStringSafe(reader, 3),
                        GroupId = GetStringSafe(reader, 4),
                        Category = GetStringSafe(reader, 5),
                        Status = GetStringSafe(reader, 6),
                        Author = GetStringSafe(reader, 7),
                        StartDate = GetStringSafe(reader, 8),
                        DueDate = GetStringSafe(reader, 9),
                        Deadline = GetStringSafe(reader, 10),
                        PendingReason = GetStringSafe(reader, 11),
                        Content = GetStringSafe(reader, 12),
                        CreatedAt = GetStringSafe(reader, 13),
                        EditedAt = GetStringSafe(reader, 14),
                        IsPrivate = (!reader.IsDBNull(15)) && (reader.GetInt32(15) != 0),
                        TargetUser = GetStringSafe(reader, 17)
                    };

                    string sharedWithJson = GetStringSafe(reader, 16);
                    if (!string.IsNullOrEmpty(sharedWithJson))
                    {
                        try { task.SharedWith = JsonSerializer.Deserialize<List<string>>(sharedWithJson) ?? []; } catch { }
                    }

                    string historyJson = GetStringSafe(reader, 18);
                    if (!string.IsNullOrEmpty(historyJson))
                    {
                        try { task.History = JsonSerializer.Deserialize<List<string>>(historyJson) ?? []; } catch { }
                    }

                    string finalReportJson = GetStringSafe(reader, 19);
                    if (!string.IsNullOrEmpty(finalReportJson))
                    {
                        try { task.FinalReport = JsonSerializer.Deserialize<Dictionary<string, string>>(finalReportJson) ?? []; } catch { }
                    }

                    tasks.Add(task);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SqliteDbHelper] Lỗi tải dữ liệu SQLite: {ex.Message}");
            }
            return tasks;
        }

        public static bool SaveTask(string dbPath, TaskItem task)
        {
            try
            {
                InitializeDatabase(dbPath);
                using var conn = OpenConnection(dbPath);
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT OR REPLACE INTO tasks (
                        id, year, folder, title, group_id, category, status, author, 
                        start_date, due_date, deadline, pending_reason, content, 
                        created_at, edited_at, is_private, shared_with, target_user, 
                        history, final_report
                    ) VALUES (
                        $id, $year, $folder, $title, $group_id, $category, $status, $author, 
                        $start_date, $due_date, $deadline, $pending_reason, $content, 
                        $created_at, $edited_at, $is_private, $shared_with, $target_user, 
                        $history, $final_report
                    );";

                cmd.Parameters.AddWithValue("$id", task.Id);
                cmd.Parameters.AddWithValue("$year", task.Year);
                cmd.Parameters.AddWithValue("$folder", task.Folder ?? string.Empty);
                cmd.Parameters.AddWithValue("$title", task.Title ?? string.Empty);
                cmd.Parameters.AddWithValue("$group_id", task.GroupId ?? string.Empty);
                cmd.Parameters.AddWithValue("$category", task.Category ?? string.Empty);
                cmd.Parameters.AddWithValue("$status", task.Status ?? string.Empty);
                cmd.Parameters.AddWithValue("$author", task.Author ?? string.Empty);
                cmd.Parameters.AddWithValue("$start_date", task.StartDate ?? string.Empty);
                cmd.Parameters.AddWithValue("$due_date", task.DueDate ?? string.Empty);
                cmd.Parameters.AddWithValue("$deadline", task.Deadline ?? string.Empty);
                cmd.Parameters.AddWithValue("$pending_reason", task.PendingReason ?? string.Empty);
                cmd.Parameters.AddWithValue("$content", task.Content ?? string.Empty);
                cmd.Parameters.AddWithValue("$created_at", task.CreatedAt ?? string.Empty);
                cmd.Parameters.AddWithValue("$edited_at", task.EditedAt ?? string.Empty);
                cmd.Parameters.AddWithValue("$is_private", task.IsPrivate ? 1 : 0);
                cmd.Parameters.AddWithValue("$shared_with", JsonSerializer.Serialize(task.SharedWith ?? []));
                cmd.Parameters.AddWithValue("$target_user", task.TargetUser ?? string.Empty);
                cmd.Parameters.AddWithValue("$history", JsonSerializer.Serialize(task.History ?? []));
                cmd.Parameters.AddWithValue("$final_report", JsonSerializer.Serialize(task.FinalReport ?? []));

                cmd.ExecuteNonQuery();
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SqliteDbHelper] Lỗi lưu SQLite: {ex.Message}");
                return false;
            }
        }

        public static bool DeleteTask(string dbPath, int id)
        {
            try
            {
                InitializeDatabase(dbPath);
                using var conn = OpenConnection(dbPath);
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM tasks WHERE id = $id;";
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SqliteDbHelper] Lỗi xóa SQLite: {ex.Message}");
                return false;
            }
        }

        public static bool BulkSaveTasks(string dbPath, List<TaskItem> tasks)
        {
            try
            {
                InitializeDatabase(dbPath);
                using var conn = OpenConnection(dbPath);
                using var transaction = conn.BeginTransaction();
                
                foreach (var task in tasks)
                {
                    using var cmd = conn.CreateCommand();
                    cmd.Transaction = transaction;
                    cmd.CommandText = @"
                        INSERT OR REPLACE INTO tasks (
                            id, year, folder, title, group_id, category, status, author, 
                            start_date, due_date, deadline, pending_reason, content, 
                            created_at, edited_at, is_private, shared_with, target_user, 
                            history, final_report
                        ) VALUES (
                            $id, $year, $folder, $title, $group_id, $category, $status, $author, 
                            $start_date, $due_date, $deadline, $pending_reason, $content, 
                            $created_at, $edited_at, $is_private, $shared_with, $target_user, 
                            $history, $final_report
                        );";

                    cmd.Parameters.AddWithValue("$id", task.Id);
                    cmd.Parameters.AddWithValue("$year", task.Year);
                    cmd.Parameters.AddWithValue("$folder", task.Folder ?? string.Empty);
                    cmd.Parameters.AddWithValue("$title", task.Title ?? string.Empty);
                    cmd.Parameters.AddWithValue("$group_id", task.GroupId ?? string.Empty);
                    cmd.Parameters.AddWithValue("$category", task.Category ?? string.Empty);
                    cmd.Parameters.AddWithValue("$status", task.Status ?? string.Empty);
                    cmd.Parameters.AddWithValue("$author", task.Author ?? string.Empty);
                    cmd.Parameters.AddWithValue("$start_date", task.StartDate ?? string.Empty);
                    cmd.Parameters.AddWithValue("$due_date", task.DueDate ?? string.Empty);
                    cmd.Parameters.AddWithValue("$deadline", task.Deadline ?? string.Empty);
                    cmd.Parameters.AddWithValue("$pending_reason", task.PendingReason ?? string.Empty);
                    cmd.Parameters.AddWithValue("$content", task.Content ?? string.Empty);
                    cmd.Parameters.AddWithValue("$created_at", task.CreatedAt ?? string.Empty);
                    cmd.Parameters.AddWithValue("$edited_at", task.EditedAt ?? string.Empty);
                    cmd.Parameters.AddWithValue("$is_private", task.IsPrivate ? 1 : 0);
                    cmd.Parameters.AddWithValue("$shared_with", JsonSerializer.Serialize(task.SharedWith ?? []));
                    cmd.Parameters.AddWithValue("$target_user", task.TargetUser ?? string.Empty);
                    cmd.Parameters.AddWithValue("$history", JsonSerializer.Serialize(task.History ?? []));
                    cmd.Parameters.AddWithValue("$final_report", JsonSerializer.Serialize(task.FinalReport ?? []));

                    cmd.ExecuteNonQuery();
                }

                transaction.Commit();
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SqliteDbHelper] Lỗi BulkSave SQLite: {ex.Message}");
                return false;
            }
        }
    }
}
