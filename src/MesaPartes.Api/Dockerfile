# Imagen de la API para Render (T455, enmienda 24, research.md R-227 del módulo 2).
# El contexto es la raíz del repositorio:
#   docker build -f src/MesaPartes.Api/Dockerfile -t mesapartes-api .
# Ningún secreto entra en la imagen: toda la configuración llega por variables de entorno de Render.
# La API escucha en el puerto de la variable PORT que fija Render (T451) y responde /alive como comprobación de salud.

# ---------- Compilación ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilacion
WORKDIR /fuente

# global.json no se copia: fija la versión exacta del SDK del equipo de desarrollo y la imagen trae su propia versión 10.0.
COPY .editorconfig Directory.Build.props Directory.Packages.props ./

# Primero los proyectos, para que la restauración quede en caché mientras no cambien las dependencias.
COPY src/MesaPartes.Domain/MesaPartes.Domain.csproj src/MesaPartes.Domain/
COPY src/MesaPartes.Application/MesaPartes.Application.csproj src/MesaPartes.Application/
COPY src/MesaPartes.Infrastructure/MesaPartes.Infrastructure.csproj src/MesaPartes.Infrastructure/
COPY src/MesaPartes.ServiceDefaults/MesaPartes.ServiceDefaults.csproj src/MesaPartes.ServiceDefaults/
COPY src/MesaPartes.Api/MesaPartes.Api.csproj src/MesaPartes.Api/
RUN dotnet restore src/MesaPartes.Api/MesaPartes.Api.csproj

COPY src/MesaPartes.Domain/ src/MesaPartes.Domain/
COPY src/MesaPartes.Application/ src/MesaPartes.Application/
COPY src/MesaPartes.Infrastructure/ src/MesaPartes.Infrastructure/
COPY src/MesaPartes.ServiceDefaults/ src/MesaPartes.ServiceDefaults/
COPY src/MesaPartes.Api/ src/MesaPartes.Api/
RUN dotnet publish src/MesaPartes.Api/MesaPartes.Api.csproj -c Release -o /publicado --no-restore -p:UseAppHost=false

# ---------- Ejecución ----------
# Debian, con ICU (la globalización no es invariante) y los certificados raíz que necesita SSL Mode=VerifyFull hacia Neon.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production
COPY --from=compilacion /publicado .

# Usuario sin privilegios que trae la imagen.
USER $APP_UID

# Puerto por defecto si no hay PORT (Render siempre lo fija).
EXPOSE 8080
ENTRYPOINT ["dotnet", "MesaPartes.Api.dll"]
