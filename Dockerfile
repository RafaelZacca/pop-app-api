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
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:80
EXPOSE 80
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "API.dll"]
