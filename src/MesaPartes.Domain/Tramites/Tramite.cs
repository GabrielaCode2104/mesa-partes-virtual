using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Tramites;

/// <summary>Cómo se cumple un requisito (<c>requisitos_tramite.modalidad</c>).</summary>
public static class ModalidadDeRequisito
{
    /// <summary>Se cumple adjuntando el documento indicado en <c>nombre_documento</c>.</summary>
    public const string Adjuntar = "adjuntar";

    /// <summary>Se cumple con la declaración del administrado.</summary>
    public const string Declarar = "declarar";

    public static bool EsValida(string? modalidad) => modalidad is Adjuntar or Declarar;
}

/// <summary>Cuándo se pide un requisito (<c>requisitos_tramite.condicion</c>, FR-270).</summary>
public static class CondicionDeRequisito
{
    public const string Siempre = "siempre";

    /// <summary>Solo si quien presenta representa al estudiante y no es su padre ni su madre (carta poder simple).</summary>
    public const string RepresentanteNoPadreMadre = "representante_no_padre_madre";

    public static bool EsValida(string? condicion) => condicion is Siempre or RepresentanteNoPadreMadre;
}

/// <summary>Acción que cumple un paso de la ruta sugerida (<c>pasos_ruta.accion</c>, FR-204).</summary>
public static class AccionDePaso
{
    public const string RevisarRequisitos = "revisar_requisitos";

    /// <summary>«Revisar y dar visto bueno» (enmienda 32, FR-313): antes se llamaba <c>atender</c>. El visto bueno no es una firma.</summary>
    public const string RevisarVistoBueno = "revisar_visto_bueno";
    public const string AprobarFirmar = "aprobar_firmar";
    public const string Notificar = "notificar";

    public static bool EsValida(string? accion) => accion is RevisarRequisitos or RevisarVistoBueno or AprobarFirmar or Notificar;
}

/// <summary>Datos de un requisito tal como los envía el administrador de la institución.</summary>
public sealed record NuevoRequisito(string Texto, bool Obligatorio, string Modalidad, string? NombreDocumento, string Condicion);

/// <summary>Datos de un paso de la ruta sugerida tal como los envía el administrador de la institución.</summary>
public sealed record NuevoPaso(Guid AreaId, string Accion);

/// <summary>Fila de <c>requisitos_tramite</c> (FR-202, FR-270).</summary>
public class Requisito : IPerteneceAInstitucion
{
    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    public Guid TramiteId { get; set; }

    /// <summary>Posición dentro del trámite, desde 1.</summary>
    public int Orden { get; set; }

    public string Texto { get; set; } = string.Empty;

    public bool Obligatorio { get; set; }

    public string Modalidad { get; set; } = ModalidadDeRequisito.Adjuntar;

    /// <summary>Documento que se espera cuando la modalidad es <c>adjuntar</c>.</summary>
    public string? NombreDocumento { get; set; }

    public string Condicion { get; set; } = CondicionDeRequisito.Siempre;
}

/// <summary>Fila de <c>pasos_ruta</c> (FR-204, FR-235): un paso de la ruta sugerida del trámite.</summary>
public class PasoDeRuta : IPerteneceAInstitucion
{
    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    public Guid TramiteId { get; set; }

    /// <summary>Posición dentro de la ruta, desde 1.</summary>
    public int Orden { get; set; }

    public Guid AreaId { get; set; }

    public string Accion { get; set; } = AccionDePaso.RevisarVistoBueno;
}

/// <summary>
/// Trámite del TUPA de una institución (FR-201 a FR-204, FR-253, FR-260; <c>data-model.md</c> «tramites»). Nace inactivo; solo se
/// activa si la institución tiene horario de atención. Cambiar costo, plazo o requisitos solo afecta a los expedientes nuevos:
/// cada expediente guarda su propia copia congelada.
/// </summary>
public class Tramite : IPerteneceAInstitucion
{
    public const int NombreMinimo = 3;
    public const int NombreMaximo = 150;
    public const int DescripcionMaxima = 1000;
    public const int RequisitoMaximo = 300;
    public const int NombreDeDocumentoMaximo = 150;

