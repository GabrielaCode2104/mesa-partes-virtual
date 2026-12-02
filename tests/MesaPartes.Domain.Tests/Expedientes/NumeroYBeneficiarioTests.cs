using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Domain.Tests.Expedientes;

/// <summary>
/// T238 (FR-210, FR-268, FR-269, FR-273; data-model.md <c>expedientes.anio</c>, <c>expedientes.numero</c>, <c>beneficiarios.*</c>,
/// <c>borradores_presentacion.*</c>): número del expediente y datos del beneficiario. Fallan hasta que T248 cree
/// Domain.Expedientes.
/// </summary>
public sealed class NumeroYBeneficiarioTests
{
    private const string DniSolicitante = "40123456";
    private const int AnioActual = 2026;

    // ---------- número AAAA-NNNNNN ----------

    [Theory]
    [InlineData(2026, 1, "2026-000001")]
    [InlineData(2026, 123, "2026-000123")]
    [InlineData(2027, 999_999, "2027-999999")]
    public void El_numero_se_escribe_con_el_anio_un_guion_y_seis_cifras(int anio, int numero, string esperado)
    {
        Assert.Equal(esperado, NumeroDeExpediente.Crear(anio, numero).ToString());
    }

    [Theory]
    [InlineData(2026, 0)]
    [InlineData(2026, 1_000_000)]
    [InlineData(1999, 1)]
    public void Un_numero_fuera_de_1_a_999999_o_un_anio_imposible_no_se_puede_crear(int anio, int numero)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NumeroDeExpediente.Crear(anio, numero));
    }

    [Theory]
    [InlineData("2026-000123", true)]
    [InlineData("2026-123", false)]
    [InlineData("26-000123", false)]
    [InlineData("2026-000000", false)]
    [InlineData("2026000123", false)]
    [InlineData(null, false)]
    public void Leer_un_numero_escrito_exige_el_formato_completo(string? texto, bool valido)
    {
        Assert.Equal(valido, NumeroDeExpediente.TryLeer(texto, out var numero));
        if (valido)
        {
            Assert.Equal(NumeroDeExpediente.Crear(2026, 123), numero);
        }
    }

    [Theory]
    [InlineData("2026-12-31T23:59:59-05:00", 2026)]
    [InlineData("2027-01-01T04:59:59Z", 2026)] // aún es 31 de diciembre en Lima
    [InlineData("2027-01-01T05:00:00Z", 2027)] // medianoche en Lima
    public void El_anio_del_numero_se_calcula_en_la_hora_de_Lima(string instante, int anio)
    {
        Assert.Equal(anio, NumeroDeExpediente.AnioEnLima(DateTimeOffset.Parse(instante, System.Globalization.CultureInfo.InvariantCulture)));
    }

    // ---------- «Para mí» ----------

    [Fact]
    public void Para_mi_como_estudiante_el_beneficiario_es_el_solicitante_con_su_grado_y_la_relacion_propio()
    {
        var resultado = Beneficiario.ParaSiMismo("Rosa Quispe Ramos", DniSolicitante, SituacionDelBeneficiario.Estudiante, "5.º de secundaria", null, AnioActual);

        Assert.True(resultado.EsExito, resultado.Error?.Mensaje);
        Assert.Equal("Rosa Quispe Ramos", resultado.Valor.Nombres);
        Assert.Equal(DniSolicitante, resultado.Valor.Dni);
        Assert.Equal("5.º de secundaria", resultado.Valor.Grado);
        Assert.Null(resultado.Valor.AnioEgreso);
        Assert.Equal(RelacionConElBeneficiario.Propio, resultado.Valor.Relacion);
    }

    [Fact]
    public void Para_mi_como_exalumno_guarda_el_anio_de_egreso_y_no_el_grado()
    {
        var resultado = Beneficiario.ParaSiMismo("Rosa Quispe Ramos", DniSolicitante, SituacionDelBeneficiario.Exalumno, "5.º", 2019, AnioActual);

        Assert.True(resultado.EsExito, resultado.Error?.Mensaje);
        Assert.Equal(2019, resultado.Valor.AnioEgreso);
        Assert.Null(resultado.Valor.Grado);
    }

    // ---------- en representación ----------

    private static Resultado<Beneficiario> Representar(
        string? nombres = "Luis Quispe Ramos", string? dni = "71234567", string? situacion = SituacionDelBeneficiario.Estudiante,
        string? grado = "3.º de secundaria", int? anioEgreso = null, string? relacion = RelacionConElBeneficiario.Madre)
        => Beneficiario.EnRepresentacion(nombres, dni, situacion, grado, anioEgreso, relacion, DniSolicitante, AnioActual);

    [Theory]
    [InlineData(RelacionConElBeneficiario.Padre)]
    [InlineData(RelacionConElBeneficiario.Madre)]
    [InlineData(RelacionConElBeneficiario.Apoderado)]
    public void En_representacion_guarda_los_datos_del_estudiante_y_la_relacion(string relacion)
    {
        var resultado = Representar(nombres: "  Luis Quispe Ramos ", relacion: relacion);

        Assert.True(resultado.EsExito, resultado.Error?.Mensaje);
        Assert.Equal("Luis Quispe Ramos", resultado.Valor.Nombres);
        Assert.Equal("71234567", resultado.Valor.Dni);
        Assert.Equal(relacion, resultado.Valor.Relacion);
    }

    [Fact]
    public void Un_dni_igual_al_del_solicitante_se_rechaza_y_sugiere_elegir_para_mi()
    {
        var resultado = Representar(dni: DniSolicitante);

        Assert.Equal("dni_igual_al_solicitante", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Validacion, resultado.Error.Tipo);
        Assert.Contains("Para mí", resultado.Error.Mensaje, StringComparison.Ordinal);
    }

    public static TheoryData<string, Func<Resultado<Beneficiario>>> Invalidos => new()
    {
        { "DNI", () => Representar(dni: "7123456") },
        { "DNI", () => Representar(dni: "7123456A") },
        { "DNI", () => Representar(dni: null) },
        { "nombres", () => Representar(nombres: "Lu") },
        { "nombres", () => Representar(nombres: new string('a', 151)) },
        { "grado", () => Representar(grado: " ") },
        { "grado", () => Representar(grado: new string('a', 41)) },
        { "año de egreso", () => Representar(situacion: SituacionDelBeneficiario.Exalumno, grado: null, anioEgreso: null) },
        { "año de egreso", () => Representar(situacion: SituacionDelBeneficiario.Exalumno, anioEgreso: 1949) },
        { "año de egreso", () => Representar(situacion: SituacionDelBeneficiario.Exalumno, anioEgreso: AnioActual + 1) },
        { "situación", () => Representar(situacion: "egresado") },
        { "relación", () => Representar(relacion: null) },
        { "relación", () => Representar(relacion: RelacionConElBeneficiario.Propio) },
        { "relación", () => Representar(relacion: "tío") },
    };

    [Theory]
    [MemberData(nameof(Invalidos))]
    public void Un_dato_incompleto_o_invalido_se_rechaza_diciendo_que_dato_corregir(string dato, Func<Resultado<Beneficiario>> intentar)
    {
        var resultado = intentar();

        Assert.True(resultado.EsFallo);
        Assert.Equal("beneficiario_invalido", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Validacion, resultado.Error.Tipo);
        Assert.Contains(dato, resultado.Error.Mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public void El_exalumno_puede_haber_egresado_en_1950_o_en_el_anio_actual()
    {
        Assert.True(Representar(situacion: SituacionDelBeneficiario.Exalumno, grado: null, anioEgreso: 1950).EsExito);
        Assert.True(Representar(situacion: SituacionDelBeneficiario.Exalumno, grado: null, anioEgreso: AnioActual).EsExito);
    }
}
