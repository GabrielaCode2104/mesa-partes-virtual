using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Firmas;
using MesaPartes.Domain.Seguridad;
using static MesaPartes.Domain.Tests.Expedientes.EscenarioDeGestion;

namespace MesaPartes.Domain.Tests.Firmas;

/// <summary>
/// T295 (FR-246, FR-247, FR-234, FR-302; enmiendas 16 y 23; data-model.md <c>firmas.*</c>): el director aprueba o deniega y firma
/// con firma electrónica simple. La huella se recalcula al firmar sobre el documento vigente, se puede verificar después y
/// devolver para corregir conserva la firma anterior. Si no corresponde, el expediente no cambia.
/// </summary>
public class FirmaTests
{
    private static readonly byte[] Certificado = "%PDF-1.7 certificado de estudios"u8.ToArray();

    private static readonly byte[] CertificadoCorregido = "%PDF-1.7 certificado de estudios corregido"u8.ToArray();

    private static Adjunto Respuesta(Expediente expediente, byte[] contenido, DateTimeOffset? subidoEn = null)
        => Adjunto.DeRespuesta(Institucion, expediente.Id, "Certificado.pdf", ReglasDeDocumentos.Validar(contenido).Valor,
            subidoEn ?? Lima(3, 10));

    private static DocumentoAFirmar Documento(Expediente expediente, byte[] contenido) => new(Respuesta(expediente, contenido), contenido);

    /// <summary>Lleva el expediente a «para aprobación» por la ruta sugerida (secuencias 2 a 5) y devuelve a la responsable.</summary>
    private static ActorDeGestion ParaAprobacion(Expediente expediente)
    {
        DerivarASecretaria(expediente);
        var responsable = ResponsableDe(Secretaria);
        Assert.True(expediente.Tomar(responsable, 4, Lima(3, 9)).EsExito);
        Assert.True(expediente.EnviarAAprobacion(responsable, true, 5, Lima(3, 10)).EsExito);
        return responsable;
    }

    private static void SinCambios(Expediente expediente, int version)
    {
        Assert.Equal(EstadoDeExpediente.ParaAprobacion, expediente.Estado);
        Assert.Equal(version, expediente.Version);
    }

    [Fact]
    public void Aprobar_firma_el_documento_vigente_y_el_expediente_queda_resuelto_de_vuelta_en_mesa_de_partes()
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        var version = expediente.Version;
        var director = Director();
        var documento = Documento(expediente, Certificado);

