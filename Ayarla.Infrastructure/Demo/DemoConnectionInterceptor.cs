using System.Data.Common;
using Ayarla.Application.Interfaces;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ayarla.Infrastructure.Demo;

// Connection pools must be re-bound on EVERY checkout. SQL RLS verifies this ID
// against the active catalog entry and the fixed slot on each workspace table.
public sealed class DemoConnectionInterceptor(IDemoWorkspace workspace) : DbConnectionInterceptor
{
    private DbCommand Create(DbConnection connection)
    {
        var id = workspace.Id ?? throw new InvalidOperationException("Demo workspace required.");
        var command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key=N'demo_workspace_id', @value=@workspace;";
        var parameter = command.CreateParameter(); parameter.ParameterName = "@workspace";
        parameter.Value = id; command.Parameters.Add(parameter);
        return command;
    }
    public override void ConnectionOpened(DbConnection c, ConnectionEndEventData e)
    { if (workspace.Enabled) { using var command = Create(c); command.ExecuteNonQuery(); } }
    public override async Task ConnectionOpenedAsync(DbConnection c, ConnectionEndEventData e, CancellationToken ct = default)
    { if (workspace.Enabled) { await using var command = Create(c); await command.ExecuteNonQueryAsync(ct); } }
}
