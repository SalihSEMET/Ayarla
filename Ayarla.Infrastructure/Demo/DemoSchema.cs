using Ayarla.Application.Interfaces;

namespace Ayarla.Infrastructure.Demo;

public static class DemoSchema
{
    public const int MaximumSlots = 8;
    public const string Claim = "demo_workspace";
    public const string Header = "X-Ayarla-Demo-Session";

    public static string For(int slot, string original)
    {
        if (slot is < 1 or > MaximumSlots || original is not ("dbo" or "ops"))
            throw new InvalidOperationException("Invalid server-owned demo schema slot.");
        return $"demo_s{slot:00}_{original}";
    }

    public static string Qualify(IDemoWorkspace? workspace, string original, string table) =>
        $"[{(workspace?.Enabled == true ? For(workspace.Slot ?? throw new InvalidOperationException("Demo workspace required."), original) : original)}].[{table.Replace("]", "]]", StringComparison.Ordinal)}]";
}
