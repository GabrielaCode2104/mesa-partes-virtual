using MesaPartes.Application.Gestion;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Tests.Gestion;

/// <summary>
/// T493 (enmienda 32, FR-315, FR-295, FR-237): la vista <c>seguimiento</c> de cada bandeja lista, de solo lectura, los expedientes
/// abiertos que pasaron por la oficina de la persona (o por ella, si no tiene área); <c>en_tramite</c> queda como alias de mesa de
/// partes.
/// </summary>
public sealed class SeguimientoTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid AreaMesa = Guid.NewGuid();
    private static readonly Guid AreaSecretaria = Guid.NewGuid();
    private static readonly Guid AreaDireccion = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 9, 2, 15, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeGestionFalso _repositorio = new();
    private readonly ServicioDeGestion _gestion;
    private readonly ActorDeGestion _mesa = new(Guid.NewGuid(), Roles.MesaDePartes, AreaMesa, "idx-mesa");
    private readonly ActorDeGestion _secretaria = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaSecretaria, "idx-secretaria");
    private readonly ActorDeGestion _directorConArea = new(Guid.NewGuid(), Roles.Director, AreaDireccion, "idx-director");
    private readonly ActorDeGestion _directorSinArea = new(Guid.NewGuid(), Roles.Director, null, "idx-director-sin-area");

    public SeguimientoTests()
    {
        _gestion = new ServicioDeGestion(_repositorio, new AlmacenDeDocumentosFalso(), new CalendarioFalso(), new BandejaFalsa(),
            new AuditoriaDePresentacionFalsa(), new ContextoDePresentacionFalso(Institucion), new RelojDePresentacion(Ahora),
            new GeneradorDeCodigosFalso(), OpcionesDeMensajeria.Encendido);
        foreach (var actor in new[] { _mesa, _secretaria, _directorConArea, _directorSinArea })
        {
            _repositorio.Agregar(actor);
        }
    }

    [Theory]
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.ResponsableDeArea)]
    [InlineData(Roles.Director)]
    public async Task Todo_el_personal_con_bandeja_tiene_seguimiento_con_los_estados_abiertos(string rol)
    {
        var actor = new[] { _mesa, _secretaria, _directorConArea }.Single(a => a.Rol == rol);

        var bandeja = await _gestion.BandejaAsync(actor.Id, actor.Rol, "seguimiento", 1, Ct);

        Assert.True(bandeja.EsExito, bandeja.Error?.Codigo);
        var filtro = _repositorio.UltimoFiltro!;
        Assert.Equal("seguimiento", filtro.Vista);
        Assert.DoesNotContain(EstadoDeExpediente.Notificado, filtro.Estados);
        Assert.DoesNotContain(EstadoDeExpediente.Archivado, filtro.Estados);
        Assert.Contains(EstadoDeExpediente.EnAtencion, filtro.Estados);
        Assert.Contains(EstadoDeExpediente.Resuelto, filtro.Estados);
        Assert.Equal(actor.AreaId, filtro.AreaId);
        Assert.Equal(actor.Id, filtro.ActorId);
    }

    [Fact]
    public async Task El_director_sin_area_ve_el_seguimiento_de_lo_que_el_mismo_toco()
    {
        var bandeja = await _gestion.BandejaAsync(_directorSinArea.Id, _directorSinArea.Rol, "seguimiento", 1, Ct);

        Assert.True(bandeja.EsExito, bandeja.Error?.Codigo);
        Assert.Null(_repositorio.UltimoFiltro!.AreaId);
        Assert.Equal(_directorSinArea.Id, _repositorio.UltimoFiltro.ActorId);
    }

    [Fact]
    public async Task En_tramite_es_un_alias_de_seguimiento_solo_para_mesa_de_partes()
    {
        var deMesa = await _gestion.BandejaAsync(_mesa.Id, _mesa.Rol, "en_tramite", 1, Ct);
        var filtro = _repositorio.UltimoFiltro!;
        var deResponsable = await _gestion.BandejaAsync(_secretaria.Id, _secretaria.Rol, "en_tramite", 1, Ct);

        Assert.True(deMesa.EsExito, deMesa.Error?.Codigo);
        Assert.Equal("seguimiento", filtro.Vista);
        Assert.Equal("sin_permiso", deResponsable.Error!.Codigo);
    }

    [Fact]
    public async Task Quien_no_es_personal_de_gestion_recibe_sin_permiso_en_seguimiento()
    {
        var bandeja = await _gestion.BandejaAsync(Guid.NewGuid(), Roles.AdministradorDeInstitucion, "seguimiento", 1, Ct);

        Assert.Equal("sin_permiso", bandeja.Error!.Codigo);
    }
}
