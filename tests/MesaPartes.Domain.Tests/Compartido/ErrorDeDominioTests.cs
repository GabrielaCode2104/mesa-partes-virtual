using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Tests.Compartido;

/// <summary>T226 (FR-264): un error de dominio puede llevar datos adicionales (por ejemplo la lista de trámites activos) sin cambiar el original.</summary>
public class ErrorDeDominioTests
{
    [Fact]
    public void Un_error_no_tiene_extensiones_por_defecto()
    {
        Assert.Null(ErrorDeDominio.Conflicto("conflicto_de_estado", "Mensaje.").Extensiones);
    }

    [Fact]
    public void ConExtensiones_devuelve_una_copia_con_los_datos_y_no_modifica_el_original()
    {
        var original = ErrorDeDominio.Conflicto("horario_con_tramites_activos", "Mensaje.");

        var conDatos = original.ConExtensiones(new Dictionary<string, object> { ["totalTramitesActivos"] = 3 });

        Assert.Null(original.Extensiones);
        Assert.Equal(3, conDatos.Extensiones!["totalTramitesActivos"]);
        Assert.Equal(original.Codigo, conDatos.Codigo);
        Assert.Equal(original.Mensaje, conDatos.Mensaje);
        Assert.Equal(original.Tipo, conDatos.Tipo);
    }

    [Fact]
    public void Las_extensiones_no_pueden_pisar_los_campos_estandar_del_problema()
    {
        var error = ErrorDeDominio.Conflicto("x_y", "Mensaje.");

        foreach (var reservado in new[] { "type", "title", "status", "codigo", "detail", "errores" })
        {
            Assert.Throws<ArgumentException>(() => error.ConExtensiones(new Dictionary<string, object> { [reservado] = 1 }));
        }
    }
}