    private readonly List<Requisito> _requisitos = [];
    private readonly List<PasoDeRuta> _ruta = [];

    /// <summary>Sin <c>horario_requerido</c>: la institución sin horario no puede activar trámites, porque no hay con qué contar los plazos (FR-260).</summary>
    public static ErrorDeDominio ErrorDeHorarioRequerido { get; } = ErrorDeDominio.Conflicto(
        "horario_requerido",
        "La institución aún no tiene un horario de atención y los plazos se cuentan con ese horario. Configure el horario de atención antes de continuar.");

    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    public string Nombre { get; private set; } = string.Empty;

    public string Descripcion { get; private set; } = string.Empty;

    public Dinero Costo { get; private set; }

    public int PlazoDiasHabiles { get; private set; }

    public Guid AreaId { get; private set; }

    public bool Activo { get; private set; }

    /// <summary>Aumenta con cada cambio del trámite.</summary>
    public int Version { get; private set; } = 1;

    public IReadOnlyList<Requisito> Requisitos => _requisitos;

    public IReadOnlyList<PasoDeRuta> Ruta => _ruta;

    public bool EsGratuito => Costo.EsGratuito;

    /// <summary>Crea un trámite inactivo en la versión 1, o devuelve el primer error de validación.</summary>
    public static Resultado<Tramite> Crear(
        Guid institucionId, string nombre, string descripcion, Dinero costo, int plazoDiasHabiles, Guid areaId,
        IReadOnlyList<NuevoRequisito> requisitos, IReadOnlyList<NuevoPaso> ruta)
    {
        var tramite = new Tramite { Id = Guid.CreateVersion7(), InstitucionId = institucionId };
        var aplicado = tramite.Aplicar(nombre, descripcion, costo, plazoDiasHabiles, areaId, requisitos, ruta);
        return aplicado.EsFallo ? Resultado.Fallo<Tramite>(aplicado.Error!) : Resultado.Exito(tramite);
    }

    /// <summary>Reemplaza los datos, los requisitos y la ruta y sube la versión; si algo no cumple, no cambia nada.</summary>
    public Resultado Editar(
        string nombre, string descripcion, Dinero costo, int plazoDiasHabiles, Guid areaId,
        IReadOnlyList<NuevoRequisito> requisitos, IReadOnlyList<NuevoPaso> ruta)
    {
        var aplicado = Aplicar(nombre, descripcion, costo, plazoDiasHabiles, areaId, requisitos, ruta);
        if (aplicado.EsExito)
        {
            Version++;
        }

        return aplicado;
    }

    /// <summary>Activa el trámite (FR-260). Es idempotente: si ya estaba activo no cambia nada.</summary>
    public Resultado Activar(bool institucionTieneHorario)
    {
        if (Activo)
        {
            return Resultado.Exito();
        }

        if (!institucionTieneHorario)
        {
            return Resultado.Fallo(ErrorDeHorarioRequerido);
        }

        Activo = true;
        Version++;
        return Resultado.Exito();
    }

    /// <summary>Desactiva el trámite; no exige horario y es idempotente. Un trámite con expedientes se desactiva, nunca se elimina.</summary>
    public void Desactivar()
    {
        if (!Activo)
        {
            return;
        }

        Activo = false;
        Version++;
    }

