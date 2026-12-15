namespace MerienelBrief.Application.Common;

/// <summary>Recurso inexistente o que no pertenece al usuario. La API responde 404 sin distinguir ambos casos.</summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException(string code, string message)
        : base(message) => Code = code;

    public NotFoundException()
        : this("not-found", "No encontrado.")
    {
    }

    public NotFoundException(string message)
        : this("not-found", message)
    {
    }

    public NotFoundException(string message, Exception innerException)
        : base(message, innerException) => Code = "not-found";

    public string Code { get; }
}
