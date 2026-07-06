using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TaskApp_WinUI3.Services
{
    public interface IDatabaseService
    {
        bool IsConnected { get; }
        bool IsInitialized { get; }
        event EventHandler<bool>? ConnectionStateChanged;

        NpgsqlDataSource DataSource { get; }
        string? LastError { get; }

        Task<bool> ReinitializeAsync();
        Task<bool> TestConnectionAsync();
        Task<T?> ExecuteScalarAsync<T>(string sql, params NpgsqlParameter[] parameters);
        Task<int> ExecuteNonQueryAsync(string sql, params NpgsqlParameter[] parameters);
        Task<List<T>> ExecuteReaderAsync<T>(string sql, Func<NpgsqlDataReader, T> map, params NpgsqlParameter[] parameters);
    }
}
