namespace MesaPartes.Domain.Compartido;

/// <summary>Clase de un error de dominio; la capa Api la traduce a un código HTTP (errores RFC 9457).</summary>
public enum TipoDeError
{
    /// <summary>Los datos no cumplen una regla (400 o 422).</summary>
    Validacion,

    /// <summary>La persona no está autenticada (401).</summary>
    NoAutenticado,

    /// <summary>La persona no tiene permiso para la acción (403).</summary>
    Prohibido,

    /// <summary>El recurso no existe o no es visible para la persona (404).</summary>
    NoEncontrado,

    /// <summary>La operación choca con el estado actual, por ejemplo un valor repetido (409).</summary>
    Conflicto,

    /// <summary>Se superó un límite de envíos o de intentos (429 con <c>Retry-After</c>).</summary>
    DemasiadasSolicitudes,

    /// <summary>La cuenta está bloqueada temporalmente (423).</summary>
    Bloqueado,

    /// <summary>El contenido enviado supera el tamaño permitido, por ejemplo un logotipo de más de 1 MB (413).</summary>
    ContenidoDemasiadoGrande,

    /// <summary>El tipo de archivo enviado no está permitido, por ejemplo un formato que el trámite no admite (415).</summary>
    TipoDeContenidoNoSoportado,

    /// <summary>Un servicio externo no respondió, por ejemplo Mercado Pago al iniciar un pago; se puede reintentar (503, P120).</summary>
    ServicioNoDisponible,
}

/// <summary>
/// Error de dominio con un código estable en minúsculas y guiones bajos (por ejemplo <c>subdominio_reservado</c>),
/// que la API devuelve en el campo <c>codigo</c>, y un mensaje en español para la persona.
/// </summary>
public sealed record ErrorDeDominio
{
    private ErrorDeDominio(string codigo, string mensaje, TipoDeError tipo)
    {
        Codigo = codigo;
        Mensaje = mensaje;
        Tipo = tipo;
    }

    public string Codigo { get; }

    public string Mensaje { get; }

    public TipoDeError Tipo { get; }

    /// <summary>
    /// Datos adicionales que la API agrega al problema (por ejemplo la lista de trámites activos de <c>horario_con_tramites_activos</c>).
    /// Nulo si el error no lleva ninguno. Nunca contienen datos personales.
    /// </summary>
    public IReadOnlyDictionary<string, object>? Extensiones { get; private init; }

    private static readonly string[] CamposReservados = ["type", "title", "status", "codigo", "detail", "errores"];

    /// <summary>Copia del error con datos adicionales; no se permiten los nombres de los campos estándar del problema.</summary>
    public ErrorDeDominio ConExtensiones(IReadOnlyDictionary<string, object> extensiones)
    {
        ArgumentNullException.ThrowIfNull(extensiones);
        var pisado = extensiones.Keys.FirstOrDefault(k => CamposReservados.Contains(k, StringComparer.OrdinalIgnoreCase));
        if (pisado is not null)
        {
            throw new ArgumentException($"La extensión '{pisado}' es un campo estándar del problema.", nameof(extensiones));
        }

        return this with { Extensiones = extensiones };
    }

    public static ErrorDeDominio Validacion(string codigo, string mensaje) => Crear(codigo, mensaje, TipoDeError.Validacion);

    public static ErrorDeDominio NoAutenticado(string codigo, string mensaje) => Crear(codigo, mensaje, TipoDeError.NoAutenticado);

    public static ErrorDeDominio Prohibido(string codigo, string mensaje) => Crear(codigo, mensaje, TipoDeError.Prohibido);

    public static ErrorDeDominio NoEncontrado(string codigo, string mensaje) => Crear(codigo, mensaje, TipoDeError.NoEncontrado);

    public static ErrorDeDominio Conflicto(string codigo, string mensaje) => Crear(codigo, mensaje, TipoDeError.Conflicto);

    public static ErrorDeDominio DemasiadasSolicitudes(string codigo, string mensaje)
        => Crear(codigo, mensaje, TipoDeError.DemasiadasSolicitudes);

    public static ErrorDeDominio Bloqueado(string codigo, string mensaje) => Crear(codigo, mensaje, TipoDeError.Bloqueado);

    public static ErrorDeDominio ContenidoDemasiadoGrande(string codigo, string mensaje)
        => Crear(codigo, mensaje, TipoDeError.ContenidoDemasiadoGrande);

    public static ErrorDeDominio TipoDeContenidoNoSoportado(string codigo, string mensaje)
        => Crear(codigo, mensaje, TipoDeError.TipoDeContenidoNoSoportado);

    public static ErrorDeDominio ServicioNoDisponible(string codigo, string mensaje)
        => Crear(codigo, mensaje, TipoDeError.ServicioNoDisponible);

    private static ErrorDeDominio Crear(string codigo, string mensaje, TipoDeError tipo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codigo);
        ArgumentException.ThrowIfNullOrWhiteSpace(mensaje);

        if (!codigo.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_'))
        {
            throw new ArgumentException(
                "El código de error debe estar en minúsculas, dígitos y guiones bajos.", nameof(codigo));
        }

        return new ErrorDeDominio(codigo, mensaje, tipo);
    }
}
