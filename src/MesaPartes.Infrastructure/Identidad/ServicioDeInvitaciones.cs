using System.Text.RegularExpressions;
using MesaPartes.Application.Administracion;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Codigos;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Invitaciones;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Mensajeria;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Núcleo de invitaciones para cuentas nuevas (T065, FR-001, FR-028, FR-044, P026). El contexto decide la tabla: en una
/// institución, <c>invitaciones</c>; en la plataforma, <c>invitaciones_plataforma</c>. La ruta de una cuenta que ya existe
/// en la institución la agrega T123: aquí solo se reconoce y se pide sesión.
/// </summary>
public sealed partial class ServicioDeInvitaciones(
    MesaPartesDbContext db,
    IContextoDeInstitucion contexto,
    CalculadorDeIndiceCiego indices,
    UserManager<Usuario> usuarios,
    ICodigosDeVerificacion codigos,
    ICodigosRepositorio codigosRepositorio,
    IBandejaDeSalida bandeja,
    IConstructorDeEnlaces enlaces,
    ISesiones sesiones,
    IRegistroDeAuditoria auditoria,
    PoliticaDeContrasena politica,
    SeguridadOptions opciones,
    IReloj reloj,
    ILogger<ServicioDeInvitaciones> registro) : IInvitaciones
{
    private const string PropositoActivacion = "activacion_invitacion";
    private static readonly string[] RolesDePersonal =
        [Invitacion.RolMesaPartes, Invitacion.RolResponsableArea, Invitacion.RolDirector, Invitacion.RolAdministradorInstitucion];

    private static ErrorDeDominio Invalida
        => ErrorDeDominio.NoEncontrado("invitacion_invalida", "La invitación no es válida o ya venció.");

    // ---------- creación ----------

    public async Task<Resultado<InvitacionCreada>> CrearAsync(NuevaInvitacion invitacion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(invitacion);
        if (contexto.EsPlataforma)
        {
            return Resultado.Fallo<InvitacionCreada>(ErrorDeDominio.Prohibido("accion_no_permitida", "Las invitaciones de personal son de una institución."));
        }

        if (!RolesDePersonal.Contains(invitacion.Rol, StringComparer.Ordinal)
            || (invitacion.Rol == Invitacion.RolResponsableArea && invitacion.AreaId is null)
            || invitacion.Nombres.Trim().Length is < 2 or > 150
            || !CorreoValido().IsMatch(invitacion.Correo))
        {
            return Resultado.Fallo<InvitacionCreada>(ErrorDeDominio.Validacion("validacion", "Revise los datos de la invitación."));
        }

        var correoIdx = indices.DeCorreo(invitacion.Correo);
        var token = ReglasDeInvitaciones.GenerarToken();
        var ahora = reloj.AhoraUtc;
        var entidad = new Invitacion
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = contexto.InstitucionId,
            NombresEnClaro = invitacion.Nombres.Trim(),
            CorreoEnClaro = invitacion.Correo.Trim(),
            CorreoIdx = correoIdx,
            Rol = invitacion.Rol,
            AreaId = invitacion.AreaId,
            TokenHash = ReglasDeInvitaciones.HashDelToken(token),
            ExpiraEn = ahora + ReglasDeInvitaciones.Vigencia,
            CreadaPor = invitacion.CreadaPor,
            UsuarioId = await db.Set<Usuario>().Where(u => u.CorreoIdx == correoIdx).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(cancelacion),
        };
        db.Add(entidad);

        var institucion = await db.Set<Institucion>().SingleAsync(i => i.Id == contexto.InstitucionId, cancelacion);
        EncolarEnlace(invitacion.Correo.Trim(), enlaces.EnlaceDeInvitacion(institucion.Subdominio, token), institucion.Nombre);
        await db.SaveChangesAsync(cancelacion);
        await PublicarSinFallarAsync(cancelacion);
        return Resultado.Exito(new InvitacionCreada(entidad.Id, token));
    }

    public async Task<Resultado<IReadOnlyList<InvitacionCreada>>> CrearInvitacionesInicialesAsync(
        IReadOnlyList<SuperadministradorInicial> personas, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(personas);
        if (!contexto.EsPlataforma)
        {
            return Resultado.Fallo<IReadOnlyList<InvitacionCreada>>(ErrorDeDominio.Prohibido("accion_no_permitida", "Solo en el ámbito de plataforma."));
        }

        if (await db.Set<Usuario>().AnyAsync(u => u.EsSuperadministrador, cancelacion))
        {
            return Resultado.Fallo<IReadOnlyList<InvitacionCreada>>(ErrorDeDominio.Conflicto(
                "configuracion_inicial_ya_realizada", "Ya existe un superadministrador: la configuración inicial no se repite."));
        }

        var ahora = reloj.AhoraUtc;
        // Repetir el comando antes de activar invalida las invitaciones anteriores sin usar.
        await db.Set<InvitacionPlataforma>()
            .Where(i => i.UsadaEn == null && i.ExpiraEn > ahora)
            .ExecuteUpdateAsync(i => i.SetProperty(x => x.ExpiraEn, ahora), cancelacion);

        var creadas = new List<InvitacionCreada>();
        foreach (var persona in personas)
        {
            var token = ReglasDeInvitaciones.GenerarToken();
            var entidad = new InvitacionPlataforma
            {
                Id = Guid.CreateVersion7(),
                NombresEnClaro = persona.Nombres,
                CorreoEnClaro = persona.Correo,
                CorreoIdx = indices.DeCorreo(persona.Correo),
                TokenHash = ReglasDeInvitaciones.HashDelToken(token),
                ExpiraEn = ahora + ReglasDeInvitaciones.Vigencia,
                CreadaEn = ahora,
            };
            db.Add(entidad);
            EncolarEnlace(persona.Correo, enlaces.EnlaceDeInvitacion("admin", token), "Mesa de Partes Virtual (plataforma)");
            creadas.Add(new InvitacionCreada(entidad.Id, token));
        }

        await db.SaveChangesAsync(cancelacion);
        await PublicarSinFallarAsync(cancelacion);
        return Resultado.Exito<IReadOnlyList<InvitacionCreada>>(creadas);
    }

    // ---------- consulta ----------

    public async Task<Resultado<DatosDeInvitacion>> ConsultarAsync(string token, CancellationToken cancelacion)
    {
        var vigente = await BuscarAsync(token, cancelacion);
        if (vigente is null)
        {
            return Resultado.Fallo<DatosDeInvitacion>(Invalida);
        }

        IdentidadPublicaDeInstitucion? identidad = null;
        if (!contexto.EsPlataforma)
        {
            var institucion = await db.Set<Institucion>().SingleAsync(i => i.Id == contexto.InstitucionId, cancelacion);
            identidad = new IdentidadPublicaDeInstitucion(institucion.Nombre, institucion.Tipo, institucion.Subdominio, institucion.ColorInstitucional);
        }

        return Resultado.Exito(new DatosDeInvitacion(
            identidad, vigente.Rol, vigente.Nombres, ReglasDeInvitaciones.EnmascararCorreo(vigente.Correo),
            RequiereDatosPersonales: !vigente.ExisteCuenta, RequiereSesion: vigente.ExisteCuenta));
    }

    // ---------- códigos ----------

    public async Task<Resultado<CodigosEnviados>> EnviarCodigosAsync(
        string token, string dni, string celular, string? direccionIp, CancellationToken cancelacion)
    {
        var vigente = await BuscarAsync(token, cancelacion);
        if (vigente is null)
        {
            return Resultado.Fallo<CodigosEnviados>(Invalida);
        }

        if (contexto.EsPlataforma || vigente.ExisteCuenta || !DniValido().IsMatch(dni) || !CelularValido().IsMatch(celular))
        {
            return Resultado.Fallo<CodigosEnviados>(ErrorDeDominio.Validacion("validacion", "Revise el DNI y el celular."));
        }

        if (await ExisteElDniAsync(dni, cancelacion))
        {
            return Resultado.Fallo<CodigosEnviados>(ErrorDeDominio.Conflicto("dni_ya_registrado", "No fue posible continuar con los datos ingresados."));
        }

        var propietario = new PropietarioDeCodigo(null, null, vigente.Id);
        var porCorreo = await codigos.EmitirAsync(new SolicitudDeCodigo(propietario, "correo", PropositoActivacion, vigente.Correo), cancelacion);
        if (porCorreo.EsFallo)
        {
            return Resultado.Fallo<CodigosEnviados>(porCorreo.Error!);
        }

        var porSms = await codigos.EmitirAsync(new SolicitudDeCodigo(propietario, "sms", PropositoActivacion, celular), cancelacion);
        if (porSms.EsFallo)
        {
            return Resultado.Fallo<CodigosEnviados>(porSms.Error!);
        }

        var minutos = ((int)opciones.VigenciaDelCodigo.TotalMinutes).ToString(System.Globalization.CultureInfo.InvariantCulture);
        bandeja.Encolar(CanalDeMensaje.Correo, PlantillasDeMensajes.CodigoDeVerificacion, vigente.Correo,
            new Dictionary<string, string> { ["codigo"] = porCorreo.Valor.Codigo, ["minutos"] = minutos });
        bandeja.Encolar(CanalDeMensaje.Sms, PlantillasDeMensajes.CodigoDeVerificacion, celular,
            new Dictionary<string, string> { ["codigo"] = porSms.Valor.Codigo, ["minutos"] = minutos });
        await db.SaveChangesAsync(cancelacion);
        await PublicarSinFallarAsync(cancelacion);
        return Resultado.Exito(new CodigosEnviados(
            ReglasDeInvitaciones.EnmascararCorreo(vigente.Correo),
            ReglasDeInvitaciones.EnmascararCelular(celular),
            (int)opciones.EsperaEntreEnvios.TotalSeconds));
    }

    // ---------- activación ----------

    public Task<Resultado<InicioDeSesion>> ActivarAsync(
        ActivacionDeInvitacion activacion, string? direccionIp, CancellationToken cancelacion)
        => ActivarConSesionAsync(activacion, null, direccionIp, cancelacion);

    public async Task<Resultado<InicioDeSesion>> ActivarConSesionAsync(
        ActivacionDeInvitacion activacion, SesionDeActivacion? sesionDeQuienActiva, string? direccionIp, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(activacion);
        var vigente = await BuscarAsync(activacion.Token, cancelacion);
        if (vigente is null)
        {
            return Resultado.Fallo<InicioDeSesion>(Invalida);
        }

        if (vigente.ExisteCuenta)
        {
            // La cuenta ya existe: el token por sí solo no basta, hace falta su sesión activa (FR-048).
            return await ActivarCuentaExistenteAsync(vigente, sesionDeQuienActiva, direccionIp, cancelacion);
        }

        var dni = activacion.Dni ?? string.Empty;
        var celular = activacion.Celular ?? string.Empty;
        var contrasena = activacion.Contrasena ?? string.Empty;
        if (!DniValido().IsMatch(dni) || !CelularValido().IsMatch(celular) || contrasena.Length == 0)
        {
            return Resultado.Fallo<InicioDeSesion>(ErrorDeDominio.Validacion("validacion", "Revise los datos ingresados."));
        }

        if (politica.Validar(contrasena, dni).Count > 0)
        {
            return Resultado.Fallo<InicioDeSesion>(ErrorDeDominio.Validacion("contrasena_insegura", "La contraseña es muy común o débil."));
        }

        if (await ExisteElDniAsync(dni, cancelacion))
        {
            return Resultado.Fallo<InicioDeSesion>(ErrorDeDominio.Conflicto("dni_ya_registrado", "No fue posible continuar con los datos ingresados."));
        }

        if (!contexto.EsPlataforma)
        {
            var verificacion = await VerificarCodigosAsync(vigente.Id, celular, activacion, cancelacion);
            if (verificacion is not null)
            {
                return Resultado.Fallo<InicioDeSesion>(verificacion);
            }
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancelacion);
        var ahora = reloj.AhoraUtc;
        var reclamada = contexto.EsPlataforma
            ? await db.Set<InvitacionPlataforma>().Where(i => i.Id == vigente.Id && i.UsadaEn == null)
                .ExecuteUpdateAsync(i => i.SetProperty(x => x.UsadaEn, ahora), cancelacion)
            : await db.Set<Invitacion>().Where(i => i.Id == vigente.Id && i.UsadaEn == null)
                .ExecuteUpdateAsync(i => i.SetProperty(x => x.UsadaEn, ahora), cancelacion);
        if (reclamada != 1)
        {
            return Resultado.Fallo<InicioDeSesion>(Invalida); // otro proceso la usó antes: un solo uso
        }

        var usuario = new Usuario
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = contexto.EsPlataforma ? null : contexto.InstitucionId,
            UserName = indices.DeDni(dni),
            CorreoIdx = indices.DeCorreo(vigente.Correo),
            Dni = dni,
            Correo = vigente.Correo,
            Celular = celular,
            Nombres = vigente.Nombres,
            EsSuperadministrador = contexto.EsPlataforma,
            CorreoVerificado = true, // la posesión del token enviado al correo (y el código) lo verifica
            CelularVerificado = !contexto.EsPlataforma, // el superadministrador no verifica el celular por SMS (P026)
            CreadoEn = ahora,
        };
        var creado = await usuarios.CreateAsync(usuario, contrasena);
        if (!creado.Succeeded)
        {
            await transaccion.RollbackAsync(cancelacion);
            var duplicado = creado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.DuplicateUserName));
            return Resultado.Fallo<InicioDeSesion>(duplicado
                ? ErrorDeDominio.Conflicto("dni_ya_registrado", "No fue posible continuar con los datos ingresados.")
                : ErrorDeDominio.Validacion("contrasena_insegura", "La contraseña es muy común o débil."));
        }

        if (contexto.EsPlataforma)
        {
            await db.Set<InvitacionPlataforma>().Where(i => i.Id == vigente.Id)
                .ExecuteUpdateAsync(i => i.SetProperty(x => x.UsuarioId, usuario.Id), cancelacion);
        }
        else
        {
            await db.Set<Invitacion>().Where(i => i.Id == vigente.Id)
                .ExecuteUpdateAsync(i => i.SetProperty(x => x.UsuarioId, usuario.Id), cancelacion);
            AgregarPerfil(usuario.Id, vigente);
        }

        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.PersonalInvitacionActivada, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = usuario.Id,
            ActorRol = vigente.Rol,
            EntidadTipo = "invitacion",
            EntidadId = vigente.Id,
            DireccionIp = direccionIp,
        });
        await db.SaveChangesAsync(cancelacion);
        await transaccion.CommitAsync(cancelacion);

        // El personal y los superadministradores deben configurar el segundo factor antes de cualquier otra cosa (FR-022, FR-043).
        var sesion = await sesiones.CrearAsync(
            usuario.Id, usuario.InstitucionId, vigente.Rol, EstadosDeSesion.PendienteConfigurar, cancelacion);
        return Resultado.Exito(new InicioDeSesion(sesion, usuario.Id, EstadosDeSesion.PendienteConfigurar, vigente.Rol));
    }

    // ---------- cuenta que ya existe (T123, FR-048) ----------

    /// <summary>
    /// Agrega el perfil de personal a una cuenta existente sin duplicarla ni tocar su casilla. Solo con la sesión activa de esa cuenta
    /// y con el correo de la invitación igual al correo verificado de la cuenta; todo rechazo queda en la auditoría.
    /// </summary>
    private async Task<Resultado<InicioDeSesion>> ActivarCuentaExistenteAsync(
        Vigente vigente, SesionDeActivacion? sesion, string? direccionIp, CancellationToken cancelacion)
    {
        var invitacion = await db.Set<Invitacion>().SingleAsync(i => i.Id == vigente.Id, cancelacion);
        var correoIdx = invitacion.CorreoIdx;
        var cuenta = invitacion.UsuarioId is { } cuentaId
            ? await usuarios.FindByIdAsync(cuentaId.ToString("D"))
            : await db.Set<Usuario>().FirstOrDefaultAsync(u => u.CorreoIdx == correoIdx, cancelacion);
        if (cuenta is null)
        {
            return Resultado.Fallo<InicioDeSesion>(Invalida);
        }

        var error = ReglasDeActivacionDeCuentaExistente.Evaluar(
            sesion?.UsuarioId, cuenta.Id, cuenta.CorreoIdx == invitacion.CorreoIdx, cuenta.CorreoVerificado);
        if (error is not null)
        {
            auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.PersonalInvitacionRechazada, ResultadoDeAuditoria.Fallo)
            {
                ActorUsuarioId = sesion?.UsuarioId,
                EntidadTipo = "invitacion",
                EntidadId = invitacion.Id,
                Motivo = error.Codigo,
                DireccionIp = direccionIp,
            });
            await db.SaveChangesAsync(cancelacion);
            return Resultado.Fallo<InicioDeSesion>(error);
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancelacion);
        var ahora = reloj.AhoraUtc;
        var reclamada = await db.Set<Invitacion>().Where(i => i.Id == vigente.Id && i.UsadaEn == null)
            .ExecuteUpdateAsync(i => i.SetProperty(x => x.UsadaEn, ahora).SetProperty(x => x.UsuarioId, cuenta.Id), cancelacion);
        if (reclamada != 1)
        {
            return Resultado.Fallo<InicioDeSesion>(Invalida); // otro proceso la usó antes: un solo uso
        }

        var existente = await db.Set<PerfilPersonal>().FirstOrDefaultAsync(p => p.UsuarioId == cuenta.Id, cancelacion);
        if (existente is null)
        {
            AgregarPerfil(cuenta.Id, vigente);
        }
        else
        {
            // Una invitación nueva reactiva el perfil dado de baja y fija el rol y el área de la invitación.
            existente.Rol = vigente.Rol;
            existente.AreaId = vigente.AreaId;
            existente.Estado = EstadoDePerfil.Activo;
        }

        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.PersonalInvitacionActivada, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = cuenta.Id,
            ActorRol = vigente.Rol,
            EntidadTipo = "invitacion",
            EntidadId = vigente.Id,
            DireccionIp = direccionIp,
        });
        await db.SaveChangesAsync(cancelacion);
        await transaccion.CommitAsync(cancelacion);

        // La sesión anterior lleva el rol de administrado: se reemplaza por una con el rol de personal. Con el segundo factor ya
        // verificado en la sesión anterior queda activa; si aún no lo tiene, debe configurarlo (FR-022).
        await sesiones.RevocarAsync(sesion!.SesionId, "invitacion_activada", cancelacion);
        var estado = cuenta.TwoFactorEnabled ? EstadosDeSesion.Activa : EstadosDeSesion.PendienteConfigurar;
        var nueva = await sesiones.CrearAsync(cuenta.Id, cuenta.InstitucionId, vigente.Rol, estado, cancelacion);
        return Resultado.Exito(new InicioDeSesion(nueva, cuenta.Id, estado, vigente.Rol));
    }

    /// <summary>Perfil de personal activo para la cuenta (el alta se hizo con la invitación; activarla lo deja en estado activo).</summary>
    private void AgregarPerfil(Guid usuarioId, Vigente vigente)
    {
        var perfil = PerfilPersonal.Invitar(contexto.InstitucionId, usuarioId, vigente.Rol, vigente.AreaId);
        perfil.Activar();
        db.Add(perfil);
    }

    // ---------- apoyo ----------

    private sealed record Vigente(Guid Id, string Rol, string Nombres, string Correo, bool ExisteCuenta, Guid? AreaId = null);

    /// <summary>Busca la invitación vigente (sin usar y sin vencer) por el hash del token, en la tabla que corresponde al contexto.</summary>
    private async Task<Vigente?> BuscarAsync(string? token, CancellationToken cancelacion)
    {
        if (!ReglasDeInvitaciones.TieneFormatoDeToken(token))
        {
            return null;
        }

        var hash = ReglasDeInvitaciones.HashDelToken(token!);
        var ahora = reloj.AhoraUtc;
        if (contexto.EsPlataforma)
        {
            var plataforma = await db.Set<InvitacionPlataforma>()
                .AsNoTracking()
                .SingleOrDefaultAsync(i => i.TokenHash == hash && i.UsadaEn == null && i.ExpiraEn > ahora, cancelacion);
            return plataforma is null
                ? null
                : new Vigente(plataforma.Id, Roles.Superadministrador, plataforma.NombresEnClaro ?? string.Empty, plataforma.CorreoEnClaro ?? string.Empty, false);
        }

        var invitacion = await db.Set<Invitacion>()
            .AsNoTracking()
            .SingleOrDefaultAsync(i => i.TokenHash == hash && i.UsadaEn == null && i.ExpiraEn > ahora, cancelacion);
        if (invitacion is null)
        {
            return null;
        }

        var correoIdx = invitacion.CorreoIdx;
        var existe = invitacion.UsuarioId is not null || await db.Set<Usuario>().AnyAsync(u => u.CorreoIdx == correoIdx, cancelacion);
        return new Vigente(
            invitacion.Id, invitacion.Rol, invitacion.NombresEnClaro ?? string.Empty, invitacion.CorreoEnClaro ?? string.Empty, existe, invitacion.AreaId);
    }

    private Task<bool> ExisteElDniAsync(string dni, CancellationToken cancelacion)
    {
        var indice = indices.DeDni(dni);
        return db.Set<Usuario>().AnyAsync(u => u.NormalizedUserName == indice, cancelacion);
    }

    /// <summary>Verifica el código del correo y el del celular; devuelve el error o <c>null</c> si ambos son correctos.</summary>
    private async Task<ErrorDeDominio?> VerificarCodigosAsync(
        Guid invitacionId, string celular, ActivacionDeInvitacion activacion, CancellationToken cancelacion)
    {
        var propietario = new PropietarioDeCodigo(null, null, invitacionId);
        var destinoDelSms = CodigosDeVerificacion.NormalizarDestino("sms", celular);
        if (!await codigosRepositorio.CoincideElDestinoAsync(propietario, "sms", PropositoActivacion, destinoDelSms, cancelacion))
        {
            return ErrorDeDominio.Validacion("validacion", "El celular no coincide con el que recibió los códigos.");
        }

        var correo = await codigos.VerificarAsync(propietario, "correo", PropositoActivacion, activacion.CodigoCorreo ?? string.Empty, cancelacion);
        if (correo.EsFallo)
        {
            return correo.Error;
        }

        var sms = await codigos.VerificarAsync(propietario, "sms", PropositoActivacion, activacion.CodigoCelular ?? string.Empty, cancelacion);
        return sms.EsFallo ? sms.Error : null;
    }

    private void EncolarEnlace(string correo, string enlace, string nombreDeInstitucion)
        => bandeja.Encolar(
            CanalDeMensaje.Correo,
            PlantillasDeMensajes.Invitacion,
            correo,
            new Dictionary<string, string>
            {
                ["enlace"] = enlace,
                ["institucion"] = nombreDeInstitucion,
                ["horas"] = ((int)ReglasDeInvitaciones.Vigencia.TotalHours).ToString(System.Globalization.CultureInfo.InvariantCulture),
            });

    /// <summary>
    /// Publica los envíos después de guardar. Si no hay servidor de trabajos, el mensaje queda <c>pendiente</c> y el barrido
    /// recurrente (P025) lo publica: no se pierde, y la solicitud no falla por eso.
    /// </summary>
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

    [GeneratedRegex(@"^[0-9]{8}$")]
    private static partial Regex DniValido();

    [GeneratedRegex(@"^9[0-9]{8}$")]
    private static partial Regex CelularValido();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[A-Za-z]{2,}$")]
    private static partial Regex CorreoValido();
}
