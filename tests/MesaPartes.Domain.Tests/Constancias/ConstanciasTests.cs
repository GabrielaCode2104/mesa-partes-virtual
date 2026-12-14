using System.Security.Cryptography;
using System.Text;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Domain.Tests.Constancias;

/// <summary>
/// T239 (FR-211, FR-244, R-206; data-model.md <c>constancias.*</c>): código de verificación de 12 caracteres del alfabeto de
/// Crockford, mostrado en tres grupos de cuatro, generado al azar y sin relación con el número; contenido canónico (JSON con las
/// claves en un orden fijo y sin datos personales) y huella SHA-256 estable. Fallan hasta que T248 cree Domain.Constancias.
/// </summary>
public sealed class ConstanciasTests
{
    private const string Crockford = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private static readonly Guid Institucion = Guid.Parse("0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b70");

    // ---------- código de verificación ----------

    [Fact]
    public void El_codigo_tiene_12_caracteres_del_alfabeto_de_Crockford_sin_I_L_O_ni_U()
    {
        var codigo = CodigoDeVerificacion.Generar();

        Assert.Equal(12, codigo.Length);
        Assert.All(codigo, c => Assert.Contains(c, Crockford));
        Assert.Equal(Crockford, CodigoDeVerificacion.Alfabeto);
    }

