using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations.Builders;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Asistente de migraciones para el Row-Level Security de PostgreSQL (R-02, principio II): habilita y fuerza RLS en una
/// tabla con <c>institucion_id</c> y crea la política con falla cerrada. Es la segunda capa del aislamiento, independiente
/// de los filtros de EF Core: protege aun si alguien escribe SQL directo.
/// </summary>
public static partial class AyudaRls
{
    /// <summary>Nombre de la política de aislamiento de cada tabla.</summary>
    public const string NombreDeLaPolitica = "aislamiento_por_institucion";

    /// <summary>
    /// Condición de la política (en <c>USING</c> y en <c>WITH CHECK</c>): la solicitud debe estar en el contexto
    /// «institucion» y la fila debe pertenecer a la institución de la variable de sesión. Si la variable falta o está
    /// vacía, la comparación es nula y no se devuelve ni se acepta ninguna fila (falla cerrada); el contexto
    /// «plataforma» o «ninguno» tampoco pasa.
    /// </summary>
    public static string Condicion(string columna = "institucion_id")
    {
        ValidarIdentificador(columna);
        return $"current_setting('app.contexto', true) = 'institucion' " +
               $"AND \"{columna}\" = nullif(current_setting('app.institucion_id', true), '')::uuid";
    }

    /// <summary>SQL que habilita y fuerza RLS en la tabla y crea su política. Se puede ejecutar más de una vez.</summary>
    public static string HabilitarSql(string tabla, string columna = "institucion_id")
    {
        ValidarIdentificador(tabla);
        var condicion = Condicion(columna);
        return $"""
            ALTER TABLE "{tabla}" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "{tabla}" FORCE ROW LEVEL SECURITY;
            DROP POLICY IF EXISTS {NombreDeLaPolitica} ON "{tabla}";
            CREATE POLICY {NombreDeLaPolitica} ON "{tabla}" USING ({condicion}) WITH CHECK ({condicion});
            """;
    }

    /// <summary>SQL que revierte <see cref="HabilitarSql"/> (para el método <c>Down</c> de una migración).</summary>
    public static string DeshabilitarSql(string tabla)
    {
        ValidarIdentificador(tabla);
        return $"""
            DROP POLICY IF EXISTS {NombreDeLaPolitica} ON "{tabla}";
            ALTER TABLE "{tabla}" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "{tabla}" DISABLE ROW LEVEL SECURITY;
            """;
    }

