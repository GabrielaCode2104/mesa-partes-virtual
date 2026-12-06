using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Domain.Tests.Expedientes;

/// <summary>
/// T357 (P118; FR-209, FR-210, FR-214, FR-268, FR-269, FR-273, R-204, R-205; data-model.md <c>borradores_presentacion.*</c>,
/// <c>adjuntos.*</c>, <c>beneficiarios.*</c>, <c>contadores_expediente.*</c>): entidades de la presentación que se guardan. Fallan
/// hasta que T357 las cree.
/// </summary>
public sealed class EntidadesDePresentacionTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Tramite = Guid.NewGuid();
    private static readonly Guid Solicitante = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);

    private static Beneficiario Propio()
        => Beneficiario.ParaSiMismo("Rosa Quispe Ramos", "40123456", SituacionDelBeneficiario.Exalumno, null, 2019, 2026).Valor;

    private static Beneficiario Hijo()
        => Beneficiario.EnRepresentacion("Luis Quispe Ramos", "71234567", SituacionDelBeneficiario.Estudiante, "3.º de secundaria", null,
            RelacionConElBeneficiario.Apoderado, "40123456", 2026).Valor;

    private static DocumentoValidado Pdf() => ReglasDeDocumentos.Validar("%PDF-1.7 contenido"u8).Valor;

    // ---------- borrador ----------

    [Fact]
    public void El_borrador_para_mi_guarda_la_situacion_y_no_datos_de_otra_persona_y_vence_a_las_24_horas()
    {
        var borrador = BorradorDePresentacion.Crear(Institucion, Tramite, Solicitante, Propio(), Ahora);

        Assert.NotEqual(Guid.Empty, borrador.Id);
        Assert.Equal(Institucion, borrador.InstitucionId);
        Assert.Equal(Tramite, borrador.TramiteId);
        Assert.Equal(Solicitante, borrador.SolicitanteId);
        Assert.Equal(ParaQuien.Propio, borrador.ParaQuien);
        Assert.Equal(RelacionConElBeneficiario.Propio, borrador.Relacion);
        Assert.Equal(SituacionDelBeneficiario.Exalumno, borrador.Situacion);
        Assert.Equal(2019, borrador.AnioEgreso);
        Assert.Null(borrador.BeneficiarioNombresEnClaro); // sus datos ya están en su cuenta
        Assert.Null(borrador.BeneficiarioDniEnClaro);
        Assert.Equal(Ahora, borrador.CreadoEn);
        Assert.Equal(Ahora.AddHours(24), borrador.ExpiraEn);
    }

    [Fact]
    public void El_borrador_en_representacion_lleva_los_datos_del_estudiante_en_claro_para_cifrarlos_y_la_relacion()
    {
        var borrador = BorradorDePresentacion.Crear(Institucion, Tramite, Solicitante, Hijo(), Ahora);

        Assert.Equal(ParaQuien.Representacion, borrador.ParaQuien);
        Assert.Equal(RelacionConElBeneficiario.Apoderado, borrador.Relacion);
        Assert.Equal("Luis Quispe Ramos", borrador.BeneficiarioNombresEnClaro);
        Assert.Equal("71234567", borrador.BeneficiarioDniEnClaro);
        Assert.Equal("3.º de secundaria", borrador.Grado);
        Assert.Null(borrador.AnioEgreso);
        Assert.Null(borrador.BeneficiarioNombres); // el valor cifrado lo pone Infrastructure al guardar
    }

    [Fact]
    public void El_borrador_esta_vencido_desde_las_24_horas()
    {
        var borrador = BorradorDePresentacion.Crear(Institucion, Tramite, Solicitante, Propio(), Ahora);

        Assert.False(borrador.EstaVencido(Ahora.AddHours(24).AddSeconds(-1)));
        Assert.True(borrador.EstaVencido(Ahora.AddHours(24)));
    }

    // ---------- adjunto ----------

    [Fact]
    public void El_adjunto_del_borrador_guarda_formato_tamano_y_huella_y_una_clave_de_objeto_sin_datos_personales()
    {
        var borrador = Guid.NewGuid();
        var requisito = Guid.NewGuid();
        var documento = Pdf();

        var adjunto = Adjunto.DeBorrador(Institucion, borrador, requisito, "Carta poder de Luis Quispe.pdf", documento, Ahora);

        Assert.NotEqual(Guid.Empty, adjunto.Id);
        Assert.Equal(borrador, adjunto.BorradorId);
        Assert.Null(adjunto.ExpedienteId);
        Assert.Equal(RolDeAdjunto.Requisito, adjunto.Rol);
        Assert.Equal(requisito, adjunto.RequisitoId);
        Assert.Equal("Carta poder de Luis Quispe.pdf", adjunto.NombreOriginalEnClaro);
        Assert.Equal("pdf", adjunto.TipoContenido);
        Assert.Equal(documento.Tamano, adjunto.TamanoBytes);
        Assert.Equal(documento.Sha256, adjunto.Sha256);
        Assert.Equal($"instituciones/{Institucion:D}/borradores/{borrador:D}/{adjunto.Id:D}", adjunto.ClaveObjeto);
        Assert.DoesNotContain("Luis", adjunto.ClaveObjeto, StringComparison.Ordinal);
        Assert.Equal(Ahora, adjunto.SubidoEn);
    }

    [Theory]
    [InlineData("   ", "documento.pdf")]
    [InlineData("C:\\Usuarios\\rosa\\solicitud.pdf", "solicitud.pdf")]
    [InlineData("../../etc/solicitud.pdf", "solicitud.pdf")]
    public void El_nombre_original_se_limpia_de_rutas_y_si_falta_toma_uno_generico(string escrito, string esperado)
    {
        var adjunto = Adjunto.DeBorrador(Institucion, Guid.NewGuid(), Guid.NewGuid(), escrito, Pdf(), Ahora);

        Assert.Equal(esperado, adjunto.NombreOriginalEnClaro);
    }

    [Fact]
    public void Un_nombre_original_muy_largo_se_recorta_a_255_caracteres()
    {
        var adjunto = Adjunto.DeBorrador(Institucion, Guid.NewGuid(), Guid.NewGuid(), new string('a', 300) + ".pdf", Pdf(), Ahora);

        Assert.Equal(Adjunto.NombreOriginalMaximo, adjunto.NombreOriginalEnClaro!.Length);
    }

    [Fact]
    public void El_documento_corregido_va_al_expediente_con_rol_subsanacion_acepta_imagenes_y_su_clave_no_tiene_datos_personales()
    {
        // T288 (FR-231): el solicitante sube la corrección directamente al expediente observado, en cualquier formato permitido.
        var expediente = Guid.NewGuid();
        var png = ReglasDeDocumentos.Validar([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00]).Valor;

        var requisito = Guid.NewGuid();

        var adjunto = Adjunto.DeSubsanacion(Institucion, expediente, requisito, "C:\\fotos\\Solicitud firmada de Rosa.png", png, Ahora);

        Assert.NotEqual(Guid.Empty, adjunto.Id);
        Assert.Equal(expediente, adjunto.ExpedienteId);
        Assert.Null(adjunto.BorradorId);
        Assert.Equal(requisito, adjunto.RequisitoId); // enmienda 19 (T399): responde al requisito observado que corrige
        Assert.Equal(RolDeAdjunto.Subsanacion, adjunto.Rol);
        Assert.Equal("Solicitud firmada de Rosa.png", adjunto.NombreOriginalEnClaro);
        Assert.Equal("png", adjunto.TipoContenido);
        Assert.Equal(png.Sha256, adjunto.Sha256);
        Assert.Equal($"instituciones/{Institucion:D}/expedientes/{expediente:D}/{adjunto.Id:D}", adjunto.ClaveObjeto);
        Assert.Equal(Ahora, adjunto.SubidoEn);
    }

    [Fact]
    public void Al_presentar_el_adjunto_pasa_del_borrador_al_expediente_una_sola_vez()
    {
        var adjunto = Adjunto.DeBorrador(Institucion, Guid.NewGuid(), Guid.NewGuid(), "solicitud.pdf", Pdf(), Ahora);
        var expediente = Guid.NewGuid();

        adjunto.PasarAlExpediente(expediente);

        Assert.Equal(expediente, adjunto.ExpedienteId);
        Assert.Null(adjunto.BorradorId);
        Assert.Throws<InvalidOperationException>(() => adjunto.PasarAlExpediente(Guid.NewGuid()));
    }

    // ---------- beneficiario del expediente ----------

    [Fact]
    public void El_beneficiario_del_expediente_copia_los_datos_validados_y_lleva_nombres_y_dni_en_claro_para_cifrarlos()
    {
        var expediente = Guid.NewGuid();

        var beneficiario = BeneficiarioDeExpediente.Registrar(Institucion, expediente, Hijo());

        Assert.NotEqual(Guid.Empty, beneficiario.Id);
        Assert.Equal(Institucion, beneficiario.InstitucionId);
        Assert.Equal(expediente, beneficiario.ExpedienteId);
        Assert.Equal("Luis Quispe Ramos", beneficiario.NombresEnClaro);
        Assert.Equal("71234567", beneficiario.DniEnClaro);
        Assert.Equal(SituacionDelBeneficiario.Estudiante, beneficiario.Situacion);
        Assert.Equal("3.º de secundaria", beneficiario.Grado);
        Assert.Null(beneficiario.AnioEgreso);
        Assert.Equal(RelacionConElBeneficiario.Apoderado, beneficiario.Relacion);
    }

    [Fact]
    public void Para_mi_el_beneficiario_del_expediente_es_el_propio_solicitante()
    {
        var beneficiario = BeneficiarioDeExpediente.Registrar(Institucion, Guid.NewGuid(), Propio());

        Assert.Equal("40123456", beneficiario.DniEnClaro);
        Assert.Equal(RelacionConElBeneficiario.Propio, beneficiario.Relacion);
        Assert.Equal(2019, beneficiario.AnioEgreso);
    }

    // ---------- contador ----------

    [Fact]
    public void El_contador_de_un_anio_nuevo_entrega_primero_el_1_y_luego_el_siguiente()
    {
        var contador = ContadorDeExpediente.Nuevo(Institucion, 2026);

        Assert.Equal(0, contador.Ultimo);
        Assert.Equal(NumeroDeExpediente.Crear(2026, 1), contador.Siguiente());
        Assert.Equal(NumeroDeExpediente.Crear(2026, 2), contador.Siguiente());
        Assert.Equal(2, contador.Ultimo);
    }

    [Fact]
    public void El_contador_no_pasa_de_999999_en_un_anio()
    {
        var contador = ContadorDeExpediente.Nuevo(Institucion, 2026);
        contador.Ultimo = NumeroDeExpediente.NumeroMaximo;

        Assert.Throws<InvalidOperationException>(() => contador.Siguiente());
        Assert.Equal(NumeroDeExpediente.NumeroMaximo, contador.Ultimo);
    }
}
