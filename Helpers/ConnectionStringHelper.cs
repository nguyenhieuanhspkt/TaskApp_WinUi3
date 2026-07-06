using System;
using System.Linq;
using Npgsql;

namespace TaskApp_WinUI3.Helpers
{
    public static class ConnectionStringHelper
    {
        public static string Normalize(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return raw;

            var builder = new NpgsqlConnectionStringBuilder();
            builder.ConnectionString = raw;

            if (builder.ContainsKey("channel_binding"))
                builder.Remove("channel_binding");

            // Npgsql 8.0.x URI parser có thể không nhận diện đúng sslmode=require
            // trong query string (URI format). Force SslMode=Require cho Neon.
            if (builder.SslMode == SslMode.Prefer)
                builder.SslMode = SslMode.Require;

            var result = builder.ConnectionString;

            return result;
        }

        public static bool IsPoolerEndpoint(string normalized)
        {
            var builder = new NpgsqlConnectionStringBuilder(normalized);
            string host = builder.Host ?? string.Empty;
            return host.Contains("-pooler", StringComparison.OrdinalIgnoreCase);
        }

        public static string BuildWithPoolerPolicy(string normalized)
        {
            var builder = new NpgsqlConnectionStringBuilder(normalized);

            if (IsPoolerEndpoint(normalized))
            {
                if (!builder.ContainsKey("Pooling"))
                    builder.Pooling = false;
            }
            else
            {
                if (!builder.ContainsKey("Pooling"))
                    builder.Pooling = true;
            }

            if (!builder.ContainsKey("ConnectionIdleLifetime"))
                builder.ConnectionIdleLifetime = 60;

            return builder.ConnectionString;
        }
    }
}
