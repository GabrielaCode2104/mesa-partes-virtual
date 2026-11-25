using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Instituciones;

/// <summary>
/// Institución educativa registrada en la plataforma (FR-001, FR-003). Las propiedades siguen las de <c>data-model.md</c> (T033)
/// y las reglas llegan con T077: <see cref="Registrar"/>, <see cref="Editar"/>, <see cref="Desactivar"/>, <see cref="Reactivar"/>
/// y <see cref="AsignarLogotipo"/>, apoyadas en <see cref="Subdominio"/>, <see cref="ColorInstitucional"/> y <see cref="Logotipo"/>.
/// Es una entidad de plataforma: no pertenece a una institución y por eso no tiene filtro global por institución. El subdominio
/// queda fijo tras el registro (la corrección con redirección, FR-042, está diferida), así que no hay operación que lo cambie.
/// </summary>
public class Institucion
{
    /// <summary>La institución usa el TUPA (instituciones públicas).</summary>
    public const string TipoPublica = "publica";

    /// <summary>La institución usa su tarifario (instituciones privadas).</summary>
    public const string TipoPrivada = "privada";

    public const string EstadoActiva = "activa";

    public const string EstadoDesactivada = "desactivada";

    public const int LongitudMinimaDelNombre = 3;

    public const int LongitudMaximaDelNombre = 150;

    public Guid Id { get; set; }

    /// <summary>De 3 a 150 caracteres; solo lo cambia el superadministrador.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary><see cref="TipoPublica"/> o <see cref="TipoPrivada"/>.</summary>
    public string Tipo { get; set; } = string.Empty;

    /// <summary>Único globalmente y fijo tras el registro (FR-002, FR-042 diferido).</summary>
    public string Subdominio { get; set; } = string.Empty;

    /// <summary><see cref="EstadoActiva"/> o <see cref="EstadoDesactivada"/> (FR-003, FR-005).</summary>
    public string Estado { get; set; } = EstadoActiva;

    /// <summary>Clave del logotipo en R2; PNG, JPEG o WebP de hasta 1 MB, sin SVG (R-09, P024).</summary>
    public string? LogotipoClave { get; set; }

    /// <summary>Hexadecimal <c>#RRGGBB</c> con contraste mínimo de 4,5:1 frente a <c>#F3EBDD</c> (FR-006).</summary>
    public string ColorInstitucional { get; set; } = string.Empty;

    public DateTimeOffset CreadaEn { get; set; }

    public DateTimeOffset ActualizadaEn { get; set; }