    [Fact]
    public void Se_forma_con_60_bits_de_los_bytes_aleatorios_que_recibe()
    {
        Assert.Equal("000000000000", CodigoDeVerificacion.Desde(new byte[8]));
        Assert.Equal("ZZZZZZZZZZZZ", CodigoDeVerificacion.Desde([0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]));
        // 0x08 en el primer byte: los primeros 5 bits son 00001.
        Assert.Equal("100000000000", CodigoDeVerificacion.Desde([0x08, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Throws<ArgumentException>(() => CodigoDeVerificacion.Desde(new byte[7]));
    }

    [Fact]
    public void Mil_codigos_generados_son_distintos_y_no_siguen_un_orden()
    {
        var codigos = Enumerable.Range(0, 1000).Select(_ => CodigoDeVerificacion.Generar()).ToList();

        Assert.Equal(1000, codigos.Distinct(StringComparer.Ordinal).Count());
        // Un generador secuencial daría códigos crecientes; con 60 bits al azar, que 1000 salgan ordenados es imposible en la práctica.
        Assert.NotEqual(codigos.Order(StringComparer.Ordinal), codigos);
    }

    [Fact]
    public void Se_muestra_en_tres_grupos_de_cuatro_separados_por_guiones()
    {
        Assert.Equal("K7QM-2XPA-H5TD", CodigoDeVerificacion.Formatear("K7QM2XPAH5TD"));
    }

    [Theory]
    [InlineData("K7QM-2XPA-H5TD", "K7QM2XPAH5TD")]
    [InlineData("k7qm 2xpa h5td", "K7QM2XPAH5TD")]
    [InlineData("I1LO-0000-0000", "111000000000")] // I y L se leen como 1 y O como 0 (Crockford)
    public void Al_normalizar_quita_guiones_y_espacios_pasa_a_mayusculas_y_corrige_las_letras_confundibles(string escrito, string esperado)
    {
        Assert.Equal(esperado, CodigoDeVerificacion.Normalizar(escrito));
    }

    [Theory]
    [InlineData("")]
    [InlineData("K7QM-2XPA")]
    [InlineData("K7QM-2XPA-H5TDX")]
    [InlineData("K7QM-2XPA-H5TU")] // U no es del alfabeto
    [InlineData(null)]
    public void Un_codigo_mal_escrito_no_se_normaliza(string? escrito)
    {
        Assert.Null(CodigoDeVerificacion.Normalizar(escrito));
    }

    // ---------- contenido canónico y huella ----------

    private static ContenidoDeConstancia DePresentacion(string tramite = "Certificado de matrícula", string codigo = "K7QM2XPAH5TD")
        => new(TipoDeConstancia.Presentacion, NumeroDeExpediente.Crear(2026, 123), new DateTimeOffset(2026, 12, 1, 10, 4, 5, 678, TimeSpan.FromHours(-5)),
            Institucion, tramite, null, codigo);

    [Fact]
    public void El_contenido_canonico_es_un_json_con_las_claves_en_orden_fijo_la_fecha_en_utc_y_sin_datos_personales()
    {
        var canonico = DePresentacion().Canonico();

        Assert.Equal(
            "{\"tipo\":\"presentacion\",\"numero\":\"2026-000123\",\"emitidaEn\":\"2026-12-01T15:04:05Z\","
            + "\"institucionId\":\"0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b70\",\"tramite\":\"Certificado de matrícula\",\"codigo\":\"K7QM2XPAH5TD\"}",
            canonico);
    }

    [Fact]
    public void La_constancia_de_pago_agrega_el_monto_y_la_moneda_antes_del_codigo()
    {
        var pago = DePresentacion() with { Tipo = TipoDeConstancia.Pago, Monto = Dinero.Crear(30m).Valor };

        Assert.Equal(
            "{\"tipo\":\"pago\",\"numero\":\"2026-000123\",\"emitidaEn\":\"2026-12-01T15:04:05Z\","
            + "\"institucionId\":\"0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b70\",\"tramite\":\"Certificado de matrícula\","
            + "\"monto\":\"30.00\",\"moneda\":\"PEN\",\"codigo\":\"K7QM2XPAH5TD\"}",
            pago.Canonico());
    }

    [Fact]
    public void La_constancia_de_notificacion_agrega_cuando_surte_efecto_antes_del_codigo_y_su_huella_cambia_con_ella()
    {
        // T405 (enmienda 20, FR-250, FR-294): la constancia dice cuándo surte efecto la notificación y esa fecha es parte del contenido.
        var notificacion = DePresentacion() with
        {
            Tipo = TipoDeConstancia.Notificacion,
            SurteEfectoEn = new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.FromHours(-5)),
        };

        Assert.Equal(
            "{\"tipo\":\"notificacion\",\"numero\":\"2026-000123\",\"emitidaEn\":\"2026-12-01T15:04:05Z\","
            + "\"institucionId\":\"0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b70\",\"tramite\":\"Certificado de matrícula\","
            + "\"surteEfectoEn\":\"2026-12-14T13:00:00Z\",\"codigo\":\"K7QM2XPAH5TD\"}",
            notificacion.Canonico());
        Assert.NotEqual(
            notificacion.Huella(),
            (notificacion with { SurteEfectoEn = new DateTimeOffset(2026, 12, 15, 8, 0, 0, TimeSpan.FromHours(-5)) }).Huella());
    }

    [Fact]
    public void La_constancia_de_notificacion_lleva_la_etiqueta_de_firma_antes_del_codigo_y_sin_ella_no_cambia()
    {
        // T495 (FR-326): la constancia de la respuesta repite la etiqueta de firma; sin etiqueta el contenido anterior no cambia.
        var sinEtiqueta = DePresentacion() with { Tipo = TipoDeConstancia.Notificacion };
        var conEtiqueta = sinEtiqueta with { EtiquetaDeFirma = "Firmado electrónicamente por Jorge Palomino Ccori, Director, Dirección" };

        Assert.DoesNotContain("etiquetaDeFirma", sinEtiqueta.Canonico());
        Assert.Contains(
            "\"etiquetaDeFirma\":\"Firmado electrónicamente por Jorge Palomino Ccori, Director, Dirección\",\"codigo\":\"K7QM2XPAH5TD\"}",
            conEtiqueta.Canonico());
        Assert.NotEqual(sinEtiqueta.Huella(), conEtiqueta.Huella());
    }

    [Fact]
    public void La_huella_es_el_sha256_del_contenido_canonico_es_estable_y_cambia_si_cambia_cualquier_dato()
    {
        var contenido = DePresentacion();
        var esperada = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(contenido.Canonico())));

        Assert.Equal(esperada, contenido.Huella());
        Assert.Equal(contenido.Huella(), DePresentacion().Huella());
        Assert.NotEqual(contenido.Huella(), DePresentacion(tramite: "Constancia de estudios").Huella());
        Assert.NotEqual(contenido.Huella(), DePresentacion(codigo: "K7QM2XPAH5TE").Huella());
    }

    [Fact]
    public void Emitir_una_constancia_guarda_el_tipo_el_codigo_la_huella_y_la_fecha_y_no_guarda_el_contenido()
    {
        var expediente = Guid.NewGuid();
        var contenido = DePresentacion();

        var constancia = Constancia.Emitir(Institucion, expediente, contenido, referenciaId: null);

        Assert.Equal(Institucion, constancia.InstitucionId);
        Assert.Equal(expediente, constancia.ExpedienteId);
        Assert.Equal(TipoDeConstancia.Presentacion, constancia.Tipo);
        Assert.Equal("K7QM2XPAH5TD", constancia.Codigo);
        Assert.Equal(contenido.Huella(), constancia.ContenidoHash);
        Assert.Equal(contenido.EmitidaEn, constancia.EmitidaEn);
        Assert.Null(constancia.ReferenciaId);
    }
}
