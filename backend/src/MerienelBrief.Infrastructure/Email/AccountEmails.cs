using System.Net;

namespace MerienelBrief.Infrastructure.Email;

/// <summary>Plantillas de los correos de cuenta, en español y con un tono sobrio.</summary>
internal static class AccountEmails
{
    public static EmailMessage VerifyEmail(string to, string? name, Uri link) => Build(
        to,
        "Confirma tu correo en MERIENEL BRIEF",
        name,
        "Gracias por registrarte en MERIENEL BRIEF. Para activar tu cuenta, confirma tu dirección de correo:",
        link,
        "Confirmar mi correo",
        "El enlace caduca en 24 horas. Si no has creado esta cuenta, ignora este mensaje.");

    public static EmailMessage AccountAlreadyExists(string to, Uri loginLink, Uri resetLink) => new(
        to,
        "Ya tienes una cuenta en MERIENEL BRIEF",
        $"""
        Hola:

        Alguien (quizá tú) ha intentado registrarse en MERIENEL BRIEF con esta dirección, pero ya tiene una cuenta.

        Entrar: {loginLink}
        ¿Has olvidado tu contraseña? {resetLink}

        Si no has sido tú, puedes ignorar este mensaje: tu cuenta no ha cambiado.
        """,
        Html(
            null,
            "Alguien (quizá tú) ha intentado registrarse en MERIENEL BRIEF con esta dirección, pero ya tiene una cuenta.",
            loginLink,
            "Entrar",
            $"¿Has olvidado tu contraseña? <a href=\"{WebUtility.HtmlEncode(resetLink.ToString())}\">Restablécela</a>. Si no has sido tú, ignora este mensaje."));

    public static EmailMessage ResetPassword(string to, string? name, Uri link) => Build(
        to,
        "Restablece tu contraseña de MERIENEL BRIEF",
        name,
        "Hemos recibido una solicitud para restablecer tu contraseña. Puedes elegir una nueva aquí:",
        link,
        "Elegir una contraseña nueva",
        "El enlace caduca en 24 horas. Al cambiarla se cerrarán tus sesiones abiertas. Si no lo has pedido tú, ignora este mensaje.");

    public static EmailMessage PasswordChanged(string to, string? name) => new(
        to,
        "Tu contraseña de MERIENEL BRIEF ha cambiado",
        $"""
        {Greeting(name)}

        La contraseña de tu cuenta se acaba de cambiar y hemos cerrado el resto de sesiones.

        Si no has sido tú, restablece la contraseña cuanto antes desde la página de acceso.
        """);

    private static EmailMessage Build(string to, string subject, string? name, string intro, Uri link, string action, string footer) => new(
        to,
        subject,
        $"""
        {Greeting(name)}

        {intro}

        {link}

        {footer}
        """,
        Html(name, intro, link, action, WebUtility.HtmlEncode(footer)));

    private static string Greeting(string? name) => string.IsNullOrWhiteSpace(name) ? "Hola:" : $"Hola, {name}:";

    private static string Html(string? name, string intro, Uri link, string action, string footerHtml)
    {
        var href = WebUtility.HtmlEncode(link.ToString());
        return $"""
            <!doctype html>
            <html lang="es"><body style="margin:0;padding:24px;background:#F6F1E7;color:#1C1B19;font-family:Georgia,serif;">
            <div style="max-width:520px;margin:0 auto;">
            <p style="font-size:20px;letter-spacing:.08em;margin:0 0 24px;">MERIENEL <span style="font-family:Arial,sans-serif;font-size:11px;letter-spacing:.3em;">BRIEF</span></p>
            <p>{WebUtility.HtmlEncode(Greeting(name))}</p>
            <p>{WebUtility.HtmlEncode(intro)}</p>
            <p style="margin:28px 0;"><a href="{href}" style="background:#1C1B19;color:#F6F1E7;padding:12px 20px;text-decoration:none;font-family:Arial,sans-serif;font-size:14px;">{WebUtility.HtmlEncode(action)}</a></p>
            <p style="font-size:14px;color:#4A4740;">Si el botón no funciona, copia este enlace en el navegador:<br><span style="word-break:break-all;">{href}</span></p>
            <p style="font-size:14px;color:#4A4740;">{footerHtml}</p>
            </div></body></html>
            """;
    }
}