        var cambio = expediente.Resolver(director, ResultadoDeFirma.Aprobado, null, documento, 6, Lima(4, 10));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.Resuelto, expediente.Estado);
        Assert.Equal(version + 1, expediente.Version);
        Assert.Equal(MesaDePartes, expediente.AreaActualId); // T491 (FR-302): vuelve a mesa de partes solo para notificar
        Assert.Null(expediente.PersonaAsignadaId);

        var firma = cambio.Valor.Firma;
        Assert.NotNull(firma);
        Assert.NotEqual(Guid.Empty, firma.Id);
        Assert.Equal(Institucion, firma.InstitucionId);
        Assert.Equal(expediente.Id, firma.ExpedienteId);
        Assert.Equal(documento.Adjunto.Id, firma.AdjuntoId);
        Assert.Equal(director.Id, firma.FirmanteId);
        Assert.Equal(ResultadoDeFirma.Aprobado, firma.Resultado);
        Assert.Null(firma.Motivo);
        Assert.Equal(ReglasDeDocumentos.Huella(Certificado), firma.Sha256);
        Assert.Equal(Lima(4, 10), firma.FirmadoEn);

        var movimiento = Assert.Single(cambio.Valor.Movimientos);
        Assert.Equal(AccionDeMovimiento.Resuelto, movimiento.Accion);
        Assert.Equal(6, movimiento.Secuencia);
        Assert.Equal(director.Id, movimiento.ActorId);
        Assert.Equal(Roles.Director, movimiento.ActorRol);
        Assert.Equal(EstadoDeExpediente.ParaAprobacion, movimiento.EstadoAnterior);
        Assert.Equal(EstadoDeExpediente.Resuelto, movimiento.EstadoNuevo);
        Assert.Null(movimiento.Comentario);
        Assert.Equal(Lima(4, 10), movimiento.OcurridoEn);
    }

    [Fact]
    public void La_huella_se_recalcula_sobre_el_contenido_vigente_al_firmar_y_no_se_copia_la_del_adjunto()
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        // El adjunto guarda la huella que tenía al subirse; el contenido vigente es otro (escenario 4 de la historia 6).
        var documento = new DocumentoAFirmar(Respuesta(expediente, Certificado), CertificadoCorregido);

        var firma = expediente.Resolver(Director(), ResultadoDeFirma.Aprobado, null, documento, 6, Lima(4, 10)).Valor.Firma!;

        Assert.Equal(ReglasDeDocumentos.Huella(CertificadoCorregido), firma.Sha256);
        Assert.NotEqual(documento.Adjunto.Sha256, firma.Sha256);
    }

    [Fact]
    public void Denegar_con_motivo_guarda_el_motivo_recortado_en_la_firma_y_en_la_hoja_de_ruta()
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);

        var cambio = expediente.Resolver(Director(), ResultadoDeFirma.Denegado, "  Las notas de 5.º de primaria no están regularizadas.  ",
            Documento(expediente, Certificado), 6, Lima(4, 10));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.Resuelto, expediente.Estado);
        Assert.Equal(ResultadoDeFirma.Denegado, cambio.Valor.Firma!.Resultado);
        Assert.Equal("Las notas de 5.º de primaria no están regularizadas.", cambio.Valor.Firma.Motivo);
        Assert.Equal("Las notas de 5.º de primaria no están regularizadas.", Assert.Single(cambio.Valor.Movimientos).Comentario);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Denegar_sin_motivo_responde_validacion_y_no_cambia_el_expediente(string? motivo)
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        var version = expediente.Version;

        var cambio = expediente.Resolver(Director(), ResultadoDeFirma.Denegado, motivo, Documento(expediente, Certificado), 6, Lima(4, 10));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        SinCambios(expediente, version);
    }

    [Fact]
    public void Denegar_con_un_motivo_de_mas_de_500_caracteres_responde_validacion_y_no_cambia_el_expediente()
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        var version = expediente.Version;

        var cambio = expediente.Resolver(Director(), ResultadoDeFirma.Denegado, new string('m', 501), Documento(expediente, Certificado),
            6, Lima(4, 10));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        Assert.Contains("500", cambio.Error.Mensaje, StringComparison.Ordinal);
        SinCambios(expediente, version);
    }

    [Fact]
    public void Denegar_acepta_500_caracteres_exactos_medidos_sobre_el_texto_recortado()
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        var motivo = new string('m', Expediente.LongitudMaximaDelComentario);

        var cambio = expediente.Resolver(Director(), ResultadoDeFirma.Denegado, $"  {motivo}  ", Documento(expediente, Certificado), 6,
            Lima(4, 10));

        Assert.True(cambio.EsExito);
        Assert.Equal(motivo, cambio.Valor.Firma!.Motivo);
    }

    [Fact]
    public void Aprobar_con_motivo_responde_validacion_porque_el_motivo_solo_se_escribe_al_denegar()
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        var version = expediente.Version;

        var cambio = expediente.Resolver(Director(), ResultadoDeFirma.Aprobado, "Conforme.", Documento(expediente, Certificado), 6, Lima(4, 10));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        SinCambios(expediente, version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("observado")]
    [InlineData("APROBADO")]
    public void Un_resultado_que_no_es_aprobado_ni_denegado_responde_validacion(string? resultado)
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        var version = expediente.Version;

        var cambio = expediente.Resolver(Director(), resultado, null, Documento(expediente, Certificado), 6, Lima(4, 10));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        SinCambios(expediente, version);
    }

    [Theory]
    [InlineData(ResultadoDeFirma.Aprobado, null)]
    [InlineData(ResultadoDeFirma.Denegado, "Falta regularizar las notas.")]
    public void Sin_documento_de_respuesta_no_se_firma_y_responde_documento_de_respuesta_requerido(string resultado, string? motivo)
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        var version = expediente.Version;

        var cambio = expediente.Resolver(Director(), resultado, motivo, null, 6, Lima(4, 10));

        Assert.True(cambio.EsFallo);
        Assert.Equal("documento_de_respuesta_requerido", cambio.Error!.Codigo);
        SinCambios(expediente, version);
    }

    [Fact]
    public void Solo_se_firma_un_documento_de_respuesta_del_mismo_expediente()
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        var validado = ReglasDeDocumentos.Validar(Certificado).Valor;
        var deSubsanacion = Adjunto.DeSubsanacion(Institucion, expediente.Id, null, "Correccion.pdf", validado, Lima(3, 10));
        var deOtroExpediente = Adjunto.DeRespuesta(Institucion, Guid.NewGuid(), "Otro.pdf", validado, Lima(3, 10));

        Assert.Throws<ArgumentException>(() =>
            expediente.Resolver(Director(), ResultadoDeFirma.Aprobado, null, new DocumentoAFirmar(deSubsanacion, Certificado), 6, Lima(4, 10)));
        Assert.Throws<ArgumentException>(() =>
            expediente.Resolver(Director(), ResultadoDeFirma.Aprobado, null, new DocumentoAFirmar(deOtroExpediente, Certificado), 6, Lima(4, 10)));
        SinCambios(expediente, expediente.Version);
    }

    [Fact]
    public void Solo_el_director_resuelve()
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        var version = expediente.Version;

        foreach (var actor in new[] { ResponsableDe(Secretaria), Mesa() })
        {
            var cambio = expediente.Resolver(actor, ResultadoDeFirma.Aprobado, null, Documento(expediente, Certificado), 6, Lima(4, 10));

            Assert.True(cambio.EsFallo);
            Assert.Equal("transicion_no_permitida", cambio.Error!.Codigo);
        }

        SinCambios(expediente, version);
    }

    [Fact]
    public void No_se_firma_un_expediente_que_no_esta_para_aprobacion()
    {
        var expediente = Presentar();
        DerivarASecretaria(expediente);
        expediente.Tomar(ResponsableDe(Secretaria), 4, Lima(3, 9));
        var version = expediente.Version;

        var cambio = expediente.Resolver(Director(), ResultadoDeFirma.Aprobado, null, Documento(expediente, Certificado), 5, Lima(4, 10));

        Assert.True(cambio.EsFallo);
        Assert.Equal("transicion_no_permitida", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnAtencion, expediente.Estado);
        Assert.Equal(version, expediente.Version);
    }

    [Fact]
    public void Un_expediente_ya_resuelto_no_se_vuelve_a_firmar()
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        expediente.Resolver(Director(), ResultadoDeFirma.Aprobado, null, Documento(expediente, Certificado), 6, Lima(4, 10));
        var version = expediente.Version;

        var cambio = expediente.Resolver(Director(), ResultadoDeFirma.Denegado, "Cambio de decisión.", Documento(expediente, Certificado),
            7, Lima(4, 11));

        Assert.True(cambio.EsFallo);
        Assert.Equal("transicion_no_permitida", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Resuelto, expediente.Estado);
        Assert.Equal(version, expediente.Version);
    }

    [Fact]
    public void Firmar_congela_el_nombre_el_cargo_el_area_y_el_codigo_del_firmante()
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        var firmante = new DatosDelFirmante("Jorge Palomino Ccori", "Director", "Dirección", "K7M2-9QXA");

        var firma = expediente.Resolver(Director(), ResultadoDeFirma.Aprobado, null, Documento(expediente, Certificado), 6, Lima(4, 10), firmante)
            .Valor.Firma!;

        // T495 (FR-326): lo que se muestra después sale de estas columnas y no de la cuenta, que puede cambiar.
        Assert.Equal("Jorge Palomino Ccori", firma.FirmanteNombre);
        Assert.Equal("Director", firma.FirmanteCargo);
        Assert.Equal("Dirección", firma.AreaNombre);
        Assert.Equal("K7M2-9QXA", firma.CodigoDeVerificacion);
    }

    [Fact]
    public void Un_firmante_sin_nombre_cargo_area_o_codigo_se_rechaza()
    {
        Assert.Throws<ArgumentException>(() => new DatosDelFirmante(" ", "Director", "Dirección", "K7M2-9QXA"));
        Assert.Throws<ArgumentException>(() => new DatosDelFirmante("Jorge", "", "Dirección", "K7M2-9QXA"));
        Assert.Throws<ArgumentException>(() => new DatosDelFirmante("Jorge", "Director", null!, "K7M2-9QXA"));
        Assert.Throws<ArgumentException>(() => new DatosDelFirmante("Jorge", "Director", "Dirección", ""));
    }

    [Fact]
    public void Verificar_con_el_mismo_contenido_confirma_que_el_documento_esta_integro()
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        var firma = expediente.Resolver(Director(), ResultadoDeFirma.Aprobado, null, Documento(expediente, Certificado), 6, Lima(4, 10))
            .Valor.Firma!;

        var verificacion = firma.Verificar([.. Certificado]);

        Assert.True(verificacion.DocumentoIntegro);
        Assert.Equal(firma.Sha256, verificacion.Sha256Actual);
    }

    [Fact]
    public void Verificar_con_un_byte_cambiado_informa_la_posible_alteracion_con_la_huella_actual()
    {
        var expediente = Presentar();
        ParaAprobacion(expediente);
        var firma = expediente.Resolver(Director(), ResultadoDeFirma.Aprobado, null, Documento(expediente, Certificado), 6, Lima(4, 10))
            .Valor.Firma!;
        byte[] alterado = [.. Certificado];
        alterado[^1] ^= 0x01;

        var verificacion = firma.Verificar(alterado);

        Assert.False(verificacion.DocumentoIntegro);
        Assert.Equal(ReglasDeDocumentos.Huella(alterado), verificacion.Sha256Actual);
        Assert.NotEqual(firma.Sha256, verificacion.Sha256Actual);
    }

    [Fact]
    public void Devolver_un_resuelto_responde_respuesta_ya_firmada_y_no_cambia_nada()
    {
        var expediente = Presentar();
        var responsable = ParaAprobacion(expediente);
        var anterior = expediente.Resolver(Director(), ResultadoDeFirma.Aprobado, null, Documento(expediente, Certificado), 6, Lima(4, 10))
            .Valor.Firma!;
        var version = expediente.Version;

        foreach (var actor in new[] { responsable, Director() })
        {
            var devuelto = expediente.Devolver(actor, "El certificado tiene un error en el grado.", [], 7, Lima(4, 11));

            Assert.True(devuelto.EsFallo);
            Assert.Equal("respuesta_ya_firmada", devuelto.Error!.Codigo);
            Assert.Equal(TipoDeError.Conflicto, devuelto.Error.Tipo);
        }

        Assert.Equal(EstadoDeExpediente.Resuelto, expediente.Estado);
        Assert.Equal(version, expediente.Version);
        Assert.Equal(Lima(4, 10), anterior.FirmadoEn);
    }

    [Fact]
    public void La_firma_anterior_sigue_verificando_su_propio_documento_despues_de_una_nueva_firma()
    {
        var expediente = Presentar();
        var responsable = ParaAprobacion(expediente);
        var anterior = expediente.Resolver(Director(), ResultadoDeFirma.Denegado, "Falta la nota de 5.º.", Documento(expediente, Certificado),
            6, Lima(4, 10)).Valor.Firma!;
        expediente.Devolver(responsable, "Corregir el grado.", [], 7, Lima(4, 11));
        expediente.EnviarAAprobacion(responsable, true, 8, Lima(4, 12));
        expediente.Resolver(Director(), ResultadoDeFirma.Aprobado, null, Documento(expediente, CertificadoCorregido), 9, Lima(4, 13));

        Assert.True(anterior.Verificar([.. Certificado]).DocumentoIntegro);
        Assert.False(anterior.Verificar([.. CertificadoCorregido]).DocumentoIntegro);
    }
}
