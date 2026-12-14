using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Firmas;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Seguridad;
using static MesaPartes.Domain.Tests.Expedientes.EscenarioDeGestion;

namespace MesaPartes.Domain.Tests.Expedientes;

/// <summary>
/// T439 (enmienda 23, FR-248, FR-250, FR-251, FR-302, FR-303; data-model.md <c>notificaciones_casilla.*</c>): notificar un
/// expediente resuelto deposita la respuesta firmada en la casilla del solicitante y lo deja notificado. Notifica mesa de partes en
/// cualquier área o el responsable del área actual; el director no notifica. Un notificado se archiva con motivo, por mesa de
/// partes o por el responsable de área o el director del área actual. Si no corresponde, el expediente no cambia.
/// </summary>
/// <remarks>
/// Septiembre de 2026 sin feriados: el jueves 03/09 se envía a aprobación, el viernes 04/09 a las 10:00 se firma y el expediente
/// queda resuelto en Secretaría con la misma responsable. El lunes 07/09 es hábil.
/// </remarks>
public class NotificarYArchivarTests
{
    private static readonly byte[] Certificado = "%PDF-1.7 certificado de estudios"u8.ToArray();

    private static readonly Guid Casilla = Guid.NewGuid();

    /// <summary>Lleva el expediente a «resuelto» por la ruta sugerida (secuencias 2 a 6) y devuelve la firma vigente.</summary>
    private static Firma Resuelto(Expediente expediente)
    {
        DerivarASecretaria(expediente);
        var responsable = ResponsableDe(Secretaria);
        Assert.True(expediente.Tomar(responsable, 4, Lima(3, 9)).EsExito);
        Assert.True(expediente.EnviarAAprobacion(responsable, true, 5, Lima(3, 10)).EsExito);
        var adjunto = Adjunto.DeRespuesta(Institucion, expediente.Id, "Certificado.pdf", ReglasDeDocumentos.Validar(Certificado).Valor, Lima(3, 10));
        return expediente.Resolver(Director(), ResultadoDeFirma.Aprobado, null, new DocumentoAFirmar(adjunto, Certificado), 6, Lima(4, 10))
            .Valor.Firma!;
    }

    private static Domain.Compartido.Resultado<CambioDeGestion> Notificar(
        Expediente expediente, ActorDeGestion actor, Firma firma, DateTimeOffset cuando, int secuencia = 7)
        => expediente.Notificar(actor, firma, Casilla, Horario, SinInhabiles, secuencia, cuando);

    /// <summary>Expediente notificado por mesa de partes el lunes 07/09 a las 10:00 (secuencia 7).</summary>
    private static Expediente Notificado()
    {
        var expediente = Presentar();
        var firma = Resuelto(expediente);
        Assert.True(Notificar(expediente, Mesa(), firma, Lima(7, 10)).EsExito);
        return expediente;
    }

    private static ActorDeGestion DirectorDe(Guid area) => new(Guid.NewGuid(), Roles.Director, area, "idx-director");

    private static void SinCambios(Expediente expediente, string estado, int version)
    {
        Assert.Equal(estado, expediente.Estado);
        Assert.Equal(version, expediente.Version);
    }

    // Notificar

    [Fact]
    public void Mesa_de_partes_notifica_un_resuelto_y_deposita_la_respuesta_firmada_en_la_casilla_del_solicitante()
    {
        var expediente = Presentar();
        var firma = Resuelto(expediente);
        var version = expediente.Version;
        var asignada = expediente.PersonaAsignadaId;
        var mesa = Mesa();

        var cambio = Notificar(expediente, mesa, firma, Lima(7, 10));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.Notificado, expediente.Estado);
        Assert.Equal(version + 1, expediente.Version);
        Assert.Equal(Secretaria, expediente.AreaActualId);
        Assert.Equal(asignada, expediente.PersonaAsignadaId);

        var movimiento = Assert.Single(cambio.Valor.Movimientos);
        Assert.Equal(AccionDeMovimiento.Notificado, movimiento.Accion);
        Assert.Equal(7, movimiento.Secuencia);
        Assert.Equal(mesa.Id, movimiento.ActorId);
        Assert.Equal(Roles.MesaDePartes, movimiento.ActorRol);
        Assert.Equal(EstadoDeExpediente.Resuelto, movimiento.EstadoAnterior);
        Assert.Equal(EstadoDeExpediente.Notificado, movimiento.EstadoNuevo);
        Assert.Null(movimiento.Comentario);
        Assert.Equal(Lima(7, 10), movimiento.OcurridoEn);

