using Npgsql;

namespace Xapi.Benchmarks.Lrs;

// SQLite always runs. PostgreSQL runs when XAPI_BENCH_POSTGRES=1 (Program starts a container with Testcontainers
// and passes its connection string down) or when XAPI_BENCH_POSTGRES_CONNECTION points at a server of your own.
public static class LrsDatabases
{
    public const string Sqlite = "SQLite";
    public const string PostgreSql = "PostgreSQL";

    public const string PostgreSqlSwitch = "XAPI_BENCH_POSTGRES";
    public const string PostgreSqlConnectionVariable = "XAPI_BENCH_POSTGRES_CONNECTION";

    // Program sets it, so that it can drop the databases of this run and no others
    public const string PostgreSqlPrefixVariable = "XAPI_BENCH_POSTGRES_PREFIX";

    public static string PostgreSqlConnectionString =>
        Environment.GetEnvironmentVariable(PostgreSqlConnectionVariable) is { Length: > 0 } connectionString
            ? connectionString
            : throw new InvalidOperationException($"Set {PostgreSqlSwitch}=1 or {PostgreSqlConnectionVariable} to run the PostgreSQL benchmarks.");

    // The values of the Database parameter of the LRS benchmarks
    public static IEnumerable<string> All()
    {
        yield return Sqlite;
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(PostgreSqlConnectionVariable)))
        {
            yield return PostgreSql;
        }
    }

    public static string NewPostgreSqlName() =>
        Environment.GetEnvironmentVariable(PostgreSqlPrefixVariable) + Guid.NewGuid().ToString("N")[..16];

    public static async Task DropPostgreSqlAsync(string prefix)
    {
        // The migrations create the databases from a connection to "postgres" too
        await using var server = NpgsqlDataSource.Create(
            new NpgsqlConnectionStringBuilder(PostgreSqlConnectionString) { Database = "postgres" });
        var names = new List<string>();
        await using (var query = server.CreateCommand("SELECT datname FROM pg_database WHERE starts_with(datname, $1)"))
        {
            query.Parameters.AddWithValue(prefix);
            await using var reader = await query.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                names.Add(reader.GetString(0));
            }
        }

        foreach (var name in names)
        {
            await using var drop = server.CreateCommand($"DROP DATABASE \"{name}\" WITH (FORCE)");
            await drop.ExecuteNonQueryAsync();
        }
    }
}
