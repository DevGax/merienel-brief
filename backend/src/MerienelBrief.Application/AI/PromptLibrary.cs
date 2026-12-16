using System.Security.Cryptography;
using System.Text;

namespace MerienelBrief.Application.AI;

/// <summary>Prompt de sistema con su versión: <c>nombre@hash</c> de su texto, así que cualquier cambio la cambia.</summary>
public sealed record Prompt(string Name, string Version, string Text);

/// <summary>
/// Prompts incrustados en el ensamblado (AI_INTEGRATION §3). La versión queda en cada artículo, triaje,
/// evaluación y registro de uso para poder comparar resultados entre versiones.
/// </summary>
public static class PromptLibrary
{
    public static readonly Prompt Triage = Load("triage");
    public static readonly Prompt Facts = Load("facts");
    public static readonly Prompt Draft = Load("draft");
    public static readonly Prompt Verify = Load("verify");
    public static readonly Prompt Evaluate = Load("evaluate");

    /// <summary>Versión compuesta de los prompts que producen el texto de un artículo.</summary>
    public static string ArticleVersion => $"{Facts.Version};{Draft.Version};{Verify.Version}";

    private static Prompt Load(string name)
    {
        using var stream = typeof(PromptLibrary).Assembly.GetManifestResourceStream($"Prompts.{name}.md")
            ?? throw new InvalidOperationException($"Falta el prompt incrustado {name}.md.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var text = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..8];
        return new Prompt(name, $"{name}@{hash}", text);
    }
}
