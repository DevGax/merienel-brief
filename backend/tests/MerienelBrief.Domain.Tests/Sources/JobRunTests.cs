using MerienelBrief.Domain.Common;
using MerienelBrief.Domain.Jobs;
using Topics = MerienelBrief.Domain.Topics;

namespace MerienelBrief.Domain.Tests.Sources;

public sealed class JobRunTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_run_finishes_once_and_truncates_long_errors()
    {
        var run = JobRun.Start(Guid.CreateVersion7(), JobKind.Ingest, JobTrigger.Schedule, "ingest:2026-12-15T10:00", null, T0);

        run.Finish(JobRunStatus.Failed, 3, 0, new string('x', 5000), null, T0.AddSeconds(5));

        Assert.Equal(JobRun.ErrorMaxLength, run.ErrorSummary.Length);
        Assert.Equal(T0.AddSeconds(5), run.FinishedAt);
        Assert.Equal("run-already-finished", Assert.Throws<DomainException>(() => run.Finish(JobRunStatus.Succeeded, 0, 0, null, null, T0)).Code);
    }

    [Fact]
    public void A_run_cannot_finish_as_running()
    {
        var run = JobRun.Start(Guid.CreateVersion7(), JobKind.Cleanup, JobTrigger.Manual, "manual:1", Guid.CreateVersion7(), T0);

        Assert.Throws<DomainException>(() => run.Finish(JobRunStatus.Running, 0, 0, null, null, T0));
    }
}

public sealed class TopicBacklogItemTests
{
    [Fact]
    public void An_ephemeris_needs_a_real_date_and_a_traceable_reference()
    {
        Assert.Equal("invalid-anniversary", Assert.Throws<DomainException>(() =>
            Topics.TopicBacklogItem.ProposeEphemeris(Guid.CreateVersion7(), "Hecho", 2, 30, 1900, ["https://es.wikipedia.org/wiki/X"], null, null)).Code);
        Assert.Equal("references-required", Assert.Throws<DomainException>(() =>
            Topics.TopicBacklogItem.ProposeEphemeris(Guid.CreateVersion7(), "Hecho", 2, 29, 1900, ["no-url"], null, null)).Code);
    }

    [Fact]
    public void The_fingerprint_is_stable_and_references_are_canonical_and_unique()
    {
        var a = Topics.TopicBacklogItem.ProposeEphemeris(Guid.CreateVersion7(), "Se firma el tratado", 12, 15, 1900,
            ["https://es.wikipedia.org/wiki/Tratado?utm_source=x", "https://es.wikipedia.org/wiki/Tratado"], null, null);
        var b = Topics.TopicBacklogItem.ProposeEphemeris(Guid.CreateVersion7(), "se firma el TRATADO", 12, 15, 1900, ["https://es.wikipedia.org/wiki/Tratado"], null, null);

        Assert.Equal(a.TopicFingerprint, b.TopicFingerprint);
        Assert.Equal(["https://es.wikipedia.org/wiki/Tratado"], a.ReferenceUrls);
        Assert.Equal(Topics.TopicStatus.Proposed, a.Status);
    }
}
