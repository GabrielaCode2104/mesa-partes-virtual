using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;
using static MesaPartes.Domain.Tests.Expedientes.EscenarioDeGestion;

namespace MesaPartes.Domain.Tests.Expedientes;

/// <summary>
/// T279 (FR-229, FR-230, FR-232, FR-234 a FR-236, FR-239, FR-266; data-model.md <c>movimientos.*</c>): los movimientos del
/// personal sobre el expediente. Cada uno consulta la tabla de transiciones, escribe la hoja de ruta con la secuencia recibida
/// y sube la versión; si no corresponde, no cambia nada.
/// </summary>
public class GestionDeExpedienteTests
{
    [Fact]
    public void Verificar_y_derivar_sin_destino_va_al_siguiente_paso_sugerido_y_escribe_verificado_y_derivado()
    {
        var expediente = Presentar();
        var mesa = Mesa();

        var cambio = expediente.VerificarYDerivar(mesa, TodoConforme(expediente), null, null, "Revisar en el día.", null, 2, Lima(2, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.Derivado, expediente.Estado);
        Assert.Equal(Secretaria, expediente.AreaActualId);
        Assert.Null(expediente.PersonaAsignadaId);
        Assert.Equal(2, expediente.PasoRutaActual);
        Assert.Equal(2, expediente.Version);

        var (verificado, derivado) = (cambio.Valor.Movimientos[0], cambio.Valor.Movimientos[1]);
        Assert.Equal(AccionDeMovimiento.Verificado, verificado.Accion);
        Assert.Equal(2, verificado.Secuencia);
        Assert.Equal(AccionDeMovimiento.Derivado, derivado.Accion);
        Assert.Equal(3, derivado.Secuencia);
        Assert.Equal(mesa.Id, derivado.ActorId);
        Assert.Equal(Roles.MesaDePartes, derivado.ActorRol);
        Assert.Equal(MesaDePartes, derivado.AreaOrigenId);
        Assert.Equal(Secretaria, derivado.AreaDestinoId);
        Assert.Equal(EstadoDeExpediente.EnRevision, derivado.EstadoAnterior);
        Assert.Equal(EstadoDeExpediente.Derivado, derivado.EstadoNuevo);
        Assert.False(derivado.EsDesvio);
        Assert.Equal("Revisar en el día.", derivado.Comentario);
        Assert.Equal(Lima(2, 9), derivado.OcurridoEn);
    }

    // T517 (FR-328): cuando el primer paso de la ruta no es el de mesa de partes, la primera derivación va a ese primer paso.

    [Fact]
    public void Con_una_ruta_que_empieza_en_otra_oficina_la_primera_derivacion_va_al_primer_paso_desde_mesa_de_partes_y_no_es_desvio()
    {
        var expediente = Presentar(TramiteQueEmpiezaEnSecretaria());
        var mesa = Mesa();

        var cambio = expediente.VerificarYDerivar(mesa, TodoConforme(expediente), null, null, null, null, 2, Lima(2, 9));

        Assert.True(cambio.EsExito, cambio.Error?.Mensaje);
        var derivado = cambio.Valor.Movimientos[1];
        Assert.False(derivado.EsDesvio);
        Assert.Equal(MesaDePartes, derivado.AreaOrigenId);
        Assert.Equal(Secretaria, derivado.AreaDestinoId);
        Assert.Equal(Secretaria, expediente.AreaActualId);
        Assert.Equal(EstadoDeExpediente.Derivado, expediente.Estado);
        Assert.Equal(1, expediente.PasoRutaActual); // el primer paso queda en curso, ya no hay otro paso por empezar
    }

    [Fact]
    public void Con_una_ruta_que_empieza_en_otra_oficina_indicar_el_primer_paso_tampoco_es_desvio_ni_pide_motivo()
    {
        var expediente = Presentar(TramiteQueEmpiezaEnSecretaria());

        var cambio = expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), Secretaria, null, null, null, 2, Lima(2, 9));

        Assert.True(cambio.EsExito, cambio.Error?.Mensaje);
        Assert.False(cambio.Valor.Movimientos[1].EsDesvio);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Con_una_ruta_que_empieza_en_otra_oficina_elegir_otra_distinta_del_primer_paso_sigue_siendo_desvio(bool conMotivo)
    {
        var expediente = Presentar(TramiteQueEmpiezaEnSecretaria());

        var cambio = expediente.VerificarYDerivar(
            Mesa(), TodoConforme(expediente), Direccion, null, null, conMotivo ? "Dirección lo atiende primero." : null, 2, Lima(2, 9));

        Assert.Equal(conMotivo, cambio.EsExito);
        if (conMotivo)
        {
            var derivado = cambio.Valor.Movimientos[1];
            Assert.True(derivado.EsDesvio);
            Assert.Equal(MesaDePartes, derivado.AreaOrigenId);
            Assert.Equal(Direccion, expediente.AreaActualId);
            Assert.Equal(1, expediente.PasoRutaActual);
        }
        else
        {
            Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        }
    }

