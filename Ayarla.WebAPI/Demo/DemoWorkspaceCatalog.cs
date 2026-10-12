using System.Data;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Microsoft.IdentityModel.Tokens;

namespace Ayarla.WebAPI.Demo;

// Control-plane procedures only. No DbContext can fall back to dbo/ops here.
public sealed class DemoWorkspaceCatalog(IConfiguration configuration)
{
    private string Connection => configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Connection string required.");

    public static byte[]? HashCapability(string? capability)
    {
        if (capability?.Length != 43) return null;
        try
        {
            var bytes = Base64UrlEncoder.DecodeBytes(capability);
            return bytes.Length == 32 ? SHA256.HashData(bytes) : null;
        }
        catch (Exception e) when (e is FormatException or ArgumentException) { return null; }
    }

    public async Task ValidateRuntimeAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(Connection);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("demo.CheckRuntime", connection) { CommandType = CommandType.StoredProcedure };
        await command.ExecuteNonQueryAsync(ct);
        // Also fail closed on the separately upgraded v7 cloud control plane.
        command.CommandType = CommandType.Text;
        command.CommandText = "IF OBJECT_ID(N'demo.RenewVisit',N'P') IS NULL THROW 51004,'Demo lifecycle upgrade required.',1;";
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<(string Capability, DemoWorkspaceLease Lease)> CreateAsync(CancellationToken ct)
    {
        var capability = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var lease = await CallAsync("demo.CreateVisit", "@TokenHash", HashCapability(capability)!, ct)
            ?? throw new InvalidOperationException("Demo visit creation did not return a workspace.");
        return (capability, lease);
    }

    public Task<DemoWorkspaceLease?> FindAsync(string? capability, CancellationToken ct)
    {
        var hash = HashCapability(capability);
        return hash is null ? Task.FromResult<DemoWorkspaceLease?>(null)
            : CallAsync("demo.FindVisit", "@TokenHash", hash, ct);
    }

    // Only called with a verified JWT claim or server-owned worker/registry ID.
    public Task<DemoWorkspaceLease?> FindTrustedAsync(Guid id, CancellationToken ct) =>
        CallAsync("demo.FindTrustedVisit", "@Id", id, ct);

    public Task<DemoWorkspaceLease?> RenewAsync(string? capability, CancellationToken ct)
    {
        var hash = HashCapability(capability);
        return hash is null ? Task.FromResult<DemoWorkspaceLease?>(null)
            : CallAsync("demo.RenewVisit", "@TokenHash", hash, ct);
    }

    public async Task EndAsync(string? capability, CancellationToken ct)
    {
        var hash = HashCapability(capability);
        if (hash is null) return;
        await using var connection = new SqlConnection(Connection);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("demo.EndVisit", connection) { CommandType = CommandType.StoredProcedure };
        command.Parameters.Add("@TokenHash", SqlDbType.Binary, 32).Value = hash;
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<DemoWorkspaceLease>> ActiveAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(Connection);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("demo.ActiveVisits", connection) { CommandType = CommandType.StoredProcedure };
        await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<DemoWorkspaceLease>();
        while (await reader.ReadAsync(ct)) result.Add(Read(reader));
        return result;
    }

    public async Task<bool> MaintainPoolAsync(CancellationToken ct)
    {
        // Session-owned SQL maintenance lock must never survive cancellation in
        // a pooled physical connection. The normal request pool is unchanged.
        var builder = new SqlConnectionStringBuilder(Connection) { Pooling = false };
        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("demo.MaintainPool", connection)
        { CommandType = CommandType.StoredProcedure, CommandTimeout = 600 };
        return (bool)(await command.ExecuteScalarAsync(ct) ?? false);
    }

    private async Task<DemoWorkspaceLease?> CallAsync(string procedure, string parameter, object value, CancellationToken ct)
    {
        await using var connection = new SqlConnection(Connection);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(procedure, connection) { CommandType = CommandType.StoredProcedure, CommandTimeout = 10 };
        command.Parameters.Add(parameter, value is Guid ? SqlDbType.UniqueIdentifier : SqlDbType.Binary, value is Guid ? 0 : 32).Value = value;
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader) : null;
    }

    private static DemoWorkspaceLease Read(SqlDataReader reader) => new(reader.GetGuid(0), reader.GetInt32(1),
        DateTime.SpecifyKind(reader.GetDateTime(2), DateTimeKind.Utc));
}
