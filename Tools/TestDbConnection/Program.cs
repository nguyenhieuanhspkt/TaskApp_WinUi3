using System.Diagnostics;
using Npgsql;

if (args.Length == 0 || string.IsNullOrWhiteSpace(args[0]))
{
    Console.Error.WriteLine("Usage: TestDbConnection \"<connection_string>\"");
    Console.Error.WriteLine();
    Console.Error.WriteLine("Examples:");
    Console.Error.WriteLine("  TestDbConnection \"Host=ep-xxx.aws.neon.tech;Database=neondb;Username=user;Password=pass;sslmode=require\"");
    Console.Error.WriteLine("  TestDbConnection \"postgresql://user:pass@ep-xxx.aws.neon.tech/neondb?sslmode=require\"");
    return 1;
}

string raw = args[0];

string connStr = raw;

// Strip channel_binding from key-value format if present
int cbIdx = connStr.IndexOf("channel_binding=", StringComparison.OrdinalIgnoreCase);
if (cbIdx >= 0)
{
    int ampIdx = connStr.IndexOf(';', cbIdx);
    if (ampIdx < 0) ampIdx = connStr.Length;
    connStr = connStr[..cbIdx] + connStr[ampIdx..];
    Console.WriteLine("ℹ️  Stripped unsupported 'channel_binding=...' from connection string.");
}

// Convert URI format to key-value if needed
if (raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase) ||
    raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        var uri = new Uri(raw);
        string userInfo = uri.UserInfo;
        string user = "", pass = "";
        int colonIdx = userInfo.IndexOf(':');
        if (colonIdx >= 0)
        {
            user = userInfo[..colonIdx];
            pass = userInfo[(colonIdx + 1)..];
        }
        else
        {
            user = userInfo;
        }
        connStr = $"Host={uri.Host};Database={uri.AbsolutePath.TrimStart('/')};Username={user};Password={pass}";
        if (uri.Port > 0) connStr += $";Port={uri.Port}";

        // Append query params
        string query = uri.Query.TrimStart('?');
        if (!string.IsNullOrEmpty(query))
        {
            foreach (string part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = part.Split('=', 2);
                if (kv.Length == 2 && !kv[0].Equals("channel_binding", StringComparison.OrdinalIgnoreCase))
                    connStr += $";{kv[0]}={kv[1]}";
            }
        }
    }
    catch (UriFormatException ex)
    {
        Console.WriteLine($"❌ Invalid URI: {ex.Message}");
        return 2;
    }
}

// Validate via builder
try
{
    var _ = new NpgsqlConnectionStringBuilder(connStr);
}
catch (Exception ex)
{
    Console.WriteLine($"❌ Invalid connection string: {ex.Message}");
    return 2;
}

Console.WriteLine($"Connecting to: {MaskPassword(connStr)}");
Console.WriteLine();

var sw = Stopwatch.StartNew();

try
{
    await using var conn = new NpgsqlConnection(connStr);
    await conn.OpenAsync();
    Console.WriteLine($"✅ Connected! ({sw.ElapsedMilliseconds} ms)");

    await using var cmd = new NpgsqlCommand("SELECT 1", conn);
    await cmd.ExecuteScalarAsync();
    Console.WriteLine($"✅ Query SELECT 1 OK ({sw.ElapsedMilliseconds} ms)");

    Console.WriteLine();
    Console.WriteLine($"Server version: {conn.PostgreSqlVersion}");
    Console.WriteLine($"Database:       {conn.Database}");
    Console.WriteLine($"Host:           {conn.Host}");
    Console.WriteLine($"Port:           {conn.Port}");
    Console.WriteLine($"User name:      {conn.UserName}");
    Console.WriteLine($"State:          {conn.FullState}");

    return 0;
}
catch (Exception ex)
{
    Console.WriteLine($"❌ FAILED after {sw.ElapsedMilliseconds} ms");
    Console.WriteLine();
    Console.WriteLine($"Exception type: {ex.GetType().FullName}");
    Console.WriteLine($"Message:        {ex.Message}");
    Console.WriteLine();

    if (ex.InnerException != null)
    {
        Console.WriteLine($"Inner exception: {ex.InnerException.GetType().FullName}");
        Console.WriteLine($"Inner message:   {ex.InnerException.Message}");
    }

    Console.WriteLine();
    Console.WriteLine("Troubleshooting:");
    if (ex.Message.Contains("No such host", StringComparison.OrdinalIgnoreCase))
        Console.WriteLine("  -> DNS resolution failed. Check hostname or network connectivity.");
    else if (ex.Message.Contains("timeout", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("timed out", StringComparison.OrdinalIgnoreCase))
        Console.WriteLine("  -> Connection timed out. Check firewall (port 5432) or Neon cold start (>5s).");
    else if (ex.Message.Contains("Authentication", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
        Console.WriteLine("  -> Authentication failed. Check username/password.");
    else if (ex.Message.Contains("SSL", StringComparison.OrdinalIgnoreCase))
        Console.WriteLine("  -> SSL/TLS error. Ensure 'sslmode=require' is set.");
    else
        Console.WriteLine($"  -> See full error above.");

    return 2;
}

static string MaskPassword(string cs)
{
    int passIdx = cs.IndexOf("password=", StringComparison.OrdinalIgnoreCase);
    if (passIdx >= 0)
    {
        int start = passIdx + "password=".Length;
        int end = cs.IndexOf(';', start);
        if (end < 0) end = cs.Length;
        return cs[..start] + new string('*', Math.Min(end - start, 8)) + cs[end..];
    }

    int atIdx = cs.IndexOf('@', StringComparison.OrdinalIgnoreCase);
    int colonIdx = cs.IndexOf(':', StringComparison.OrdinalIgnoreCase);
    if (atIdx >= 0 && colonIdx >= 0 && colonIdx < atIdx)
    {
        return cs[..(colonIdx + 1)] + "****" + cs[atIdx..];
    }

    return cs;
}
