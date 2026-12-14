using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Domain.Tests.Tramites;

/// <summary>
/// T217 (FR-201 a FR-204, FR-253, FR-260): reglas del trámite del TUPA según <c>data-model.md</c> (<c>tramites</c>,
/// <c>requisitos_tramite</c> y <c>pasos_ruta</c>): nombre, descripción, costo, plazo, al menos un requisito y un paso, y la
/// activación, que exige que la institución tenga horario de atención. Fallan hasta que T224 cree el dominio.
/// </summary>
public class TramiteTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Area = Guid.NewGuid();

    private static NuevoRequisito RequisitoValido(string texto = "Partida de nacimiento del estudiante")
        => new(texto, true, ModalidadDeRequisito.Adjuntar, "Partida de nacimiento", CondicionDeRequisito.Siempre);

    private static NuevoPaso PasoValido(string accion = AccionDePaso.RevisarVistoBueno) => new(Area, accion);

    private static Resultado<Tramite> Crear(
        string nombre = "Constancia de estudios",
        string descripcion = "Documento que acredita que el estudiante cursa el año en curso.",
        decimal costo = 15m,
        int plazo = 3,
        IReadOnlyList<NuevoRequisito>? requisitos = null,
        IReadOnlyList<NuevoPaso>? ruta = null)
        => Tramite.Crear(Institucion, nombre, descripcion, Dinero.Crear(costo).Valor, plazo, Area, requisitos ?? [RequisitoValido()], ruta ?? [PasoValido()]);

    private static Tramite Valido() => Crear().Valor;

    // ---------- creación ----------

    [Fact]
    public void Un_tramite_valido_se_crea_inactivo_en_la_version_1_con_su_institucion_y_sus_listas_ordenadas()
    {
        var resultado = Crear(requisitos: [RequisitoValido("Primero"), RequisitoValido("Segundo")], ruta: [PasoValido(AccionDePaso.RevisarRequisitos), PasoValido(AccionDePaso.Notificar)]);

        Assert.True(resultado.EsExito, resultado.Error?.Mensaje);
        var tramite = resultado.Valor;
        Assert.NotEqual(Guid.Empty, tramite.Id);
        Assert.Equal(Institucion, tramite.InstitucionId);
        Assert.Equal(Area, tramite.AreaId);
        Assert.False(tramite.Activo);
        Assert.Equal(1, tramite.Version);
        Assert.Equal([1, 2], tramite.Requisitos.Select(r => r.Orden));
        Assert.Equal(["Primero", "Segundo"], tramite.Requisitos.Select(r => r.Texto));
        Assert.Equal([1, 2], tramite.Ruta.Select(p => p.Orden));
        Assert.Equal([AccionDePaso.RevisarRequisitos, AccionDePaso.Notificar], tramite.Ruta.Select(p => p.Accion));
    }

    [Fact]
    public void Cada_requisito_y_cada_paso_nacen_con_su_propio_identificador_para_que_la_presentacion_los_reconozca_antes_de_guardarlos()
    {
        var tramite = Crear(
            requisitos: [RequisitoValido("Primero"), RequisitoValido("Segundo")],
            ruta: [PasoValido(AccionDePaso.RevisarRequisitos), PasoValido(AccionDePaso.Notificar)]).Valor;

        Assert.All(tramite.Requisitos, r => Assert.NotEqual(Guid.Empty, r.Id));
        Assert.Equal(2, tramite.Requisitos.Select(r => r.Id).Distinct().Count());
        Assert.All(tramite.Ruta, p => Assert.NotEqual(Guid.Empty, p.Id));
        Assert.Equal(2, tramite.Ruta.Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void Los_textos_se_recortan_y_el_costo_cero_es_gratuito()
    {
        var tramite = Crear(nombre: "  Traslado  ", descripcion: "  Solicitud de traslado.  ", costo: 0m).Valor;

        Assert.Equal("Traslado", tramite.Nombre);
        Assert.Equal("Solicitud de traslado.", tramite.Descripcion);
        Assert.True(tramite.EsGratuito);
        Assert.Equal("15.00", Crear().Valor.Costo.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("ab")]
    public void Un_nombre_de_menos_de_3_caracteres_se_rechaza(string nombre)
    {
        var resultado = Crear(nombre: nombre);

        Assert.True(resultado.EsFallo);
        Assert.Equal("nombre_invalido", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Validacion, resultado.Error.Tipo);
    }

    [Fact]
    public void El_nombre_admite_150_caracteres_y_rechaza_151()
    {
        Assert.True(Crear(nombre: new string('a', 150)).EsExito);
        Assert.Equal("nombre_invalido", Crear(nombre: new string('a', 151)).Error!.Codigo);
    }

    [Fact]
    public void La_descripcion_es_obligatoria_y_admite_hasta_1000_caracteres()
    {
        Assert.Equal("descripcion_invalida", Crear(descripcion: " ").Error!.Codigo);
        Assert.True(Crear(descripcion: new string('d', 1000)).EsExito);
        Assert.Equal("descripcion_invalida", Crear(descripcion: new string('d', 1001)).Error!.Codigo);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void El_plazo_debe_ser_un_entero_mayor_que_cero(int plazo)
    {
        Assert.Equal("plazo_invalido", Crear(plazo: plazo).Error!.Codigo);
    }

    [Fact]
    public void El_area_es_obligatoria()
    {
        var resultado = Tramite.Crear(Institucion, "Constancia", "Descripción.", Dinero.Cero, 3, Guid.Empty, [RequisitoValido()], [PasoValido()]);

        Assert.Equal("area_invalida", resultado.Error!.Codigo);
    }

    // ---------- requisitos ----------

    [Fact]
    public void Un_tramite_sin_requisitos_se_rechaza_con_el_mensaje_de_agregar_al_menos_uno()
    {
        var resultado = Crear(requisitos: []);

        Assert.Equal("sin_requisitos", resultado.Error!.Codigo);
        Assert.Equal("Agregue al menos un requisito.", resultado.Error.Mensaje);
    }

    [Fact]
    public void El_texto_del_requisito_es_obligatorio_y_admite_hasta_300_caracteres()
    {
        Assert.Equal("requisito_invalido", Crear(requisitos: [RequisitoValido(" ")]).Error!.Codigo);
        Assert.True(Crear(requisitos: [RequisitoValido(new string('r', 300))]).EsExito);
        Assert.Equal("requisito_invalido", Crear(requisitos: [RequisitoValido(new string('r', 301))]).Error!.Codigo);
    }

    [Fact]
    public void Un_requisito_de_adjuntar_exige_el_nombre_del_documento_y_uno_de_declarar_no()
    {
        var sinNombre = new NuevoRequisito("Boleta", true, ModalidadDeRequisito.Adjuntar, " ", CondicionDeRequisito.Siempre);
        var declarar = new NuevoRequisito("Declaro que los datos son ciertos.", true, ModalidadDeRequisito.Declarar, null, CondicionDeRequisito.Siempre);

        Assert.Equal("requisito_invalido", Crear(requisitos: [sinNombre]).Error!.Codigo);
        Assert.True(Crear(requisitos: [declarar]).EsExito);
    }

    [Fact]
    public void El_nombre_del_documento_admite_hasta_150_caracteres()
    {
        var largo = new NuevoRequisito("Boleta", true, ModalidadDeRequisito.Adjuntar, new string('n', 151), CondicionDeRequisito.Siempre);

        Assert.Equal("requisito_invalido", Crear(requisitos: [largo]).Error!.Codigo);
    }

    [Theory]
    [InlineData("pdf", "siempre")]
    [InlineData("adjuntar", "a_veces")]
    [InlineData("", "siempre")]
    public void Una_modalidad_o_condicion_desconocida_se_rechaza(string modalidad, string condicion)
    {
        var requisito = new NuevoRequisito("Documento", true, modalidad, "Documento", condicion);

        Assert.Equal("requisito_invalido", Crear(requisitos: [requisito]).Error!.Codigo);
    }

    [Fact]
    public void La_carta_poder_se_modela_como_requisito_condicional_del_representante_que_no_es_padre_ni_madre()
    {
        var cartaPoder = new NuevoRequisito(
            "Carta poder simple del padre o madre", true, ModalidadDeRequisito.Adjuntar, "Carta poder simple", CondicionDeRequisito.RepresentanteNoPadreMadre);

        var tramite = Crear(requisitos: [RequisitoValido(), cartaPoder]).Valor;

        Assert.Equal([CondicionDeRequisito.Siempre, CondicionDeRequisito.RepresentanteNoPadreMadre], tramite.Requisitos.Select(r => r.Condicion));
        Assert.Equal("representante_no_padre_madre", CondicionDeRequisito.RepresentanteNoPadreMadre);
    }

    // ---------- ruta ----------

    [Fact]
    public void Un_tramite_sin_pasos_de_ruta_se_rechaza()
    {
        Assert.Equal("sin_ruta", Crear(ruta: []).Error!.Codigo);
    }

    [Theory]
    [InlineData("revisar_requisitos")]
    [InlineData("revisar_visto_bueno")]
    [InlineData("aprobar_firmar")]
    [InlineData("notificar")]
    public void Las_cuatro_acciones_del_contrato_son_validas(string accion)
    {
        Assert.True(Crear(ruta: [PasoValido(accion)]).EsExito);
    }

    [Fact]
    public void Una_accion_desconocida_o_un_area_vacia_en_la_ruta_se_rechaza()
    {
        Assert.Equal("paso_invalido", Crear(ruta: [PasoValido("archivar")]).Error!.Codigo);
        Assert.Equal("paso_invalido", Crear(ruta: [new NuevoPaso(Guid.Empty, AccionDePaso.RevisarVistoBueno)]).Error!.Codigo);
    }

    // ---------- activación (FR-260) ----------

    [Fact]
    public void Activar_sin_horario_se_rechaza_con_horario_requerido_y_no_cambia_nada()
    {
        var tramite = Valido();

        var resultado = tramite.Activar(institucionTieneHorario: false);

        Assert.True(resultado.EsFallo);
        Assert.Equal("horario_requerido", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Conflicto, resultado.Error.Tipo);
        Assert.False(tramite.Activo);
        Assert.Equal(1, tramite.Version);
    }

    [Fact]
    public void Activar_con_horario_lo_activa_y_sube_la_version_y_activar_de_nuevo_no_cambia_nada()
    {
        var tramite = Valido();

        Assert.True(tramite.Activar(institucionTieneHorario: true).EsExito);
        Assert.True(tramite.Activo);
        Assert.Equal(2, tramite.Version);

        Assert.True(tramite.Activar(institucionTieneHorario: true).EsExito);
        Assert.Equal(2, tramite.Version);
    }

    [Fact]
    public void Desactivar_no_exige_horario_sube_la_version_y_es_idempotente()
    {
        var tramite = Valido();
        tramite.Activar(institucionTieneHorario: true);

        tramite.Desactivar();
        Assert.False(tramite.Activo);
        Assert.Equal(3, tramite.Version);

        tramite.Desactivar();
        Assert.Equal(3, tramite.Version);
    }

    // ---------- edición (FR-253) ----------

    [Fact]
    public void Editar_reemplaza_los_datos_las_listas_y_sube_la_version_sin_cambiar_el_estado_activo()
    {
        var tramite = Valido();
        tramite.Activar(institucionTieneHorario: true);

        var resultado = tramite.Editar(
            "Constancia de estudios (nueva)", "Otra descripción.", Dinero.Crear(20m).Valor, 5, Area,
            [RequisitoValido("Único requisito")], [PasoValido(AccionDePaso.AprobarFirmar)]);

        Assert.True(resultado.EsExito, resultado.Error?.Mensaje);
        Assert.Equal("Constancia de estudios (nueva)", tramite.Nombre);
        Assert.Equal("20.00", tramite.Costo.ToString());
        Assert.Equal(5, tramite.PlazoDiasHabiles);
        Assert.Equal(["Único requisito"], tramite.Requisitos.Select(r => r.Texto));
        Assert.Equal([AccionDePaso.AprobarFirmar], tramite.Ruta.Select(p => p.Accion));
        Assert.True(tramite.Activo);
        Assert.Equal(3, tramite.Version);
    }

    [Fact]
    public void Una_edicion_invalida_no_cambia_nada()
    {
        var tramite = Valido();

        var resultado = tramite.Editar("ab", "Descripción.", Dinero.Cero, 3, Area, [RequisitoValido()], [PasoValido()]);

        Assert.True(resultado.EsFallo);
        Assert.Equal("Constancia de estudios", tramite.Nombre);
        Assert.Equal(1, tramite.Version);
    }

    [Fact]
    public void Un_tramite_activo_no_se_puede_dejar_sin_requisitos()
    {
        var tramite = Valido();
        tramite.Activar(institucionTieneHorario: true);

        var resultado = tramite.Editar("Constancia", "Descripción.", Dinero.Cero, 3, Area, [], [PasoValido()]);

        Assert.Equal("sin_requisitos", resultado.Error!.Codigo);
        Assert.Single(tramite.Requisitos);
    }
}
