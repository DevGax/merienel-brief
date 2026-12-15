namespace MerienelBrief.Domain.Common;

/// <summary>Violación de una regla de dominio. La API la traduce a 422/400 con ProblemDetails.</summary>
public sealed class DomainException : Exception
{
    public DomainException(string code, string message)
        : base(message) => Code = code;

    public DomainException()
    {
        Code = "domain_error";
    }

    public DomainException(string message)
        : this("domain_error", message)
    {
    }

    public DomainException(string message, Exception innerException)
        : base(message, innerException) => Code = "domain_error";

    public string Code { get; }
}
