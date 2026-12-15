using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MerienelBrief.Infrastructure.Email;

/// <summary>
/// Cola en memoria de correos salientes (ADR-021). La petición HTTP solo encola: no espera al servidor SMTP,
/// así un fallo de correo no rompe el registro y el tiempo de respuesta no revela si la cuenta existía.
/// Un correo encolado se pierde si el proceso se detiene; el usuario puede pedir que se reenvíe.
/// </summary>
public sealed partial class EmailOutbox(ILogger<EmailOutbox> logger)
{
    private readonly Channel<EmailMessage> _channel = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    internal ChannelReader<EmailMessage> Reader => _channel.Reader;

    public void Enqueue(EmailMessage message)
    {
        if (!_channel.Writer.TryWrite(message))
        {
            LogQueueFull(logger, message.Subject);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Cola de correo llena: se descarta «{Subject}»")]
    private static partial void LogQueueFull(ILogger logger, string subject);
}

/// <summary>Vacía la cola de correo con reintentos limitados.</summary>
internal sealed partial class EmailDispatcher(EmailOutbox outbox, IServiceScopeFactory scopes, ILogger<EmailDispatcher> logger)
    : BackgroundService
{
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in outbox.Reader.ReadAllAsync(stoppingToken))
        {
            await DeliverAsync(message, stoppingToken);
        }
    }

    private async Task DeliverAsync(EmailMessage message, CancellationToken stoppingToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IEmailSender>().SendAsync(message, stoppingToken);
                LogSent(logger, message.Subject);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Un fallo de entrega no debe detener el despachador.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                if (attempt >= RetryDelays.Length)
                {
                    LogGaveUp(logger, ex, message.Subject, attempt + 1);
                    return;
                }

                LogRetry(logger, ex, message.Subject, attempt + 1);
                await Task.Delay(RetryDelays[attempt], stoppingToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Correo enviado: «{Subject}»")]
    private static partial void LogSent(ILogger logger, string subject);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Fallo al enviar «{Subject}» (intento {Attempt}); se reintentará")]
    private static partial void LogRetry(ILogger logger, Exception ex, string subject, int attempt);

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudo enviar «{Subject}» tras {Attempts} intentos")]
    private static partial void LogGaveUp(ILogger logger, Exception ex, string subject, int attempts);
}
