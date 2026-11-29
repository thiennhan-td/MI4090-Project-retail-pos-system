using Microsoft.Data.SqlClient;
using Pos.Infrastructure.Persistence;

namespace Pos.Tests.SqlIntegration;

[AttributeUsage(AttributeTargets.Method)]
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SqlServerDatabase.ConnectionVariable)))
        {
            Skip = $"Set {SqlServerDatabase.ConnectionVariable} to a SQL Server connection with CREATE DATABASE permission.";
        }
    }
}

internal sealed class SqlServerDatabase : IAsyncDisposable
{
    public const string ConnectionVariable = "POS_TEST_SQL";

    private readonly string _name = $"PosIntegration_{Guid.NewGuid():N}";
    private readonly string _masterConnection;
    private bool _created;

    public SqlServerDatabase()
    {
        var configured = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(configured))
        {
            throw new InvalidOperationException($"Set {ConnectionVariable} to run SQL Server integration tests.");
        }

        var connection = new SqlConnectionStringBuilder(configured)
        {
            InitialCatalog = "master",
            AttachDBFilename = string.Empty,
            Pooling = false,
            Enlist = false
        };
        _masterConnection = connection.ConnectionString;
        connection.InitialCatalog = _name;
        Factory = new SqlConnectionFactory(connection.ConnectionString);
    }

    public SqlConnectionFactory Factory { get; }

    public async Task InitializeAsync()
    {
        await using var master = new SqlConnection(_masterConnection);
        await master.OpenAsync();
        await ExecuteAsync(master, $"CREATE DATABASE [{_name}];");
        _created = true;

        try
        {
            GhiTaiNguyen("created");
            // SQL Express có thể kế thừa AUTO_CLOSE=ON từ model; giữ CSDL thử mở ổn định.
            await ExecuteAsync(master, $"ALTER DATABASE [{_name}] SET AUTO_CLOSE OFF;");
            await using var database = Factory.CreateConnection();
            await database.OpenAsync();
            foreach (var script in new[] { "01_Schema.sql", "02_SeedData.sql", "04_CounterRequests.sql", "001_DongKiemLucDem.sql", "002_NhaCungCapHoatDong.sql", "003_PhienDangNhap.sql" })
            {
                await ExecuteAsync(database, await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Database", script)));
            }
        }
        catch (Exception setupError)
        {
            try
            {
                await DisposeAsync();
            }
            catch (Exception cleanupError)
            {
                setupError.Data["SqlServerDatabase.CleanupError"] = cleanupError;
            }
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!_created)
        {
            return;
        }

        await using var master = new SqlConnection(_masterConnection);
        await master.OpenAsync();
        await ExecuteAsync(master, $"DROP DATABASE [{_name}];");
        _created = false;
        GhiTaiNguyen("dropped");
    }

    public async Task<T> ReadScalarAsync<T>(string sql)
    {
        await using var connection = Factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return Assert.IsType<T>(await command.ExecuteScalarAsync());
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 60 };
        await command.ExecuteNonQueryAsync();
    }

    private void GhiTaiNguyen(string trangThai)
    {
        if (Environment.GetEnvironmentVariable("POS_TEST_RESOURCE_LOG") is not { Length: > 0 } path) return;
        lock (typeof(SqlServerDatabase))
        {
            File.AppendAllText(path, System.Text.Json.JsonSerializer.Serialize(new
                { Database = _name, Status = trangThai, Utc = DateTime.UtcNow }) + Environment.NewLine);
        }
    }
}
