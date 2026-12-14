using System.Text.RegularExpressions;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Infrastructure.Mensajeria;

namespace MesaPartes.Application.Tests.Mensajeria;

/// <summary>
/// T482 (enmienda 31, RNF-29 a): ningún correo ni SMS lleva dos puntos ni punto y coma dentro de una oración. Se revisa el texto ya
/// renderizado de cada plantilla y cada canal, porque un texto armado con varias cadenas o con el enlace al final escapa al barrido
/// del código fuente (<c>TextosSinDosPuntosTests</c>, en la prueba de arquitectura).
/// </summary>
public sealed partial class PlantillasSinDosPuntosTests
{
    private const string Enlace = "https://colegio.mesadepartesvirtual.test/activar#token-de-prueba";

    /// <summary>Rótulo con el que el SMS firma al remitente; es la única excepción.</summary>
    private const string RotuloDelSms = "Mesa de Partes Virtual: ";

    /// <summary>Dos puntos seguidos de espacio o del final del texto, o punto y coma. Las horas («8:00») y las direcciones valen.</summary>
    [GeneratedRegex(@";|:(\s|$)")]
    private static partial Regex Puntuacion();

    /// <summary>Un punto doble, como el de «8:00 a. m..», es un error de redacción.</summary>
    [GeneratedRegex(@"\.\.(?!\.)")]
    private static partial Regex PuntoDoble();

    public static TheoryData<string, CanalDeMensaje, bool> Casos()
    {
        var casos = new TheoryData<string, CanalDeMensaje, bool>();
        foreach (var plantilla in PlantillasDeMensajes.ParametrosDeCadaPlantilla.Keys)
        {
            foreach (var canal in Enum.GetValues<CanalDeMensaje>())
            {
                casos.Add(plantilla, canal, true);
            }
        }

        return casos;
    }

    [Theory]
    [MemberData(nameof(Casos))]
    public void Ninguna_plantilla_renderizada_usa_dos_puntos_ni_punto_y_coma_dentro_de_una_oracion(string plantilla, CanalDeMensaje canal, bool _)
    {
        var parametros = PlantillasDeMensajes.ParametrosDeCadaPlantilla[plantilla]
            .ToDictionary(nombre => nombre, ValorDeEjemplo, StringComparer.Ordinal);
        var mensaje = PlantillasDeMensajes.Renderizar(plantilla, canal, parametros);

        var texto = mensaje.Texto.Replace(Enlace, "ENLACE", StringComparison.Ordinal);
        if (texto.StartsWith(RotuloDelSms, StringComparison.Ordinal))
        {
            texto = texto[RotuloDelSms.Length..];
        }

        Assert.False(Puntuacion().IsMatch(texto), $"«{plantilla}» por {canal} tiene dos puntos o punto y coma: {mensaje.Texto}");
        Assert.False(Puntuacion().IsMatch(mensaje.Asunto), $"El asunto de «{plantilla}» tiene dos puntos o punto y coma: {mensaje.Asunto}");
        Assert.False(PuntoDoble().IsMatch(mensaje.Texto), $"«{plantilla}» por {canal} tiene un punto doble: {mensaje.Texto}");
    }

    [Fact]
    public void La_invitacion_por_correo_da_el_enlace_y_su_vigencia_en_oraciones_completas()
    {
        var mensaje = PlantillasDeMensajes.Renderizar(
            PlantillasDeMensajes.Invitacion, CanalDeMensaje.Correo,
            new Dictionary<string, string> { ["enlace"] = Enlace, ["institucion"] = "Colegio Nuevo", ["horas"] = "72" });

        Assert.Contains("72 horas", mensaje.Texto, StringComparison.Ordinal);
        Assert.Contains(Enlace, mensaje.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("horas:", mensaje.Texto, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CanalDeMensaje.Correo)]
    [InlineData(CanalDeMensaje.Sms)]
    public void El_aviso_de_observacion_con_fecha_de_efecto_tampoco_tiene_dos_puntos_ni_punto_doble(CanalDeMensaje canal)
    {
        // `surte_efecto` es un parámetro opcional de esta plantilla, así que el barrido de arriba no lo incluye.
        var mensaje = PlantillasDeMensajes.Renderizar(
            Application.Gestion.PlantillasDeGestion.ExpedienteObservado, canal,
            new Dictionary<string, string> { ["numero"] = "2026-000007", ["surte_efecto"] = "07/09/2026 8:00 a. m." });

        Assert.Contains("surte efecto el 07/09/2026 8:00 a. m.", mensaje.Texto, StringComparison.Ordinal);
        Assert.False(Puntuacion().IsMatch(mensaje.Texto.Replace("Mesa de Partes Virtual: ", string.Empty, StringComparison.Ordinal)), mensaje.Texto);
        Assert.False(PuntoDoble().IsMatch(mensaje.Texto), mensaje.Texto);
    }

    private static string ValorDeEjemplo(string nombre) => nombre switch
    {
        "enlace" => Enlace,
        "surte_efecto" => "07/09/2026 8:00 a. m.",
        "horas" => "72",
        "minutos" => "10",
        "codigo" => "123456",
        "monto" => "25.00",
        _ => "Colegio Nuevo",
    };
}
