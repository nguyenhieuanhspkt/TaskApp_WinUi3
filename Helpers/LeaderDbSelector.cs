using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;

namespace TaskApp_WinUI3.Helpers
{
    public static class LeaderDbSelector
    {
        public const string NeonKey = "neon";
        public const string MongoKey = "mongo";

        public static string ActiveBackend { get; set; } = NeonKey;

        private static readonly string PrefPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TaskApp_WinUI3", "db_backend.json");

        public static void Load()
        {
            try
            {
                if (File.Exists(PrefPath))
                {
                    string json = File.ReadAllText(PrefPath);
                    var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                    if (dict != null && dict.TryGetValue("backend", out var backend))
                        ActiveBackend = backend;
                    return;
                }

                // If no pref file, try to auto-detect available backend:
                // prefer Mongo when a connection string is available (PasswordVault or .env)
                try
                {
                    var mongoCs = CredentialHelper.GetMongoConnectionString();
                    if (!string.IsNullOrEmpty(mongoCs))
                    {
                        ActiveBackend = MongoKey;
                        return;
                    }
                }
                catch { }

                // default remains NeonKey
            }
            catch { }
        }

        public static void Save(string backend)
        {
            try
            {
                ActiveBackend = backend;
                string dir = Path.GetDirectoryName(PrefPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(PrefPath, JsonSerializer.Serialize(new { backend }));
            }
            catch { }
        }
    }
}
