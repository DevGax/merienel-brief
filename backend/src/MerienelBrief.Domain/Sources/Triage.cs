namespace MerienelBrief.Domain.Sources;

internal static class Triage
{
    public static double Clamp(double relevance) =>
        double.IsFinite(relevance) ? Math.Round(Math.Clamp(relevance, 0, 1), 3) : 0;

    public static string Reason(string? reason)
    {
        var text = (reason ?? string.Empty).Trim();
        return text.Length > TriageVerdict.ReasonMaxLength ? text[..TriageVerdict.ReasonMaxLength] : text;
    }
}
