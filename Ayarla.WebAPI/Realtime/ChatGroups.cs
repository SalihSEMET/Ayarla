namespace Ayarla.WebAPI.Realtime;

public static class ChatGroups
{
    public static string ForConversation(Guid conversationId) => $"chat:{conversationId:N}";
}
