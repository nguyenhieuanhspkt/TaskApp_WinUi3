using Windows.Security.Credentials;

namespace TaskApp_WinUI3.Helpers
{
    public static class CredentialHelper
    {
        private const string ResourceName = "TaskApp_DB";

        public static void SaveConnectionString(string connectionString)
        {
            try
            {
                DeleteConnectionString();
                var vault = new PasswordVault();
                vault.Add(new PasswordCredential(ResourceName, "DbConnectionString", connectionString));
            }
            catch { }
        }

        public static string? GetConnectionString()
        {
            try
            {
                var vault = new PasswordVault();
                var cred = vault.Retrieve(ResourceName, "DbConnectionString");
                cred.RetrievePassword();
                return cred.Password;
            }
            catch
            {
                return null;
            }
        }

        public static void DeleteConnectionString()
        {
            try
            {
                var vault = new PasswordVault();
                var cred = vault.Retrieve(ResourceName, "DbConnectionString");
                vault.Remove(cred);
            }
            catch { }
        }
    }
}