        var notificacion = cambio.Valor.Notificacion;
        Assert.NotNull(notificacion);
        Assert.Equal(TipoDeNotificacion.Respuesta, notificacion.Tipo);
        Assert.Equal(Institucion, notificacion.InstitucionId);
        Assert.Equal(expediente.Id, notificacion.ExpedienteId);
        Assert.Equal(Casilla, notificacion.CasillaId);
        Assert.Equal(firma.AdjuntoId, notificacion.AdjuntoId);
        Assert.Equal("Respuesta del expediente 2026-000001", notificacion.Titulo);
        Assert.Equal(Lima(7, 10), notificacion.DepositadaEn);
        Assert.Equal(Lima(7, 10), notificacion.SurteEfectoEn);
        Assert.Equal(Lima(14, 17), notificacion.PlazoConfirmacionHasta);
        Assert.Null(cambio.Valor.Firma);
    }

    [Fact]
    public void Fuera_del_horario_la_respuesta_surte_efecto_a_la_apertura_del_siguiente_dia_habil()
    {
        var expediente = Presentar();
        var firma = Resuelto(expediente);

        // Viernes 04/09 a las 18:40: surte efecto el lunes 07/09 a las 8:00 y se cuentan cinco días hábiles desde ahí.
        var notificacion = Notificar(expediente, Mesa(), firma, Lima(4, 18, 40)).Valor.Notificacion!;

        Assert.Equal(Lima(4, 18, 40), notificacion.DepositadaEn);
        Assert.Equal(Lima(7, 8), notificacion.SurteEfectoEn);
        Assert.Equal(Lima(14, 17), notificacion.PlazoConfirmacionHasta);
    }

    [Fact]
    public void El_responsable_del_area_actual_notifica()
    {
        var expediente = Presentar();
        var firma = Resuelto(expediente);
        var responsable = ResponsableDe(Secretaria);

        var cambio = Notificar(expediente, responsable, firma, Lima(7, 10));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.Notificado, expediente.Estado);
        Assert.Equal(Roles.ResponsableDeArea, Assert.Single(cambio.Valor.Movimientos).ActorRol);
    }

    [Fact]
    public void El_responsable_de_otra_area_recibe_sin_permiso_y_el_expediente_no_cambia()
    {
        var expediente = Presentar();
        var firma = Resuelto(expediente);
        var version = expediente.Version;

        var cambio = Notificar(expediente, ResponsableDe(Tesoreria), firma, Lima(7, 10));

        Assert.True(cambio.EsFallo);
        Assert.Equal("sin_permiso", cambio.Error!.Codigo);
        SinCambios(expediente, EstadoDeExpediente.Resuelto, version);
    }

    [Fact]
    public void El_director_no_notifica_ni_siquiera_en_su_area()
    {
        var expediente = Presentar();
        var firma = Resuelto(expediente);
        var version = expediente.Version;

        foreach (var director in new[] { Director(), DirectorDe(Secretaria) })
        {
            var cambio = Notificar(expediente, director, firma, Lima(7, 10));

            Assert.True(cambio.EsFallo);
            Assert.Equal("transicion_no_permitida", cambio.Error!.Codigo);
        }

        SinCambios(expediente, EstadoDeExpediente.Resuelto, version);
    }

    [Fact]
    public void Solo_se_notifica_un_expediente_resuelto()
    {
        var expediente = Presentar();
        var firma = Resuelto(expediente);

        // T490: un resuelto ya no vuelve a atención por la vía de negocio; el estado se fuerza solo para probar la guarda de Notificar.
        typeof(Expediente).GetProperty(nameof(Expediente.Estado))!.GetSetMethod(true)!.Invoke(expediente, [EstadoDeExpediente.EnAtencion]);
        var estado = expediente.Estado;
        var version = expediente.Version;

        var cambio = Notificar(expediente, Mesa(), firma, Lima(7, 10), secuencia: 8);

        Assert.True(cambio.EsFallo);
        Assert.Equal("transicion_no_permitida", cambio.Error!.Codigo);
        SinCambios(expediente, estado, version);
    }

    [Fact]
    public void Un_expediente_ya_notificado_no_se_vuelve_a_notificar()
    {
        var expediente = Presentar();
        var firma = Resuelto(expediente);
        Assert.True(Notificar(expediente, Mesa(), firma, Lima(7, 10)).EsExito);
        var version = expediente.Version;

        var cambio = Notificar(expediente, ResponsableDe(Secretaria), firma, Lima(7, 11), secuencia: 8);

        Assert.True(cambio.EsFallo);
        Assert.Equal("transicion_no_permitida", cambio.Error!.Codigo);
        SinCambios(expediente, EstadoDeExpediente.Notificado, version);
    }

    [Fact]
    public void Sin_horario_de_atencion_no_se_notifica_y_el_expediente_no_cambia()
    {
        var expediente = Presentar();
        var firma = Resuelto(expediente);
        var version = expediente.Version;
        var sinHorario = Domain.Configuracion.HorarioDeAtencion.Crear([]).Valor;

        var cambio = expediente.Notificar(Mesa(), firma, Casilla, sinHorario, SinInhabiles, 7, Lima(7, 10));

        Assert.True(cambio.EsFallo);
        Assert.Equal("sin_horario_de_atencion", cambio.Error!.Codigo);
        SinCambios(expediente, EstadoDeExpediente.Resuelto, version);
    }

    [Fact]
    public void La_firma_de_otro_expediente_es_un_error_de_quien_llama()
    {
        var expediente = Presentar();
        Resuelto(expediente);
        var otro = Presentar();
        var firmaDeOtro = Resuelto(otro);
        var version = expediente.Version;

        Assert.Throws<ArgumentException>(() => Notificar(expediente, Mesa(), firmaDeOtro, Lima(7, 10)));
        SinCambios(expediente, EstadoDeExpediente.Resuelto, version);
    }

    // Archivar el notificado

    [Fact]
    public void Mesa_de_partes_archiva_un_notificado_con_el_motivo_recortado_en_la_hoja_de_ruta()
    {
        var expediente = Notificado();
        var version = expediente.Version;
        var mesa = Mesa();

        var cambio = expediente.Archivar(mesa, "  Trámite concluido y notificado.  ", 8, Lima(8, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.Archivado, expediente.Estado);
        Assert.Equal(version + 1, expediente.Version);
        var movimiento = Assert.Single(cambio.Valor.Movimientos);
        Assert.Equal(AccionDeMovimiento.Archivado, movimiento.Accion);
        Assert.Equal(8, movimiento.Secuencia);
        Assert.Equal(mesa.Id, movimiento.ActorId);
        Assert.Equal(EstadoDeExpediente.Notificado, movimiento.EstadoAnterior);
        Assert.Equal(EstadoDeExpediente.Archivado, movimiento.EstadoNuevo);
        Assert.Equal("Trámite concluido y notificado.", movimiento.Comentario);
        Assert.Equal(Lima(8, 9), movimiento.OcurridoEn);
    }

    [Theory]
    [InlineData(Roles.ResponsableDeArea)]
    [InlineData(Roles.Director)]
    public void El_responsable_de_area_o_el_director_del_area_actual_archivan_el_notificado(string rol)
    {
        var expediente = Notificado();

        var cambio = expediente.Archivar(new ActorDeGestion(Guid.NewGuid(), rol, Secretaria, "idx"), "Trámite concluido.", 8, Lima(8, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.Archivado, expediente.Estado);
        Assert.Equal(rol, Assert.Single(cambio.Valor.Movimientos).ActorRol);
    }

    [Theory]
    [InlineData(Roles.ResponsableDeArea)]
    [InlineData(Roles.Director)]
    public void El_responsable_de_area_o_el_director_de_otra_area_reciben_sin_permiso(string rol)
    {
        var expediente = Notificado();
        var version = expediente.Version;

        var cambio = expediente.Archivar(new ActorDeGestion(Guid.NewGuid(), rol, Tesoreria, "idx"), "Trámite concluido.", 8, Lima(8, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("sin_permiso", cambio.Error!.Codigo);
        SinCambios(expediente, EstadoDeExpediente.Notificado, version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" ab ")]
    public void Archivar_sin_motivo_responde_validacion_y_no_cambia_el_expediente(string? motivo)
    {
        var expediente = Notificado();
        var version = expediente.Version;

        var cambio = expediente.Archivar(Mesa(), motivo, 8, Lima(8, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        SinCambios(expediente, EstadoDeExpediente.Notificado, version);
    }

    [Fact]
    public void Archivar_con_un_motivo_de_mas_de_500_caracteres_responde_validacion()
    {
        var expediente = Notificado();
        var version = expediente.Version;

        var cambio = expediente.Archivar(Mesa(), new string('m', 501), 8, Lima(8, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        Assert.Contains("500", cambio.Error.Mensaje, StringComparison.Ordinal);
        SinCambios(expediente, EstadoDeExpediente.Notificado, version);
    }

    [Fact]
    public void Archivar_acepta_500_caracteres_exactos_medidos_sobre_el_texto_recortado()
    {
        var expediente = Notificado();
        var motivo = new string('m', Expediente.LongitudMaximaDelComentario);

        var cambio = expediente.Archivar(Mesa(), $"  {motivo}  ", 8, Lima(8, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(motivo, Assert.Single(cambio.Valor.Movimientos).Comentario);
    }

    [Fact]
    public void Archivar_un_resuelto_sin_notificar_responde_transicion_no_permitida()
    {
        var expediente = Presentar();
        Resuelto(expediente);
        var version = expediente.Version;

        var cambio = expediente.Archivar(Mesa(), "Trámite concluido.", 7, Lima(7, 10));

        Assert.True(cambio.EsFallo);
        Assert.Equal("transicion_no_permitida", cambio.Error!.Codigo);
        SinCambios(expediente, EstadoDeExpediente.Resuelto, version);
    }
}
