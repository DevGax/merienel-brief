using MerienelBrief.Application.Common;
using Microsoft.Extensions.Options;

namespace MerienelBrief.Infrastructure.Persistence;

internal sealed class EditorialCalendar(IOptions<EditorialOptions> options, TimeProvider clock) : IEditorialCalendar
{
    public TimeZoneInfo TimeZone => TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone);

    public DateOnly Today() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZone).DateTime);
}
