# Build from the repository root. No database or server is started while building.
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /src
COPY global.json Directory.Build.props ./
COPY Ayarla.Domain/Ayarla.Domain.csproj Ayarla.Domain/
COPY Ayarla.Application/Ayarla.Application.csproj Ayarla.Application/
COPY Ayarla.Infrastructure/Ayarla.Infrastructure.csproj Ayarla.Infrastructure/
COPY Ayarla.WebAPI/Ayarla.WebAPI.csproj Ayarla.WebAPI/
RUN dotnet restore Ayarla.WebAPI/Ayarla.WebAPI.csproj
COPY Ayarla.Domain/ Ayarla.Domain/
COPY Ayarla.Application/ Ayarla.Application/
COPY Ayarla.Infrastructure/ Ayarla.Infrastructure/
COPY Ayarla.WebAPI/ Ayarla.WebAPI/
RUN dotnet publish Ayarla.WebAPI/Ayarla.WebAPI.csproj -c Release --no-restore -o /out /p:UseAppHost=false \
    && rm -f /out/appsettings.Development.json

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS runtime
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0
RUN mkdir -p /var/ayarla/keys && chown -R "$APP_UID:$APP_UID" /var/ayarla
COPY --from=build /out ./
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Ayarla.WebAPI.dll"]
