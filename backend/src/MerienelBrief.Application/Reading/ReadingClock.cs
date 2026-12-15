using MerienelBrief.Application.Abstractions;
using MerienelBrief.Domain.Reading;
using Microsoft.EntityFrameworkCore;

namespace MerienelBrief.Application.Reading;

/// <summary>
/// Acceso al consumo diario. Las escrituras bloquean la fila <c>(usuario, día)</c> con <c>FOR UPDATE</c>
/// dentro de la transacción del llamante: todos los latidos de un usuario se serializan, así que el
/// crédito siempre se calcula sobre el último estado (ADR-023).
/// </summary>
public sealed class ReadingClock(IAppDbContext db, IUserTimeZones timeZones, TimeProvider clock)
{
    public DateTimeOffset Now() => clock.GetUtcNow();

    public async Task<(DateOnly UsageDate, DateTimeOffset ResetsAt)> TodayAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var schedule = await timeZones.GetAsync(userId, cancellationToken);
        return (UsageCalendar.UsageDate(schedule, now), UsageCalendar.NextReset(schedule, now));
    }

    /// <summary>Lectura sin bloqueo: para mostrar el estado y decidir si se sirve un cuerpo.</summary>
    public async Task<ReadingStatusDto> StatusAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = Now();
        var (date, resetsAt) = await TodayAsync(userId, now, cancellationToken);
        var usage = await db.DailyUsage.AsNoTracking()
            .SingleOrDefaultAsync(u => u.UserId == userId && u.UsageDate == date, cancellationToken)
            ?? DailyUsage.Start(userId, date);
        return ToStatus(usage, null, now, resetsAt);
    }

    /// <summary>Crea la fila del día si no existe y la bloquea hasta el final de la transacción en curso.</summary>
    public async Task<DailyUsage> LockAsync(Guid userId, DateOnly date, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO app.daily_usage (user_id, usage_date, consumed_seconds) VALUES ({userId}, {date}, 0) ON CONFLICT (user_id, usage_date) DO NOTHING",
            cancellationToken);

        // Sin operadores LINQ encima: EF envía el SQL tal cual, con su FOR UPDATE.
        var rows = await db.DailyUsage
            .FromSql($"SELECT * FROM app.daily_usage WHERE user_id = {userId} AND usage_date = {date} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return rows.Single();
    }

    public static ReadingStatusDto ToStatus(DailyUsage usage, Guid? sessionId, DateTimeOffset now, DateTimeOffset resetsAt)
    {
        ArgumentNullException.ThrowIfNull(usage);
        return new ReadingStatusDto(
            usage.RemainingSeconds, usage.ConsumedSeconds, usage.StateFor(sessionId, now), usage.UsageDate, resetsAt, now);
    }
}
