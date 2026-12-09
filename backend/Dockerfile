FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore dependencies first for better layer caching
COPY SmartRouteAI.Api/SmartRouteAI.Api.csproj SmartRouteAI.Api/
RUN dotnet restore SmartRouteAI.Api/SmartRouteAI.Api.csproj

# Copy API source and publish
COPY SmartRouteAI.Api/ SmartRouteAI.Api/
RUN dotnet publish SmartRouteAI.Api/SmartRouteAI.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .
RUN mkdir -p /app/ML

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=45s --retries=3 \
    CMD curl -fsS http://localhost:8080/api/health || exit 1

ENTRYPOINT ["dotnet", "SmartRouteAI.Api.dll"]
