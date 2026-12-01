using System.Text.Json;
using MesaPartes.Application.Administracion;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Application.Registro;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Legal;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Verificacion;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Mensajeria;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Registro de un administrado y su casilla (T095, FR-007 a FR-017, FR-038, FR-039). Valida los datos, exige las tres aceptaciones
/// vigentes, guarda un registro pendiente cifrado (1 hora) y envía un código por correo y otro por SMS; al verificar ambos crea, en
/// una transacción, la cuenta, la casilla y las aceptaciones y abre la sesión. En desarrollo los mensajes llegan al buzón de
/// <c>/dev/mensajes</c>. El DNI y el correo no se reservan mientras el registro está pendiente: la unicidad se aplica sobre las cuentas.
/// </summary>
public sealed partial class ServicioDeRegistro(
    MesaPartesDbContext db,
    IContextoDeInstitucion contexto,
    CalculadorDeIndiceCiego indices,
    UserManager<Usuario> usuarios,
    ICodigosDeVerificacion codigos,
    IBandejaDeSalida bandeja,
    ISesiones sesiones,
    IRegistroDeAuditoria auditoria,
    PoliticaDeContrasena politica,
    SeguridadOptions opciones,
    IReloj reloj,
    ILogger<ServicioDeRegistro> registro) : IRegistroDeAdministrados, ICasillas
{
    private const string Proposito = CodigoVerificacion.PropositoRegistro;

    private static ErrorDeDominio CodigoInvalido => ErrorDeDominio.Validacion("codigo_invalido", "El código no es correcto. Revíselo e inténtelo de nuevo.");

    private sealed record DatosDelRegistro(string Dni, string Nombres, string Correo, string Celular);

    // ---------- textos legales ----------

    public async Task<IReadOnlyList<TextoLegalVigente>> ListarTextosAsync(CancellationToken cancelacion)
        => [.. (await VigentesAsync(cancelacion)).Select(t => new TextoLegalVigente(t.Id, t.Tipo, t.Version, t.Titulo, t.Contenido))];

    /// <summary>La versión más alta ya vigente de cada uno de los tres textos.</summary>
    private async Task<IReadOnlyList<TextoLegal>> VigentesAsync(CancellationToken cancelacion)
    {
        var ahora = reloj.AhoraUtc;
        var todos = await db.Set<TextoLegal>().AsNoTracking().Where(t => t.VigenteDesde <= ahora).ToListAsync(cancelacion);
        return [.. todos.GroupBy(t => t.Tipo, StringComparer.Ordinal).Select(g => g.OrderByDescending(t => t.Version).First()).OrderBy(t => t.Tipo, StringComparer.Ordinal)];
    }

    // ---------- primer paso: validar los datos (FR-049) ----------

    private const string MotivoConAviso = "Se avisó al titular por correo.";
    private const string MotivoSinAviso = "No se avisó al titular: ya se le avisó en la última hora.";

    private static ErrorDeDominio DniYaRegistrado => ErrorDeDominio.Conflicto(
        "dni_ya_registrado",
        "Ya existe una casilla con este DNI en esta institución. Si es suya, inicie sesión o recupere su contraseña. Si usted no la creó, comuníquese con la institución.");

    private static ErrorDeDominio CorreoNoDisponible => ErrorDeDominio.Conflicto(
        "correo_no_disponible", "Ese correo electrónico no está disponible. Use otro correo e inténtelo de nuevo.");

    public async Task<Resultado> ValidarDatosAsync(DatosDelPrimerPaso datos, string? direccionIp, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (contexto.EsPlataforma)
        {
            return Resultado.Fallo(ErrorDeDominio.Prohibido("accion_no_permitida", "El registro de administrados es de una institución."));
        }

        var dni = datos.Dni?.Trim();
        var correo = datos.Correo?.Trim();
        if (!ReglasDeRegistro.DniValido(dni) || !ReglasDeRegistro.CorreoValido(correo) || !ReglasDeRegistro.CelularValido(datos.Celular?.Trim())
            || !ReglasDeRegistro.NombresValidos(datos.Nombres?.Trim()))
        {
            return Resultado.Fallo(ErrorDeDominio.Validacion("validacion", "Revise los datos ingresados: hay campos con errores."));
        }

        var rechazo = await RechazarSiYaExisteAsync(indices.DeDni(dni!), indices.DeCorreo(correo!), direccionIp, cancelacion);
        return rechazo is null ? Resultado.Exito() : Resultado.Fallo(rechazo);
    }

    /// <summary>
    /// Devuelve el error si el DNI o el correo ya tienen cuenta en la institución. Con un DNI repetido avisa por correo al titular
    /// (a lo sumo una vez por hora) y audita el intento; con un correo repetido solo audita. Ninguna fila lleva el DNI ni el correo.
    /// </summary>
    private async Task<ErrorDeDominio?> RechazarSiYaExisteAsync(string dniIdx, string correoIdx, string? direccionIp, CancellationToken cancelacion)
    {
        var titular = await db.Set<Usuario>().AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedUserName == dniIdx, cancelacion);
        if (titular is not null)
        {
            var ahora = reloj.AhoraUtc;
            var ultimoAviso = await db.Set<EventoDeAuditoria>()
                .Where(e => e.Accion == CatalogoDeAcciones.UsuarioRegistroRechazadoPorDni && e.EntidadId == titular.Id && e.Motivo == MotivoConAviso)
                .MaxAsync(e => (DateTimeOffset?)e.OcurrioEn, cancelacion);
            var avisar = ReglasDeRegistro.DebeAvisarAlTitular(ultimoAviso, ahora);
            if (avisar)
            {
                var institucion = await db.Set<Institucion>().Where(i => i.Id == contexto.InstitucionId).Select(i => i.Nombre).FirstAsync(cancelacion);
                bandeja.Encolar(CanalDeMensaje.Correo, PlantillasDeMensajes.IntentoDeRegistro, titular.Correo!,
                    new Dictionary<string, string> { ["institucion"] = institucion });
            }

            RegistrarRechazo(CatalogoDeAcciones.UsuarioRegistroRechazadoPorDni, titular.Id, avisar ? MotivoConAviso : MotivoSinAviso, direccionIp);
            await db.SaveChangesAsync(cancelacion);
            if (avisar)
            {
                await PublicarSinFallarAsync(cancelacion);
            }

            return DniYaRegistrado;
        }

        var dueno = await db.Set<Usuario>().AsNoTracking().Where(u => u.CorreoIdx == correoIdx).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(cancelacion);
        if (dueno is not null)
        {
            RegistrarRechazo(CatalogoDeAcciones.UsuarioRegistroRechazadoPorCorreo, dueno.Value, null, direccionIp);
            await db.SaveChangesAsync(cancelacion);
            return CorreoNoDisponible;
        }

        return null;
    }

    private void RegistrarRechazo(string accion, Guid cuentaExistente, string? motivo, string? direccionIp)
        => auditoria.Registrar(new SolicitudDeAuditoria(accion, ResultadoDeAuditoria.Fallo)
        {
            EntidadTipo = "usuario",
            EntidadId = cuentaExistente,
            Motivo = motivo,
            DireccionIp = direccionIp,
        });

    // ---------- iniciar ----------

    public async Task<Resultado<RegistroIniciado>> IniciarAsync(SolicitudDeRegistro solicitud, string? direccionIp, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        if (contexto.EsPlataforma)
        {
            return Resultado.Fallo<RegistroIniciado>(ErrorDeDominio.Prohibido("accion_no_permitida", "El registro de administrados es de una institución."));
        }

        var dni = solicitud.Dni?.Trim();
        var correo = solicitud.Correo?.Trim();
        var celular = solicitud.Celular?.Trim();
        var nombres = solicitud.Nombres?.Trim();
        var contrasena = solicitud.Contrasena ?? string.Empty;
        if (!ReglasDeRegistro.DniValido(dni) || !ReglasDeRegistro.CorreoValido(correo) || !ReglasDeRegistro.CelularValido(celular)
            || !ReglasDeRegistro.NombresValidos(nombres) || contrasena.Length == 0)
        {
            return Resultado.Fallo<RegistroIniciado>(ErrorDeDominio.Validacion("validacion", "Revise los datos ingresados: hay campos con errores."));
        }

        var vigentes = await VigentesAsync(cancelacion);
        if (vigentes.Count != 3)
        {
            return Resultado.Fallo<RegistroIniciado>(ErrorDeDominio.Validacion("validacion", "Los textos legales no están disponibles."));
        }

        var versiones = new VersionesVigentes(
            vigentes.Single(t => t.Tipo == TextoLegal.TipoTerminosNotificacion).Id,
            vigentes.Single(t => t.Tipo == TextoLegal.TipoDatosPersonales).Id,
            vigentes.Single(t => t.Tipo == TextoLegal.TipoDeclaracionJurada).Id);
        var aceptadas = solicitud.Aceptaciones ?? new AceptacionesDeRegistro(null, null, null);
        var faltantes = ReglasDeRegistro.AceptacionesFaltantes(aceptadas, versiones);
        if (faltantes.Count > 0)
        {
            return Resultado.Fallo<RegistroIniciado>(ErrorDeDominio.Validacion(
                "aceptacion_requerida", $"Debe aceptar para continuar: {string.Join(", ", faltantes.Select(NombreDeLaAceptacion))}."));
        }

        if (politica.Validar(contrasena, dni!).Count > 0)
        {
            return Resultado.Fallo<RegistroIniciado>(ErrorDeDominio.Validacion("contrasena_insegura", "La contraseña es muy común o débil."));
        }

        // Rechazos sin datos del titular (FR-010, FR-038, FR-049): se repite la comprobación del primer paso por si otra persona se registró entre ambos.
        var dniIdx = indices.DeDni(dni!);
        var correoIdx = indices.DeCorreo(correo!);
        var rechazo = await RechazarSiYaExisteAsync(dniIdx, correoIdx, direccionIp, cancelacion);
        if (rechazo is not null)
        {
            return Resultado.Fallo<RegistroIniciado>(rechazo);
        }

        var pendiente = RegistroPendiente.Crear(
            contexto.InstitucionId, dniIdx, correoIdx, versiones.TerminosNotificacionId, versiones.DatosPersonalesId,
            versiones.DeclaracionJuradaId, usuarios.PasswordHasher.HashPassword(new Usuario(), contrasena), reloj.AhoraUtc);
        pendiente.DatosEnClaro = JsonSerializer.Serialize(new DatosDelRegistro(dni!, nombres!, correo!, celular!));
        db.Add(pendiente);
        await db.SaveChangesAsync(cancelacion);

        var enviados = await EmitirYEncolarAsync(pendiente.Id, correo!, celular!, canales: null, cancelacion);
        if (enviados.EsFallo)
        {
            db.Remove(pendiente);
            await db.SaveChangesAsync(cancelacion);
            return Resultado.Fallo<RegistroIniciado>(enviados.Error!);
        }

        return Resultado.Exito(new RegistroIniciado(
            pendiente.Id, ReglasDeInvitaciones.EnmascararCorreo(correo!), ReglasDeInvitaciones.EnmascararCelular(celular!), EsperaEnSegundos));
    }

    private int EsperaEnSegundos => (int)opciones.EsperaEntreEnvios.TotalSeconds;

    private static string NombreDeLaAceptacion(TipoDeAceptacion tipo) => tipo switch
    {
        TipoDeAceptacion.TerminosDeNotificacion => "los términos de notificación electrónica",
        TipoDeAceptacion.DatosPersonales => "el tratamiento de datos personales",
        _ => "la declaración jurada de veracidad y mayoría de edad",
    };

    /// <summary>Emite y encola el código del correo y el del SMS (o solo el del canal indicado).</summary>
    private async Task<Resultado> EmitirYEncolarAsync(Guid registroId, string correo, string celular, string? canales, CancellationToken cancelacion)
    {
        var propietario = new PropietarioDeCodigo(null, registroId, null);
        var minutos = ((int)opciones.VigenciaDelCodigo.TotalMinutes).ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var (canal, destino, canalDeMensaje) in new[] { ("correo", correo, CanalDeMensaje.Correo), ("sms", celular, CanalDeMensaje.Sms) })
        {
            if (canales is not null && canales != canal)
            {
                continue;
            }

            var emitido = await codigos.EmitirAsync(new SolicitudDeCodigo(propietario, canal, Proposito, destino), cancelacion);
            if (emitido.EsFallo)
            {
                return Resultado.Fallo(emitido.Error!);
            }

            bandeja.Encolar(canalDeMensaje, PlantillasDeMensajes.CodigoDeVerificacion, destino,
                new Dictionary<string, string> { ["codigo"] = emitido.Valor.Codigo, ["minutos"] = minutos });
        }

        await db.SaveChangesAsync(cancelacion);
        await PublicarSinFallarAsync(cancelacion);
        return Resultado.Exito();
    }

    // ---------- reenviar ----------

    public async Task<Resultado<int>> ReenviarAsync(Guid registroId, string canal, CancellationToken cancelacion)
    {
        if (canal is not ("correo" or "sms"))
        {
            return Resultado.Fallo<int>(ErrorDeDominio.Validacion("validacion", "El canal debe ser correo o sms."));
        }

        var pendiente = await BuscarVigenteAsync(registroId, cancelacion);
        if (pendiente is null)
        {
            return Resultado.Fallo<int>(CodigoInvalido);
        }

        var datos = JsonSerializer.Deserialize<DatosDelRegistro>(pendiente.DatosEnClaro!)!;
        var enviado = await EmitirYEncolarAsync(registroId, datos.Correo, datos.Celular, canal, cancelacion);
        return enviado.EsFallo ? Resultado.Fallo<int>(enviado.Error!) : Resultado.Exito(EsperaEnSegundos);
    }

    private async Task<RegistroPendiente?> BuscarVigenteAsync(Guid registroId, CancellationToken cancelacion)
    {
        var pendiente = await db.Set<RegistroPendiente>().AsNoTracking().SingleOrDefaultAsync(r => r.Id == registroId, cancelacion);
        return pendiente is not null && pendiente.EstaVigente(reloj.AhoraUtc) ? pendiente : null;
    }

    // ---------- verificar ----------

    public async Task<Resultado<InicioDeSesion>> VerificarAsync(
        Guid registroId, string? codigoCorreo, string? codigoCelular, string? direccionIp, CancellationToken cancelacion)
    {
        var pendiente = await db.Set<RegistroPendiente>().AsNoTracking().SingleOrDefaultAsync(r => r.Id == registroId, cancelacion);
        if (pendiente is null)
        {
            return Resultado.Fallo<InicioDeSesion>(CodigoInvalido);
        }

        if (!pendiente.EstaVigente(reloj.AhoraUtc))
        {
            return Resultado.Fallo<InicioDeSesion>(ErrorDeDominio.Validacion("codigo_vencido", "El registro venció. Empiece de nuevo."));
        }

        var propietario = new PropietarioDeCodigo(null, registroId, null);
        var correoVerificado = await codigos.VerificarAsync(propietario, "correo", Proposito, codigoCorreo ?? string.Empty, cancelacion);
        if (correoVerificado.EsFallo)
        {
            return Resultado.Fallo<InicioDeSesion>(correoVerificado.Error!);
        }

        var celularVerificado = await codigos.VerificarAsync(propietario, "sms", Proposito, codigoCelular ?? string.Empty, cancelacion);
        if (celularVerificado.EsFallo)
        {
            return Resultado.Fallo<InicioDeSesion>(celularVerificado.Error!);
        }

        var datos = JsonSerializer.Deserialize<DatosDelRegistro>(pendiente.DatosEnClaro!)!;
        var ahora = reloj.AhoraUtc;
        await using var transaccion = await db.Database.BeginTransactionAsync(cancelacion);

        // Reclama el registro: si otra solicitud lo completó antes, esta no crea nada (un solo uso, SC-004).
        var reclamado = await db.Set<RegistroPendiente>().Where(r => r.Id == registroId).ExecuteDeleteAsync(cancelacion);
        if (reclamado != 1)
        {
            return Resultado.Fallo<InicioDeSesion>(CodigoInvalido);
        }

        var usuario = new Usuario
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = contexto.InstitucionId,
            UserName = pendiente.DniIdx,
            CorreoIdx = pendiente.CorreoIdx,
            Dni = datos.Dni,
            Correo = datos.Correo,
            Celular = datos.Celular,
            Nombres = datos.Nombres,
            PasswordHash = pendiente.ContrasenaHash,
            CorreoVerificado = true,
            CelularVerificado = true,
            CreadoEn = ahora,
        };
        var creado = await usuarios.CreateAsync(usuario);
        if (!creado.Succeeded)
        {
            await transaccion.RollbackAsync(cancelacion);
            return Resultado.Fallo<InicioDeSesion>(DniYaRegistrado);
        }

        db.Add(Casilla.Activar(contexto.InstitucionId, usuario.Id, ahora));
        db.AddRange(Aceptacion.DeRegistro(
            contexto.InstitucionId, usuario.Id,
            new AceptacionesDeRegistro(pendiente.TerminosNotificacionId, pendiente.DatosPersonalesId, pendiente.DeclaracionJuradaId), ahora));
        foreach (var accion in new[]
                 {
                     CatalogoDeAcciones.UsuarioRegistrado, CatalogoDeAcciones.UsuarioCasillaActivada, CatalogoDeAcciones.UsuarioAceptacionesRegistradas,
                 })
        {
            auditoria.Registrar(new SolicitudDeAuditoria(accion, ResultadoDeAuditoria.Exito)
            {
                ActorUsuarioId = usuario.Id,
                ActorRol = Roles.Administrado,
                EntidadTipo = "usuario",
                EntidadId = usuario.Id,
                DireccionIp = direccionIp,
            });
        }

        try
        {
            await db.SaveChangesAsync(cancelacion);
            await transaccion.CommitAsync(cancelacion);
        }
        catch (DbUpdateException excepcion) when (excepcion.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Dos registros a la vez con el mismo DNI o correo: gana uno y el otro no deja nada a medias.
            await transaccion.RollbackAsync(cancelacion);
            db.ChangeTracker.Clear();
            return Resultado.Fallo<InicioDeSesion>(DniYaRegistrado);
        }

        var sesion = await sesiones.CrearAsync(usuario.Id, usuario.InstitucionId, Roles.Administrado, EstadosDeSesion.Activa, cancelacion);
        return Resultado.Exito(new InicioDeSesion(sesion, usuario.Id, EstadosDeSesion.Activa, Roles.Administrado));
    }

    // ---------- casilla ----------

    public async Task<Resultado<DatosDeCasilla>> ObtenerAsync(Guid usuarioId, CancellationToken cancelacion)
    {
        var casilla = await db.Set<Casilla>().AsNoTracking().SingleOrDefaultAsync(c => c.UsuarioId == usuarioId, cancelacion);
        return casilla is null
            ? Resultado.Fallo<DatosDeCasilla>(ErrorDeDominio.Prohibido("sin_casilla", "Todavía no tiene una casilla electrónica."))
            : Resultado.Exito(new DatosDeCasilla(casilla.Estado, casilla.ActivadaEn));
    }

    public async Task<Resultado<DatosDeCasilla>> ActivarAsync(
        Guid usuarioId, AceptacionesDeRegistro? aceptaciones, string? direccionIp, CancellationToken cancelacion)
    {
        var existe = await db.Set<Casilla>().AnyAsync(c => c.UsuarioId == usuarioId, cancelacion);
        if (existe)
        {
            return Resultado.Fallo<DatosDeCasilla>(CasillaExistente);
        }

        var vigentes = await VigentesAsync(cancelacion);
        if (vigentes.Count != 3)
        {
            return Resultado.Fallo<DatosDeCasilla>(ErrorDeDominio.Validacion("validacion", "Los textos legales no están disponibles."));
        }

        var versiones = new VersionesVigentes(
            vigentes.Single(t => t.Tipo == TextoLegal.TipoTerminosNotificacion).Id,
            vigentes.Single(t => t.Tipo == TextoLegal.TipoDatosPersonales).Id,
            vigentes.Single(t => t.Tipo == TextoLegal.TipoDeclaracionJurada).Id);
        var aceptadas = aceptaciones ?? new AceptacionesDeRegistro(null, null, null);
        var faltantes = ReglasDeRegistro.AceptacionesFaltantes(aceptadas, versiones);
        if (faltantes.Count > 0)
        {
            return Resultado.Fallo<DatosDeCasilla>(ErrorDeDominio.Validacion(
                "aceptacion_requerida", $"Debe aceptar para continuar: {string.Join(", ", faltantes.Select(NombreDeLaAceptacion))}."));
        }

        var ahora = reloj.AhoraUtc;
        var casilla = Casilla.Activar(contexto.InstitucionId, usuarioId, ahora);
        db.Add(casilla);
        db.AddRange(Aceptacion.DeRegistro(contexto.InstitucionId, usuarioId, aceptadas, ahora));
        foreach (var accion in new[] { CatalogoDeAcciones.UsuarioCasillaActivada, CatalogoDeAcciones.UsuarioAceptacionesRegistradas })
        {
            auditoria.Registrar(new SolicitudDeAuditoria(accion, ResultadoDeAuditoria.Exito)
            {
                ActorUsuarioId = usuarioId,
                ActorRol = Roles.Administrado,
                EntidadTipo = "usuario",
                EntidadId = usuarioId,
                DireccionIp = direccionIp,
            });
        }

        try
        {
            await db.SaveChangesAsync(cancelacion);
        }
        catch (DbUpdateException excepcion) when (excepcion.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            return Resultado.Fallo<DatosDeCasilla>(CasillaExistente); // dos solicitudes simultáneas de la misma cuenta
        }

        return Resultado.Exito(new DatosDeCasilla(casilla.Estado, casilla.ActivadaEn));
    }

    private static ErrorDeDominio CasillaExistente => ErrorDeDominio.Conflicto("casilla_existente", "Su cuenta ya tiene una casilla electrónica.");

    // ---------- apoyo ----------

    /// <summary>Publica los envíos después de guardar; sin servidor de trabajos el mensaje queda pendiente y el barrido (P025) lo publica.</summary>
    private async Task PublicarSinFallarAsync(CancellationToken cancelacion)
    {
        try
        {
            await bandeja.PublicarPendientesAsync(cancelacion);
        }
        catch (InvalidOperationException ex)
        {
            AvisarPublicacionPendiente(ex.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo publicar el envío de un mensaje ({TipoDeError}); queda pendiente para el barrido.")]
    private partial void AvisarPublicacionPendiente(string tipoDeError);
}
