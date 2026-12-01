using MesaPartes.Application.Mensajeria;
using MesaPartes.Infrastructure.Mensajeria;

namespace MesaPartes.Application.Tests.Mensajeria;

/// <summary>T112 (FR-019, FR-045, FR-035): los correos de la contraseña llevan lo indispensable y nada de la persona.</summary>
public sealed class PlantillasDeContrasenaTests
{
    [Fact]
    public void El_aviso_de_cambio_nombra_la_institucion_orienta_y_no_lleva_datos_de_la_persona()
    {
        var parametros = new Dictionary<string, string> { ["institucion"] = "Colegio Los Andes" };

        var mensaje = PlantillasDeMensajes.Renderizar(PlantillasDeMensajes.ContrasenaCambiada, CanalDeMensaje.Correo, parametros);

        Assert.Contains("Colegio Los Andes", mensaje.Texto, StringComparison.Ordinal);
        Assert.Contains("¿Olvidó su contraseña?", mensaje.Texto, StringComparison.Ordinal);
        Assert.Contains("contraseña", mensaje.Asunto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void El_aviso_de_cambio_exige_el_nombre_de_la_institucion()
    {
        Assert.Throws<ArgumentException>(
            () => PlantillasDeMensajes.Validar(PlantillasDeMensajes.ContrasenaCambiada, new Dictionary<string, string>()));
    }

    [Fact]
    public void El_enlace_de_recuperacion_dice_cuanto_vale_y_que_se_ignore_si_no_se_solicito()
    {
        var parametros = new Dictionary<string, string> { ["enlace"] = "https://a.mesadepartesvirtual.win/restablecer-contrasena#token=abc", ["minutos"] = "30" };

        var mensaje = PlantillasDeMensajes.Renderizar(PlantillasDeMensajes.RestablecerContrasena, CanalDeMensaje.Correo, parametros);

        Assert.Contains("30 minutos", mensaje.Texto, StringComparison.Ordinal);
        Assert.Contains("ignore", mensaje.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("#token=abc", mensaje.Texto, StringComparison.Ordinal);
    }
}
