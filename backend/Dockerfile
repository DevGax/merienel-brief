# syntax=docker/dockerfile:1
# Imagen única para API y Worker (ADR-002). Debian (no Alpine) para tener ICU y tzdata:
# las zonas horarias IANA son parte del dominio (reinicio diario por usuario).
FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/MerienelBrief.Domain/MerienelBrief.Domain.csproj src/MerienelBrief.Domain/
COPY src/MerienelBrief.Application/MerienelBrief.Application.csproj src/MerienelBrief.Application/
COPY src/MerienelBrief.Infrastructure/MerienelBrief.Infrastructure.csproj src/MerienelBrief.Infrastructure/
COPY src/MerienelBrief.Api/MerienelBrief.Api.csproj src/MerienelBrief.Api/
COPY src/MerienelBrief.Worker/MerienelBrief.Worker.csproj src/MerienelBrief.Worker/
RUN dotnet restore src/MerienelBrief.Api/MerienelBrief.Api.csproj \
 && dotnet restore src/MerienelBrief.Worker/MerienelBrief.Worker.csproj
COPY src/ src/
RUN dotnet publish src/MerienelBrief.Api/MerienelBrief.Api.csproj -c Release -o /out/api --no-restore \
 && dotnet publish src/MerienelBrief.Worker/MerienelBrief.Worker.csproj -c Release -o /out/worker --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16 AS api
WORKDIR /app
COPY --from=build /out/api ./
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=3s --start-period=20s --retries=5 \
  CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health/live HTTP/1.0\\r\\nHost: localhost\\r\\n\\r\\n' >&3 && head -n1 <&3 | grep -q ' 200 '"]
ENTRYPOINT ["dotnet", "MerienelBrief.Api.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16 AS worker
WORKDIR /app
COPY --from=build /out/worker ./
USER $APP_UID
# El Worker no expone HTTP: WorkerHeartbeat toca este fichero cada 30 s si Quartz corre y PostgreSQL
# responde, y lo borra si no. Sano mientras el fichero exista y tenga menos de 2 minutos.
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
  CMD ["bash", "-c", "f=/tmp/merienel-worker.alive; [ -f \"$f\" ] && [ $(( $(date +%s) - $(stat -c %Y \"$f\") )) -lt 120 ]"]
ENTRYPOINT ["dotnet", "MerienelBrief.Worker.dll"]
