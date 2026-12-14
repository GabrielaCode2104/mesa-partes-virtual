using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Firmas;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Firmas;

/// <summary>
/// Tabla <c>firmas</c> (T303; FR-246, R-211, RNF-18; data-model.md <c>firmas.*</c>): de solo inserción, una fila por decisión del
/// director y la vigente es la última. El motivo de la denegación va cifrado en <c>motivo_cifrado</c>. La columna
/// <c>adjunto_rol</c> vale siempre <c>respuesta</c> y existe para la clave foránea compuesta hacia <c>adjuntos</c>
/// (<c>institucion_id</c>, <c>expediente_id</c>, <c>adjunto_id</c>, <c>adjunto_rol</c>): una firma solo apunta al documento de
/// respuesta de su propio expediente en su propia institución, aunque alguien escriba SQL directo. Esa clave, la que va hacia el
/// expediente, la RLS y el solo inserción los crea la migración con SQL.
/// </summary>
public sealed class FirmaConfiguracion : IEntityTypeConfiguration<Firma>
{
    /// <summary>Propiedad sombra del rol del adjunto firmado, parte de la clave foránea compuesta.</summary>
    public const string AdjuntoRol = "AdjuntoRol";

    public void Configure(EntityTypeBuilder<Firma> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("firmas", tabla =>
        {
            tabla.HasCheckConstraint(
                "ck_firmas_resultado", $"resultado IN ('{ResultadoDeFirma.Aprobado}', '{ResultadoDeFirma.Denegado}')");

            // El motivo es obligatorio al denegar y no existe al aprobar (enmienda 16, FR-247).
            tabla.HasCheckConstraint(
                "ck_firmas_motivo", $"(resultado = '{ResultadoDeFirma.Denegado}') = (motivo_cifrado IS NOT NULL)");
            tabla.HasCheckConstraint("ck_firmas_sha256", "sha256 ~ '^[0-9a-f]{64}$'");
            tabla.HasCheckConstraint("ck_firmas_adjunto_rol", $"adjunto_rol = '{RolDeAdjunto.Respuesta}'");
        });
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Ignore(f => f.Motivo);

        builder.Property(f => f.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(f => f.ExpedienteId).HasColumnName("expediente_id").IsRequired();
        builder.Property(f => f.AdjuntoId).HasColumnName("adjunto_id").IsRequired();
        builder.Property<string>(AdjuntoRol).HasColumnName("adjunto_rol").HasMaxLength(20)
            .HasDefaultValue(RolDeAdjunto.Respuesta).IsRequired();
        builder.Property(f => f.FirmanteId).HasColumnName("firmante_id").IsRequired();
        builder.Property(f => f.Resultado).HasColumnName("resultado").HasMaxLength(20).IsRequired();
        builder.Property(f => f.MotivoCifrado).HasColumnName("motivo_cifrado");
        builder.Property(f => f.Sha256).HasColumnName("sha256").HasMaxLength(64).IsRequired();
        builder.Property(f => f.FirmadoEn).HasColumnName("firmado_en").IsRequired();

        // T495 (FR-326): quién firmó, congelado al firmar; vacío en las firmas anteriores.
        builder.Property(f => f.FirmanteNombre).HasColumnName("firmante_nombre").HasMaxLength(200).HasDefaultValue(string.Empty).IsRequired();
        builder.Property(f => f.FirmanteCargo).HasColumnName("firmante_cargo").HasMaxLength(100).HasDefaultValue(string.Empty).IsRequired();
        builder.Property(f => f.AreaNombre).HasColumnName("area_nombre").HasMaxLength(200).HasDefaultValue(string.Empty).IsRequired();
        builder.Property(f => f.CodigoDeVerificacion).HasColumnName("codigo_de_verificacion").HasMaxLength(30).HasDefaultValue(string.Empty).IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(f => f.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Expediente>().WithMany().HasForeignKey(f => f.ExpedienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Adjunto>().WithMany().HasForeignKey(f => f.AdjuntoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(f => f.FirmanteId).OnDelete(DeleteBehavior.Restrict);

        // La firma vigente de un expediente es la última (FR-234: devolver para corregir deja la anterior).
        builder.HasIndex(f => new { f.InstitucionId, f.ExpedienteId, f.FirmadoEn }).HasDatabaseName("ix_firmas_expediente_firmado");
    }
}
