using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Domain.Configuracion;

/// <summary>
/// Unidad organizativa de una institución (T121, FR-027). El nombre es único por institución sin distinguir mayúsculas; se
/// desactiva, no se borra, para conservar el historial.
/// </summary>
public class Area : IPerteneceAInstitucion
{
    public const int NombreMinimo = 2;

    public const int NombreMaximo = 100;

    public const int DescripcionMaxima = 300;

    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    public string Nombre { get; set; } = string.Empty;

    public string? Descripcion { get; set; }

    public bool Activa { get; set; } = true;

    /// <summary>Crea un área válida (nombre de 2 a 100 caracteres y descripción de hasta 300) con los espacios de los extremos recortados.</summary>
    public static Resultado<Area> Crear(Guid institucionId, string? nombre, string? descripcion)
    {
        var error = Validar(nombre, descripcion, out var nombreLimpio, out var descripcionLimpia);
        return error is not null
            ? Resultado.Fallo<Area>(error)
            : Resultado.Exito(new Area
            {
                Id = Guid.CreateVersion7(),
                InstitucionId = institucionId,
                Nombre = nombreLimpio,
                Descripcion = descripcionLimpia,
            });
    }

    /// <summary>Cambia el nombre y la descripción con las mismas reglas que al crear.</summary>
    public Resultado Editar(string? nombre, string? descripcion)
    {
        var error = Validar(nombre, descripcion, out var nombreLimpio, out var descripcionLimpia);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Nombre = nombreLimpio;
        Descripcion = descripcionLimpia;
        return Resultado.Exito();
    }

    public void Desactivar() => Activa = false;

    /// <summary>Indica si dos nombres son el mismo para la regla de unicidad: sin distinguir mayúsculas ni espacios en los extremos.</summary>
    public static bool MismoNombre(string a, string b)
        => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static ErrorDeDominio? Validar(string? nombre, string? descripcion, out string nombreLimpio, out string? descripcionLimpia)
    {
        nombreLimpio = nombre?.Trim() ?? string.Empty;
        descripcionLimpia = string.IsNullOrWhiteSpace(descripcion) ? null : descripcion.Trim();
        if (nombreLimpio.Length is < NombreMinimo or > NombreMaximo)
        {
            return ErrorDeDominio.Validacion("validacion", $"El nombre del área debe tener entre {NombreMinimo} y {NombreMaximo} caracteres.");
        }

        return descripcionLimpia is { Length: > DescripcionMaxima }
            ? ErrorDeDominio.Validacion("validacion", $"La descripción del área no puede pasar de {DescripcionMaxima} caracteres.")
            : null;
    }
}

/// <summary>Reglas de rol y área del personal (T121, FR-028).</summary>
public static class ReglasDePersonal
{
    /// <summary>
    /// Valida el rol de personal y su área: solo los cuatro roles de personal; el responsable de área exige un área y en los demás
    /// roles el área es opcional. Devuelve el error o <c>null</c>.
    /// </summary>
    public static ErrorDeDominio? Validar(string? rol, Guid? areaId)
    {
        if (rol is null || !Roles.EsDePersonal(rol))
        {
            return ErrorDeDominio.Validacion("validacion", "El rol debe ser mesa de partes, responsable de área, director o administrador de la institución.");
        }

        return rol == Roles.ResponsableDeArea && areaId is null
            ? ErrorDeDominio.Validacion("validacion", "El responsable de área debe tener un área asignada. Elija el área.")
            : null;
    }

    /// <summary>
    /// Protege al administrador de la institución (P077, FR-028, FR-029): nadie actúa sobre sí mismo y la institución nunca se queda
    /// sin al menos un administrador activo. <paramref name="rolNuevo"/> es <c>null</c> en la baja. Devuelve el error de conflicto
    /// (<c>no_puede_actuar_sobre_si_mismo</c> o <c>ultimo_administrador</c>) o <c>null</c> si la operación se puede aplicar.
    /// </summary>
    /// <param name="otrosAdministradoresActivos">Administradores activos de la institución sin contar a la persona objetivo.</param>
    public static ErrorDeDominio? ValidarProteccionDelAdministrador(
        Guid actorId, Guid objetivoId, string rolActual, string? rolNuevo, int otrosAdministradoresActivos)
    {
        if (actorId == objetivoId)
        {
            return ErrorDeDominio.Conflicto(
                "no_puede_actuar_sobre_si_mismo",
                "No puede darse de baja ni cambiarse el rol o el área a sí mismo. Pida a otro administrador de la institución que lo haga.");
        }

        var dejaDeSerAdministrador = rolActual == Roles.AdministradorDeInstitucion && rolNuevo != Roles.AdministradorDeInstitucion;
        return dejaDeSerAdministrador && otrosAdministradoresActivos < 1
            ? ErrorDeDominio.Conflicto(
                "ultimo_administrador",
                "La institución debe conservar al menos un administrador activo. Designe a otro administrador antes de continuar.")
            : null;
    }
}
