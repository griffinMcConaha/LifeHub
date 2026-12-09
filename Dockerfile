# syntax=docker/dockerfile:1
# Multi-arch: builds natively on the runner and cross-targets linux/arm64 for Oracle Ampere VMs.

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props LifeHub.sln ./
COPY src/LifeHub.Core/LifeHub.Core.csproj src/LifeHub.Core/
COPY src/LifeHub.Infrastructure/LifeHub.Infrastructure.csproj src/LifeHub.Infrastructure/
COPY src/LifeHub.Web/LifeHub.Web.csproj src/LifeHub.Web/
RUN dotnet restore src/LifeHub.Web/LifeHub.Web.csproj -a $TARGETARCH

COPY src/ src/
RUN dotnet publish src/LifeHub.Web/LifeHub.Web.csproj -c Release -a $TARGETARCH --no-restore -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    LifeHub__StoragePath=/data \
    DOTNET_NOLOGO=1
# /data holds covers, photos, data-protection keys and the backup trigger. Mount a volume here.
RUN mkdir -p /data && chown app:app /data
VOLUME /data
COPY --from=build /app ./
USER app
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=40s --retries=3 \
  CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /healthz HTTP/1.0\\r\\nHost: localhost\\r\\n\\r\\n' >&3 && grep -q ok <&3"]
ENTRYPOINT ["dotnet", "LifeHub.Web.dll"]
