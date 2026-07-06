using Windows.Security.Credentials;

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
    }
}
