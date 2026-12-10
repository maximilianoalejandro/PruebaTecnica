# =============================================================================
# Imagen de la API. Build en dos etapas: se compila con el SDK y se ejecuta con
# el runtime de ASP.NET, que es mas liviano y no incluye el compilador.
#
#   docker build -t prueba-tecnica-api .
#
# Las direcciones de Oracle, RabbitMQ y Zendesk se pasan por variables de entorno
# al ejecutar (ver README, seccion "Ejecutar con Docker").
# =============================================================================

# --- Etapa 1: compilar y publicar --------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Primero solo el .csproj: si las dependencias no cambian, Docker reutiliza la capa
# del restore y las siguientes compilaciones son mas rapidas.
COPY src/PruebaTecnica.Api/PruebaTecnica.Api.csproj src/PruebaTecnica.Api/
RUN dotnet restore src/PruebaTecnica.Api/PruebaTecnica.Api.csproj

COPY src/PruebaTecnica.Api/ src/PruebaTecnica.Api/
RUN dotnet publish src/PruebaTecnica.Api/PruebaTecnica.Api.csproj \
        --configuration Release \
        --no-restore \
        --output /app/publish \
        /p:UseAppHost=false

# --- Etapa 2: imagen final ---------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# La imagen de .NET 8 escucha en el puerto 8080 por defecto.
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /app/publish .

# Usuario sin privilegios que trae la imagen base, en vez de root.
USER $APP_UID

ENTRYPOINT ["dotnet", "PruebaTecnica.Api.dll"]
