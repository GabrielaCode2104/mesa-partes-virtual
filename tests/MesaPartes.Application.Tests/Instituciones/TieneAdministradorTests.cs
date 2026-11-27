using MesaPartes.Application.Instituciones;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Almacenamiento.Falso;

namespace MesaPartes.Application.Tests.Instituciones;

/// <summary>
/// T149 (FR-003, P064): toda institución que la API entrega a la plataforma informa si ya tiene administrador, con el mismo criterio
/// con el que el reenvío de la invitación responde <c>institucion_con_administrador</c>. La interfaz solo ofrece reenviar sin él.
/// </summary>
public class TieneAdministradorTests
{
    private const string Dominio = "mesadepartesvirtual.win";
    private static readonly Guid Actor = Guid.Parse("0197a000-0000-7000-8000-0000000000aa");
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly RepositorioEnMemoria _repositorio = new();
    private readonly ServicioDeInstituciones _servicio;

    public TieneAdministradorTests()
    {
        _servicio = new ServicioDeInstituciones(
            _repositorio, new InvitadorDePrueba(), new RevocadorDePrueba(), new AlmacenDeLogotiposFalso(Dominio), new CacheDePrueba(),
            new AuditoriaDePrueba(), new BandejaDePrueba(), new ContextoDePrueba(), new RelojDePrueba(Ahora));
    }

    private Institucion Sembrar(string subdominio, string nombre)
    {
        var institucion = Institucion.Registrar(Guid.CreateVersion7(), nombre, Institucion.TipoPrivada, subdominio, "#1F3A5F", Ahora).Valor;
        _repositorio.Sembrar(institucion);
        return institucion;
    }

    [Fact]
    public async Task La_lista_marca_cuales_instituciones_ya_tienen_administrador()
    {
        var conAdministrador = Sembrar("colegio-a", "Colegio A");
        var sinAdministrador = Sembrar("colegio-b", "Colegio B");
        _repositorio.IdsConAdministrador.Add(conAdministrador.Id);

        var lista = await _servicio.ListarAsync(TestContext.Current.CancellationToken);

        Assert.True(lista.Instituciones.Single(i => i.Id == conAdministrador.Id).TieneAdministrador);
        Assert.False(lista.Instituciones.Single(i => i.Id == sinAdministrador.Id).TieneAdministrador);
    }

    [Fact]
    public async Task La_busqueda_tambien_lo_informa()
    {
        var conAdministrador = Sembrar("colegio-a", "Colegio A");
        _repositorio.IdsConAdministrador.Add(conAdministrador.Id);

        var resultado = await _servicio.BuscarAsync("Colegio", 1, TestContext.Current.CancellationToken);

        Assert.True(resultado.Valor.Instituciones.Single().TieneAdministrador);
    }

    [Fact]
    public async Task Obtener_una_institucion_lo_informa()
    {
        var institucion = Sembrar("colegio-a", "Colegio A");

        Assert.False((await _servicio.ObtenerAsync(institucion.Id, TestContext.Current.CancellationToken)).Valor.TieneAdministrador);

        _repositorio.IdsConAdministrador.Add(institucion.Id);
        Assert.True((await _servicio.ObtenerAsync(institucion.Id, TestContext.Current.CancellationToken)).Valor.TieneAdministrador);
    }

    [Fact]
    public async Task Una_institucion_recien_registrada_no_tiene_administrador_hasta_que_activa_la_invitacion()
    {
        var registrada = await _servicio.RegistrarAsync(
            new RegistroDeInstitucion("Colegio Nuevo", "privada", "colegio-nuevo", "#1F3A5F", new NuevoAdministrador("Rosa Quispe Mamani", "rosa.quispe@ejemplo.pe")),
            new ActorDePlataforma(Actor, "190.10.20.30"),
            TestContext.Current.CancellationToken);

        Assert.True(registrada.EsExito);
        Assert.False(registrada.Valor.TieneAdministrador);
    }

    [Fact]
    public async Task Editar_una_institucion_conserva_lo_que_informa_sobre_su_administrador()
    {
        var institucion = Sembrar("colegio-a", "Colegio A");
        _repositorio.IdsConAdministrador.Add(institucion.Id);

        var editada = await _servicio.EditarAsync(
            institucion.Id, new EdicionDeInstitucion("Colegio Alfa", null, null), new ActorDePlataforma(Actor, "190.10.20.30"), TestContext.Current.CancellationToken);

        Assert.True(editada.EsExito);
        Assert.True(editada.Valor.TieneAdministrador);
    }
}
