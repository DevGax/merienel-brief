using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MerienelBrief.Domain.AI;
using MerienelBrief.Domain.Articles;

namespace MerienelBrief.Application.AI;

/// <summary>Llamadas con validación: esquema + reglas de dominio, y un único reintento si no se cumplen.</summary>
public static partial class AiCalls
{
    /// <summary>
    /// Pide JSON, lo deserializa y aplica <paramref name="validate"/>. Si falla, reintenta una vez indicando
    /// el problema; si vuelve a fallar, devuelve <see cref="AiOutcome.InvalidOutput"/> (AI_INTEGRATION §5).
    /// </summary>
    public static async Task<AiResult<T>> StructuredAsync<T>(
        IAIProvider provider, AiRequest request, string schema, Func<T, string?> validate, CancellationToken cancellationToken)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(validate);
        var attempt = request;
        AiResult<T>? last = null;
        for (var i = 0; i < 2; i++)
        {
            var raw = await provider.GenerateJsonAsync(attempt, schema, cancellationToken);
            if (raw.Outcome != AiOutcome.Succeeded || raw.Value is null)
            {
                return raw.With<T>(null, raw.Outcome, raw.ErrorCode, raw.ErrorMessage);
            }

            var (value, problem) = Parse(raw.Value, validate);
            if (problem is null)
            {
                return raw.With(value, AiOutcome.Succeeded);
            }

            last = raw.With<T>(null, AiOutcome.InvalidOutput, "invalid_output", problem);
            attempt = request with
            {
                Instructions = request.Instructions + $"\n\nTu respuesta anterior no era válida: {problem} Corrígelo y responde de nuevo completa.",
            };
        }

        return last!;
    }

    private static (T? Value, string? Problem) Parse<T>(string json, Func<T, string?> validate)
        where T : class
    {
        try
        {
            var value = JsonSerializer.Deserialize<T>(json, AiSchemas.Json);
            return value is null ? (null, "Respuesta vacía.") : (value, validate(value));
        }
        catch (JsonException ex)
        {
            return (null, $"JSON no válido: {ex.Message}");
        }
    }

    /// <summary>
    /// Une las citas de la verificación con cada afirmación: el texto sigue el formato <c>[C3] VEREDICTO</c>
    /// y cada cita pertenece a la última afirmación marcada antes de ella. Una afirmación sin marcador queda
    /// sin respaldo; un veredicto «respaldado» sin citas lo degrada el dominio.
    /// </summary>
    public static IReadOnlyDictionary<int, ClaimCheck> ParseVerification(IReadOnlyList<AiCitedBlock> blocks, int claimCount)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        var checks = new Dictionary<int, ClaimCheck>();
        var text = new StringBuilder();
        int? current = null;
        foreach (var block in blocks)
        {
            text.Append(block.Text);
            var markers = Marker().Matches(text.ToString());
            if (markers.Count > 0)
            {
                foreach (Match m in markers)
                {
                    var number = int.Parse(m.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture);
                    if (number >= 1 && number <= claimCount && !checks.ContainsKey(number))
                    {
                        checks[number] = new ClaimCheck(Verdict(m.Groups[2].Value), []);
                    }

                    current = number;
                }

                // Lo ya analizado no se vuelve a leer: se conserva solo la cola por si un marcador viene partido.
                var tail = text.ToString()[(markers[^1].Index + markers[^1].Length)..];
                text.Clear().Append(tail);
            }

            if (current is { } c && checks.TryGetValue(c, out var check) && block.Citations.Count > 0)
            {
                checks[c] = check with { Citations = [.. check.Citations, .. block.Citations] };
            }
        }

        return checks;
    }

    private static ClaimSupport Verdict(string word) => word switch
    {
        "RESPALDADA" => ClaimSupport.Supported,
        "PARCIAL" => ClaimSupport.Partial,
        "CONTRADICHA" => ClaimSupport.Contradicted,
        _ => ClaimSupport.Unsupported,
    };

    [GeneratedRegex(@"\[C(\d{1,2})\]\s*(RESPALDADA|PARCIAL|SIN_RESPALDO|CONTRADICHA)", RegexOptions.CultureInvariant)]
    private static partial Regex Marker();
}

public sealed record ClaimCheck(ClaimSupport Support, IReadOnlyList<AiCitation> Citations);
