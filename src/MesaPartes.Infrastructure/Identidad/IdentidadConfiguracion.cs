using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Cuenta;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Registro de la autenticación base (T063, R-04, R-06): Identity solo para contraseña, bloqueo y claves de segundo factor,
/// con el almacén propio, el nombre de usuario como índice ciego del DNI, la política de contraseñas de R-06 (sin reglas de
/// composición) y sin <c>ProtectPersonalData</c> (P016). Requiere que el llamador registre el contexto de EF Core con los
/// interceptores de cifrado, el protector y el calculador de índices, las sesiones, la caché y la auditoría.
/// </summary>
public static class IdentidadConfiguracion
{
    public static IServiceCollection AgregarIdentidad(this IServiceCollection servicios, SeguridadOptions opciones)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(opciones);

        servicios.TryAddSingleton(opciones);
        servicios.TryAddSingleton(_ => new PoliticaDeContrasena(opciones, ListaDeContrasenasComunes.Cargar()));

        servicios.AddIdentityCore<Usuario>(o =>
            {
                o.User.RequireUniqueEmail = false;
                // El nombre de usuario es un índice ciego en base64url; no se transforma.
                o.User.AllowedUserNameCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
                o.Password.RequiredLength = opciones.LongitudMinimaDeContrasena;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequiredUniqueChars = 1;
                o.Lockout.MaxFailedAccessAttempts = opciones.IntentosFallidosParaBloquear;
                o.Lockout.DefaultLockoutTimeSpan = opciones.DuracionDelBloqueo;
            })
            .AddEntityFrameworkStores<MesaPartesDbContext>()
            .AddPasswordValidator<ValidadorDeContrasena>();

        // El almacén propio (cifra la clave del autenticador y guarda los códigos de recuperación como HMAC) reemplaza al de Identity.
        servicios.AddScoped<AlmacenDeUsuarios<MesaPartesDbContext>>();
        servicios.AddScoped<IUserStore<Usuario>>(p => p.GetRequiredService<AlmacenDeUsuarios<MesaPartesDbContext>>());
        servicios.AddScoped<ILookupNormalizer, NormalizadorSinCambios>();

        servicios.TryAddScoped<IProveedorDeRoles, ProveedorDeRoles>();
        servicios.TryAddScoped<Application.Administracion.IInvitaciones, ServicioDeInvitaciones>();
        servicios.TryAddScoped<ServicioDeRegistro>();
        servicios.TryAddScoped<Application.Registro.IRegistroDeAdministrados>(p => p.GetRequiredService<ServicioDeRegistro>());
        servicios.TryAddScoped<Application.Registro.ICasillas>(p => p.GetRequiredService<ServicioDeRegistro>());
        servicios.TryAddScoped<IAutenticacion, ServicioDeAutenticacion>();
        servicios.TryAddScoped<ISegundoFactorDeCuenta, ServicioDeSegundoFactor>();
        servicios.TryAddScoped<AplicadorDeContrasena>();
        servicios.TryAddScoped<VerificadorDeSegundoFactor>();
        servicios.TryAddScoped<IRecuperacionDeContrasena, ServicioDeRecuperacionDeContrasena>();
        servicios.TryAddScoped<ICuenta, ServicioDeCuenta>();
        servicios.TryAddScoped<Application.Administracion.IRestablecimientosDeSegundoFactor, RestablecimientosDeSegundoFactor>();

        // Áreas, personal y búsqueda de administrados (T123).
        servicios.TryAddScoped<Application.Administracion.IAreas, Persistencia.ServicioDeAreas>();
        servicios.TryAddScoped<Application.Administracion.IPersonal, ServicioDePersonal>();
        servicios.TryAddScoped<Application.Administracion.IBusquedaDeAdministrados, ServicioDeBusquedaDeAdministrados>();

        // Configuración de la institución (T124): horario, días inhábiles, calendario para los demás módulos y lista de auditoría.
        servicios.TryAddScoped<Application.Administracion.IHorarioDeAtencion, Persistencia.ServicioDeHorario>();
        servicios.TryAddScoped<Application.Administracion.IDiasInhabiles, Persistencia.ServicioDeDiasInhabiles>();
        servicios.TryAddScoped<Application.Puertos.ICalendarioInstitucional, Persistencia.CalendarioInstitucional>();
        servicios.TryAddScoped<Application.Puertos.IConsultaDeTramitesActivos, Application.Puertos.SinTramitesActivos>();

        // Módulo 2: trámites del TUPA (T228). La consulta real reemplaza a la que no encuentra trámites (FR-264).
        servicios.AddScoped<Application.Puertos.IConsultaDeTramitesActivos, Persistencia.Tramites.ConsultaDeTramitesActivos>();
        servicios.TryAddScoped<Application.Tramites.IRepositorioDeTramites, Persistencia.Tramites.RepositorioDeTramites>();
        servicios.TryAddScoped<Application.Tramites.ITramites, Application.Tramites.GestionDeTramites>();
        servicios.TryAddScoped<Application.Tramites.CargarTupaDeEjemplo>();

        // Módulo 2: presentación y expedientes del administrado (T252).
        servicios.TryAddSingleton<Application.Constancias.IGeneradorDeCodigosDeConstancia, Application.Constancias.GeneradorDeCodigosDeConstanciaAleatorios>();
        servicios.TryAddScoped<Application.Presentacion.IRepositorioDePresentacion, Persistencia.Expedientes.RepositorioDePresentacion>();
        servicios.TryAddScoped<Application.Presentacion.IPresentacion, Application.Presentacion.ServicioDePresentacion>();
        servicios.TryAddScoped<Application.Expedientes.IRepositorioDeExpedientes, Persistencia.Expedientes.RepositorioDeExpedientes>();
        servicios.TryAddScoped<Application.Expedientes.IMisExpedientes, Application.Expedientes.ServicioDeMisExpedientes>();
        servicios.TryAddScoped<Application.Expedientes.IContadoresDeCasilla, Persistencia.Expedientes.ContadoresDeCasillaConsulta>(); // T254
        servicios.TryAddScoped<Application.Auditoria.IConsultaDeAuditoria, Persistencia.ConsultaDeAuditoria>();

        // Módulo 2: gestión del expediente por el personal (T289).
        servicios.TryAddScoped<Application.Gestion.IRepositorioDeGestion, Persistencia.Expedientes.RepositorioDeGestion>();
        servicios.TryAddSingleton<Application.Gestion.IGeneradorDeEntregable, Documentos.GeneradorDeEntregable>(); // T496
        servicios.TryAddScoped<Application.Gestion.IGestion, Application.Gestion.ServicioDeGestion>();
        servicios.TryAddScoped<Application.Expedientes.ISubsanacion, Application.Expedientes.ServicioDeSubsanacion>(); // T288

        // Módulo 2: notificaciones de la casilla (T407, enmienda 20).
        servicios.TryAddScoped<Application.Notificaciones.IRepositorioDeNotificaciones, Persistencia.Expedientes.RepositorioDeNotificaciones>();
        servicios.TryAddScoped<Application.Notificaciones.INotificaciones, Application.Notificaciones.ServicioDeNotificaciones>();

        // Módulo 2: persistencia de los pagos (T272).
        servicios.TryAddScoped<Application.Pagos.IRepositorioDePagos, Persistencia.Pagos.RepositorioDePagos>();
        return servicios;
    }
}
