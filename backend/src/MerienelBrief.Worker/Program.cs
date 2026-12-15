using MerienelBrief.Application;
using MerienelBrief.Infrastructure;
using Serilog;

// Host del pipeline editorial. En M1 solo compone las dependencias compartidas;
// Quartz.NET y los jobs llegan en el hito M5 (docs/ROADMAP.md).
Log.Logger = new LoggerConfiguration().WriteTo.Console(formatProvider: System.Globalization.CultureInfo.InvariantCulture).CreateBootstrapLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);
    builder.Services.AddSerilog((services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);

    await builder.Build().RunAsync();
    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "El Worker terminó de forma inesperada");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}