    [Fact]
    public void Con_una_ruta_que_empieza_en_otra_oficina_tras_la_primera_derivacion_el_siguiente_paso_sigue_siendo_el_segundo()
    {
        var expediente = Presentar(TramiteQueEmpiezaEnSecretaria());
        expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), null, null, null, null, 2, Lima(2, 9));
        var secretaria = ResponsableDe(Secretaria);
        Assert.True(expediente.Tomar(secretaria, 4, Lima(2, 10)).EsExito);

        var cambio = expediente.DarVistoBuenoYDerivar(secretaria, null, null, "Visto bueno de Rosa", 5, Lima(2, 11));

        Assert.True(cambio.EsExito, cambio.Error?.Mensaje);
        Assert.False(cambio.Valor.Movimientos[1].EsDesvio);
        Assert.Equal(Direccion, expediente.AreaActualId);
        Assert.Equal(2, expediente.PasoRutaActual);
    }

    [Fact]
    public void Con_la_ruta_que_empieza_en_mesa_de_partes_la_primera_derivacion_sigue_yendo_al_segundo_paso()
    {
        var expediente = Presentar();

        var cambio = expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), null, null, null, null, 2, Lima(2, 9));

        Assert.True(cambio.EsExito, cambio.Error?.Mensaje);
        Assert.Equal(MesaDePartes, cambio.Valor.Movimientos[1].AreaOrigenId);
        Assert.Equal(Secretaria, expediente.AreaActualId);
        Assert.Equal(2, expediente.PasoRutaActual);
    }

    [Fact]
    public void El_resultado_por_requisito_queda_en_la_hoja_de_ruta_ligado_al_movimiento_verificado()
    {
        var expediente = Presentar();

        var cambio = expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), null, null, null, null, 2, Lima(2, 9)).Valor;

        var fila = Assert.Single(cambio.Verificaciones);
        Assert.Equal(cambio.Movimientos[0].Id, fila.MovimientoId);
        Assert.Equal(Clave(expediente, 0), fila.RequisitoClave);
        Assert.True(fila.Conforme);
        Assert.Equal(Institucion, fila.InstitucionId);
    }

    [Fact]
    public void Con_un_requisito_no_conforme_no_se_deriva_y_responde_requisito_faltante()
    {
        var expediente = Presentar();
        var verificacion = VerificacionDeRequisitos.Crear(expediente.TramiteCongelado, RelacionConElBeneficiario.Propio,
            [new FilaDeVerificacion(Clave(expediente, 0), false)]).Valor;

        var cambio = expediente.VerificarYDerivar(Mesa(), verificacion, null, null, null, null, 2, Lima(2, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("requisito_faltante", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        Assert.Equal(1, expediente.Version);
    }

    [Fact]
    public void Derivar_a_otra_area_que_la_sugerida_exige_motivo()
    {
        var expediente = Presentar();

        var cambio = expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), Tesoreria, null, null, "  ", 2, Lima(2, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        Assert.Equal(MesaDePartes, expediente.AreaActualId);
    }

    [Fact]
    public void Un_desvio_con_motivo_queda_marcado_lleva_el_motivo_y_no_avanza_el_paso_sugerido()
    {
        var expediente = Presentar();

        var cambio = expediente.VerificarYDerivar(
            Mesa(), TodoConforme(expediente), Tesoreria, null, null, "Debe revisar primero la deuda.", 2, Lima(2, 9));

        Assert.True(cambio.EsExito);
        var derivado = cambio.Valor.Movimientos[1];
        Assert.True(derivado.EsDesvio);
        Assert.Equal("Debe revisar primero la deuda.", derivado.Comentario);
        Assert.Equal(Tesoreria, derivado.AreaDestinoId);
        Assert.Equal(Tesoreria, expediente.AreaActualId);
        Assert.Equal(1, expediente.PasoRutaActual);
    }

    [Fact]
    public void Derivar_al_area_sugerida_aunque_se_indique_no_es_desvio()
    {
        var expediente = Presentar();

        var cambio = expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), Secretaria, null, null, null, 2, Lima(2, 9));

        Assert.True(cambio.EsExito);
        Assert.False(cambio.Valor.Movimientos[1].EsDesvio);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Una_indicacion_de_mas_de_500_caracteres_es_validacion_y_no_deriva(bool desvio)
    {
        // T393 (enmienda 15): el dominio aplica el maxLength 500 del contrato verificarYDerivar.
        var expediente = Presentar();
        var indicacion = new string('i', Expediente.LongitudMaximaDelComentario + 1);

        var cambio = desvio
            ? expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), Tesoreria, null, indicacion, "Debe revisar primero la deuda.", 2, Lima(2, 9))
            : expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), null, null, indicacion, null, 2, Lima(2, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        Assert.Equal(MesaDePartes, expediente.AreaActualId);
        Assert.Equal(1, expediente.Version);
    }

    [Fact]
    public void Una_indicacion_de_500_caracteres_exactos_deriva_y_queda_en_el_movimiento()
    {
        var expediente = Presentar();
        var indicacion = new string('i', Expediente.LongitudMaximaDelComentario);

        var cambio = expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), null, null, $" {indicacion} ", null, 2, Lima(2, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(indicacion, cambio.Valor.Movimientos[1].Comentario);
    }

    [Fact]
    public void Un_motivo_de_desvio_de_mas_de_500_caracteres_es_validacion_y_no_deriva()
    {
        // T394 (enmienda 16): el dominio aplica el maxLength 500 del motivoDesvio del contrato verificarYDerivar.
        var expediente = Presentar();

        var cambio = expediente.VerificarYDerivar(
            Mesa(), TodoConforme(expediente), Tesoreria, null, null, new string('d', Expediente.LongitudMaximaDelComentario + 1), 2, Lima(2, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        Assert.Equal(MesaDePartes, expediente.AreaActualId);
        Assert.Equal(1, expediente.Version);
    }

    [Fact]
    public void Un_motivo_de_desvio_de_500_caracteres_exactos_deriva_como_desvio()
    {
        var expediente = Presentar();
        var motivo = new string('d', Expediente.LongitudMaximaDelComentario);

        var cambio = expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), Tesoreria, null, null, $" {motivo} ", 2, Lima(2, 9));

        Assert.True(cambio.EsExito);
        Assert.True(cambio.Valor.Movimientos[1].EsDesvio);
        Assert.Equal(motivo, cambio.Valor.Movimientos[1].Comentario);
    }

    [Fact]
    public void Derivar_a_una_persona_la_deja_asignada()
    {
        var expediente = Presentar();
        var persona = Guid.NewGuid();

        var cambio = expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), null, persona, null, null, 2, Lima(2, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(persona, expediente.PersonaAsignadaId);
        Assert.Equal(persona, cambio.Valor.Movimientos[1].PersonaDestinoId);
    }

    [Theory]
    [InlineData(Roles.ResponsableDeArea)]
    [InlineData(Roles.Director)]
    [InlineData(Roles.AdministradorDeInstitucion)]
    public void Solo_mesa_de_partes_verifica_y_deriva(string rol)
    {
        var expediente = Presentar();
        var actor = new ActorDeGestion(Guid.NewGuid(), rol, MesaDePartes, "idx");

        var cambio = expediente.VerificarYDerivar(actor, TodoConforme(expediente), null, null, null, null, 2, Lima(2, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("transicion_no_permitida", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
    }

    [Fact]
    public void Un_expediente_pendiente_de_pago_no_se_verifica()
    {
        var tramite = Tramite() with { Costo = Domain.Compartido.Dinero.Crear(30m).Valor };
        var expediente = Presentar(tramite);

        var cambio = expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), null, null, null, null, 2, Lima(2, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("transicion_no_permitida", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.PendientePago, expediente.Estado);
    }

    [Fact]
    public void El_responsable_del_area_toma_el_expediente_y_queda_asignado()
    {
        var expediente = Presentar();
        DerivarASecretaria(expediente);
        var responsable = ResponsableDe(Secretaria);

        var cambio = expediente.Tomar(responsable, 4, Lima(3, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.EnAtencion, expediente.Estado);
        Assert.Equal(responsable.Id, expediente.PersonaAsignadaId);
        Assert.Equal(AccionDeMovimiento.Tomado, Assert.Single(cambio.Valor.Movimientos).Accion);
        Assert.Equal(3, expediente.Version);
    }

    [Fact]
    public void El_responsable_de_otra_area_no_toma_el_expediente()
    {
        var expediente = Presentar();
        DerivarASecretaria(expediente);

        var cambio = expediente.Tomar(ResponsableDe(Tesoreria), 4, Lima(3, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("sin_permiso", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Derivado, expediente.Estado);
    }

    [Fact]
    public void Un_expediente_derivado_a_una_persona_solo_lo_toma_esa_persona()
    {
        var expediente = Presentar();
        var persona = ResponsableDe(Secretaria);
        expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), null, persona.Id, null, null, 2, Lima(2, 9));

        Assert.Equal("sin_permiso", expediente.Tomar(ResponsableDe(Secretaria), 4, Lima(3, 9)).Error!.Codigo);
        Assert.True(expediente.Tomar(persona, 4, Lima(3, 9)).EsExito);
    }

    [Fact]
    public void Devolver_un_derivado_lo_regresa_a_revision_en_mesa_de_partes_con_el_motivo()
    {
        var expediente = Presentar();
        var hoja = DerivarASecretaria(expediente);

        var cambio = expediente.Devolver(ResponsableDe(Secretaria), "Falta la firma del padre.", hoja, 4, Lima(3, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        Assert.Equal(MesaDePartes, expediente.AreaActualId);
        Assert.Null(expediente.PersonaAsignadaId);
        Assert.Equal(1, expediente.PasoRutaActual);
        var devuelto = Assert.Single(cambio.Valor.Movimientos);
        Assert.Equal(AccionDeMovimiento.Devuelto, devuelto.Accion);
        Assert.Equal("Falta la firma del padre.", devuelto.Comentario);
        Assert.Equal(Secretaria, devuelto.AreaOrigenId);
        Assert.Equal(MesaDePartes, devuelto.AreaDestinoId);
    }

    [Fact]
    public void Devolver_desde_la_atencion_tambien_regresa_al_area_anterior()
    {
        var expediente = Presentar();
        var hoja = DerivarASecretaria(expediente);
        var responsable = ResponsableDe(Secretaria);
        hoja.AddRange(expediente.Tomar(responsable, 4, Lima(3, 9)).Valor.Movimientos);

        var cambio = expediente.Devolver(responsable, "No corresponde a esta área.", hoja, 5, Lima(3, 10));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        Assert.Equal(MesaDePartes, expediente.AreaActualId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no")]
    public void Devolver_exige_un_motivo_de_al_menos_tres_caracteres(string? motivo)
    {
        var expediente = Presentar();
        var hoja = DerivarASecretaria(expediente);

        var cambio = expediente.Devolver(ResponsableDe(Secretaria), motivo, hoja, 4, Lima(3, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Derivado, expediente.Estado);
    }

    [Fact]
    public void Un_motivo_de_devolucion_de_mas_de_500_caracteres_es_validacion_y_no_devuelve()
    {
        // T394 (enmienda 16): el dominio aplica el maxLength 500 del motivo de ConMotivo.
        var expediente = Presentar();
        var hoja = DerivarASecretaria(expediente);
        var version = expediente.Version;

        var cambio = expediente.Devolver(ResponsableDe(Secretaria), new string('v', Expediente.LongitudMaximaDelComentario + 1), hoja, 4, Lima(3, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Derivado, expediente.Estado);
        Assert.Equal(Secretaria, expediente.AreaActualId);
        Assert.Equal(version, expediente.Version);
    }

    [Fact]
    public void Un_motivo_de_devolucion_de_500_caracteres_exactos_devuelve()
    {
        var expediente = Presentar();
        var hoja = DerivarASecretaria(expediente);
        var motivo = new string('v', Expediente.LongitudMaximaDelComentario);

        var cambio = expediente.Devolver(ResponsableDe(Secretaria), $" {motivo} ", hoja, 4, Lima(3, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        Assert.Equal(motivo, cambio.Valor.Movimientos[0].Comentario);
    }

    [Fact]
    public void Enviar_a_aprobacion_exige_el_documento_de_respuesta()
    {
        var expediente = Presentar();
        DerivarASecretaria(expediente);
        var responsable = ResponsableDe(Secretaria);
        expediente.Tomar(responsable, 4, Lima(3, 9));

        var sinDocumento = expediente.EnviarAAprobacion(responsable, false, 5, Lima(3, 10));
        Assert.Equal("documento_de_respuesta_requerido", sinDocumento.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnAtencion, expediente.Estado);

        var cambio = expediente.EnviarAAprobacion(responsable, true, 5, Lima(3, 10));
        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.ParaAprobacion, expediente.Estado);
        Assert.Equal(AccionDeMovimiento.EnviadoAAprobacion, Assert.Single(cambio.Valor.Movimientos).Accion);
    }

    [Fact]
    public void Solo_la_persona_asignada_envia_a_aprobacion()
    {
        var expediente = Presentar();
        DerivarASecretaria(expediente);
        expediente.Tomar(ResponsableDe(Secretaria), 4, Lima(3, 9));

        var cambio = expediente.EnviarAAprobacion(ResponsableDe(Secretaria), true, 5, Lima(3, 10));

        Assert.True(cambio.EsFallo);
        Assert.Equal("sin_permiso", cambio.Error!.Codigo);
    }

    [Fact]
    public void El_director_devuelve_un_expediente_para_aprobacion_a_la_atencion()
    {
        var expediente = Presentar();
        var hoja = DerivarASecretaria(expediente);
        var responsable = ResponsableDe(Secretaria);
        expediente.Tomar(responsable, 4, Lima(3, 9));
        expediente.EnviarAAprobacion(responsable, true, 5, Lima(3, 10));

        var cambio = expediente.Devolver(Director(), "Corrija la fecha del documento.", hoja, 6, Lima(4, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.EnAtencion, expediente.Estado);
        Assert.Equal(Secretaria, expediente.AreaActualId);
        Assert.Equal(responsable.Id, expediente.PersonaAsignadaId);
    }

    [Fact]
    public void El_director_con_area_toma_envia_a_aprobacion_y_devuelve_lo_derivado_a_su_area()
    {
        // Enmienda 19 (FR-237): atiende lo derivado a su área como el responsable de área.
        var director = new ActorDeGestion(Guid.NewGuid(), Roles.Director, Secretaria, "idx-director");
        var expediente = Presentar();
        DerivarASecretaria(expediente);

        var tomado = expediente.Tomar(director, 4, Lima(3, 9));
        var enviado = expediente.EnviarAAprobacion(director, true, 5, Lima(3, 10));

        Assert.True(tomado.EsExito);
        Assert.True(enviado.EsExito);
        Assert.Equal(EstadoDeExpediente.ParaAprobacion, expediente.Estado);

        var otro = Presentar();
        var hojaDelOtro = DerivarASecretaria(otro);
        hojaDelOtro.AddRange(otro.Tomar(director, 4, Lima(3, 9)).Valor.Movimientos);
        var devuelto = otro.Devolver(director, "No corresponde a esta área.", hojaDelOtro, 5, Lima(3, 10));
        Assert.True(devuelto.EsExito);
        Assert.Equal(EstadoDeExpediente.EnRevision, otro.Estado);
        Assert.Equal(MesaDePartes, otro.AreaActualId);
    }

    [Fact]
    public void El_director_de_otra_area_o_sin_area_no_atiende_lo_derivado()
    {
        var sinArea = new ActorDeGestion(Guid.NewGuid(), Roles.Director, null, "idx-director");
        var expediente = Presentar();
        var hoja = DerivarASecretaria(expediente);

        Assert.Equal("sin_permiso", expediente.Tomar(Director(), 4, Lima(3, 9)).Error!.Codigo);
        Assert.Equal("sin_permiso", expediente.Tomar(sinArea, 4, Lima(3, 9)).Error!.Codigo);
        Assert.Equal("sin_permiso", expediente.Devolver(Director(), "No corresponde a esta área.", hoja, 4, Lima(3, 9)).Error!.Codigo);
        Assert.Equal("sin_permiso", expediente.Devolver(sinArea, "No corresponde a esta área.", hoja, 4, Lima(3, 9)).Error!.Codigo);

        var responsable = ResponsableDe(Secretaria);
        expediente.Tomar(responsable, 4, Lima(3, 9));
        Assert.Equal("sin_permiso", expediente.EnviarAAprobacion(Director(), true, 5, Lima(3, 10)).Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnAtencion, expediente.Estado);
        Assert.Equal(responsable.Id, expediente.PersonaAsignadaId);
    }

    [Fact]
    public void Una_transicion_rechazada_no_escribe_movimientos_ni_sube_la_version()
    {
        var expediente = Presentar();

        var cambio = expediente.Tomar(ResponsableDe(MesaDePartes), 2, Lima(2, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("transicion_no_permitida", cambio.Error!.Codigo);
        Assert.Equal(Domain.Compartido.TipoDeError.Conflicto, cambio.Error.Tipo);
        Assert.Equal(1, expediente.Version);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
    }
}
