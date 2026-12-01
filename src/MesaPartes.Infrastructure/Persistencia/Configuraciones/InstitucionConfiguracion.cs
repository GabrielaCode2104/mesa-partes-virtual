using MesaPartes.Application.Instituciones;
using MesaPartes.Domain.Instituciones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>instituciones</c> (T033, FR-001 a FR-003). Es una tabla de plataforma: sin
/// <c>institucion_id</c>, sin filtro global y con sus propias políticas RLS (T080). El subdominio es único y la base de
/// datos rechaza por sí sola los nombres reservados y los formatos inválidos (restricciones <c>CHECK</c>).
/// </summary>
public sealed class InstitucionConfiguracion : IEntityTypeConfiguration<Institucion>
{
    /// <summary>Formato de FR-002: 3 a 30 caracteres, minúsculas, dígitos y guiones, sin guion al inicio ni al final.</summary>
    public const string FormatoDelSubdominio = "^[a-z0-9][a-z0-9-]{1,28}[a-z0-9]$";

    public void Configure(EntityTypeBuilder<Institucion> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var reservados = string.Join(", ", AnalizadorDeAnfitrion.NombresReservados.Order(StringComparer.Ordinal).Select(n => $"'{n}'"));

        builder.ToTable("instituciones", tabla =>
        {
            tabla.HasCheckConstraint("ck_instituciones_nombre_longitud", "char_length(nombre) BETWEEN 3 AND 150");
            tabla.HasCheckConstraint("ck_instituciones_tipo", $"tipo IN ('{Institucion.TipoPublica}', '{Institucion.TipoPrivada}')");
            tabla.HasCheckConstraint(
                "ck_instituciones_estado", $"estado IN ('{Institucion.EstadoActiva}', '{Institucion.EstadoDesactivada}')");
            tabla.HasCheckConstraint("ck_instituciones_subdominio_formato", $"subdominio ~ '{FormatoDelSubdominio}'");
            tabla.HasCheckConstraint("ck_instituciones_subdominio_no_reservado", $"subdominio NOT IN ({reservados})");
            tabla.HasCheckConstraint("ck_instituciones_color_institucional", "color_institucional ~ '^#[0-9A-Fa-f]{6}$'");
        });

        builder.HasKey(i => i.Id);

        builder.Property(i => i.Nombre).HasMaxLength(150).IsRequired();
        builder.Property(i => i.Tipo).HasMaxLength(10).IsRequired();
        builder.Property(i => i.Subdominio).HasMaxLength(30).IsRequired();
        builder.Property(i => i.Estado).HasMaxLength(12).IsRequired();
        builder.Property(i => i.LogotipoClave).HasColumnName("logotipo_clave").HasMaxLength(200);
        builder.Property(i => i.ColorInstitucional).HasColumnName("color_institucional").HasMaxLength(7).IsRequired();
        builder.Property(i => i.CreadaEn).HasColumnName("creada_en").IsRequired();
        builder.Property(i => i.ActualizadaEn).HasColumnName("actualizada_en").IsRequired();

        builder.HasIndex(i => i.Subdominio).IsUnique().HasDatabaseName("ux_instituciones_subdominio");
    }
}
