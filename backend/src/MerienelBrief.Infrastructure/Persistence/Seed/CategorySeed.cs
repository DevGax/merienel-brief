namespace MerienelBrief.Infrastructure.Persistence.Seed;

/// <summary>
/// Las doce categorías iniciales del producto (docs/PRODUCT.md §6). Identificadores fijos para que
/// la migración sea determinista; a partir de aquí se gestionan desde administración.
/// </summary>
internal static class CategorySeed
{
    internal static readonly DateTimeOffset SeededAt = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);

    internal static readonly (int Order, string Slug, string Name, string Description)[] Items =
    [
        (1, "actualidad", "Actualidad y noticias internacionales", "Lo que está pasando en el mundo, explicado con contexto."),
        (2, "politica-economia", "Política y economía", "Instituciones, decisiones y cifras que dan forma a nuestras sociedades."),
        (3, "historia", "Historia y civilizaciones", "Pueblos, imperios y momentos que explican el presente."),
        (4, "tecnologia-ia", "Tecnología e inteligencia artificial", "Cómo funcionan las herramientas que transforman nuestra vida."),
        (5, "ciencia", "Ciencia y descubrimientos", "Hallazgos, experimentos y las preguntas que siguen abiertas."),
        (6, "psicologia", "Psicología y comportamiento humano", "Por qué pensamos, sentimos y decidimos como lo hacemos."),
        (7, "geografia-culturas", "Geografía y culturas", "Lugares, paisajes y formas de vivir de todo el planeta."),
        (8, "filosofia", "Filosofía y pensamiento crítico", "Ideas para pensar mejor y con más libertad."),
        (9, "naturaleza", "Naturaleza y animales", "La vida en la Tierra, de lo microscópico a lo inmenso."),
        (10, "salud", "Salud y bienestar", "El cuerpo, la mente y los hábitos, con rigor y sin alarmismo."),
        (11, "arte-cultura", "Arte, literatura y cultura", "Obras, autores y movimientos que merecen conocerse."),
        (12, "curiosidades", "Curiosidades y conocimientos generales", "Lo sorprendente, lo inesperado y lo que merece saberse."),
    ];

    internal static Guid IdFor(int order) => new($"0193c3a0-0000-7000-8000-0000000002{order:D2}");
}
