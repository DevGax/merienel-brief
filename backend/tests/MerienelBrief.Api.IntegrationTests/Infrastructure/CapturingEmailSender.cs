using System.Collections.Concurrent;
using MerienelBrief.Infrastructure.Email;

namespace MerienelBrief.Api.IntegrationTests.Infrastructure;

/// <summary>Sustituye al SMTP: guarda los correos para que las pruebas lean los enlaces.</summary>
public sealed class CapturingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public IReadOnlyCollection<EmailMessage> Sent => _sent;

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        _sent.Enqueue(message);
        return Task.CompletedTask;
    }

    /// <summary>Espera al correo que cumpla la condición (la entrega es asíncrona, por la cola).</summary>
    public Task<EmailMessage> WaitForAsync(Func<EmailMessage, bool> predicate, TimeSpan? timeout = null) =>
        WaitForAsync(predicate, skip: 0, timeout);

    /// <summary>Espera al correo número <paramref name="skip"/>+1 que cumpla la condición (para ignorar los anteriores).</summary>
    public async Task<EmailMessage> WaitForAsync(Func<EmailMessage, bool> predicate, int skip, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (DateTime.UtcNow < deadline)
        {
            if (_sent.Where(predicate).Skip(skip).FirstOrDefault() is { } message)
            {
                return message;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("No llegó el correo esperado.");
    }

    public int CountTo(string to) => _sent.Count(m => string.Equals(m.To, to, StringComparison.OrdinalIgnoreCase));
}
