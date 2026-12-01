using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations.Builders;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Ayudantes de las migraciones del módulo 2 (RNF-18, RNF-25, FR-230) sobre <see cref="AyudaRls"/>. Toda tabla con
/// <c>institucion_id</c> lleva RLS forzado con falla cerrada; las de solo inserción (<c>movimientos</c>, <c>firmas</c>,
/// <c>constancias</c> y <c>eventos_pago</c>) además dejan al rol de la aplicación solo <c>INSERT</c> y <c>SELECT</c>: ni siquiera con
/// SQL directo se puede alterar el rastro.
/// </summary>
public static class AyudantesDeMigracion
{
    /// <summary>Roles de aplicación a los que se les quita la modificación de una tabla de solo inserción.</summary>
    private const string RolesSinModificacion = "PUBLIC, mpv_app, mpv_hangfire";

    /// <summary>SQL de una tabla por institución: RLS habilitado y forzado con la política de aislamiento.</summary>
    public static string TablaConRlsSql(string tabla) => AyudaRls.HabilitarSql(tabla);

    /// <summary>SQL de una tabla por institución de solo inserción: RLS forzado más <c>REVOKE UPDATE, DELETE, TRUNCATE</c>.</summary>
    public static string TablaDeSoloInsercionSql(string tabla)
        => AyudaRls.HabilitarSql(tabla) + Environment.NewLine +
           $"REVOKE UPDATE, DELETE, TRUNCATE ON TABLE \"{tabla}\" FROM {RolesSinModificacion};";

    /// <summary>Revierte <see cref="TablaDeSoloInsercionSql"/> en el <c>Down</c> de una migración (devuelve la modificación al rol de la aplicación).</summary>
    public static string RevertirSoloInsercionSql(string tabla)
    {
        var deshabilitar = AyudaRls.DeshabilitarSql(tabla); // valida el nombre antes de usarlo en el SQL
        return $"GRANT UPDATE, DELETE ON TABLE \"{tabla}\" TO mpv_app;" + Environment.NewLine + deshabilitar;
    }

    /// <summary>Habilita el aislamiento por institución en una migración.</summary>
    public static OperationBuilder<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation> HabilitarRlsDeTabla(
        this MigrationBuilder migrationBuilder, string tabla)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        return migrationBuilder.Sql(TablaConRlsSql(tabla));
    }

    /// <summary>Habilita el aislamiento por institución y deja la tabla de solo inserción en una migración.</summary>
    public static OperationBuilder<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation> HabilitarRlsDeTablaDeSoloInsercion(
        this MigrationBuilder migrationBuilder, string tabla)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        return migrationBuilder.Sql(TablaDeSoloInsercionSql(tabla));
    }
}
