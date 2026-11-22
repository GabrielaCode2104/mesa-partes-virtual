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