    /// <summary>Habilita RLS con la política de aislamiento en una migración.</summary>
    public static OperationBuilder<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation> HabilitarRls(
        this MigrationBuilder migrationBuilder, string tabla, string columna = "institucion_id")
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        return migrationBuilder.Sql(HabilitarSql(tabla, columna));
    }

    /// <summary>Revierte <see cref="HabilitarRls"/> en el método <c>Down</c> de una migración.</summary>
    public static OperationBuilder<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation> DeshabilitarRls(
        this MigrationBuilder migrationBuilder, string tabla)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        return migrationBuilder.Sql(DeshabilitarSql(tabla));
    }

    /// <summary>
    /// Condición para tablas con <c>institucion_id</c> opcional (usuarios, sesiones, mensajes salientes): en el
    /// contexto «institucion» solo las filas de esa institución; en el contexto «plataforma» solo las de institución
    /// nula (superadministradores). Sin contexto o sin variable no pasa ninguna fila (falla cerrada).
    /// </summary>
    public static string CondicionInstitucionOpcional(string columna = "institucion_id")
    {
        ValidarIdentificador(columna);
        return $"(current_setting('app.contexto', true) = 'institucion' " +
               $"AND \"{columna}\" = nullif(current_setting('app.institucion_id', true), '')::uuid) " +
               $"OR (current_setting('app.contexto', true) = 'plataforma' AND \"{columna}\" IS NULL)";
    }

    /// <summary>SQL de RLS para una tabla con institución opcional (<see cref="CondicionInstitucionOpcional"/>).</summary>
    public static string HabilitarInstitucionOpcionalSql(string tabla, string columna = "institucion_id")
        => HabilitarConCondicionSql(tabla, CondicionInstitucionOpcional(columna), destinatario: null);

    /// <summary>
    /// SQL de RLS para una tabla sin <c>institucion_id</c> propio que depende de su usuario dueño: una fila es visible
    /// solo si el usuario al que apunta es visible bajo la política de <c>usuarios</c> (que ya aísla por institución).
    /// </summary>
    public static string HabilitarPorUsuarioSql(string tabla, string columnaDeUsuario = "usuario_id")
    {
        ValidarIdentificador(columnaDeUsuario);
        ValidarIdentificador(tabla);
        var condicion = $"EXISTS (SELECT 1 FROM usuarios u WHERE u.id = \"{tabla}\".\"{columnaDeUsuario}\")";
        return HabilitarConCondicionSql(tabla, condicion, destinatario: null);
    }

    /// <summary>
    /// SQL de RLS para una tabla de plataforma que solo un rol puede tocar (por ejemplo <c>claves_institucion</c> y
    /// <c>mpv_cifrado</c>): la política se limita a ese rol, así que ningún otro rol ve filas aunque conserve un permiso
    /// por error. Complementa los permisos <c>GRANT</c>/<c>REVOKE</c> de la migración.
    /// </summary>
    public static string HabilitarSoloParaRolSql(string tabla, string rol)
    {
        ValidarIdentificador(rol);
        return HabilitarConCondicionSql(tabla, "true", destinatario: rol);
    }

    /// <summary>
    /// SQL de RLS para una tabla de plataforma sin <c>institucion_id</c> (por ejemplo <c>invitaciones_plataforma</c>): solo hay
    /// filas visibles y escribibles con el contexto «plataforma»; en una institución o sin contexto no hay ninguna (falla cerrada).
    /// </summary>
    public static string HabilitarSoloPlataformaSql(string tabla)
        => HabilitarConCondicionSql(tabla, "current_setting('app.contexto', true) = 'plataforma'", destinatario: null);

    /// <summary>Habilita RLS de solo plataforma en una migración.</summary>
    public static OperationBuilder<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation> HabilitarRlsSoloPlataforma(
        this MigrationBuilder migrationBuilder, string tabla)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        return migrationBuilder.Sql(HabilitarSoloPlataformaSql(tabla));
    }

    /// <summary>Habilita RLS para una tabla con institución opcional en una migración.</summary>
    public static OperationBuilder<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation> HabilitarRlsInstitucionOpcional(
        this MigrationBuilder migrationBuilder, string tabla, string columna = "institucion_id")
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        return migrationBuilder.Sql(HabilitarInstitucionOpcionalSql(tabla, columna));
    }

    /// <summary>Habilita RLS para una tabla que depende de su usuario dueño en una migración.</summary>
    public static OperationBuilder<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation> HabilitarRlsPorUsuario(
        this MigrationBuilder migrationBuilder, string tabla, string columnaDeUsuario = "usuario_id")
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        return migrationBuilder.Sql(HabilitarPorUsuarioSql(tabla, columnaDeUsuario));
    }

    /// <summary>Habilita RLS limitado a un solo rol de base de datos en una migración.</summary>
    public static OperationBuilder<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation> HabilitarRlsSoloParaRol(
        this MigrationBuilder migrationBuilder, string tabla, string rol)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        return migrationBuilder.Sql(HabilitarSoloParaRolSql(tabla, rol));
    }

    private static string HabilitarConCondicionSql(string tabla, string condicion, string? destinatario)
    {
        ValidarIdentificador(tabla);
        var para = destinatario is null ? string.Empty : $" TO {destinatario}";
        return $"""
            ALTER TABLE "{tabla}" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "{tabla}" FORCE ROW LEVEL SECURITY;
            DROP POLICY IF EXISTS {NombreDeLaPolitica} ON "{tabla}";
            CREATE POLICY {NombreDeLaPolitica} ON "{tabla}"{para} USING ({condicion}) WITH CHECK ({condicion});
            """;
    }

    // Los nombres se escriben en el SQL de la migración: solo se aceptan identificadores simples en snake_case.
    private static void ValidarIdentificador(string nombre)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nombre);
        if (!IdentificadorValido().IsMatch(nombre))
        {
            throw new ArgumentException($"'{nombre}' no es un identificador válido en snake_case.", nameof(nombre));
        }
    }

    [GeneratedRegex("^[a-z_][a-z0-9_]*$")]
    private static partial Regex IdentificadorValido();
}
