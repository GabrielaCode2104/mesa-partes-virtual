using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Instituciones;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Almacenamiento;
using MesaPartes.Infrastructure.Cache;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Mensajeria;
using MesaPartes.Infrastructure.Pagos;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Plazos;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Infrastructure;

/// <summary>
/// Composición de Infrastructure (T066): registra persistencia, cifrado, caché, sesiones, identidad, códigos, auditoría y
/// mensajería con lo que T030 a T063 dejaron sin cablear. Falla al arrancar, con el nombre de la configuración que falta pero
/// nunca su valor, si falta algo crítico: una clave maestra ausente no se descubre en la primera solicitud.
/// </summary>
/// <remarks>
/// Nombres de configuración (User Secrets, variables de entorno o Key Vault; nunca en el repositorio):
/// <c>ConnectionStrings:Aplicacion</c> (rol <c>mpv_app</c>; en desarrollo la inyecta el AppHost, T142; nunca la del superusuario),
/// <c>ConnectionStrings:Cifrado</c> (rol <c>mpv_cifrado</c>), <c>ConnectionStrings:Hangfire</c> (rol <c>mpv_hangfire</c>,
/// opcional), <c>ConnectionStrings:Redis</c> (opcional), <c>Auditoria:ClaveHuella</c> y la clave maestra, que elige
/// <see cref="SeleccionDeProveedorDeClaves"/> (T047): <c>Cifrado:ClaveMaestraLocal</c> en desarrollo y Key Vault fuera de él. La
/// conexión debe ser directa a PostgreSQL, no al pooler de transacciones (T039). Las secciones <c>Seguridad</c> y
/// <c>Plataforma</c> ajustan los parámetros de R-06 y los enlaces.
/// </remarks>
public static class InfraestructuraConfiguracion
{
    private static readonly InterceptorDeConexion InterceptorDeConexionCompartido = new();
    private static readonly InterceptorDeCifradoDeColumnas InterceptorDeCifradoCompartido = new();
    private static readonly InterceptorDeIndicesCiegos InterceptorDeIndicesCompartido = new();

    /// <summary>
    /// Registra Infrastructure. El llamador (Api) debe registrar antes <see cref="IContextoDeInstitucion"/> e
    /// <see cref="IFijadorDeContexto"/>, que viven en la capa de solicitudes.
    /// </summary>
    public static IServiceCollection AgregarInfraestructura(
        this IServiceCollection servicios, IConfiguration configuracion, bool esDesarrollo, string entorno)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        // T450 (enmienda 24, R-227): fuera de desarrollo, ninguna conexión a un PostgreSQL remoto sin TLS obligatorio. Va antes
        // que todo lo demás, como la clave maestra: las dos fallan cerradas al arrancar.
        if (!esDesarrollo)
        {
            foreach (var nombre in new[] { "Aplicacion", "Cifrado", "Hangfire" })
            {
                if (configuracion.GetConnectionString(nombre) is { } cadena && !string.IsNullOrWhiteSpace(cadena))
                {
                    ExigenciaDeTls.Verificar(cadena, $"ConnectionStrings:{nombre}");
                }
            }
        }

        // T047: primero la clave maestra, para que fuera de desarrollo la falta de Key Vault detenga el arranque (falla cerrada)
        // antes de cualquier otra cosa; nunca se recurre a la clave local.
        var envoltura = SeleccionDeProveedorDeClaves.Crear(configuracion, esDesarrollo);
        // T142: sin respaldo en ConnectionStrings:mesapartes (en Aspire es el superusuario de PostgreSQL, que se salta RLS): la
        // API solo usa las cadenas de sus roles, y ninguna puede ser la del superusuario.
        var cadenaDeLaAplicacion = SinSuperusuario(
            Requerida(configuracion.GetConnectionString("Aplicacion"), "ConnectionStrings:Aplicacion"), "ConnectionStrings:Aplicacion");
        var cadenaDeCifrado = SinSuperusuario(
            Requerida(configuracion.GetConnectionString("Cifrado"), "ConnectionStrings:Cifrado"), "ConnectionStrings:Cifrado");
        var claveDeHuella = LeerClave(configuracion, "Auditoria:ClaveHuella");
        var dominioBase = Requerida(configuracion["Plataforma:DominioBase"], "Plataforma:DominioBase");
        var seguridad = configuracion.GetSection("Seguridad").Get<SeguridadOptions>() ?? new SeguridadOptions();
        var cadenaDeHangfire = configuracion.GetConnectionString("Hangfire");
        if (!string.IsNullOrWhiteSpace(cadenaDeHangfire))
        {
            SinSuperusuario(cadenaDeHangfire, "ConnectionStrings:Hangfire");
        }

