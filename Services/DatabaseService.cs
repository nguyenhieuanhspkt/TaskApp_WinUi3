using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using TaskApp_WinUI3.Helpers;

namespace TaskApp_WinUI3.Services
{
    public class DatabaseService : IDatabaseService, IDisposable
    {
        private NpgsqlDataSource? _dataSource;
        private bool _disposed;
        private const int MaxRetries = 2;

        public bool IsConnected { get; private set; }
        public bool IsInitialized => _dataSource != null;
        public string? LastError { get; private set; }
        public event EventHandler<bool>? ConnectionStateChanged;

        public NpgsqlDataSource DataSource =>
            _dataSource ?? throw new InvalidOperationException("Database chưa được khởi tạo. Vui lòng nhập connection string trong Settings.");

        public DatabaseService()
        {
            InitializeFromCredentialManager();
        }

        private void InitializeFromCredentialManager()
        {
            string? raw = CredentialHelper.GetNeonConnectionString();
            Debug.WriteLine("RAW = " + raw);
            Debug.WriteLine("LastError = " + LastError);

            if (string.IsNullOrEmpty(raw))
            {
                Debug.WriteLine("Không có credential → dùng fallback");

                // 👉 fallback tạm
                raw = "Host=localhost;Username=postgres;Password=123;Database=test";

                return;
            }

            try
            {
                string normalized = ConnectionStringHelper.Normalize(raw);
                normalized = ConnectionStringHelper.BuildWithPoolerPolicy(normalized);
                _dataSource = NpgsqlDataSource.Create(normalized);
                LastError = null;
            }
            catch (Exception ex)
            {
                LastError = $"Lỗi khởi tạo DataSource: {ex.Message}";
                Debug.WriteLine($"[DatabaseService] {LastError}");
            }
        }

        public async Task<bool> ReinitializeAsync()
        {
            try
            {
                if (_disposed)
                {
                    LastError = "DatabaseService đã được dispose.";
                    return false;
                }

                _dataSource?.Dispose();
                _dataSource = null;
                IsConnected = false;

                InitializeFromCredentialManager();

                if (!IsInitialized)
                    return false;

                return await TestConnectionAsync();
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Debug.WriteLine($"[DatabaseService] Reinitialize FAIL: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> TestConnectionAsync()
        {
            if (!IsInitialized)
            {
                LastError = "Database chưa được khởi tạo. Vui lòng nhập connection string trong Settings.";
                Debug.WriteLine($"[DatabaseService] TestConnection skipped: {LastError}");
                return false;
            }

            for (int i = 0; i < MaxRetries; i++)
            {
                try
                {
                    await using var conn = await DataSource.OpenConnectionAsync();
                    await using var cmd = new NpgsqlCommand("SELECT 1", conn);
                    await cmd.ExecuteScalarAsync();
                    IsConnected = true;
                    LastError = null;
                    ConnectionStateChanged?.Invoke(this, true);
                    return true;
                }
                catch (Exception ex) when (i < MaxRetries - 1)
                {
                    LastError = ex.Message;
                    Debug.WriteLine($"[DatabaseService] Thử lần {i + 1} thất bại: {ex.Message}");
                    await Task.Delay(2000 * (i + 1));
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    Debug.WriteLine($"[DatabaseService] TestConnection FAIL: {ex.Message}");
                    IsConnected = false;
                    ConnectionStateChanged?.Invoke(this, false);
                    return false;
                }
            }

            return false;
        }

        public async Task<T?> ExecuteScalarAsync<T>(string sql, params NpgsqlParameter[] parameters)
        {
            if (!IsInitialized)
                throw new InvalidOperationException("Database chưa được khởi tạo.");

            try
            {
                await using var conn = await DataSource.OpenConnectionAsync();
                await using var cmd = new NpgsqlCommand(sql, conn);
                if (parameters != null)
                    cmd.Parameters.AddRange(parameters);
                var result = await cmd.ExecuteScalarAsync();
                return result == DBNull.Value ? default : (T?)result;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DatabaseService] ExecuteScalar FAIL: {ex.Message}");
                throw;
            }
        }

        public async Task<int> ExecuteNonQueryAsync(string sql, params NpgsqlParameter[] parameters)
        {
            if (!IsInitialized)
                throw new InvalidOperationException("Database chưa được khởi tạo.");

            try
            {
                await using var conn = await DataSource.OpenConnectionAsync();
                await using var cmd = new NpgsqlCommand(sql, conn);
                if (parameters != null)
                    cmd.Parameters.AddRange(parameters);
                return await cmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DatabaseService] ExecuteNonQuery FAIL: {ex.Message}");
                throw;
            }
        }

        public async Task<List<T>> ExecuteReaderAsync<T>(string sql, Func<NpgsqlDataReader, T> map, params NpgsqlParameter[] parameters)
        {
            if (!IsInitialized)
                throw new InvalidOperationException("Database chưa được khởi tạo.");

            var results = new List<T>();
            try
            {
                await using var conn = await DataSource.OpenConnectionAsync();
                await using var cmd = new NpgsqlCommand(sql, conn);
                if (parameters != null)
                    cmd.Parameters.AddRange(parameters);
                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                    results.Add(map(reader));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DatabaseService] ExecuteReader FAIL: {ex.Message}");
                throw;
            }
            return results;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _dataSource?.Dispose();
        }
    }
}
