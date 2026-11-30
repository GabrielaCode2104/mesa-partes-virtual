using MesaPartes.Application.Mensajeria;
using MesaPartes.Infrastructure.Mensajeria;

namespace MesaPartes.Application.Tests.Mensajeria;

/// <summary>T157 (P074, FR-021, FR-035): el aviso de que se desactivó el segundo factor orienta y no lleva datos de la persona.</summary>
public sealed class PlantillasDeSegundoFactorTests
{
    [Fact]
    public void El_aviso_de_desactivacion_nombra_la_institucion_y_orienta_si_no_fue_la_persona()
    {
        var parametros = new Dictionary<string, string> { ["institucion"] = "Colegio Los Andes" };

        var mensaje = PlantillasDeMensajes.Renderizar(PlantillasDeMensajes.SegundoFactorDesactivado, CanalDeMensaje.Correo, parametros);

        Assert.Contains("Colegio Los Andes", mensaje.Texto, StringComparison.Ordinal);
        Assert.Contains("verificación en dos pasos", mensaje.Asunto, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("¿Olvidó su contraseña?", mensaje.Texto, StringComparison.Ordinal);
        Assert.Contains("Si no fue usted", mensaje.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void El_aviso_de_desactivacion_exige_el_nombre_de_la_institucion()
    {
        Assert.Throws<ArgumentException>(
            () => PlantillasDeMensajes.Validar(PlantillasDeMensajes.SegundoFactorDesactivado, new Dictionary<string, string>()));
    }

    [Fact]
    public void El_aviso_de_desactivacion_existe_como_plantilla()
    {
        Assert.True(PlantillasDeMensajes.Existe(PlantillasDeMensajes.SegundoFactorDesactivado));
    }
}