        // Persistencia y cifrado (T030, T042, T043): los interceptores son singletons por la regla de EF Core.
        servicios.AddSingleton<IReloj, RelojDelSistema>();
        servicios.AddSingleton(NpgsqlDataSource.Create(cadenaDeLaAplicacion));
        servicios.AddSingleton<IResolutorDeInstitucion, ResolutorDeInstitucion>();
        // Una sola instancia por proceso: EF Core crea un proveedor interno por cada instancia distinta de interceptor y avisa
        // (como error) al pasar de 20; las pruebas arrancan muchas veces la API en el mismo proceso.
        servicios.AddSingleton(InterceptorDeConexionCompartido);
        servicios.AddSingleton(InterceptorDeCifradoCompartido);
        servicios.AddSingleton(InterceptorDeIndicesCompartido);
        servicios.AddDbContext<MesaPartesDbContext>((proveedor, opciones) => opciones
            .UseNpgsql(cadenaDeLaAplicacion)
            .AddInterceptors(InterceptorDeConexionCompartido, InterceptorDeCifradoCompartido, InterceptorDeIndicesCompartido));
        servicios.AddPooledDbContextFactory<ClavesDbContext>(opciones => opciones.UseNpgsql(cadenaDeCifrado));
        servicios.AddSingleton<IEnvolturaDeClaveMaestra>(envoltura);
        servicios.AddSingleton<IRepositorioDeClaves, RepositorioDeClaves>();
        servicios.AddSingleton<IProveedorDeClaves, ProveedorDeClavesDeInstitucion>();
        servicios.AddScoped<ProtectorDeDatos>();
        servicios.AddScoped<IProtectorDeDatos>(p => p.GetRequiredService<ProtectorDeDatos>());
        servicios.AddScoped<CalculadorDeIndiceCiego>();

        // Auditoría, caché, sesiones, identidad y códigos de verificación.
        servicios.AddSingleton(new HuellaDeOrigen(claveDeHuella));
        servicios.AddScoped<IRegistroDeAuditoria, RegistroDeAuditoria>();
        servicios.AgregarCacheDeInstitucion(configuracion.GetConnectionString("Redis"), entorno);
        servicios.AgregarSesiones(seguridad);
        servicios.AgregarIdentidad(seguridad);
        // T082: casos de uso de plataforma sobre las instituciones y sus adaptadores.
        servicios.AddScoped<IRepositorioDeInstituciones, RepositorioDeInstituciones>();
        servicios.AddScoped<IInvitadorDelPrimerAdministrador, InvitadorDelPrimerAdministrador>();
        servicios.AddScoped<IRevocadorDeSesionesDeInstitucion, RevocadorDeSesionesDeInstitucion>();
        servicios.AddScoped<IInstituciones, MesaPartes.Application.Instituciones.ServicioDeInstituciones>();
        servicios.AgregarCodigosDeVerificacion(seguridad);
        servicios.AddSingleton<IConstructorDeEnlaces>(_ => new ConstructorDeEnlaces(
            dominioBase,
            configuracion["Plataforma:Esquema"] ?? "https",
            configuracion.GetValue<int?>("Plataforma:Puerto")));

        // Mensajería y trabajos en segundo plano.
        var hayServidorDeTrabajos = !string.IsNullOrWhiteSpace(cadenaDeHangfire);
        servicios.AgregarAlmacenDeLogotipos(configuracion, dominioBase, esDesarrollo, hayServidorDeTrabajos);
        servicios.AgregarAlmacenDeDocumentos(configuracion, esDesarrollo); // T250: documentos adjuntos cifrados
        servicios.AgregarPagos(configuracion, entorno); // T271: Mercado Pago real o simulado según MercadoPago:Modo y el entorno
        servicios.AgregarRecalculoDePlazos(entorno); // T361: recálculo de los plazos guardados al arrancar (FR-276)
        // T470 (enmienda 30, R-232): el canal SMS se lee en todos los entornos y un valor inválido detiene el arranque.
        servicios.AddSingleton(EnviadoresReales.LeerCanalSms(configuracion));
        // T102 (enmienda 25, R-228): falsos solo en Development y Testing; en otro entorno, Resend y Twilio con falla cerrada.
        var usarAdaptadoresFalsos = EnviadoresReales.UsaAdaptadoresFalsos(configuracion, entorno);
        servicios.AgregarMensajeria(usarAdaptadoresFalsos, registrarPublicadorDeHangfire: hayServidorDeTrabajos);
        if (!usarAdaptadoresFalsos)
        {
            servicios.AgregarEnviadoresReales(configuracion);
        }
        if (hayServidorDeTrabajos)
        {
            servicios.AgregarTareasEnSegundoPlano(cadenaDeHangfire!, iniciarServidor: true);
        }
        else
        {
            servicios.AddSingleton<IPublicadorDeEnvios, PublicadorDeEnviosInactivo>();
        }

        return servicios;
    }

    /// <summary>
    /// Rechaza una cadena que usa el superusuario <c>postgres</c>: un superusuario se salta RLS (R-02) y la API nunca debe
    /// conectarse así, ni en desarrollo. El mensaje nombra la configuración, no su valor.
    /// </summary>
    private static string SinSuperusuario(string cadena, string nombre)
        => string.Equals(new NpgsqlConnectionStringBuilder(cadena).Username, "postgres", StringComparison.OrdinalIgnoreCase)
            ? throw new InvalidOperationException(
                $"La configuración {nombre} usa el superusuario postgres; la aplicación debe conectarse con el rol que le corresponde (mpv_app, mpv_cifrado o mpv_hangfire), porque un superusuario se salta RLS.")
            : cadena;

    private static string Requerida(string? valor, string nombre)
        => string.IsNullOrWhiteSpace(valor)
            ? throw new InvalidOperationException($"Falta la configuración {nombre}; la API no puede arrancar sin ella.")
            : valor;

    private static byte[] LeerClave(IConfiguration configuracion, string nombre)
    {
        var texto = Requerida(configuracion[nombre], nombre);
        var buffer = new byte[64];
        return Convert.TryFromBase64String(texto, buffer, out var escritos) && escritos >= 32
            ? buffer[..escritos]
            : throw new InvalidOperationException($"La configuración {nombre} debe ser una clave de al menos 256 bits en base64.");
    }
}
