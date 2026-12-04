# syntax=docker/dockerfile:1.7-labs
# Build from the repository root: docker build -f src/Host/EnterprisePlatform.Host/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore from the project files only, so the restore layer stays cached while only code changes (COPY --parents keeps
# the folder of each project; it comes from the Dockerfile syntax declared on the first line).
COPY global.json NuGet.config Directory.Build.props Directory.Build.targets Directory.Packages.props .editorconfig ./
COPY --parents src/**/*.csproj ./
RUN dotnet restore src/Host/EnterprisePlatform.Host/EnterprisePlatform.Host.csproj
COPY src/ src/
RUN dotnet publish src/Host/EnterprisePlatform.Host/EnterprisePlatform.Host.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
# The non-root user of the .NET images.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "EnterprisePlatform.Host.dll"]