    /// <summary>
    /// Crea una institución activa sin logotipo. Valida el nombre (3 a 150 caracteres), el tipo, el subdominio (formato y nombres
    /// reservados) y el color (formato y contraste). La unicidad del subdominio la comprueba la base de datos.
    /// </summary>
    public static Resultado<Institucion> Registrar(
        Guid id, string? nombre, string? tipo, string? subdominio, string? color, DateTimeOffset ahora)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador no puede estar vacío.", nameof(id));
        }

        var nombreValido = ValidarNombre(nombre);
        if (nombreValido.EsFallo)
        {
            return Resultado.Fallo<Institucion>(nombreValido.Error!);
        }

        var tipoValido = ValidarTipo(tipo);
        if (tipoValido.EsFallo)
        {
            return Resultado.Fallo<Institucion>(tipoValido.Error!);
        }

        var subdominioValido = Instituciones.Subdominio.Validar(subdominio);
        if (subdominioValido.EsFallo)
        {
            return Resultado.Fallo<Institucion>(subdominioValido.Error!);
        }

        var colorValido = Instituciones.ColorInstitucional.Crear(color);
        if (colorValido.EsFallo)
        {
            return Resultado.Fallo<Institucion>(colorValido.Error!);
        }

        return Resultado.Exito(new Institucion
        {
            Id = id,
            Nombre = nombreValido.Valor,
            Tipo = tipoValido.Valor,
            Subdominio = subdominioValido.Valor,
            Estado = EstadoActiva,
            ColorInstitucional = colorValido.Valor.Valor,
            CreadaEn = ahora,
            ActualizadaEn = ahora,
        });
    }

    /// <summary>
    /// Cambia el nombre, el tipo o el color; un valor nulo no se toca. Si algún dato informado es inválido no se cambia nada.
    /// Sin ningún dato es un error de validación.
    /// </summary>
    public Resultado Editar(string? nombre, string? tipo, string? color, DateTimeOffset ahora)
    {
        if (nombre is null && tipo is null && color is null)
        {
            return Resultado.Fallo(ErrorDeDominio.Validacion("validacion", "No se indicó ningún dato para cambiar."));
        }

        string? nombreNuevo = null;
        if (nombre is not null)
        {
            var valido = ValidarNombre(nombre);
            if (valido.EsFallo)
            {
                return Resultado.Fallo(valido.Error!);
            }

            nombreNuevo = valido.Valor;
        }

        string? tipoNuevo = null;
        if (tipo is not null)
        {
            var valido = ValidarTipo(tipo);
            if (valido.EsFallo)
            {
                return Resultado.Fallo(valido.Error!);
            }

            tipoNuevo = valido.Valor;
        }

        string? colorNuevo = null;
        if (color is not null)
        {
            var valido = Instituciones.ColorInstitucional.Crear(color);
            if (valido.EsFallo)
            {
                return Resultado.Fallo(valido.Error!);
            }

            colorNuevo = valido.Valor.Valor;
        }

        Nombre = nombreNuevo ?? Nombre;
        Tipo = tipoNuevo ?? Tipo;
        ColorInstitucional = colorNuevo ?? ColorInstitucional;
        ActualizadaEn = ahora;
        return Resultado.Exito();
    }

    /// <summary>Desactiva la institución (FR-003, FR-005); los datos se conservan. Error <c>institucion_ya_desactivada</c>.</summary>
    public Resultado Desactivar(DateTimeOffset ahora)
    {
        if (Estado == EstadoDesactivada)
        {
            return Resultado.Fallo(ErrorDeDominio.Conflicto("institucion_ya_desactivada", "La institución ya está desactivada."));
        }

        Estado = EstadoDesactivada;
        ActualizadaEn = ahora;
        return Resultado.Exito();
    }

    /// <summary>Reactiva la institución con sus datos intactos. Error <c>institucion_ya_activa</c>.</summary>
    public Resultado Reactivar(DateTimeOffset ahora)
    {
        if (Estado == EstadoActiva)
        {
            return Resultado.Fallo(ErrorDeDominio.Conflicto("institucion_ya_activa", "La institución ya está activa."));
        }

        Estado = EstadoActiva;
        ActualizadaEn = ahora;
        return Resultado.Exito();
    }

    /// <summary>Guarda la clave del logotipo vigente (la validación del archivo es de <see cref="Logotipo"/>).</summary>
    public void AsignarLogotipo(string clave, DateTimeOffset ahora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clave);
        LogotipoClave = clave;
        ActualizadaEn = ahora;
    }

    private static Resultado<string> ValidarNombre(string? nombre)
    {
        var recortado = (nombre ?? string.Empty).Trim();
        return recortado.Length is >= LongitudMinimaDelNombre and <= LongitudMaximaDelNombre
            ? Resultado.Exito(recortado)
            : Resultado.Fallo<string>(ErrorDeDominio.Validacion("validacion", "El nombre debe tener de 3 a 150 caracteres."));
    }

    private static Resultado<string> ValidarTipo(string? tipo)
        => tipo is TipoPublica or TipoPrivada
            ? Resultado.Exito(tipo)
            : Resultado.Fallo<string>(ErrorDeDominio.Validacion("validacion", "El tipo debe ser pública o privada."));
}