    private Resultado Aplicar(
        string nombre, string descripcion, Dinero costo, int plazoDiasHabiles, Guid areaId,
        IReadOnlyList<NuevoRequisito> requisitos, IReadOnlyList<NuevoPaso> ruta)
    {
        ArgumentNullException.ThrowIfNull(requisitos);
        ArgumentNullException.ThrowIfNull(ruta);

        var nombreLimpio = (nombre ?? string.Empty).Trim();
        if (nombreLimpio.Length is < NombreMinimo or > NombreMaximo)
        {
            return Invalido("nombre_invalido", $"El nombre del trámite debe tener entre {NombreMinimo} y {NombreMaximo} caracteres.");
        }

        var descripcionLimpia = (descripcion ?? string.Empty).Trim();
        if (descripcionLimpia.Length is 0 or > DescripcionMaxima)
        {
            return Invalido("descripcion_invalida", $"Escriba una descripción de hasta {DescripcionMaxima} caracteres.");
        }

        if (plazoDiasHabiles <= 0)
        {
            return Invalido("plazo_invalido", "El plazo debe ser un número entero de días hábiles mayor que cero.");
        }

        if (areaId == Guid.Empty)
        {
            return Invalido("area_invalida", "Elija el área responsable del trámite.");
        }

        if (requisitos.Count == 0)
        {
            return Invalido("sin_requisitos", "Agregue al menos un requisito.");
        }

        var nuevosRequisitos = new List<Requisito>();
        foreach (var requisito in requisitos)
        {
            var invalido = ValidarRequisito(requisito);
            if (invalido is not null)
            {
                return Resultado.Fallo(invalido);
            }

            // Sin Id: lo asigna EF (UUID v7) al guardar, así un requisito nuevo de un trámite ya rastreado se inserta y no se «modifica».
            nuevosRequisitos.Add(new Requisito
            {
                Id = Guid.CreateVersion7(), // la presentación lo reconoce aunque el trámite aún no se haya guardado (T249)
                InstitucionId = InstitucionId,
                TramiteId = Id,
                Orden = nuevosRequisitos.Count + 1,
                Texto = requisito.Texto.Trim(),
                Obligatorio = requisito.Obligatorio,
                Modalidad = requisito.Modalidad,
                NombreDocumento = requisito.Modalidad == ModalidadDeRequisito.Adjuntar ? requisito.NombreDocumento!.Trim() : null,
                Condicion = requisito.Condicion,
            });
        }

        if (ruta.Count == 0)
        {
            return Invalido("sin_ruta", "Agregue al menos un paso a la ruta del trámite.");
        }

        var nuevosPasos = new List<PasoDeRuta>();
        foreach (var paso in ruta)
        {
            if (paso.AreaId == Guid.Empty || !AccionDePaso.EsValida(paso.Accion))
            {
                return Invalido("paso_invalido", "Cada paso de la ruta necesita un área y una acción válida.");
            }

            nuevosPasos.Add(new PasoDeRuta
            {
                Id = Guid.CreateVersion7(),
                InstitucionId = InstitucionId,
                TramiteId = Id,
                Orden = nuevosPasos.Count + 1,
                AreaId = paso.AreaId,
                Accion = paso.Accion,
            });
        }

        Nombre = nombreLimpio;
        Descripcion = descripcionLimpia;
        Costo = costo;
        PlazoDiasHabiles = plazoDiasHabiles;
        AreaId = areaId;
        _requisitos.Clear();
        _requisitos.AddRange(nuevosRequisitos);
        _ruta.Clear();
        _ruta.AddRange(nuevosPasos);
        return Resultado.Exito();
    }

    private static ErrorDeDominio? ValidarRequisito(NuevoRequisito requisito)
    {
        var texto = (requisito.Texto ?? string.Empty).Trim();
        if (texto.Length is 0 or > RequisitoMaximo)
        {
            return ErrorDeDominio.Validacion("requisito_invalido", $"Cada requisito debe tener un texto de hasta {RequisitoMaximo} caracteres.");
        }

        if (!ModalidadDeRequisito.EsValida(requisito.Modalidad) || !CondicionDeRequisito.EsValida(requisito.Condicion))
        {
            return ErrorDeDominio.Validacion("requisito_invalido", "Elija cómo se cumple el requisito y cuándo se pide.");
        }

        if (requisito.Modalidad == ModalidadDeRequisito.Adjuntar)
        {
            var documento = (requisito.NombreDocumento ?? string.Empty).Trim();
            if (documento.Length is 0 or > NombreDeDocumentoMaximo)
            {
                return ErrorDeDominio.Validacion(
                    "requisito_invalido", $"Indique el documento que debe adjuntarse, de hasta {NombreDeDocumentoMaximo} caracteres.");
            }
        }

        return null;
    }

    private static Resultado Invalido(string codigo, string mensaje) => Resultado.Fallo(ErrorDeDominio.Validacion(codigo, mensaje));
}
