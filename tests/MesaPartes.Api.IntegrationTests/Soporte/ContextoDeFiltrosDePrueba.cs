using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Api.IntegrationTests.Soporte;

/// <summary>Entidad de prueba que pertenece a una institución (recibe el filtro global).</summary>
public class DocumentoDePrueba : IPerteneceAInstitucion
{
    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    public string Titulo { get; set; } = string.Empty;

    public DateTimeOffset CreadoEn { get; set; }
}

/// <summary>Entidad de prueba de plataforma, sin institución (no recibe filtro).</summary>
public class ParametroDePrueba
{
    public Guid Id { get; set; }

    public string NombreDelParametro { get; set; } = string.Empty;
}

/// <summary>
/// Contexto de prueba que deriva del <see cref="MesaPartesDbContext"/> base con dos entidades propias, para
/// comprobar el filtro global, el UUID v7 y el snake_case sin depender de las entidades reales (T033 a T037).
/// </summary>
public sealed class ContextoDeFiltrosDePrueba(
    DbContextOptions<ContextoDeFiltrosDePrueba> opciones, IContextoDeInstitucion contexto, IReloj reloj)
    : MesaPartesDbContext(opciones, contexto, reloj)
{
    public DbSet<DocumentoDePrueba> Documentos => Set<DocumentoDePrueba>();

    public DbSet<ParametroDePrueba> Parametros => Set<ParametroDePrueba>();
}
