using MerienelBrief.Domain.Reading;

namespace MerienelBrief.Domain.Tests.Reading;

public sealed class ReadingSessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    private static ReadingSession NewSession() => ReadingSession.Open(
        Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
        ReadingSessionKind.DailyEdition, "tab-1", new DateOnly(2026, 12, 15), Now);

    [Fact]
    public void A_repeated_or_older_sequence_is_rejected()
    {
        var session = NewSession();

        Assert.True(session.TryAcceptSequence(1));
        Assert.False(session.TryAcceptSequence(1));
        Assert.True(session.TryAcceptSequence(3));
        Assert.False(session.TryAcceptSequence(2));
        Assert.Equal(3, session.LastSequence);
    }

    [Fact]
    public void The_client_instance_id_is_trimmed_to_its_maximum_length()
    {
        var session = ReadingSession.Open(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            ReadingSessionKind.DailyEdition, new string('x', 200), new DateOnly(2026, 12, 15), Now);

        Assert.Equal(ReadingSession.ClientInstanceIdMaxLength, session.ClientInstanceId.Length);
    }
}
