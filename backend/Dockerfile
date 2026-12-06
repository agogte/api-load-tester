# Build
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/LoadTester.Api/LoadTester.Api.csproj src/LoadTester.Api/
RUN dotnet restore src/LoadTester.Api/LoadTester.Api.csproj
COPY src/ src/
RUN dotnet publish src/LoadTester.Api/LoadTester.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# Run
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

# Runs as the non-root "app" user that ships with the image, on port 8080.
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=1
EXPOSE 8080

# Health endpoint for your host's probe: GET /health
ENTRYPOINT ["dotnet", "LoadTester.Api.dll"]
