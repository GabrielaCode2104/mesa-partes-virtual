using MesaPartes.Application.Administracion;
using MesaPartes.Application.Instituciones;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Mensajeria;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Adaptador de <see cref="IInvitadorDelPrimerAdministrador"/> (T082, T080, FR-001, FR-026). El superadministrador actúa en el
/// contexto de plataforma, que no puede escribir en <c>invitaciones</c>: los nombres y el correo se cifran con la clave de la
/// institución en un ámbito aparte con ese contexto fijado, y la fila se deja con la función <c>SECURITY DEFINER</c>
/// <c>invitar_primer_administrador</c>, que no devuelve nada. El correo con el enlace de activación se encola en la misma
/// transacción. El token en claro existe solo aquí y en el correo; la respuesta al superadministrador no lo lleva.
/// </summary>
public sealed class InvitadorDelPrimerAdministrador(
    MesaPartesDbContext db,
    IServiceScopeFactory ambitos,
    IBandejaDeSalida bandeja,
    IConstructorDeEnlaces enlaces,
    IReloj reloj) : IInvitadorDelPrimerAdministrador
{
    public async Task<Resultado> InvitarAsync(
        Guid institucionId, string subdominio, string nombreDeInstitucion, NuevoAdministrador administrador, Guid creadaPor,
        CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(administrador);

        var invitacionId = Guid.CreateVersion7();
        var token = ReglasDeInvitaciones.GenerarToken();
        byte[] nombresCifrados;
        byte[] correoCifrado;
        string correoIdx;
        await using (var ambito = ambitos.CreateAsyncScope())
        {
            // Un ámbito propio: el cifrado y el índice ciego usan la institución del contexto, no el de plataforma de la solicitud.
            ambito.ServiceProvider.GetRequiredService<IFijadorDeContexto>().FijarInstitucion(institucionId);
            var protector = ambito.ServiceProvider.GetRequiredService<IProtectorDeDatos>();
            nombresCifrados = protector.Cifrar(administrador.Nombres, "invitaciones", "nombres", invitacionId);
            correoCifrado = protector.Cifrar(administrador.Correo, "invitaciones", "correo", invitacionId);
            correoIdx = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>().DeCorreo(administrador.Correo);
        }

        var ahora = reloj.AhoraUtc;
        var expira = ahora + ReglasDeInvitaciones.Vigencia;
        var hash = ReglasDeInvitaciones.HashDelToken(token);
        await using var transaccion = await db.Database.BeginTransactionAsync(cancelacion);
        try
        {
            // También invalida las invitaciones anteriores de administrador sin usar (reenvío, T143).
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                SELECT invitar_primer_administrador({invitacionId}, {institucionId}, {creadaPor}, {nombresCifrados}, {correoCifrado}, {correoIdx}, {hash}, {expira}, {ahora})
                """,
                cancelacion);
        }
        catch (PostgresException excepcion) when (excepcion.MessageText.StartsWith("administrador_existente", StringComparison.Ordinal))
        {
            // La transacción se revierte al salir; no queda ninguna invitación ni mensaje.
            return Resultado.Fallo(ErrorDeDominio.Conflicto("institucion_con_administrador", "La institución ya tiene un administrador."));
        }

        bandeja.Encolar(
            CanalDeMensaje.Correo,
            PlantillasDeMensajes.Invitacion,
            administrador.Correo,
            new Dictionary<string, string>
            {
                ["enlace"] = enlaces.EnlaceDeInvitacion(subdominio, token),
                ["institucion"] = nombreDeInstitucion,
                ["horas"] = ((int)ReglasDeInvitaciones.Vigencia.TotalHours).ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
        await db.SaveChangesAsync(cancelacion);
        await transaccion.CommitAsync(cancelacion);
        return Resultado.Exito();
    }
}

/// <summary>
/// Adaptador de <see cref="IRevocadorDeSesionesDeInstitucion"/> (T082): revoca las sesiones de una institución desde un ámbito con
/// ese contexto fijado, porque desde el de plataforma no son visibles por RLS. La revocación invalida de inmediato la caché de
/// sesiones (<see cref="MesaPartes.Application.Autenticacion.ISesiones"/>).
/// </summary>
public sealed class RevocadorDeSesionesDeInstitucion(IServiceScopeFactory ambitos) : IRevocadorDeSesionesDeInstitucion
{
    public async Task<int> RevocarAsync(Guid institucionId, string motivo, CancellationToken cancelacion)
    {
        await using var ambito = ambitos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<IFijadorDeContexto>().FijarInstitucion(institucionId);
        return await ambito.ServiceProvider.GetRequiredService<MesaPartes.Application.Autenticacion.ISesiones>()
            .RevocarDeInstitucionAsync(institucionId, motivo, cancelacion);
    }
}
