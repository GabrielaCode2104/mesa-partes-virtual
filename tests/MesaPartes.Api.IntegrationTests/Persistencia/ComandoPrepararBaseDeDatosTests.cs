using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Infrastructure.Persistencia;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// T142: el modo <c>--preparar-base-de-datos</c> ejecutado como lo hace el recurso migrador del AppHost
/// (<c>dotnet MesaPartes.Api.dll …</c>), para comprobar el cableado de <c>Program.cs</c>: se atiende antes de registrar los
/// servicios, así que no exige las claves de cifrado, el secreto del Worker ni las cadenas de los roles. Los casos de error
/// fallan antes de conectarse a ninguna base de datos.
/// </summary>
public sealed class ComandoPrepararBaseDeDatosTests
{
    [Fact]
    public async Task Sin_la_cadena_del_superusuario_de_Aspire_el_comando_falla_sin_pedir_nada_mas()
    {
        var resultado = await ProcesoDeLaApi.EjecutarAsync(PreparadorDeBaseDeDatos.Argumento, "Development");

        Assert.Equal(1, resultado.Codigo);
        Assert.Contains(PreparadorDeBaseDeDatos.ConfiguracionDeLaCadenaDeAdministracion, resultado.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Worker:SecretoOrigen", resultado.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Cifrado:ClaveMaestraLocal", resultado.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sin_las_contrasenas_de_los_roles_el_comando_falla_nombrando_la_primera_que_falta()
    {
        var resultado = await ProcesoDeLaApi.EjecutarAsync(
            PreparadorDeBaseDeDatos.Argumento,
            "Development",
            ("ConnectionStrings__mesapartes", "Host=127.0.0.1;Port=1;Database=mesapartes;Username=postgres;Password=no-se-usa-0000000000"));

        Assert.Equal(1, resultado.Codigo);
        Assert.Contains("BaseDeDatos:ContrasenaMigrador", resultado.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("no-se-usa-0000000000", resultado.Error, StringComparison.Ordinal);
    }
}
