namespace Ayarla.Domain.Enums;

public enum QueueEntryStatus
{
    Waiting = 1,
    Called = 2,
    Serving = 3,
    Completed = 4,
    Cancelled = 5,
    Expired = 6,
    NoShow = 7
}
