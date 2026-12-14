using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>usuarios</c> (T035, <c>data-model.md</c> «usuarios», R-04 y enmienda P016) y de la
/// tabla de tokens de Identity donde se guardan los códigos de recuperación como índice HMAC.
/// </summary>
/// <remarks>
/// Identity solo aporta contraseña, bloqueo, TOTP y códigos de recuperación: <c>UserName</c> y
/// <c>NormalizedUserName</c> son el índice ciego del DNI (<c>dni_idx</c>, una sola columna); <c>Email</c> y
/// <c>PhoneNumber</c> de Identity no existen. Los datos personales están en columnas propias cifradas. Los índices
/// únicos son compuestos con la institución para las cuentas de institución y parciales para las de plataforma
/// (<c>institucion_id</c> nulo), porque PostgreSQL trata los nulos como distintos.
/// </remarks>
public sealed class UsuarioConfiguracion : IEntityTypeConfiguration<Usuario>, IEntityTypeConfiguration<IdentityUserToken<Guid>>
{
    public void Configure(EntityTypeBuilder<Usuario> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("usuarios", tabla =>
        {
            tabla.HasCheckConstraint("ck_usuarios_estado", $"estado IN ('{Usuario.EstadoActivo}', '{Usuario.EstadoDeBaja}')");
            tabla.HasCheckConstraint(
                "ck_usuarios_superadministrador_sin_institucion", "NOT es_superadministrador OR institucion_id IS NULL");
            tabla.HasCheckConstraint("ck_usuarios_intentos_fallidos", "intentos_fallidos >= 0");
        });

        builder.HasKey(u => u.Id);

        // Lo que Identity define y esta tabla no usa (el nombre de usuario comparte columna con dni_idx).
        builder.Ignore(u => u.UserName);
        builder.Ignore(u => u.Email);
        builder.Ignore(u => u.NormalizedEmail);
        builder.Ignore(u => u.EmailConfirmed);
        builder.Ignore(u => u.PhoneNumber);
        builder.Ignore(u => u.PhoneNumberConfirmed);
        builder.Ignore(u => u.LockoutEnabled);
        builder.Ignore(u => u.ConcurrencyStamp);

        // Control de concurrencia optimista con la columna de sistema xmin de PostgreSQL: no agrega columna al modelo.
        builder.Property<uint>("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();

        builder.Property(u => u.InstitucionId).HasColumnName("institucion_id");
        builder.Property(u => u.NormalizedUserName).HasColumnName("dni_idx").HasMaxLength(64).IsRequired();
        builder.Property(u => u.CorreoIdx).HasColumnName("correo_idx").HasMaxLength(64).IsRequired();
        builder.Property(u => u.DniCifrado).HasColumnName("dni").IsRequired();
        builder.Property(u => u.NombresCifrado).HasColumnName("nombres").IsRequired();
        builder.Property(u => u.CorreoCifrado).HasColumnName("correo").IsRequired();
        // Enmienda 30 (R-232): el celular es opcional (personal y superadministradores sin celular; el de contacto del administrado puede faltar).
        builder.Property(u => u.CelularCifrado).HasColumnName("celular");
        builder.Property(u => u.ClaveAutenticadorCifrada).HasColumnName("clave_autenticador");
        builder.Property(u => u.CorreoVerificado).HasColumnName("correo_verificado").IsRequired();
        builder.Property(u => u.CelularVerificado).HasColumnName("celular_verificado").IsRequired();
        builder.Property(u => u.PasswordHash).HasColumnName("hash_contrasena");
        builder.Property(u => u.SecurityStamp).HasColumnName("sello_seguridad");
        builder.Property(u => u.TwoFactorEnabled).HasColumnName("segundo_factor_activo").IsRequired();
        builder.Property(u => u.UltimoPasoTotp).HasColumnName("ultimo_paso_totp");
        builder.Property(u => u.AccessFailedCount).HasColumnName("intentos_fallidos").IsRequired();
        builder.Property(u => u.LockoutEnd).HasColumnName("bloqueado_hasta");
        builder.Property(u => u.Estado).HasColumnName("estado").HasMaxLength(10).IsRequired();
        builder.Property(u => u.EsSuperadministrador).HasColumnName("es_superadministrador").IsRequired();
        builder.Property(u => u.ContrasenaCambiadaEn).HasColumnName("contrasena_cambiada_en");
        builder.Property(u => u.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.HasOne<Institucion>()
            .WithMany()
            .HasForeignKey(u => u.InstitucionId)
            .OnDelete(DeleteBehavior.Restrict);

        // Cuentas de institución: único por institución. Cuentas de plataforma: único propio.
        builder.HasIndex(u => new { u.InstitucionId, u.NormalizedUserName })
            .IsUnique().HasFilter("institucion_id IS NOT NULL").HasDatabaseName("ux_usuarios_institucion_dni");
        builder.HasIndex(u => u.NormalizedUserName)
            .IsUnique().HasFilter("institucion_id IS NULL").HasDatabaseName("ux_usuarios_plataforma_dni");
        builder.HasIndex(u => new { u.InstitucionId, u.CorreoIdx })
            .IsUnique().HasFilter("institucion_id IS NOT NULL").HasDatabaseName("ux_usuarios_institucion_correo");
        builder.HasIndex(u => u.CorreoIdx)
            .IsUnique().HasFilter("institucion_id IS NULL").HasDatabaseName("ux_usuarios_plataforma_correo");
    }

    /// <summary>
    /// Tabla de tokens de Identity (<c>tokens_usuario</c>): guarda los códigos de recuperación como índice HMAC por
    /// usuario e institución, nunca en claro ni cifrados. No tiene <c>institucion_id</c>: su acceso es por el
    /// usuario dueño, que sí está aislado por institución.
    /// </summary>
    public void Configure(EntityTypeBuilder<IdentityUserToken<Guid>> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("tokens_usuario");
        builder.HasKey(t => new { t.UserId, t.LoginProvider, t.Name });
        builder.Property(t => t.UserId).HasColumnName("usuario_id");
        builder.Property(t => t.LoginProvider).HasColumnName("proveedor").HasMaxLength(128);
        builder.Property(t => t.Name).HasColumnName("nombre").HasMaxLength(128);
        builder.Property(t => t.Value).HasColumnName("valor");

        builder.HasOne<Usuario>()
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
