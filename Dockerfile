# syntax=docker/dockerfile:1

# ---- build: restore and publish with the .NET 5 SDK ----
FROM mcr.microsoft.com/dotnet/sdk:5.0 AS build
WORKDIR /src
# Restore first, using only the project files, so the restore layer is cached.
COPY PopAppApi.sln ./
COPY PopAppApi/API.csproj PopAppApi/
COPY Core/Core.csproj Core/
COPY Database/Database.csproj Database/
RUN dotnet restore PopAppApi/API.csproj
COPY . .
RUN dotnet publish PopAppApi/API.csproj -c Release -o /app/publish --no-restore

# ---- runtime: ASP.NET Core 5 runtime only, no SDK ----
FROM mcr.microsoft.com/dotnet/aspnet:5.0 AS runtime
# Unprivileged app user (the aspnet:5.0 image has none). The app files stay root-owned and read-only to it.
RUN groupadd --gid 1000 app \
    && useradd --uid 1000 --gid app --create-home --shell /usr/sbin/nologin app
WORKDIR /app
# Listen on a non-privileged port so a non-root user can bind it on any container runtime.
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
USER app
ENTRYPOINT ["dotnet", "API.dll"]
