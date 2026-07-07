using Windows.Security.Credentials;
using System;
using System.IO;
using System.Collections.Generic;

namespace TaskApp_WinUI3.Helpers
{
    public static class CredentialHelper
    {
        private const string NeonResource = "TaskApp_DB";
        private const string MongoResource = "TaskApp_DB_Mongo";

        // ── Neon PostgreSQL ──

        public static void SaveNeonConnectionString(string connectionString)
        {
            try
            {
                DeleteNeonConnectionString();
                var vault = new PasswordVault();
                vault.Add(new PasswordCredential(NeonResource, "DbConnectionString", connectionString));
            }
            catch { }
        }

        public static string? GetNeonConnectionString()
        {
            try
            {
                var vault = new PasswordVault();
                var cred = vault.Retrieve(NeonResource, "DbConnectionString");
                cred.RetrievePassword();
                return cred.Password;
            }
            catch
            {
                return null;
            }
        }

        public static void DeleteNeonConnectionString()
        {
            try
            {
                var vault = new PasswordVault();
                var cred = vault.Retrieve(NeonResource, "DbConnectionString");
                vault.Remove(cred);
            }
            catch { }
        }

        // ── MongoDB ──

        public static void SaveMongoConnectionString(string connectionString)
        {
            try
            {
                DeleteMongoConnectionString();
                var vault = new PasswordVault();
                vault.Add(new PasswordCredential(MongoResource, "MongoConnectionString", connectionString));
            }
            catch { }
        }

        public static string? GetMongoConnectionString()
        {
            try
            {
                var vault = new PasswordVault();
                var cred = vault.Retrieve(MongoResource, "MongoConnectionString");
                cred.RetrievePassword();
                return cred.Password;
            }
            catch
            {
                // Fallback to .env / environment path when PasswordVault doesn't have the value
                try
                {
                    string? fromDotEnv = ReadConnectionStringFromDotEnv();
                    if (!string.IsNullOrEmpty(fromDotEnv))
                        return fromDotEnv;
                }
                catch { }
                return null;
            }
        }

        public static void DeleteMongoConnectionString()
        {
            try
            {
                var vault = new PasswordVault();
                var cred = vault.Retrieve(MongoResource, "MongoConnectionString");
                vault.Remove(cred);
            }
            catch { }
        }

        private static string? ReadConnectionStringFromDotEnv()
        {
            // 1) If user specified explicit path via env var, try it first
            string? explicitPath = Environment.GetEnvironmentVariable("TASKAPP_MONGO_DOTENV_PATH");
            var candidates = new List<string>();
            if (!string.IsNullOrEmpty(explicitPath))
                candidates.Add(explicitPath);

            // 2) Look for ".env" in base directory and up to 5 parent folders
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            for (int i = 0; i < 6 && dir != null; i++)
            {
                candidates.Add(Path.Combine(dir.FullName, ".env"));
                dir = dir.Parent;
            }

            // 3) Also check local app data folder used by the app
            string localAppDataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskApp_WinUI3", ".env");
            candidates.Add(localAppDataPath);

            foreach (var path in candidates)
            {
                if (string.IsNullOrEmpty(path)) continue;
                try
                {
                    if (!File.Exists(path)) continue;
                    var lines = File.ReadAllLines(path);
                    foreach (var raw in lines)
                    {
                        var line = raw.Trim();
                        if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;
                        int idx = line.IndexOf('=');
                        if (idx <= 0) continue;
                        var key = line[..idx].Trim();
                        var val = line[(idx + 1)..].Trim().Trim('"', '\'');
                        if (string.Equals(key, "MONGO_CONNECTION_STRING", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(key, "MONGODB_URI", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(key, "MONGO_URI", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(key, "DATABASE_URL", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!string.IsNullOrEmpty(val))
                                return val;
                        }
                    }
                }
                catch { }
            }

            return null;
        }
    }
}
