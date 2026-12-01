using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class InstitucionesRlsEInvitarPrimerAdministrador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // T080. Escrito a mano. RLS de `instituciones` SIN FORCE: el dueño (el migrador) la sigue leyendo, que es lo que
            // necesita la función SECURITY DEFINER resolver_subdominio (T032) antes de que exista contexto. Para la aplicación
            // (mpv_app): lectura en el contexto «plataforma» (todas) y en el de «institución» (solo la propia); escritura
            // únicamente en el de «plataforma». Sin contexto no hay ninguna fila (falla cerrada).
            migrationBuilder.Sql("""
                ALTER TABLE instituciones ENABLE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS instituciones_lectura ON instituciones;
                DROP POLICY IF EXISTS instituciones_plataforma ON instituciones;
                CREATE POLICY instituciones_lectura ON instituciones FOR SELECT USING (
                    current_setting('app.contexto', true) = 'institucion'
                    AND id = nullif(current_setting('app.institucion_id', true), '')::uuid);
                CREATE POLICY instituciones_plataforma ON instituciones FOR ALL
                    USING (current_setting('app.contexto', true) = 'plataforma')
                    WITH CHECK (current_setting('app.contexto', true) = 'plataforma');
                """);
            migrationBuilder.Sql(LectorDeScripts.Leer("invitar_primer_administrador.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // La firma con p_ahora es la de T143; la anterior ya no existe, pero se borran las dos por si una base quedó con la de T080.
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS invitar_primer_administrador(uuid, uuid, uuid, bytea, bytea, text, text, timestamptz, timestamptz);");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS invitar_primer_administrador(uuid, uuid, uuid, bytea, bytea, text, text, timestamptz);");
            migrationBuilder.Sql("""
                DROP POLICY IF EXISTS instituciones_lectura ON instituciones;
                DROP POLICY IF EXISTS instituciones_plataforma ON instituciones;
                ALTER TABLE instituciones DISABLE ROW LEVEL SECURITY;
                """);
        }
    }
}
