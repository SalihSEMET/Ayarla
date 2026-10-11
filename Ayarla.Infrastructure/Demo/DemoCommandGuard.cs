using System.Data.Common;
using System.Text.RegularExpressions;
using Ayarla.Application.Interfaces;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Ayarla.Infrastructure.Demo;

// EF mappings isolate all entities, including IgnoreQueryFilters/bulk writes.
// This additionally rejects raw SQL reaching the baseline or another slot.
public sealed partial class DemoCommandGuard(IDemoWorkspace workspace) : DbCommandInterceptor
{
    private void Validate(DbCommand command)
    {
        if (!workspace.Enabled) return;
        var slot = workspace.Slot ?? throw new InvalidOperationException("Demo workspace required.");
        foreach (Match match in SchemaReferences().Matches(command.CommandText))
        {
            var schema = match.Groups[1].Value;
            if (schema.Equals("demo", StringComparison.OrdinalIgnoreCase))
            {
                // Only the immutable byte store is queried through EF.
                if (!command.CommandText.Contains("[demo].[MediaBlobs]", StringComparison.Ordinal) ||
                    !command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Demo control data is not an application table.");
                continue;
            }
            if (!schema.Equals(DemoSchema.For(slot, "dbo"), StringComparison.OrdinalIgnoreCase) &&
                !schema.Equals(DemoSchema.For(slot, "ops"), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Database command crossed the demo workspace boundary.");
        }
    }

    [GeneratedRegex(@"\[?(dbo|ops|demo_s\d{2}_(?:dbo|ops)|demo)\]?\s*\.", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SchemaReferences();

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand c, CommandEventData e, InterceptionResult<DbDataReader> r) { Validate(c); return r; }
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<DbDataReader> r, CancellationToken ct = default) { Validate(c); return ValueTask.FromResult(r); }
    public override InterceptionResult<int> NonQueryExecuting(DbCommand c, CommandEventData e, InterceptionResult<int> r) { Validate(c); return r; }
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<int> r, CancellationToken ct = default) { Validate(c); return ValueTask.FromResult(r); }
    public override InterceptionResult<object> ScalarExecuting(DbCommand c, CommandEventData e, InterceptionResult<object> r) { Validate(c); return r; }
    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<object> r, CancellationToken ct = default) { Validate(c); return ValueTask.FromResult(r); }
}
