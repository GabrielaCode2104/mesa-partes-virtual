using System.Security.Claims;
using MesaPartes.Application.Registro;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authorization;

namespace MesaPartes.Api.Configuracion;

/// <summary>Políticas de autorización del módulo 2 (FR-025, FR-237); las del módulo 1 están en el otro archivo parcial.</summary>
public static partial class Politicas
{
    /// <summary>Mesa de partes con sesión activa.</summary>
    public const string MesaDePartes = "mesa_de_partes";

    /// <summary>Responsable de área con sesión activa.</summary>
    public const string ResponsableDeArea = "responsable_de_area";

    /// <summary>Director con sesión activa.</summary>
    public const string Director = "director";

    /// <summary>Quien gestiona expedientes: mesa de partes, responsable de área o director, con sesión activa.</summary>
    public const string PersonalDeGestion = "personal_de_gestion";

    /// <summary>Administrador de la institución con sesión activa.</summary>
    public const string AdministradorDeInstitucion = "administrador_de_institucion";

    /// <summary>Persona con sesión activa y casilla activa en la institución: la única que puede presentar trámites (FR-207).</summary>
    public const string AdministradoConCasilla = "administrado_con_casilla";
}

/// <summary>Registro de las políticas de autorización del módulo 2.</summary>
public static class AutorizacionDelModuloDos
{
    public static IServiceCollection AgregarAutorizacionDelModuloDos(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        servicios.AddScoped<IAuthorizationHandler, CasillaActivaHandler>();
        servicios.AddAuthorizationBuilder()
            .AddPolicy(Politicas.MesaDePartes, PoliticaDeRoles(Roles.MesaDePartes))
            .AddPolicy(Politicas.ResponsableDeArea, PoliticaDeRoles(Roles.ResponsableDeArea))
            .AddPolicy(Politicas.Director, PoliticaDeRoles(Roles.Director))
            .AddPolicy(Politicas.PersonalDeGestion, PoliticaDeRoles(Roles.MesaDePartes, Roles.ResponsableDeArea, Roles.Director))
            .AddPolicy(Politicas.AdministradorDeInstitucion, PoliticaDeRoles(Roles.AdministradorDeInstitucion))
            .AddPolicy(
                Politicas.AdministradoConCasilla,
                new AuthorizationPolicyBuilder(AutenticacionConfiguracion.Esquema)
                    .RequireAuthenticatedUser()
                    .RequireClaim(AutenticacionConfiguracion.TipoDeEstado, EstadosDeSesion.Activa)
                    .AddRequirements(new CasillaActivaRequirement())
                    .Build());
        return servicios;
    }

    /// <summary>Sesión activa y alguno de los roles; el superadministrador nunca está entre ellos.</summary>
    private static AuthorizationPolicy PoliticaDeRoles(params string[] roles)
        => new AuthorizationPolicyBuilder(AutenticacionConfiguracion.Esquema)
            .RequireAuthenticatedUser()
            .RequireClaim(AutenticacionConfiguracion.TipoDeEstado, EstadosDeSesion.Activa)
            .RequireRole(roles)
            .Build();
}

/// <summary>Exige que la persona de la sesión tenga una casilla activa en la institución de la solicitud.</summary>
public sealed class CasillaActivaRequirement : IAuthorizationRequirement;

/// <summary>
/// Comprueba la casilla en la base de datos (con el filtro de la institución activa): el personal que activó su casilla también
/// puede presentar (FR-010); el superadministrador no tiene casilla ni acceso a este módulo.
/// </summary>
public sealed class CasillaActivaHandler(ICasillas casillas) : AuthorizationHandler<CasillaActivaRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, CasillaActivaRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.User.IsInRole(Roles.Superadministrador)
            || !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId))
        {
            return;
        }

        var casilla = await casillas.ObtenerAsync(usuarioId, CancellationToken.None);
        if (casilla.EsExito && casilla.Valor.Estado == Casilla.EstadoActiva)
        {
            context.Succeed(requirement);
        }
    }
}
