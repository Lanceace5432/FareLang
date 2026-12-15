FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY FareLang/FareLang/FareLang.csproj ./
RUN dotnet restore FareLang.csproj
COPY FareLang/FareLang/ ./
RUN dotnet publish FareLang.csproj -c Release --no-restore -o /app/publish -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish/ ./
USER $APP_UID
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 10000
ENTRYPOINT ["sh", "-c", "exec dotnet FareLang.dll --urls http://0.0.0.0:${PORT:-10000}"]
