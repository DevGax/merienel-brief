namespace MerienelBrief.Infrastructure.Email;

/// <summary>Correo transaccional. Texto plano siempre; HTML opcional.</summary>
public sealed record EmailMessage(string To, string Subject, string TextBody, string? HtmlBody = null);

/// <summary>Entrega real de un correo (SMTP en producción; sustituible en pruebas).</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
