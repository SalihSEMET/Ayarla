namespace Ayarla.WebAPI.Realtime;

public static class ChatGroups
{
    public static string ForConversation(Guid conversationId, string? workspace = null) =>
        $"chat:{workspace ?? "standard"}:{conversationId:N}";
}
