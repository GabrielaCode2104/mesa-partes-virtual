using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Tramites;

/// <summary>
/// T219 (FR-206, FR-270, FR-271): la semilla de demostración carga cinco trámites idempotentes con costos, requisitos sin copia
/// del DNI y carta poder condicional, y un horario de demostración solo si la institución no tenía uno. Fallan hasta que T227 y T230
/// creen <see cref="CargarTupaDeEjemplo"/>.
/// </summary>
public sealed class CargarTupaDeEjemploTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();

    private readonly RepositorioFalso _repositorio = new();
    private readonly AuditoriaFalsa _auditoria = new();

    private CargarTupaDeEjemplo Semilla(HorarioFalso horario)
    {
        _repositorio.Horario = horario;
        return new CargarTupaDeEjemplo(_repositorio, horario, _auditoria, new ContextoFalso(Institucion));
    }

    [Fact]
    public async Task Carga_los_cinco_tramites_con_los_costos_de_la_demostracion_y_los_deja_activos()
    {
        var horario = new HorarioFalso();

        var resultado = await Semilla(horario).EjecutarAsync(Actor, null, TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito, resultado.Error?.Mensaje);
        Assert.Equal(5, resultado.Valor.TramitesCreados);
        var costos = _repositorio.Tramites.ToDictionary(t => t.Nombre, t => t.Costo.ToString());
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["Constancia de estudios"] = "15.00",
                ["Certificado de estudios"] = "30.00",
                ["Constancia de matrícula"] = "0.00",
                ["Traslado"] = "20.00",
                ["Duplicado de libreta de notas"] = "20.00",
            },
            costos);
        Assert.All(_repositorio.Tramites, t => Assert.True(t.Activo));
    }

    [Fact]
    public async Task Crea_el_horario_de_demostracion_solo_si_la_institucion_no_tenia_uno()
    {
        var sinHorario = new HorarioFalso();
        var primera = await Semilla(sinHorario).EjecutarAsync(Actor, null, TestContext.Current.CancellationToken);

        Assert.True(primera.Valor.HorarioDeDemostracionCreado);
        Assert.Equal(10, sinHorario.Tramos.Count); // lunes a viernes, mañana y tarde
        Assert.All(Enumerable.Range(1, 5), dia => Assert.Equal(2, sinHorario.Tramos.Count(t => t.DiaSemana == dia)));
        Assert.Contains(sinHorario.Tramos, t => t.Apertura == new TimeOnly(8, 0) && t.Cierre == new TimeOnly(13, 0));
        Assert.Contains(sinHorario.Tramos, t => t.Apertura == new TimeOnly(14, 0) && t.Cierre == new TimeOnly(17, 0));

        var conHorario = HorarioFalso.ConHorario();
        var otraBase = new RepositorioFalso { Horario = conHorario };
        var segunda = await new CargarTupaDeEjemplo(otraBase, conHorario, new AuditoriaFalsa(), new ContextoFalso(Institucion))
            .EjecutarAsync(Actor, null, TestContext.Current.CancellationToken);

        Assert.False(segunda.Valor.HorarioDeDemostracionCreado);
        Assert.Equal(0, conHorario.Reemplazos);
        Assert.Equal(5, segunda.Valor.TramitesCreados);
    }

    [Fact]
    public async Task Es_idempotente_la_segunda_vez_no_crea_nada_y_no_toca_el_horario()
    {
        var horario = new HorarioFalso();
        var semilla = Semilla(horario);
        await semilla.EjecutarAsync(Actor, null, TestContext.Current.CancellationToken);
        var areas = _repositorio.AreasCreadas.Count;

        var segunda = await semilla.EjecutarAsync(Actor, null, TestContext.Current.CancellationToken);

        Assert.Equal(0, segunda.Valor.TramitesCreados);
        Assert.False(segunda.Valor.HorarioDeDemostracionCreado);
        Assert.Equal(5, _repositorio.Tramites.Count);
        Assert.Equal(1, horario.Reemplazos);
        Assert.Equal(areas, _repositorio.AreasCreadas.Count);
    }

    [Fact]
    public async Task Crea_las_areas_que_faltan_y_reutiliza_las_existentes()
    {
        _repositorio.AgregarArea("Secretaría");

        await Semilla(new HorarioFalso()).EjecutarAsync(Actor, null, TestContext.Current.CancellationToken);

        Assert.DoesNotContain("Secretaría", _repositorio.AreasCreadas);
        Assert.NotEmpty(_repositorio.AreasCreadas);
        Assert.All(_repositorio.Tramites, t => Assert.NotEqual(Guid.Empty, t.AreaId));
    }

    [Fact]
    public async Task Ningun_requisito_pide_copia_del_dni_y_la_carta_poder_es_condicional()
    {
        await Semilla(new HorarioFalso()).EjecutarAsync(Actor, null, TestContext.Current.CancellationToken);

        var requisitos = _repositorio.Tramites.SelectMany(t => t.Requisitos).ToList();
        Assert.All(requisitos, r =>
        {
            Assert.False(DetectorDeMencionDeDni.Menciona(r.Texto), r.Texto);
            Assert.False(DetectorDeMencionDeDni.Menciona(r.NombreDocumento), r.NombreDocumento);
        });
        var cartaPoder = requisitos.Where(r => r.Condicion == CondicionDeRequisito.RepresentanteNoPadreMadre).ToList();
        Assert.NotEmpty(cartaPoder);
        Assert.All(cartaPoder, r => Assert.Contains("carta poder", r.Texto, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Cada_tramite_tiene_una_ruta_y_audita_la_semilla_una_vez()
    {
        await Semilla(new HorarioFalso()).EjecutarAsync(Actor, null, TestContext.Current.CancellationToken);

        Assert.All(_repositorio.Tramites, t => Assert.NotEmpty(t.Ruta));
        var semilla = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.TramiteSemillaCargada);
        Assert.Equal(Actor, semilla.ActorUsuarioId);
        Assert.Equal(5, _auditoria.Eventos.Count(e => e.Accion == CatalogoDeAcciones.TramiteCreado));
    }
}
