using System.Linq.Expressions;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// <c>DbContext</c> base de la aplicación (T030). Aplica al final del modelo, en este orden: (1) filtro global de
/// consultas por <c>institucion_id</c> a toda entidad que implementa <see cref="IPerteneceAInstitucion"/>, (2) claves
/// primarias UUID v7 generadas por la aplicación con la hora del <see cref="IReloj"/>, y (3) nombres en
/// <c>snake_case</c>. Las entidades se agregan en <see cref="ConfigurarEntidades"/> para que el modelo siempre
/// termine con estas reglas. El filtro lee la institución del <see cref="IContextoDeInstitucion"/>, que falla
/// cerrado: sin institución fijada la consulta lanza excepción, nunca devuelve filas de otra institución.
/// Es la primera capa del aislamiento; la segunda es la política RLS de PostgreSQL (T031).
/// </summary>
public class MesaPartesDbContext : DbContext
{
    public MesaPartesDbContext(
        DbContextOptions<MesaPartesDbContext> opciones,
        IContextoDeInstitucion contexto,
        IReloj reloj,
        IProtectorDeDatos? protector = null,
        CalculadorDeIndiceCiego? indices = null)
        : this((DbContextOptions)opciones, contexto, reloj, protector, indices)
    {
    }

    protected MesaPartesDbContext(
        DbContextOptions opciones,
        IContextoDeInstitucion contexto,
        IReloj reloj,
        IProtectorDeDatos? protector = null,
        CalculadorDeIndiceCiego? indices = null)
        : base(opciones)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(reloj);
        Contexto = contexto;
        Reloj = reloj;
        Protector = protector;
        Indices = indices;
    }

    /// <summary>
    /// Protector de datos de la solicitud (T043): los interceptores de cifrado, que son singletons, lo toman del
    /// contexto en uso para cifrar y descifrar con la institución de esa solicitud. Es <c>null</c> en los contextos que no
    /// manejan datos personales cifrados.
    /// </summary>
    public IProtectorDeDatos? Protector { get; }

    /// <summary>Calculador de índices ciegos de la solicitud (T043), tomado del contexto por el interceptor de índices.</summary>
    public CalculadorDeIndiceCiego? Indices { get; }

    /// <summary>Contexto de institución de la solicitud; lo leen el filtro global y el interceptor de conexión.</summary>
    public IContextoDeInstitucion Contexto { get; }

    /// <summary>Reloj del contexto, usado por el generador de identificadores UUID v7.</summary>
    public IReloj Reloj { get; }

    /// <summary>
    /// Institución del filtro global. Lo leen las consultas de EF Core en cada ejecución; lanza excepción si no hay
    /// institución fijada o si el ámbito es de plataforma (falla cerrado). No usar desde el código de negocio.
    /// </summary>
    public Guid InstitucionActual => Contexto.InstitucionId;

    /// <summary>
    /// Institución con la que se filtran las entidades de institución opcional (usuarios, sesiones y mensajes): la del
    /// contexto, o <c>null</c> en el ámbito de plataforma. Falla cerrado como <see cref="InstitucionActual"/>:
    /// sin institución fijada ni ámbito de plataforma lanza excepción. No usar desde el código de negocio.
    /// </summary>
    public Guid? InstitucionDeUsuarios => Contexto.EsPlataforma ? null : Contexto.InstitucionId;

    /// <summary>
    /// Verdadero solo en el ámbito de plataforma; lo lee el filtro de las entidades <see cref="IDePlataforma"/>. Falla cerrado:
    /// en una institución, o sin contexto fijado, lanza excepción en vez de devolver o filtrar filas (T065, P026).
    /// </summary>
    public bool SoloPlataforma => Contexto.EsPlataforma
        ? true
        : throw new InvalidOperationException("Esta entidad solo existe en el ámbito de plataforma.");

    /// <summary>Agrega las entidades y sus configuraciones; se llama antes de aplicar las reglas comunes.</summary>
    protected virtual void ConfigurarEntidades(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MesaPartesDbContext).Assembly);
    }

    protected sealed override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ConfigurarEntidades(modelBuilder);
        AplicarFiltroPorInstitucion(modelBuilder);
        AplicarFiltroDeInstitucionOpcional(modelBuilder);
        AplicarFiltroDeTokens(modelBuilder);
        AplicarFiltroDePlataforma(modelBuilder);
        AplicarUuidV7(modelBuilder);
        AplicarSnakeCase(modelBuilder);
    }

    private void AplicarFiltroPorInstitucion(ModelBuilder modelBuilder)
    {
        foreach (var tipo in modelBuilder.Model.GetEntityTypes()
                     .Where(t => t.BaseType is null && typeof(IPerteneceAInstitucion).IsAssignableFrom(t.ClrType))
                     .Select(t => t.ClrType)
                     .ToList())
        {
            var entidad = Expression.Parameter(tipo, "e");
            var deLaEntidad = Expression.Property(
                Expression.Convert(entidad, typeof(IPerteneceAInstitucion)), nameof(IPerteneceAInstitucion.InstitucionId));
            var delContexto = Expression.Property(Expression.Constant(this, GetType()), nameof(InstitucionActual));
            var filtro = Expression.Lambda(Expression.Equal(deLaEntidad, delContexto), entidad);
            modelBuilder.Entity(tipo).HasQueryFilter(filtro);
        }
    }

    /// <summary>
    /// Filtro global de las entidades con institución opcional (<see cref="IConInstitucionOpcional"/>: usuarios,
    /// sesiones y mensajes salientes): no usan el filtro de <see cref="IPerteneceAInstitucion"/>. En una institución
    /// solo ven sus filas; en el ámbito de plataforma solo las de institución nula (<c>institucion_id IS NULL</c>).
    /// </summary>
    private void AplicarFiltroDeInstitucionOpcional(ModelBuilder modelBuilder)
    {
        foreach (var tipo in modelBuilder.Model.GetEntityTypes()
                     .Where(t => t.BaseType is null && typeof(IConInstitucionOpcional).IsAssignableFrom(t.ClrType))
                     .Select(t => t.ClrType)
                     .ToList())
        {
            var entidad = Expression.Parameter(tipo, "e");
            var deLaEntidad = Expression.Property(
                Expression.Convert(entidad, typeof(IConInstitucionOpcional)), nameof(IConInstitucionOpcional.InstitucionId));
            var delContexto = Expression.Property(Expression.Constant(this, GetType()), nameof(InstitucionDeUsuarios));
            var filtro = Expression.Lambda(Expression.Equal(deLaEntidad, delContexto), entidad);
            modelBuilder.Entity(tipo).HasQueryFilter(filtro);
        }
    }

    /// <summary>
    /// Filtro global de <c>tokens_usuario</c> (<c>IdentityUserToken</c>), que no tiene <c>institucion_id</c>: solo se ven
    /// los tokens de un usuario visible para el contexto (de la institución, o de plataforma). Falla cerrado como los
    /// demás filtros. Segunda capa: la política RLS por usuario dueño (<c>data-model.md</c>, P023).
    /// </summary>
    private void AplicarFiltroDeTokens(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<IdentityUserToken<Guid>>().HasQueryFilter(
            t => Set<Usuario>().Any(u => u.Id == t.UserId && u.InstitucionId == InstitucionDeUsuarios));
    }

    /// <summary>Filtro de las entidades de plataforma: solo se consultan con el ámbito de plataforma declarado.</summary>
    private void AplicarFiltroDePlataforma(ModelBuilder modelBuilder)
    {
        foreach (var tipo in modelBuilder.Model.GetEntityTypes()
                     .Where(t => t.BaseType is null && typeof(IDePlataforma).IsAssignableFrom(t.ClrType))
                     .Select(t => t.ClrType)
                     .ToList())
        {
            var entidad = Expression.Parameter(tipo, "e");
            var cuerpo = Expression.Property(Expression.Constant(this, GetType()), nameof(SoloPlataforma));
            modelBuilder.Entity(tipo).HasQueryFilter(Expression.Lambda(cuerpo, entidad));
        }
    }

    private static void AplicarUuidV7(ModelBuilder modelBuilder)
    {
        foreach (var entidad in modelBuilder.Model.GetEntityTypes())
        {
            var clave = entidad.FindPrimaryKey();
            if (clave is null || clave.Properties.Count != 1)
            {
                continue;
            }

            var propiedad = clave.Properties[0];
            // Una clave declarada explícitamente sin generación (las entidades del módulo 2, que reciben su Id en Domain) se
            // respeta: así EF agrega como nuevos los requisitos y pasos que reemplazan a otros al editar un trámite (T250).
            var sinGeneracionDeclarada = propiedad.ValueGenerated == ValueGenerated.Never
                && propiedad is IConventionProperty convencion
                && convencion.GetValueGeneratedConfigurationSource() == ConfigurationSource.Explicit;
            if (propiedad.ClrType == typeof(Guid) && !propiedad.IsForeignKey() && !sinGeneracionDeclarada)
            {
                propiedad.ValueGenerated = ValueGenerated.OnAdd;
                propiedad.SetValueGeneratorFactory((_, _) => new GeneradorUuidV7());
            }
        }
    }

    private static void AplicarSnakeCase(ModelBuilder modelBuilder)
    {
        foreach (var entidad in modelBuilder.Model.GetEntityTypes())
        {
            var tabla = entidad.GetTableName();
            if (tabla is null)
            {
                continue; // entidad sin tabla propia (por ejemplo, mapeada a la tabla de su tipo base)
            }

            entidad.SetTableName(NombresSnakeCase.Convertir(tabla));

            foreach (var propiedad in entidad.GetProperties())
            {
                var columna = propiedad.GetColumnName();
                if (columna is not null)
                {
                    propiedad.SetColumnName(NombresSnakeCase.Convertir(columna));
                }
            }

            foreach (var clave in entidad.GetKeys())
            {
                var nombreDeClave = clave.GetName();
                if (nombreDeClave is not null)
                {
                    clave.SetName(NombresSnakeCase.Convertir(nombreDeClave));
                }
            }

            foreach (var relacion in entidad.GetForeignKeys())
            {
                var nombreDeRelacion = relacion.GetConstraintName();
                if (nombreDeRelacion is not null)
                {
                    relacion.SetConstraintName(NombresSnakeCase.Convertir(nombreDeRelacion));
                }
            }

            foreach (var indice in entidad.GetIndexes())
            {
                var nombre = indice.GetDatabaseName();
                if (nombre is not null)
                {
                    indice.SetDatabaseName(NombresSnakeCase.Convertir(nombre));
                }
            }
        }
    }
}
