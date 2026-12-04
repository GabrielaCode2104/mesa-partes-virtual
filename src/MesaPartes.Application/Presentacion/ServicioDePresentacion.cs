using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Constancias;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Presentacion;

/// <summary>
/// Casos de uso de la presentación (FR-207 a FR-214, FR-260, FR-261, FR-268 a FR-273). Valida con el dominio, guarda los
/// documentos cifrados con el almacén, presenta en una sola transacción con el contador y la clave de solicitud, audita sin datos
/// personales y avisa por correo al solicitante.
/// </summary>
public sealed class ServicioDePresentacion(
    IRepositorioDePresentacion repositorio,
    IAlmacenDeDocumentos almacen,
    IGeneradorDeCodigosDeConstancia codigos,
    ICalendarioInstitucional calendario,
    IBandejaDeSalida bandeja,
    IRegistroDeAuditoria auditoria,
    IContextoDeInstitucion contexto,
    IReloj reloj) : IPresentacion
{
    /// <summary>Versión del texto de la declaración de veracidad que se registra con cada presentación (FR-208).</summary>
    public const string VersionDeLaDeclaracion = "declaracion_de_veracidad:v1";

    private const string EntidadExpediente = "expediente";
    private const string EntidadAdjunto = "adjunto";

    private static readonly ErrorDeDominio NoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "El borrador no existe o ya venció.");
    private static readonly ErrorDeDominio AdjuntoNoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "El documento no existe.");
    private static readonly ErrorDeDominio SinCasilla = ErrorDeDominio.Prohibido("sin_permiso", "Necesita una casilla activa para presentar trámites.");
    private static readonly ErrorDeDominio RequisitoInvalido = ErrorDeDominio.Validacion(
        "validacion", "Ese documento no corresponde a un requisito de este trámite. Elija el requisito de la lista.");
    private static readonly ErrorDeDominio InstitucionDesactivadaAlCrear = ErrorDeDominio.Prohibido(
        "institucion_no_disponible", "La institución no está disponible. No puede presentar trámites por ahora.");
    private static readonly ErrorDeDominio InstitucionDesactivadaAlEnviar = ErrorDeDominio.Conflicto(
        "institucion_no_disponible", "La institución no está disponible. No puede presentar trámites por ahora.");

    public async Task<Resultado<BorradorVista>> CrearBorradorAsync(Guid solicitanteId, EntradaDeBorrador entrada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        var solicitante = await repositorio.SolicitanteAsync(solicitanteId, cancelacion);
        if (solicitante is null)
        {
            return Resultado.Fallo<BorradorVista>(SinCasilla);
        }

        var disponible = await ComprobarDisponibilidadAsync(entrada.TramiteId, InstitucionDesactivadaAlCrear, cancelacion);
        if (disponible.EsFallo)
        {
            return Resultado.Fallo<BorradorVista>(disponible.Error!);
        }

        var ahora = reloj.AhoraUtc;
        var beneficiario = ValidarBeneficiario(entrada, solicitante, NumeroDeExpediente.AnioEnLima(ahora));
        if (beneficiario.EsFallo)
        {
            return Resultado.Fallo<BorradorVista>(beneficiario.Error!);
        }

        var borrador = BorradorDePresentacion.Crear(contexto.InstitucionId, disponible.Valor.Id, solicitanteId, beneficiario.Valor, ahora);
        repositorio.Agregar(borrador);
        await repositorio.GuardarCambiosAsync(cancelacion);
        return Resultado.Exito(await VistaAsync(borrador, disponible.Valor, [], cancelacion));
    }

    public async Task<Resultado<BorradorVista>> ObtenerBorradorAsync(Guid solicitanteId, Guid borradorId, CancellationToken cancelacion)
    {
        var borrador = await BorradorVigenteAsync(solicitanteId, borradorId, cancelacion);
        var tramite = borrador is null ? null : await repositorio.TramiteAsync(borrador.TramiteId, cancelacion);
        if (borrador is null || tramite is null)
        {
            // T371 (FR-285): si la misma persona ya lo envió, se dice qué expediente se creó; un borrador ajeno sigue en 404.
            return await repositorio.PresentadoDesdeBorradorAsync(solicitanteId, borradorId, cancelacion) is { } enviado
                ? Resultado.Fallo<BorradorVista>(ErroresDelModuloDos.Obtener("borrador_ya_enviado").ConExtensiones(
                    new Dictionary<string, object> { ["expedienteId"] = enviado.Id, ["numero"] = enviado.NumeroVisible }))
                : Resultado.Fallo<BorradorVista>(NoExiste);
        }

        var adjuntos = await repositorio.AdjuntosDelBorradorAsync(borrador.Id, cancelacion);
        return Resultado.Exito(await VistaAsync(borrador, tramite, adjuntos, cancelacion));
    }

    public async Task<Resultado<AdjuntoVista>> SubirAdjuntoAsync(
        Guid solicitanteId, Guid borradorId, Guid? requisitoId, string? nombreOriginal, ReadOnlyMemory<byte> contenido, CancellationToken cancelacion)
    {
        var borrador = await BorradorVigenteAsync(solicitanteId, borradorId, cancelacion);
        var tramite = borrador is null ? null : await repositorio.TramiteAsync(borrador.TramiteId, cancelacion);
        if (borrador is null || tramite is null)
        {
            return Resultado.Fallo<AdjuntoVista>(NoExiste);
        }

        var exigibles = TramiteCongelado.Desde(tramite).RequisitosExigibles(borrador.Relacion);
        var requisito = exigibles.FirstOrDefault(r => r.Id == requisitoId && r.Modalidad == ModalidadDeRequisito.Adjuntar);
        if (requisito is null)
        {
            return Resultado.Fallo<AdjuntoVista>(RequisitoInvalido);
        }

        var documento = ReglasDeDocumentos.Validar(contenido.Span);
        var adjuntos = await repositorio.AdjuntosDelBorradorAsync(borrador.Id, cancelacion);
        Resultado cupo = documento.EsFallo
            ? documento
            : ReglasDeDocumentos.ComprobarCupo(adjuntos.Count, adjuntos.Sum(a => a.TamanoBytes), documento.Valor.Tamano);
        if (cupo.EsFallo)
        {
            auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.AdjuntoRechazado, ResultadoDeAuditoria.Fallo)
            {
                ActorUsuarioId = solicitanteId,
                ActorRol = Roles.Administrado,
                EntidadTipo = "borrador_presentacion",
                EntidadId = borrador.Id,
                Motivo = cupo.Error!.Codigo,
            });
            return Resultado.Fallo<AdjuntoVista>(cupo.Error!);
        }

        var adjunto = Adjunto.DeBorrador(contexto.InstitucionId, borrador.Id, requisito.Id, nombreOriginal, documento.Valor, reloj.AhoraUtc);
        await almacen.GuardarAsync(contexto.InstitucionId, adjunto.Id, adjunto.ClaveObjeto, contenido, cancelacion);
        repositorio.Agregar(adjunto);
        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.AdjuntoSubido, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = solicitanteId,
            ActorRol = Roles.Administrado,
            EntidadTipo = EntidadAdjunto,
            EntidadId = adjunto.Id,
        });
        try
        {
            await repositorio.GuardarCambiosAsync(cancelacion);
        }
        catch
        {
            await almacen.EliminarAsync(adjunto.ClaveObjeto, CancellationToken.None); // no deja objetos huérfanos
            throw;
        }

        return Resultado.Exito(VistaDeAdjunto(adjunto));
    }

    public async Task<Resultado> QuitarAdjuntoAsync(Guid solicitanteId, Guid borradorId, Guid adjuntoId, CancellationToken cancelacion)
    {
        var borrador = await BorradorVigenteAsync(solicitanteId, borradorId, cancelacion);
        if (borrador is null)
        {
            return Resultado.Fallo(NoExiste);
        }

        var adjunto = (await repositorio.AdjuntosDelBorradorAsync(borrador.Id, cancelacion)).FirstOrDefault(a => a.Id == adjuntoId);
        if (adjunto is null)
        {
            return Resultado.Fallo(AdjuntoNoExiste);
        }

        repositorio.Quitar(adjunto);
        await repositorio.GuardarCambiosAsync(cancelacion);
        await almacen.EliminarAsync(adjunto.ClaveObjeto, cancelacion);
        return Resultado.Exito();
    }

    public async Task<Resultado<EnvioDeBorrador>> EnviarAsync(
        Guid solicitanteId, Guid borradorId, Guid claveSolicitud, bool declaracionDeVeracidad, string? direccionIp, CancellationToken cancelacion)
    {
        // FR-212: la misma clave devuelve el expediente ya creado, aunque el borrador ya no exista.
        if (await repositorio.PresentadoConClaveAsync(solicitanteId, claveSolicitud, cancelacion) is { } existente)
        {
            return Resultado.Exito(new EnvioDeBorrador(VistaDePresentado(existente.Expediente, existente.ConstanciaId), YaExistia: true));
        }

        var borrador = await BorradorVigenteAsync(solicitanteId, borradorId, cancelacion);
        var solicitante = await repositorio.SolicitanteAsync(solicitanteId, cancelacion);
        if (borrador is null || solicitante is null)
        {
            return Resultado.Fallo<EnvioDeBorrador>(NoExiste);
        }

        if (!declaracionDeVeracidad)
        {
            return Resultado.Fallo<EnvioDeBorrador>(ErroresDelModuloDos.Obtener("declaracion_requerida"));
        }

        var disponible = await ComprobarDisponibilidadAsync(borrador.TramiteId, InstitucionDesactivadaAlEnviar, cancelacion);
        if (disponible.EsFallo)
        {
            Rechazar(solicitanteId, borrador.Id, disponible.Error!.Codigo, direccionIp);
            return Resultado.Fallo<EnvioDeBorrador>(disponible.Error!);
        }

        var ahora = reloj.AhoraUtc;
        var congelado = TramiteCongelado.Desde(disponible.Valor);
        var adjuntos = await repositorio.AdjuntosDelBorradorAsync(borrador.Id, cancelacion);
        var faltante = congelado.RequisitosExigibles(borrador.Relacion)
            .Any(r => r.Obligatorio && r.Modalidad == ModalidadDeRequisito.Adjuntar && adjuntos.All(a => a.RequisitoId != r.Id));
        if (faltante)
        {
            return Resultado.Fallo<EnvioDeBorrador>(ErroresDelModuloDos.Obtener("requisito_faltante"));
        }

        var beneficiario = BeneficiarioDelBorrador(borrador, solicitante, NumeroDeExpediente.AnioEnLima(ahora));
        if (beneficiario.EsFallo)
        {
            return Resultado.Fallo<EnvioDeBorrador>(beneficiario.Error!);
        }

        var calendarioActual = await calendario.ObtenerAsync(cancelacion);
        var numero = await repositorio.IniciarPresentacionAsync(ahora, cancelacion);
        var presentado = Expediente.Presentar(
            contexto.InstitucionId, numero, congelado, solicitanteId, claveSolicitud, ahora, calendarioActual.Horario, calendarioActual.DiasInhabiles);
        if (presentado.EsFallo)
        {
            return Resultado.Fallo<EnvioDeBorrador>(presentado.Error!); // la transacción sin confirmar se revierte al terminar
        }

        var expediente = presentado.Valor.Expediente;
        expediente.RegistrarBorradorDeOrigen(borrador.Id); // T371 (FR-285)
        var contenido = new ContenidoDeConstancia(
            TipoDeConstancia.Presentacion, numero, ahora, contexto.InstitucionId, congelado.Nombre, null, codigos.Generar());
        var constancia = Constancia.Emitir(contexto.InstitucionId, expediente.Id, contenido, null);
        foreach (var adjunto in adjuntos)
        {
            adjunto.PasarAlExpediente(expediente.Id);
        }

        repositorio.AgregarPresentacion(presentado.Valor, BeneficiarioDeExpediente.Registrar(contexto.InstitucionId, expediente.Id, beneficiario.Valor), constancia);
        repositorio.Quitar(borrador);
        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.ExpedientePresentado, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = solicitanteId,
            ActorRol = Roles.Administrado,
            EntidadTipo = EntidadExpediente,
            EntidadId = expediente.Id,
            Motivo = VersionDeLaDeclaracion,
            DireccionIp = direccionIp,
        });
        bandeja.Encolar(CanalDeMensaje.Correo, PlantillasDeLaPresentacion.ExpedientePresentado, solicitante.Correo, new Dictionary<string, string>
        {
            ["numero"] = numero.ToString(),
            ["tramite"] = congelado.Nombre,
            ["institucion"] = await repositorio.NombreDeInstitucionAsync(cancelacion),
        });

        if (!await repositorio.ConfirmarPresentacionAsync(cancelacion))
        {
            // Otra solicitud con la misma clave se confirmó primero (doble clic): se devuelve la suya.
            var ganador = await repositorio.PresentadoConClaveAsync(solicitanteId, claveSolicitud, cancelacion)
                ?? throw new InvalidOperationException("La clave de solicitud está repetida pero no se encontró el expediente.");
            return Resultado.Exito(new EnvioDeBorrador(VistaDePresentado(ganador.Expediente, ganador.ConstanciaId), YaExistia: true));
        }

        await bandeja.PublicarPendientesAsync(cancelacion);
        return Resultado.Exito(new EnvioDeBorrador(VistaDePresentado(expediente, constancia.Id), YaExistia: false));
    }

    // ---------- apoyo ----------

    /// <summary>Institución activa (leída de la base), con horario (FR-260) y trámite activo de la institución.</summary>
    private async Task<Resultado<Tramite>> ComprobarDisponibilidadAsync(Guid tramiteId, ErrorDeDominio institucionDesactivada, CancellationToken cancelacion)
    {
        if (!await repositorio.InstitucionActivaAsync(cancelacion))
        {
            return Resultado.Fallo<Tramite>(institucionDesactivada);
        }

        if ((await calendario.ObtenerAsync(cancelacion)).Horario.Tramos.Count == 0)
        {
            return Resultado.Fallo<Tramite>(Tramite.ErrorDeHorarioRequerido);
        }

        var tramite = await repositorio.TramiteAsync(tramiteId, cancelacion);
        return tramite is { Activo: true }
            ? Resultado.Exito(tramite)
            : Resultado.Fallo<Tramite>(ErroresDelModuloDos.Obtener("tramite_no_disponible"));
    }

    private static Resultado<Beneficiario> ValidarBeneficiario(EntradaDeBorrador entrada, SolicitanteDePresentacion solicitante, int anioActual)
    {
        var invalido = Resultado.Fallo<Beneficiario>(ErroresDelModuloDos.Obtener("beneficiario_invalido"));
        return entrada.ParaQuien switch
        {
            ParaQuien.Propio when entrada.CondicionPropia is { } condicion => Beneficiario.ParaSiMismo(
                solicitante.Nombres, solicitante.Dni, condicion.Situacion, condicion.Grado, condicion.AnioEgreso, anioActual),
            ParaQuien.Representacion when entrada.Beneficiario is { } estudiante => Beneficiario.EnRepresentacion(
                estudiante.Nombres, estudiante.Dni, estudiante.Situacion, estudiante.Grado, estudiante.AnioEgreso, entrada.Relacion,
                solicitante.Dni, anioActual),
            _ => invalido,
        };
    }

    /// <summary>Beneficiario del expediente: el propio solicitante o el estudiante guardado (cifrado) en el borrador.</summary>
    private static Resultado<Beneficiario> BeneficiarioDelBorrador(BorradorDePresentacion borrador, SolicitanteDePresentacion solicitante, int anioActual)
        => borrador.ParaQuien == ParaQuien.Propio
            ? Beneficiario.ParaSiMismo(solicitante.Nombres, solicitante.Dni, borrador.Situacion, borrador.Grado, borrador.AnioEgreso, anioActual)
            : Beneficiario.EnRepresentacion(
                borrador.BeneficiarioNombresEnClaro, borrador.BeneficiarioDniEnClaro, borrador.Situacion, borrador.Grado, borrador.AnioEgreso,
                borrador.Relacion, solicitante.Dni, anioActual);

    private async Task<BorradorDePresentacion?> BorradorVigenteAsync(Guid solicitanteId, Guid borradorId, CancellationToken cancelacion)
    {
        var borrador = await repositorio.BorradorAsync(borradorId, cancelacion);
        return borrador is not null && borrador.SolicitanteId == solicitanteId && !borrador.EstaVencido(reloj.AhoraUtc) ? borrador : null;
    }

    private void Rechazar(Guid solicitanteId, Guid borradorId, string motivo, string? direccionIp)
        => auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.ExpedientePresentacionRechazada, ResultadoDeAuditoria.Fallo)
        {
            ActorUsuarioId = solicitanteId,
            ActorRol = Roles.Administrado,
            EntidadTipo = "borrador_presentacion",
            EntidadId = borradorId,
            Motivo = motivo,
            DireccionIp = direccionIp,
        });

    private async Task<BorradorVista> VistaAsync(
        BorradorDePresentacion borrador, Tramite tramite, IReadOnlyList<Adjunto> adjuntos, CancellationToken cancelacion)
    {
        var area = await repositorio.NombreDeAreaAsync(tramite.AreaId, cancelacion);
        var congelado = TramiteCongelado.Desde(tramite);
        var todos = congelado.Requisitos.Select(VistaDeRequisito).ToList();
        var publico = new TramitePublicoVista(tramite.Id, tramite.Nombre, tramite.Descripcion, tramite.Costo.ToString(), tramite.PlazoDiasHabiles, area, todos);
        return new BorradorVista(
            borrador.Id, publico, borrador.ParaQuien, borrador.Relacion,
            [.. congelado.RequisitosExigibles(borrador.Relacion).Select(VistaDeRequisito)],
            [.. adjuntos.Select(VistaDeAdjunto)], borrador.ExpiraEn);
    }

    private static RequisitoVista VistaDeRequisito(RequisitoCongelado r) => new(r.Id, r.Texto, r.Obligatorio, r.Modalidad, r.NombreDocumento, r.Condicion);

    internal static AdjuntoVista VistaDeAdjunto(Adjunto a)
        => new(a.Id, a.Rol, a.RequisitoId, a.NombreOriginalEnClaro ?? string.Empty, a.TipoContenido, a.TamanoBytes, a.Sha256, a.SubidoEn);

    private static ExpedientePresentadoVista VistaDePresentado(Expediente expediente, Guid constanciaId)
        => new(expediente.Id, expediente.NumeroVisible, expediente.Estado, expediente.CostoCongelado.ToString(), constanciaId,
            expediente.Estado == EstadoDeExpediente.PendientePago);
}
