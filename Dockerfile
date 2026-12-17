FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY . .
RUN dotnet restore src/Journal.Web/Journal.Web.csproj
RUN dotnet publish src/Journal.Web/Journal.Web.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 10000
ENTRYPOINT ["/bin/sh", "-c", "exec dotnet Journal.Web.dll --urls http://0.0.0.0:${PORT:-10000}"]
