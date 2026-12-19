using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TaskApp_WinUI3.Helpers
{
    public class TauriLanServerConfig
    {
        [JsonPropertyName("host")] public string Host { get; set; } = string.Empty;
        [JsonPropertyName("share_path")] public string SharePath { get; set; } = string.Empty;
        [JsonPropertyName("smb_port")] public int SmbPort { get; set; } = 445;
    }

    public class TauriTeamMemberConfig
    {
        [JsonPropertyName("key")] public string Key { get; set; } = string.Empty;
        [JsonPropertyName("full_name")] public string FullName { get; set; } = string.Empty;
        [JsonPropertyName("short_name")] public string ShortName { get; set; } = string.Empty;
        [JsonPropertyName("domain_user")] public string DomainUser { get; set; } = string.Empty;
        [JsonPropertyName("is_manager")] public bool IsManager { get; set; }
        [JsonPropertyName("is_admin")] public bool IsAdmin { get; set; }
    }

    public class TauriInternalEndpointsConfig
    {
        [JsonPropertyName("ews_url")] public string EwsUrl { get; set; } = string.Empty;
    }

    public class TauriWorkspaceConfig
    {
        [JsonPropertyName("config_revision")] public ulong ConfigRevision { get; set; }
        [JsonPropertyName("ad_domain")] public string AdDomain { get; set; } = string.Empty;
        [JsonPropertyName("lan_server")] public TauriLanServerConfig LanServer { get; set; } = new();
        [JsonPropertyName("team_members")] public List<TauriTeamMemberConfig> TeamMembers { get; set; } = [];
        [JsonPropertyName("win_username_map")] public Dictionary<string, string> WinUsernameMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        [JsonPropertyName("internal_endpoints")] public TauriInternalEndpointsConfig InternalEndpoints { get; set; } = new();
    }

    public class TauriAppConfig
    {
        [JsonPropertyName("root_folder")] public string RootFolder { get; set; } = string.Empty;
        [JsonPropertyName("selected_user")] public string SelectedUser { get; set; } = string.Empty;
    }

    /// <summary>
    /// Mã hóa / giải mã và ký xác thực tương thích 100% với TaskApp_Tauri:
    ///  - AES-256-GCM (<c>enc:v1:&lt;nonce_hex&gt;:&lt;ciphertext_and_tag_hex&gt;</c>) khớp <c>encrypt_mysql_password</c> / <c>decrypt_mysql_password</c>.
    ///  - HMAC-SHA256 cho giao thức NAS SMB Relay khớp <c>nas_relay.rs</c>.
    ///  - DPAPI (<c>TAWSCFG1</c>) đọc trực tiếp <c>%LOCALAPPDATA%\TaskApp\workspace_config.dpapi</c> của TaskApp_Tauri.
    /// </summary>
    public static class TauriCryptoHelper
    {
        public const string EncPasswordPrefix = "enc:v1:";
        private const int NonceSize = 12;
        private const int TagSize = 16;

        private static readonly byte[] WsDpapiMagic = Encoding.ASCII.GetBytes("TAWSCFG1");
        private static readonly byte[] WsDpapiEntropy = Encoding.UTF8.GetBytes("TaskApp_WorkspaceConfig_DPAPI_v1");

        private static readonly JsonSerializerOptions JsonReadOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct DATA_BLOB
        {
            public int cbData;
            public IntPtr pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool CryptUnprotectData(
            ref DATA_BLOB pDataIn,
            IntPtr ppszDataDescr,
            ref DATA_BLOB pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            out DATA_BLOB pDataOut);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

        public static byte[] DpapiUnprotect(byte[] ciphertext, byte[] entropy)
        {
            IntPtr inPtr = Marshal.AllocHGlobal(ciphertext.Length);
            IntPtr entPtr = Marshal.AllocHGlobal(entropy.Length);
            try
            {
                Marshal.Copy(ciphertext, 0, inPtr, ciphertext.Length);
                Marshal.Copy(entropy, 0, entPtr, entropy.Length);

                var inBlob = new DATA_BLOB { cbData = ciphertext.Length, pbData = inPtr };
                var entBlob = new DATA_BLOB { cbData = entropy.Length, pbData = entPtr };

                if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, ref entBlob, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out var outBlob))
                    throw new CryptographicException($"CryptUnprotectData failed: 0x{Marshal.GetLastWin32Error():X8}");

                try
                {
                    var plain = new byte[outBlob.cbData];
                    Marshal.Copy(outBlob.pbData, plain, 0, outBlob.cbData);
                    return plain;
                }
                finally
                {
                    if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(inPtr);
                Marshal.FreeHGlobal(entPtr);
            }
        }

        /// <summary>
        /// Tự động đọc <c>workspace_config</c> của TaskApp_Tauri theo thứ tự ưu tiên:
        ///  1. Cache DPAPI cục bộ <c>%LOCALAPPDATA%\TaskApp\workspace_config.dpapi</c>
        ///  2. Tệp <c>config\workspace_config.json</c> trên NAS (nếu đã biết đường dẫn)
        ///  3. Tệp <c>config\workspace_config.json</c> trong thư mục gốc OneDrive
        ///  4. Tệp <c>workspace_config.json</c> cạnh ứng dụng
        /// </summary>
        public static (TauriWorkspaceConfig? Config, string Source) TryLoadTauriWorkspaceConfig(
            string? nasShareHint = null,
            string? oneDriveRootHint = null)
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string dpapiPath = Path.Combine(localAppData, "TaskApp", "workspace_config.dpapi");
            if (File.Exists(dpapiPath))
            {
                try
                {
                    byte[] raw = File.ReadAllBytes(dpapiPath);
                    if (raw.Length > WsDpapiMagic.Length && raw.AsSpan(0, WsDpapiMagic.Length).SequenceEqual(WsDpapiMagic))
                    {
                        byte[] plain = DpapiUnprotect(raw[WsDpapiMagic.Length..], WsDpapiEntropy);
                        var cfg = JsonSerializer.Deserialize<TauriWorkspaceConfig>(plain, JsonReadOptions);
                        if (cfg != null) return (cfg, dpapiPath);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[TauriCrypto] Không đọc được DPAPI cache: {ex.Message}");
                }
            }

            var jsonCandidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(nasShareHint))
            {
                jsonCandidates.Add(Path.Combine(nasShareHint.Trim(), "config", "workspace_config.json"));
                jsonCandidates.Add(Path.Combine(nasShareHint.Trim(), "workspace_config.json"));
            }
            if (!string.IsNullOrWhiteSpace(oneDriveRootHint))
            {
                jsonCandidates.Add(Path.Combine(oneDriveRootHint.Trim(), "config", "workspace_config.json"));
                jsonCandidates.Add(Path.Combine(oneDriveRootHint.Trim(), "workspace_config.json"));
            }
            jsonCandidates.Add(Path.Combine(AppContext.BaseDirectory, "workspace_config.json"));

            foreach (string path in jsonCandidates)
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    var cfg = JsonSerializer.Deserialize<TauriWorkspaceConfig>(File.ReadAllText(path), JsonReadOptions);
                    if (cfg != null) return (cfg, path);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[TauriCrypto] Lỗi đọc {path}: {ex.Message}");
                }
            }

            return (null, string.Empty);
        }

        /// <summary>Đọc <c>%LOCALAPPDATA%\TaskApp\app_config.json</c> (nếu máy đã chạy TaskApp_Tauri).</summary>
        public static TauriAppConfig? TryLoadTauriAppConfig()
        {
            try
            {
                string path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TaskApp",
                    "app_config.json");
                if (!File.Exists(path)) return null;
                return JsonSerializer.Deserialize<TauriAppConfig>(File.ReadAllText(path), JsonReadOptions);
            }
            catch
            {
                return null;
            }
        }

        // Khóa mã hóa mật khẩu khớp chính xác password_cipher_key() trong TaskApp_Tauri/src-tauri/src/db/mysql.rs
        private static byte[] DerivePasswordCipherKey()
        {
            byte[] partA =
            [
                0x3b, 0x92, 0xe4, 0x17, 0x6c, 0xa8, 0x05, 0xd1,
                0x4f, 0x83, 0x29, 0xbe, 0x70, 0x15, 0xc6, 0x5a,
            ];
            byte[] partB =
            [
                0x81, 0x2d, 0xf3, 0x46, 0x9a, 0x0e, 0x75, 0xc2,
                0x58, 0xb7, 0x14, 0x6f, 0xd9, 0x30, 0xa4, 0xec,
            ];
            const byte mask = 0x6a;

            var key = new byte[32];
            for (int i = 0; i < 16; i++)
            {
                key[i] = (byte)(partA[i] ^ mask ^ unchecked((byte)(i * 3)));
                key[16 + i] = (byte)(partB[i] ^ mask ^ unchecked((byte)((16 + i) * 3)));
            }
            return key;
        }

        /// <summary>Mã hóa chuỗi mật khẩu theo chuẩn AES-256-GCM (<c>enc:v1:...</c>) của TaskApp_Tauri.</summary>
        public static string EncryptPassword(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return string.Empty;
            if (plain.StartsWith(EncPasswordPrefix, StringComparison.Ordinal)) return plain;

            byte[] key = DerivePasswordCipherKey();
            try
            {
                byte[] plainBytes = Encoding.UTF8.GetBytes(plain);
                byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
                byte[] cipher = new byte[plainBytes.Length];
                byte[] tag = new byte[TagSize];

                using var aes = new AesGcm(key, TagSize);
                aes.Encrypt(nonce, plainBytes, cipher, tag);

                // Rust aes-gcm nối tag 16 byte vào cuối ciphertext
                byte[] combined = new byte[cipher.Length + tag.Length];
                Buffer.BlockCopy(cipher, 0, combined, 0, cipher.Length);
                Buffer.BlockCopy(tag, 0, combined, cipher.Length, tag.Length);

                return $"{EncPasswordPrefix}{Convert.ToHexString(nonce).ToLowerInvariant()}:{Convert.ToHexString(combined).ToLowerInvariant()}";
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }

        /// <summary>Giải mã chuỗi <c>enc:v1:...</c>. Nếu là chuỗi thường chưa mã hóa thì trả nguyên văn.</summary>
        public static string DecryptPassword(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return string.Empty;
            if (!stored.StartsWith(EncPasswordPrefix, StringComparison.Ordinal)) return stored;

            string rest = stored[EncPasswordPrefix.Length..];
            int sep = rest.IndexOf(':');
            if (sep <= 0 || sep >= rest.Length - 1)
                throw new FormatException("Định dạng chuỗi mã hóa không hợp lệ.");

            byte[] nonce = Convert.FromHexString(rest[..sep]);
            if (nonce.Length != NonceSize)
                throw new FormatException("Độ dài nonce không hợp lệ.");

            byte[] combined = Convert.FromHexString(rest[(sep + 1)..]);
            if (combined.Length < TagSize)
                throw new FormatException("Ciphertext không hợp lệ.");

            int cipherLen = combined.Length - TagSize;
            byte[] cipher = combined[..cipherLen];
            byte[] tag = combined[cipherLen..];
            byte[] plainBytes = new byte[cipherLen];

            byte[] key = DerivePasswordCipherKey();
            try
            {
                using var aes = new AesGcm(key, TagSize);
                aes.Decrypt(nonce, cipher, tag, plainBytes);
                return Encoding.UTF8.GetString(plainBytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
                CryptographicOperations.ZeroMemory(plainBytes);
            }
        }

        /// <summary>Khóa ký HMAC-SHA256 cho giao thức NAS SMB Relay (khớp <c>relay_signing_key()</c> trong nas_relay.rs).</summary>
        public static byte[] DeriveRelaySigningKey()
        {
            byte[] baseKey = SHA256.HashData(Encoding.UTF8.GetBytes("TaskApp_Tauri::MysqlConfig::HMAC::v1::2026"));
            byte[] prefix = Encoding.UTF8.GetBytes("TaskApp_NAS_SMB_Relay_HMAC_v1|");
            try
            {
                return SHA256.HashData(prefix.Concat(baseKey).ToArray());
            }
            finally
            {
                CryptographicOperations.ZeroMemory(baseKey);
            }
        }

        public static string ComputeRelayHmacHex(string canonicalJson)
        {
            byte[] key = DeriveRelaySigningKey();
            try
            {
                using var hmac = new HMACSHA256(key);
                return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(canonicalJson))).ToLowerInvariant();
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }

        public static bool VerifyRelayHmacHex(string canonicalJson, string providedHex)
        {
            string expected = ComputeRelayHmacHex(canonicalJson);
            string actual = (providedHex ?? string.Empty).Trim().ToLowerInvariant();
            if (expected.Length != actual.Length) return false;
            return CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(expected),
                Encoding.ASCII.GetBytes(actual));
        }
    }
}
