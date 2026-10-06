namespace Ayarla.Application.Interfaces.Services;

public interface IAccountEmailQueue
{
    // Adds to the caller's unit of work. Does not independently commit or send email.
    void Enqueue(string email, string template, string? token = null);
}
