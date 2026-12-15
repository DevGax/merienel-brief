namespace MerienelBrief.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Reloj controlable: solo sustituye <see cref="TimeProvider.GetUtcNow"/>, así que los temporizadores
/// (reintentos de correo, etc.) siguen funcionando con tiempo real. A diferencia de un reloj falso
/// estándar, permite volver atrás: cada prueba fija su propio instante y usa un usuario nuevo.
/// </summary>
public sealed class TestClock : TimeProvider
{
    private readonly Lock _gate = new();
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    public void Set(DateTimeOffset now)
    {
        lock (_gate)
        {
            _now = now.ToUniversalTime();
        }
    }

    public void Advance(TimeSpan delta)
    {
        lock (_gate)
        {
            _now += delta;
        }
    }
}
