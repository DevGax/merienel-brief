using MerienelBrief.Domain.Common;

namespace MerienelBrief.Domain.Articles;

/// <summary>Sección del cuerpo con su ladillo. El texto es Markdown restringido (párrafos, negrita y cursiva).</summary>
public sealed class ArticleSection
{
    public const int HeadingMaxLength = 160;

    private ArticleSection(Guid id, int position, string heading, string bodyMarkdown)
    {
        Id = id;
        Position = position;
        Heading = heading;
        BodyMarkdown = bodyMarkdown;
    }

    public Guid Id { get; private set; }

    public Guid ArticleId { get; private set; }

    public int Position { get; private set; }

    public string Heading { get; private set; }

    public string BodyMarkdown { get; private set; }

    internal static ArticleSection Create(Guid id, int position, string heading, string bodyMarkdown) =>
        new(
            id,
            position,
            Text.Require(heading, HeadingMaxLength, "section_heading"),
            Text.Require(bodyMarkdown, Article.BodyMaxLength, "section_body"));
}
