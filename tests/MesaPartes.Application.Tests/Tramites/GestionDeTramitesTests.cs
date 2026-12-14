using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Tramites;

/// <summary>
/// T219 (FR-201 a FR-206, FR-253, FR-260, FR-271, FR-274): casos de uso de trámites con puertos en memoria. Fallan hasta que T227
/// cree <see cref="GestionDeTramites"/>.
/// </summary>
public sealed class GestionDeTramitesTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();

    private readonly RepositorioFalso _repositorio = new();
    private readonly AuditoriaFalsa _auditoria = new();
    private readonly Guid _area;

    public GestionDeTramitesTests()
    {
        _area = _repositorio.AgregarArea("Secretaría académica");
    }

    private GestionDeTramites Servicio() => new(_repositorio, _auditoria, new ContextoFalso(Institucion));

    private EntradaDeTramite Entrada(
        string nombre = "Constancia de estudios", string costo = "15.00", bool activo = false, IReadOnlyList<NuevoRequisito>? requisitos = null, Guid? area = null)
        => new(
            nombre, "Documento que acredita los estudios.", costo, 3, area ?? _area,
            requisitos ?? [new NuevoRequisito("Partida de nacimiento", true, ModalidadDeRequisito.Adjuntar, "Partida de nacimiento", CondicionDeRequisito.Siempre)],
            [new NuevoPaso(area ?? _area, AccionDePaso.RevisarVistoBueno)], activo);

    // ---------- crear ----------

    [Fact]
    public async Task Crear_guarda_un_tramite_inactivo_de_la_institucion_y_lo_audita_sin_datos_personales()
    {
        var resultado = await Servicio().CrearAsync(Actor, Entrada(), "10.0.0.1", TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito, resultado.Error?.Mensaje);
        var guardado = resultado.Valor.Tramite;
        Assert.Equal("Constancia de estudios", guardado.Nombre);
        Assert.Equal("15.00", guardado.Costo);
        Assert.False(guardado.Activo);
        Assert.Equal("Secretaría académica", guardado.AreaNombre);
        Assert.Equal(Institucion, Assert.Single(_repositorio.Tramites).InstitucionId);
        Assert.Equal(1, _repositorio.Guardados);
        var evento = Assert.Single(_auditoria.Eventos);
        Assert.Equal(CatalogoDeAcciones.TramiteCreado, evento.Accion);
        Assert.Equal(guardado.Id, evento.EntidadId);
        Assert.Equal(Actor, evento.ActorUsuarioId);
        Assert.Null(evento.Motivo);
    }

    [Fact]
    public async Task Crear_activo_sin_horario_se_rechaza_con_horario_requerido_y_no_guarda_nada()
    {
        _repositorio.Horario.Vaciar();

        var resultado = await Servicio().CrearAsync(Actor, Entrada(activo: true), null, TestContext.Current.CancellationToken);

        Assert.Equal("horario_requerido", resultado.Error!.Codigo);
        Assert.Empty(_repositorio.Tramites);
        Assert.Empty(_auditoria.Eventos);
    }

    [Fact]
    public async Task Crear_activo_con_horario_lo_deja_activo_y_audita_la_creacion_y_la_activacion()
    {
        var resultado = await Servicio().CrearAsync(Actor, Entrada(activo: true), null, TestContext.Current.CancellationToken);

        Assert.True(resultado.Valor.Tramite.Activo);
        Assert.Equal(
            [CatalogoDeAcciones.TramiteCreado, CatalogoDeAcciones.TramiteActivado],
            _auditoria.Eventos.Select(e => e.Accion));
    }

    [Fact]
    public async Task Crear_con_un_nombre_ya_usado_sin_distinguir_mayusculas_responde_conflicto()
    {
        await Servicio().CrearAsync(Actor, Entrada("Constancia de estudios"), null, TestContext.Current.CancellationToken);

        var repetido = await Servicio().CrearAsync(Actor, Entrada("CONSTANCIA DE ESTUDIOS"), null, TestContext.Current.CancellationToken);

        Assert.Equal("tramite_duplicado", repetido.Error!.Codigo);
        Assert.Equal(TipoDeError.Conflicto, repetido.Error.Tipo);
        Assert.Single(_repositorio.Tramites);
    }

    [Fact]
    public async Task Crear_con_un_area_inexistente_o_desactivada_se_rechaza()
    {
        var desactivada = _repositorio.AgregarArea("Archivo antiguo", activa: false);

        var inexistente = await Servicio().CrearAsync(Actor, Entrada(area: Guid.NewGuid()), null, TestContext.Current.CancellationToken);
        var inactiva = await Servicio().CrearAsync(Actor, Entrada(area: desactivada), null, TestContext.Current.CancellationToken);

        Assert.Equal("area_invalida", inexistente.Error!.Codigo);
        Assert.Equal("area_invalida", inactiva.Error!.Codigo);
        Assert.Empty(_repositorio.Tramites);
    }

    [Theory]
    [InlineData("abc", "validacion")]
    [InlineData("-1.00", "monto_negativo")]
    [InlineData("10.005", "monto_con_mas_de_dos_decimales")]
    [InlineData("", "validacion")]
    public async Task Crear_con_un_costo_invalido_se_rechaza_sin_redondear(string costo, string codigo)
    {
        var resultado = await Servicio().CrearAsync(Actor, Entrada(costo: costo), null, TestContext.Current.CancellationToken);

        Assert.Equal(codigo, resultado.Error!.Codigo);
        Assert.Empty(_repositorio.Tramites);
    }

    [Fact]
    public async Task Crear_con_una_regla_del_dominio_incumplida_devuelve_ese_error()
    {
        var resultado = await Servicio().CrearAsync(Actor, Entrada(requisitos: []), null, TestContext.Current.CancellationToken);

        Assert.Equal("sin_requisitos", resultado.Error!.Codigo);
    }

    [Fact]
    public async Task Un_requisito_que_menciona_el_dni_se_guarda_y_devuelve_la_advertencia_con_su_posicion()
    {
        var requisitos = new[]
        {
            new NuevoRequisito("Partida de nacimiento", true, ModalidadDeRequisito.Adjuntar, "Partida", CondicionDeRequisito.Siempre),
            new NuevoRequisito("Copia del DNI del padre", true, ModalidadDeRequisito.Adjuntar, "Copia del DNI", CondicionDeRequisito.Siempre),
        };

        var resultado = await Servicio().CrearAsync(Actor, Entrada(requisitos: requisitos), null, TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito);
        var advertencia = Assert.Single(resultado.Valor.Advertencias);
        Assert.Equal(2, advertencia.Posicion);
        Assert.Equal("requisito_menciona_dni", advertencia.Codigo);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.TramiteAdvertenciaDni);
    }

    // ---------- editar ----------

    [Fact]
    public async Task Editar_cambia_los_datos_sube_la_version_mantiene_el_estado_y_audita()
    {
        var creado = (await Servicio().CrearAsync(Actor, Entrada(activo: true), null, TestContext.Current.CancellationToken)).Valor.Tramite;
        _auditoria.Eventos.Clear();

        var editado = await Servicio().EditarAsync(Actor, creado.Id, Entrada(costo: "20.00"), "10.0.0.1", TestContext.Current.CancellationToken);

        Assert.True(editado.EsExito, editado.Error?.Mensaje);
        Assert.Equal("20.00", editado.Valor.Tramite.Costo);
        Assert.Equal(creado.Version + 1, editado.Valor.Tramite.Version);
        Assert.True(editado.Valor.Tramite.Activo);
        Assert.Equal(CatalogoDeAcciones.TramiteEditado, Assert.Single(_auditoria.Eventos).Accion);
    }

    [Fact]
    public async Task Editar_puede_conservar_el_propio_nombre_pero_no_tomar_el_de_otro_tramite()
    {
        var uno = (await Servicio().CrearAsync(Actor, Entrada("Uno"), null, TestContext.Current.CancellationToken)).Valor.Tramite;
        await Servicio().CrearAsync(Actor, Entrada("Dos"), null, TestContext.Current.CancellationToken);

        var mismoNombre = await Servicio().EditarAsync(Actor, uno.Id, Entrada("uno"), null, TestContext.Current.CancellationToken);
        var nombreAjeno = await Servicio().EditarAsync(Actor, uno.Id, Entrada("DOS"), null, TestContext.Current.CancellationToken);

        Assert.True(mismoNombre.EsExito);
        Assert.Equal("tramite_duplicado", nombreAjeno.Error!.Codigo);
    }

    [Fact]
    public async Task Editar_un_tramite_que_no_existe_responde_no_encontrado()
    {
        var resultado = await Servicio().EditarAsync(Actor, Guid.NewGuid(), Entrada(), null, TestContext.Current.CancellationToken);

        Assert.Equal(TipoDeError.NoEncontrado, resultado.Error!.Tipo);
    }

    // ---------- activar y desactivar ----------

    [Fact]
    public async Task Activar_sin_horario_se_rechaza_y_con_horario_se_activa_y_audita()
    {
        var creado = (await Servicio().CrearAsync(Actor, Entrada(), null, TestContext.Current.CancellationToken)).Valor.Tramite;
        _auditoria.Eventos.Clear();

        _repositorio.Horario.Vaciar();
        var rechazado = await Servicio().ActivarAsync(Actor, creado.Id, null, TestContext.Current.CancellationToken);
        Assert.Equal("horario_requerido", rechazado.Error!.Codigo);
        Assert.Empty(_auditoria.Eventos);

        _repositorio.Horario = HorarioFalso.ConHorario();
        var activado = await Servicio().ActivarAsync(Actor, creado.Id, null, TestContext.Current.CancellationToken);
        Assert.True(activado.Valor.Activo);
        Assert.True(_repositorio.Bloqueos >= 2); // cada activación toma el bloqueo del horario antes de leerlo
        Assert.Equal(CatalogoDeAcciones.TramiteActivado, Assert.Single(_auditoria.Eventos).Accion);
    }

    [Fact]
    public async Task Desactivar_no_exige_horario_y_audita_una_sola_vez()
    {
        var creado = (await Servicio().CrearAsync(Actor, Entrada(activo: true), null, TestContext.Current.CancellationToken)).Valor.Tramite;
        _auditoria.Eventos.Clear();
        _repositorio.Horario.Vaciar();

        var primero = await Servicio().DesactivarAsync(Actor, creado.Id, null, TestContext.Current.CancellationToken);
        var segundo = await Servicio().DesactivarAsync(Actor, creado.Id, null, TestContext.Current.CancellationToken);

        Assert.False(primero.Valor.Activo);
        Assert.True(segundo.EsExito);
        Assert.Equal(CatalogoDeAcciones.TramiteDesactivado, Assert.Single(_auditoria.Eventos).Accion);
    }

    // ---------- catálogo público y rótulo ----------

    [Fact]
    public async Task El_catalogo_publico_solo_trae_los_tramites_activos_con_el_costo_con_dos_decimales_y_sin_la_ruta()
    {
        await Servicio().CrearAsync(Actor, Entrada("Activo", activo: true), null, TestContext.Current.CancellationToken);
        await Servicio().CrearAsync(Actor, Entrada("Inactivo"), null, TestContext.Current.CancellationToken);

        var catalogo = await Servicio().CatalogoPublicoAsync(TestContext.Current.CancellationToken);

        var tramite = Assert.Single(catalogo.Tramites);
        Assert.Equal("Activo", tramite.Nombre);
        Assert.Equal("15.00", tramite.Costo);
        Assert.Equal("Secretaría académica", tramite.Area);
        Assert.DoesNotContain(typeof(TramitePublicoVista).GetProperties(), p => p.Name.Contains("Ruta", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("publica", "TUPA")]
    [InlineData("privada", "Tarifario")]
    public async Task El_rotulo_del_catalogo_depende_del_tipo_de_institucion(string tipo, string rotulo)
    {
        _repositorio.Tipo = tipo;

        var catalogo = await Servicio().CatalogoPublicoAsync(TestContext.Current.CancellationToken);

        Assert.Equal(rotulo, catalogo.Rotulo);
        Assert.Equal(rotulo, RotuloDelCatalogo.Para(tipo));
    }

    [Fact]
    public async Task Un_tramite_inactivo_no_se_obtiene_por_la_via_publica_pero_si_por_la_de_administracion()
    {
        var creado = (await Servicio().CrearAsync(Actor, Entrada(), null, TestContext.Current.CancellationToken)).Valor.Tramite;

        var publico = await Servicio().ObtenerPublicoAsync(creado.Id, TestContext.Current.CancellationToken);
        var admin = await Servicio().ObtenerAdminAsync(creado.Id, TestContext.Current.CancellationToken);

        Assert.Equal(TipoDeError.NoEncontrado, publico.Error!.Tipo);
        Assert.True(admin.EsExito);
        Assert.Single(admin.Valor.Ruta);
    }

    /// <summary>
    /// T356 (FR-202, FR-205, enmienda 7): los requisitos y los pasos salen en el orden que definió la institución (su
    /// <c>Orden</c>), no en el de la colección, que con EF Core depende de cómo la base devuelva las filas.
    /// </summary>
    [Fact]
    public async Task Los_requisitos_y_los_pasos_salen_en_el_orden_que_definio_la_institucion_y_no_en_el_de_la_coleccion()
    {
        var segunda = _repositorio.AgregarArea("Dirección");
        var entrada = Entrada(activo: true, requisitos:
        [
            new NuevoRequisito("Solicitud dirigida al director", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre),
            new NuevoRequisito("Carta poder simple", true, ModalidadDeRequisito.Adjuntar, "Carta poder", CondicionDeRequisito.RepresentanteNoPadreMadre),
            new NuevoRequisito("Declaración de no tener deuda", false, ModalidadDeRequisito.Declarar, null, CondicionDeRequisito.Siempre),
        ]) with { Ruta = [new NuevoPaso(_area, AccionDePaso.RevisarRequisitos), new NuevoPaso(segunda, AccionDePaso.AprobarFirmar)] };
        var creado = (await Servicio().CrearAsync(Actor, entrada, null, TestContext.Current.CancellationToken)).Valor.Tramite;
        // La colección queda al revés de su orden, como podría llegar de la base de datos.
        var tramite = Assert.Single(_repositorio.Tramites);
        var requisitos = tramite.Requisitos.ToList();
        requisitos[0].Orden = 3;
        requisitos[2].Orden = 1;
        var pasos = tramite.Ruta.ToList();
        pasos[0].Orden = 2;
        pasos[1].Orden = 1;

        var publico = (await Servicio().ObtenerPublicoAsync(creado.Id, TestContext.Current.CancellationToken)).Valor;
        var admin = (await Servicio().ObtenerAdminAsync(creado.Id, TestContext.Current.CancellationToken)).Valor;

        string[] esperado = ["Declaración de no tener deuda", "Carta poder simple", "Solicitud dirigida al director"];
        Assert.Equal(esperado, publico.Requisitos.Select(r => r.Texto));
        Assert.Equal(esperado, admin.Requisitos.Select(r => r.Texto));
        Assert.Equal([AccionDePaso.AprobarFirmar, AccionDePaso.RevisarRequisitos], admin.Ruta.Select(p => p.Accion));
    }

    // ---------- configuración ----------

    [Fact]
    public async Task La_configuracion_vale_2_y_0_por_defecto_y_se_actualiza_dentro_de_los_limites()
    {
        var servicio = Servicio();
        Assert.Equal(new ConfiguracionDeTramites(2, 0), await servicio.ObtenerConfiguracionAsync(TestContext.Current.CancellationToken));

        var guardada = await servicio.ActualizarConfiguracionAsync(Actor, new ConfiguracionDeTramites(5, 1), null, TestContext.Current.CancellationToken);

        Assert.True(guardada.EsExito);
        Assert.Equal(new ConfiguracionDeTramites(5, 1), _repositorio.Configuracion);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(11, 0)]
    [InlineData(2, -1)]
    public async Task La_configuracion_fuera_de_limites_se_rechaza_y_no_cambia_nada(int subsanacion, int umbral)
    {
        var resultado = await Servicio().ActualizarConfiguracionAsync(Actor, new ConfiguracionDeTramites(subsanacion, umbral), null, TestContext.Current.CancellationToken);

        Assert.Equal("validacion", resultado.Error!.Codigo);
        Assert.Equal(ConfiguracionDeTramites.PorDefecto, _repositorio.Configuracion);
    }
}
