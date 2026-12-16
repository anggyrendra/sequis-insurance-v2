# syntax=docker/dockerfile:1

# ---------------------------------------------------------------------------
# Stage 1 - build & publish
# ---------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy the project files first so that `dotnet restore` is cached independently
# of the source code. Rebuilding after a code change then skips the restore step.
COPY Sequis.Insurance.sln ./
COPY src/Sequis.Insurance.Domain/Sequis.Insurance.Domain.csproj src/Sequis.Insurance.Domain/
COPY src/Sequis.Insurance.Application/Sequis.Insurance.Application.csproj src/Sequis.Insurance.Application/
COPY src/Sequis.Insurance.Infrastructure/Sequis.Insurance.Infrastructure.csproj src/Sequis.Insurance.Infrastructure/
COPY src/Sequis.Insurance.Api/Sequis.Insurance.Api.csproj src/Sequis.Insurance.Api/
COPY tests/Sequis.Insurance.UnitTests/Sequis.Insurance.UnitTests.csproj tests/Sequis.Insurance.UnitTests/
COPY tests/Sequis.Insurance.IntegrationTests/Sequis.Insurance.IntegrationTests.csproj tests/Sequis.Insurance.IntegrationTests/

RUN dotnet restore src/Sequis.Insurance.Api/Sequis.Insurance.Api.csproj

# Copy the remaining sources and publish the API.
COPY src/ src/
RUN dotnet publish src/Sequis.Insurance.Api/Sequis.Insurance.Api.csproj \
        -c Release \
        -o /app/publish \
        --no-restore \
        /p:UseAppHost=false

# ---------------------------------------------------------------------------
# Stage 2 - runtime
# ---------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# Run as the non-root user that ships with the ASP.NET Core images.
USER $APP_UID

COPY --from=build /app/publish ./

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
    CMD ["/bin/sh", "-c", "wget --no-verbose --tries=1 --spider http://localhost:8080/health || exit 1"]

ENTRYPOINT ["dotnet", "Sequis.Insurance.Api.dll"]
