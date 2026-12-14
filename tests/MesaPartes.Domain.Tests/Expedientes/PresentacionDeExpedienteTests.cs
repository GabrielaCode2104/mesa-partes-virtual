using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Plazos;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Domain.Tests.Expedientes;

/// <summary>
/// T238 (FR-207, FR-213, FR-253, FR-270, FR-272; data-model.md <c>expedientes.*</c>, <c>movimientos.*</c>): copia congelada
/// del trámite, requisitos que corresponden según la relación y estado inicial del expediente según el costo. Fallan hasta que
/// T248 cree Domain.Expedientes.
/// </summary>
public sealed class PresentacionDeExpedienteTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Secretaria = Guid.NewGuid();
    private static readonly Guid Direccion = Guid.NewGuid();
    private static readonly Guid Solicitante = Guid.NewGuid();
    private static readonly Guid Clave = Guid.NewGuid();

    // Martes 1 de diciembre de 2026 a las 10:00 en Lima.
    private static readonly DateTimeOffset Presentado = new(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(-5));

    private static HorarioDeAtencion Horario()
        => HorarioDeAtencion.Crear(Enumerable.Range(1, 5).SelectMany(dia => new[]
        {
            new TramoDeAtencion(dia, new TimeOnly(8, 0), new TimeOnly(13, 0)),
            new TramoDeAtencion(dia, new TimeOnly(14, 0), new TimeOnly(17, 0)),
        })).Valor;

    private static Tramite Traslado(decimal costo = 20m)
        => Tramite.Crear(Institucion, "Traslado", "Traslado a otra institución.", Dinero.Crear(costo).Valor, 3, Secretaria,
        [
            new NuevoRequisito("Solicitud dirigida al director", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre),
            new NuevoRequisito("Carta poder simple", true, ModalidadDeRequisito.Adjuntar, "Carta poder", CondicionDeRequisito.RepresentanteNoPadreMadre),
            new NuevoRequisito("Declaración de no tener deuda", false, ModalidadDeRequisito.Declarar, null, CondicionDeRequisito.Siempre),
        ],
        [new NuevoPaso(Secretaria, AccionDePaso.RevisarRequisitos), new NuevoPaso(Direccion, AccionDePaso.AprobarFirmar)]).Valor;

    private static Resultado<ExpedientePresentado> Presentar(Tramite tramite)
        => Expediente.Presentar(
            Institucion, NumeroDeExpediente.Crear(2026, 7), TramiteCongelado.Desde(tramite), Solicitante, Clave, Presentado, Horario(),
            new HashSet<DateOnly>());

    // ---------- borrador de origen (T371, FR-285) ----------

    [Fact]
    public void El_expediente_recuerda_el_borrador_del_que_salio_una_sola_vez()
    {
        var expediente = Presentar(Traslado()).Valor.Expediente;
        var borrador = Guid.NewGuid();
        Assert.Null(expediente.BorradorOrigenId);

        expediente.RegistrarBorradorDeOrigen(borrador);

        Assert.Equal(borrador, expediente.BorradorOrigenId);
        Assert.Throws<InvalidOperationException>(() => expediente.RegistrarBorradorDeOrigen(Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => Presentar(Traslado()).Valor.Expediente.RegistrarBorradorDeOrigen(Guid.Empty));
    }

    // ---------- copia congelada (FR-253) ----------

    [Fact]
    public void La_copia_congelada_guarda_nombre_descripcion_costo_plazo_area_requisitos_y_ruta_en_su_orden()
    {
        var tramite = Traslado();

        var copia = TramiteCongelado.Desde(tramite);

        Assert.Equal(tramite.Id, copia.TramiteId);
        Assert.Equal("Traslado", copia.Nombre);
        Assert.Equal("Traslado a otra institución.", copia.Descripcion);
        Assert.Equal("20.00", copia.Costo.ToString());
        Assert.Equal(3, copia.PlazoDiasHabiles);
        Assert.Equal(Secretaria, copia.AreaId);
        Assert.Equal(["Solicitud dirigida al director", "Carta poder simple", "Declaración de no tener deuda"], copia.Requisitos.Select(r => r.Texto));
        Assert.Equal([1, 2, 3], copia.Requisitos.Select(r => r.Orden));
        Assert.Equal(CondicionDeRequisito.RepresentanteNoPadreMadre, copia.Requisitos[1].Condicion);
        Assert.Equal("Carta poder", copia.Requisitos[1].NombreDocumento);
        Assert.Equal([Secretaria, Direccion], copia.Ruta.Select(p => p.AreaId));
        Assert.Equal([AccionDePaso.RevisarRequisitos, AccionDePaso.AprobarFirmar], copia.Ruta.Select(p => p.Accion));
    }

    [Fact]
    public void La_copia_toma_los_requisitos_por_su_orden_aunque_la_coleccion_venga_desordenada()
    {
        var tramite = Traslado();
        var requisitos = tramite.Requisitos.ToList();
        requisitos[0].Orden = 3;
        requisitos[2].Orden = 1;

        var copia = TramiteCongelado.Desde(tramite);

        Assert.Equal(["Declaración de no tener deuda", "Carta poder simple", "Solicitud dirigida al director"], copia.Requisitos.Select(r => r.Texto));
    }

    [Fact]
    public void Editar_el_tramite_despues_no_cambia_la_copia_congelada()
    {
        var tramite = Traslado();
        var copia = TramiteCongelado.Desde(tramite);

        tramite.Editar("Traslado externo", "Otra descripción.", Dinero.Crear(50m).Valor, 10, Direccion,
            [new NuevoRequisito("Otro requisito", true, ModalidadDeRequisito.Declarar, null, CondicionDeRequisito.Siempre)],
            [new NuevoPaso(Direccion, AccionDePaso.RevisarVistoBueno)]);

        Assert.Equal("Traslado", copia.Nombre);
        Assert.Equal("20.00", copia.Costo.ToString());
        Assert.Equal(3, copia.PlazoDiasHabiles);
        Assert.Equal(3, copia.Requisitos.Count);
        Assert.Equal(2, copia.Ruta.Count);
    }

    // ---------- requisitos que corresponden según la relación (FR-270, FR-272) ----------

    [Theory]
    [InlineData(RelacionConElBeneficiario.Propio, false)]
    [InlineData(RelacionConElBeneficiario.Padre, false)]
    [InlineData(RelacionConElBeneficiario.Madre, false)]
    [InlineData(RelacionConElBeneficiario.Apoderado, true)]
    public void La_carta_poder_solo_corresponde_al_apoderado(string relacion, bool pideCartaPoder)
    {
        var copia = TramiteCongelado.Desde(Traslado());

        var exigibles = copia.RequisitosExigibles(relacion);

        Assert.Equal(pideCartaPoder, exigibles.Any(r => r.Texto == "Carta poder simple"));
        Assert.Contains(exigibles, r => r.Texto == "Solicitud dirigida al director");
        Assert.Contains(exigibles, r => r.Texto == "Declaración de no tener deuda");
        Assert.Equal(exigibles.OrderBy(r => r.Orden), exigibles); // conservan el orden de la institución
    }

    // ---------- estado inicial según el costo (FR-213) ----------

    [Fact]
    public void Un_tramite_gratuito_queda_en_revision_con_el_plazo_corriendo_desde_la_presentacion()
    {
        var resultado = Presentar(Traslado(costo: 0m));

        Assert.True(resultado.EsExito, resultado.Error?.Mensaje);
        var expediente = resultado.Valor.Expediente;
        var esperado = CalculadoraDePlazos.Calcular(Presentado, 3, Horario(), new HashSet<DateOnly>()).Valor;
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        Assert.Equal(Presentado, expediente.InicioPlazoEn);
        Assert.Equal(esperado.VenceEn, expediente.VenceEn);
        Assert.Equal(esperado.PorVencerDesde, expediente.PorVencerDesde);
        // Día cero no contado: miércoles 2, jueves 3 y viernes 4; vence el viernes 4 a las 17:00 de Lima.
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 17, 0, 0, TimeSpan.FromHours(-5)), expediente.VenceEn);
    }

    [Fact]
    public void Un_tramite_con_costo_queda_pendiente_de_pago_sin_plazo_y_con_el_costo_congelado()
    {
        var resultado = Presentar(Traslado(costo: 20m));

        Assert.True(resultado.EsExito, resultado.Error?.Mensaje);
        var expediente = resultado.Valor.Expediente;
        Assert.Equal(EstadoDeExpediente.PendientePago, expediente.Estado);
        Assert.Null(expediente.InicioPlazoEn);
        Assert.Null(expediente.VenceEn);
        Assert.Null(expediente.PorVencerDesde);
        Assert.Equal("20.00", expediente.CostoCongelado.ToString());
    }

    [Fact]
    public void El_expediente_guarda_su_numero_la_institucion_el_solicitante_la_clave_y_empieza_en_el_primer_paso_de_la_ruta()
    {
        var tramite = Traslado();

        var expediente = Presentar(tramite).Valor.Expediente;

        Assert.Equal(Institucion, expediente.InstitucionId);
        Assert.Equal(2026, expediente.Anio);
        Assert.Equal(7, expediente.Numero);
        Assert.Equal("2026-000007", expediente.NumeroVisible);
        Assert.Equal(tramite.Id, expediente.TramiteId);
        Assert.Equal("Traslado", expediente.TramiteCongelado.Nombre);
        Assert.Equal(Solicitante, expediente.SolicitanteId);
        Assert.Equal(Clave, expediente.ClaveSolicitud);
        Assert.Equal(Presentado, expediente.PresentadoEn);
        Assert.Equal(Secretaria, expediente.AreaActualId);
        Assert.Equal(1, expediente.PasoRutaActual);
        Assert.Equal(1, expediente.Version);
    }

    [Fact]
    public void La_presentacion_escribe_el_primer_movimiento_presentado_a_nombre_del_solicitante()
    {
        var presentado = Presentar(Traslado()).Valor;

        var movimiento = presentado.Movimiento;
        Assert.Equal(presentado.Expediente.Id, movimiento.ExpedienteId);
        Assert.Equal(Institucion, movimiento.InstitucionId);
        Assert.Equal(1, movimiento.Secuencia);
        Assert.Equal(AccionDeMovimiento.Presentado, movimiento.Accion);
        Assert.Equal(Solicitante, movimiento.ActorId);
        Assert.Equal("administrado", movimiento.ActorRol);
        Assert.Equal(Presentado, movimiento.OcurridoEn);
        Assert.Null(movimiento.Comentario);
    }

    [Fact]
    public void Un_tramite_gratuito_sin_horario_no_se_puede_presentar_porque_el_plazo_no_se_puede_calcular()
    {
        var resultado = Expediente.Presentar(
            Institucion, NumeroDeExpediente.Crear(2026, 1), TramiteCongelado.Desde(Traslado(costo: 0m)), Solicitante, Clave, Presentado,
            HorarioDeAtencion.Crear([]).Valor, new HashSet<DateOnly>());

        Assert.True(resultado.EsFallo);
        Assert.Equal("sin_horario_de_atencion", resultado.Error!.Codigo);
    }
}
