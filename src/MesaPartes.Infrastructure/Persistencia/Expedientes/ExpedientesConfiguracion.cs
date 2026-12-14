using System.Text.Json;
using System.Text.Json.Serialization;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Expedientes;

/// <summary>
/// Tablas de la presentación (T251; data-model.md <c>expedientes.*</c>, <c>movimientos.*</c>, <c>beneficiarios.*</c>,
/// <c>adjuntos.*</c>, <c>borradores_presentacion.*</c>, <c>contadores_expediente.*</c>, <c>constancias.*</c>). Las claves
/// foráneas compuestas con <c>institucion_id</c> (un expediente nunca apunta a un trámite, un área o un expediente de otra
/// institución), las políticas RLS y el solo inserción los crea la migración con SQL.
/// </summary>
public sealed class ExpedienteConfiguracion : IEntityTypeConfiguration<Expediente>
{
    public void Configure(EntityTypeBuilder<Expediente> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("expedientes", tabla =>
        {
            tabla.HasCheckConstraint("ck_expedientes_numero", $"numero BETWEEN 1 AND {NumeroDeExpediente.NumeroMaximo}");
            tabla.HasCheckConstraint("ck_expedientes_costo", "costo_congelado >= 0");
            tabla.HasCheckConstraint("ck_expedientes_version", "version >= 1");
            tabla.HasCheckConstraint(
                "ck_expedientes_estado",
                $"estado IN ('{EstadoDeExpediente.PendientePago}', '{EstadoDeExpediente.EnRevision}', '{EstadoDeExpediente.Observado}', " +
                $"'{EstadoDeExpediente.Derivado}', '{EstadoDeExpediente.EnAtencion}', '{EstadoDeExpediente.ParaAprobacion}', " +
                $"'{EstadoDeExpediente.Resuelto}', '{EstadoDeExpediente.Notificado}', '{EstadoDeExpediente.Archivado}')");
        });
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Ignore(e => e.NumeroVisible);

        builder.Property(e => e.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(e => e.Anio).HasColumnName("anio").IsRequired();
        builder.Property(e => e.Numero).HasColumnName("numero").IsRequired();
        builder.Property(e => e.TramiteId).HasColumnName("tramite_id").IsRequired();
        builder.Property(e => e.TramiteCongelado).HasColumnName("tramite_congelado").HasColumnType("jsonb")
            .HasConversion(t => TramiteCongeladoEnJson.Escribir(t), json => TramiteCongeladoEnJson.Leer(json), TramiteCongeladoEnJson.Comparador)
            .IsRequired();
        builder.Property(e => e.CostoCongelado).HasColumnName("costo_congelado").HasColumnType("numeric(10,2)")
            .HasConversion(d => d.Monto, monto => Dinero.Crear(monto).Valor).IsRequired();
        builder.Property(e => e.SolicitanteId).HasColumnName("solicitante_id").IsRequired();
        builder.Property(e => e.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired();
        builder.Property(e => e.AreaActualId).HasColumnName("area_actual_id").IsRequired();
        builder.Property(e => e.PersonaAsignadaId).HasColumnName("persona_asignada_id");
        builder.Property(e => e.PasoRutaActual).HasColumnName("paso_ruta_actual").IsRequired();
        builder.Property(e => e.PresentadoEn).HasColumnName("presentado_en").IsRequired();
        builder.Property(e => e.InicioPlazoEn).HasColumnName("inicio_plazo_en");
        builder.Property(e => e.VenceEn).HasColumnName("vence_en");
        builder.Property(e => e.PorVencerDesde).HasColumnName("por_vencer_desde");
        builder.Property(e => e.PlazoSuspendido).HasColumnName("plazo_suspendido").HasDefaultValue(false).IsRequired(); // FR-243
        builder.Property(e => e.DiasRestantesSuspension).HasColumnName("dias_restantes_suspension");
        builder.Property(e => e.ClaveSolicitud).HasColumnName("clave_solicitud").IsRequired();
        builder.Property(e => e.BorradorOrigenId).HasColumnName("borrador_origen_id"); // T371: sin clave foránea, el borrador se borra
        builder.Property(e => e.Version).HasColumnName("version").IsConcurrencyToken().IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(e => e.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(e => e.SolicitanteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(e => e.PersonaAsignadaId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.InstitucionId, e.Anio, e.Numero }).IsUnique().HasDatabaseName("ux_expedientes_institucion_anio_numero");
        builder.HasIndex(e => new { e.InstitucionId, e.SolicitanteId, e.ClaveSolicitud }).IsUnique()
            .HasDatabaseName("ux_expedientes_institucion_solicitante_clave");
        builder.HasIndex(e => new { e.InstitucionId, e.SolicitanteId, e.BorradorOrigenId })
            .HasDatabaseName("ix_expedientes_institucion_solicitante_borrador");
        builder.HasIndex(e => new { e.InstitucionId, e.Estado }).HasDatabaseName("ix_expedientes_institucion_estado");
        builder.HasIndex(e => new { e.InstitucionId, e.AreaActualId, e.Estado }).HasDatabaseName("ix_expedientes_institucion_area_estado");
        builder.HasIndex(e => new { e.InstitucionId, e.VenceEn }).HasDatabaseName("ix_expedientes_institucion_vence");

        // Bandejas (FR-237, RNF-22): por estado y área ordenadas por vencimiento, y los por vencer de cada estado.
        builder.HasIndex(e => new { e.InstitucionId, e.Estado, e.AreaActualId, e.VenceEn })
            .HasDatabaseName("ix_expedientes_bandeja_estado_area_vence");
        builder.HasIndex(e => new { e.InstitucionId, e.Estado, e.PorVencerDesde })
            .HasDatabaseName("ix_expedientes_bandeja_estado_por_vencer");
    }
}

/// <summary>Tabla <c>movimientos</c> (FR-230, R-207): de solo inserción; el comentario va cifrado.</summary>
public sealed class MovimientoConfiguracion : IEntityTypeConfiguration<Movimiento>
{
    public void Configure(EntityTypeBuilder<Movimiento> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("movimientos", tabla =>
        {
            tabla.HasCheckConstraint("ck_movimientos_secuencia", "secuencia >= 1");
            tabla.HasCheckConstraint("ck_movimientos_estado_anterior", $"estado_anterior IS NULL OR {ReglasDeColumnas.EstadoEn("estado_anterior")}");
            tabla.HasCheckConstraint("ck_movimientos_estado_nuevo", $"estado_nuevo IS NULL OR {ReglasDeColumnas.EstadoEn("estado_nuevo")}");
        });
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Ignore(m => m.Comentario);

        builder.Property(m => m.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(m => m.ExpedienteId).HasColumnName("expediente_id").IsRequired();
        builder.Property(m => m.Secuencia).HasColumnName("secuencia").IsRequired();
        builder.Property(m => m.Accion).HasColumnName("accion").HasMaxLength(40).IsRequired();
        builder.Property(m => m.ActorId).HasColumnName("actor_id");
        builder.Property(m => m.ActorRol).HasColumnName("actor_rol").HasMaxLength(30);
        builder.Property(m => m.ComentarioCifrado).HasColumnName("comentario");
        builder.Property(m => m.EsDesvio).HasColumnName("es_desvio").IsRequired();
        builder.Property(m => m.OcurridoEn).HasColumnName("ocurrido_en").IsRequired();

        // Corte 4 (R-207): de dónde a dónde va el expediente y con qué estados; nulos en los movimientos anteriores.
        builder.Property(m => m.AreaOrigenId).HasColumnName("area_origen_id");
        builder.Property(m => m.AreaDestinoId).HasColumnName("area_destino_id");
        builder.Property(m => m.PersonaDestinoId).HasColumnName("persona_destino_id");
        builder.Property(m => m.EstadoAnterior).HasColumnName("estado_anterior").HasMaxLength(20);
        builder.Property(m => m.EstadoNuevo).HasColumnName("estado_nuevo").HasMaxLength(20);

        builder.HasOne<Institucion>().WithMany().HasForeignKey(m => m.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Expediente>().WithMany().HasForeignKey(m => m.ExpedienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(m => m.ActorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(m => m.PersonaDestinoId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(m => new { m.ExpedienteId, m.Secuencia }).IsUnique().HasDatabaseName("ux_movimientos_expediente_secuencia");

        // Seguimiento (enmienda 32, FR-315): los expedientes que pasaron por mi área o por mí.
        builder.HasIndex(m => new { m.InstitucionId, m.AreaDestinoId, m.ExpedienteId }).HasDatabaseName("ix_movimientos_institucion_area_destino");
        builder.HasIndex(m => new { m.InstitucionId, m.AreaOrigenId, m.ExpedienteId }).HasDatabaseName("ix_movimientos_institucion_area_origen");
        builder.HasIndex(m => new { m.InstitucionId, m.ActorId, m.ExpedienteId }).HasDatabaseName("ix_movimientos_institucion_actor");
    }
}

/// <summary>Tabla <c>beneficiarios</c> (FR-269, FR-273): una fila por expediente; nombres y DNI cifrados con índice ciego.</summary>
public sealed class BeneficiarioDeExpedienteConfiguracion : IEntityTypeConfiguration<BeneficiarioDeExpediente>
{
    public void Configure(EntityTypeBuilder<BeneficiarioDeExpediente> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("beneficiarios", tabla =>
        {
            tabla.HasCheckConstraint(
                "ck_beneficiarios_situacion", $"situacion IN ('{SituacionDelBeneficiario.Estudiante}', '{SituacionDelBeneficiario.Exalumno}')");
            tabla.HasCheckConstraint("ck_beneficiarios_relacion", ReglasDeColumnas.Relacion);
            tabla.HasCheckConstraint("ck_beneficiarios_grado_o_egreso", "grado IS NOT NULL OR anio_egreso IS NOT NULL");
        });
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Ignore(b => b.NombresEnClaro);
        builder.Ignore(b => b.DniEnClaro);

        builder.Property(b => b.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(b => b.ExpedienteId).HasColumnName("expediente_id").IsRequired();
        builder.Property(b => b.Nombres).HasColumnName("nombres").IsRequired();
        builder.Property(b => b.Dni).HasColumnName("dni").IsRequired();
        builder.Property(b => b.DniIdx).HasColumnName("dni_idx").HasMaxLength(64).IsRequired();
        builder.Property(b => b.Situacion).HasColumnName("situacion").HasMaxLength(20).IsRequired();
        builder.Property(b => b.Grado).HasColumnName("grado").HasMaxLength(60);
        builder.Property(b => b.AnioEgreso).HasColumnName("anio_egreso");
        builder.Property(b => b.Relacion).HasColumnName("relacion").HasMaxLength(20).IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(b => b.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Expediente>().WithMany().HasForeignKey(b => b.ExpedienteId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(b => b.ExpedienteId).IsUnique().HasDatabaseName("ux_beneficiarios_expediente");
        builder.HasIndex(b => new { b.InstitucionId, b.DniIdx }).HasDatabaseName("ix_beneficiarios_institucion_dni_idx");
    }
}

/// <summary>Tabla <c>borradores_presentacion</c> (R-204, R-205): vence a las 24 horas; los datos del estudiante van cifrados.</summary>
public sealed class BorradorDePresentacionConfiguracion : IEntityTypeConfiguration<BorradorDePresentacion>
{
    public void Configure(EntityTypeBuilder<BorradorDePresentacion> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("borradores_presentacion", tabla =>
        {
            tabla.HasCheckConstraint("ck_borradores_para_quien", $"para_quien IN ('{ParaQuien.Propio}', '{ParaQuien.Representacion}')");
            tabla.HasCheckConstraint(
                "ck_borradores_situacion", $"situacion IN ('{SituacionDelBeneficiario.Estudiante}', '{SituacionDelBeneficiario.Exalumno}')");
            tabla.HasCheckConstraint("ck_borradores_relacion", ReglasDeColumnas.Relacion);
            tabla.HasCheckConstraint(
                "ck_borradores_datos_del_beneficiario",
                $"(para_quien = '{ParaQuien.Propio}' AND beneficiario_dni IS NULL AND beneficiario_nombres IS NULL) OR " +
                $"(para_quien = '{ParaQuien.Representacion}' AND beneficiario_dni IS NOT NULL AND beneficiario_nombres IS NOT NULL)");
            tabla.HasCheckConstraint("ck_borradores_vencimiento", "expira_en > creado_en");
        });
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Ignore(b => b.BeneficiarioNombresEnClaro);
        builder.Ignore(b => b.BeneficiarioDniEnClaro);

        builder.Property(b => b.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(b => b.TramiteId).HasColumnName("tramite_id").IsRequired();
        builder.Property(b => b.SolicitanteId).HasColumnName("solicitante_id").IsRequired();
        builder.Property(b => b.ParaQuien).HasColumnName("para_quien").HasMaxLength(20).IsRequired();
        builder.Property(b => b.Situacion).HasColumnName("situacion").HasMaxLength(20).IsRequired();
        builder.Property(b => b.Grado).HasColumnName("grado").HasMaxLength(60);
        builder.Property(b => b.AnioEgreso).HasColumnName("anio_egreso");
        builder.Property(b => b.Relacion).HasColumnName("relacion").HasMaxLength(20).IsRequired();
        builder.Property(b => b.BeneficiarioNombres).HasColumnName("beneficiario_nombres");
        builder.Property(b => b.BeneficiarioDni).HasColumnName("beneficiario_dni");
        builder.Property(b => b.BeneficiarioDniIdx).HasColumnName("beneficiario_dni_idx").HasMaxLength(64);
        builder.Property(b => b.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(b => b.ExpiraEn).HasColumnName("expira_en").IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(b => b.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(b => b.SolicitanteId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(b => new { b.InstitucionId, b.SolicitanteId }).HasDatabaseName("ix_borradores_institucion_solicitante");
        builder.HasIndex(b => b.ExpiraEn).HasDatabaseName("ix_borradores_expira_en");
    }
}

/// <summary>Tabla <c>adjuntos</c> (FR-209, FR-214, R-205): de un borrador o de un expediente, nunca de los dos.</summary>
public sealed class AdjuntoConfiguracion : IEntityTypeConfiguration<Adjunto>
{
    public void Configure(EntityTypeBuilder<Adjunto> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("adjuntos", tabla =>
        {
            tabla.HasCheckConstraint("ck_adjuntos_borrador_o_expediente", "num_nonnulls(borrador_id, expediente_id) = 1");
            tabla.HasCheckConstraint(
                "ck_adjuntos_rol", $"rol IN ('{RolDeAdjunto.Requisito}', '{RolDeAdjunto.Subsanacion}', '{RolDeAdjunto.Respuesta}', '{RolDeAdjunto.Interno}')");
            tabla.HasCheckConstraint("ck_adjuntos_tipo_contenido", "tipo_contenido IN ('pdf', 'jpeg', 'png')");
            tabla.HasCheckConstraint("ck_adjuntos_tamano", $"tamano_bytes BETWEEN 1 AND {ReglasDeDocumentos.TamanoMaximoPorArchivo}");
            tabla.HasCheckConstraint("ck_adjuntos_sha256", "sha256 ~ '^[0-9a-f]{64}$'");
        });
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Ignore(a => a.NombreOriginalEnClaro);

        builder.Property(a => a.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(a => a.BorradorId).HasColumnName("borrador_id");
        builder.Property(a => a.ExpedienteId).HasColumnName("expediente_id");
        builder.Property(a => a.Rol).HasColumnName("rol").HasMaxLength(20).IsRequired();
        builder.Property(a => a.RequisitoId).HasColumnName("requisito_id");
        builder.Property(a => a.NombreOriginal).HasColumnName("nombre_original").IsRequired();
        builder.Property(a => a.TipoContenido).HasColumnName("tipo_contenido").HasMaxLength(10).IsRequired();
        builder.Property(a => a.TamanoBytes).HasColumnName("tamano_bytes").IsRequired();
        builder.Property(a => a.Sha256).HasColumnName("sha256").HasMaxLength(64).IsRequired();
        builder.Property(a => a.ClaveObjeto).HasColumnName("clave_objeto").HasMaxLength(300).IsRequired();
        builder.Property(a => a.SubidoEn).HasColumnName("subido_en").IsRequired();
        builder.Property(a => a.AreaId).HasColumnName("area_id");
        builder.Property(a => a.SubidoPorId).HasColumnName("subido_por_id");

        builder.HasOne<Institucion>().WithMany().HasForeignKey(a => a.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BorradorDePresentacion>().WithMany().HasForeignKey(a => a.BorradorId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Expediente>().WithMany().HasForeignKey(a => a.ExpedienteId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => a.BorradorId).HasDatabaseName("ix_adjuntos_borrador");
        builder.HasIndex(a => a.ExpedienteId).HasDatabaseName("ix_adjuntos_expediente");
        builder.HasIndex(a => a.ClaveObjeto).IsUnique().HasDatabaseName("ux_adjuntos_clave_objeto");
    }
}

/// <summary>Tabla <c>contadores_expediente</c> (FR-210, R-204): último número por institución y año.</summary>
public sealed class ContadorDeExpedienteConfiguracion : IEntityTypeConfiguration<ContadorDeExpediente>
{
    public void Configure(EntityTypeBuilder<ContadorDeExpediente> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("contadores_expediente", tabla =>
            tabla.HasCheckConstraint("ck_contadores_expediente_ultimo", $"ultimo BETWEEN 0 AND {NumeroDeExpediente.NumeroMaximo}"));
        builder.HasKey(c => new { c.InstitucionId, c.Anio });
        builder.Property(c => c.InstitucionId).HasColumnName("institucion_id");
        builder.Property(c => c.Anio).HasColumnName("anio").ValueGeneratedNever();
        builder.Property(c => c.Ultimo).HasColumnName("ultimo").IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(c => c.InstitucionId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Tabla <c>constancias</c> (FR-212, R-209): de solo inserción; código único por institución.</summary>
public sealed class ConstanciaConfiguracion : IEntityTypeConfiguration<Constancia>
{
    public void Configure(EntityTypeBuilder<Constancia> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("constancias", tabla =>
        {
            tabla.HasCheckConstraint(
                "ck_constancias_tipo",
                $"tipo IN ('{TipoDeConstancia.Presentacion}', '{TipoDeConstancia.Pago}', '{TipoDeConstancia.Notificacion}')");
            tabla.HasCheckConstraint("ck_constancias_contenido_hash", "contenido_hash ~ '^[0-9a-f]{64}$'");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        builder.Property(c => c.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(c => c.ExpedienteId).HasColumnName("expediente_id").IsRequired();
        builder.Property(c => c.Tipo).HasColumnName("tipo").HasMaxLength(20).IsRequired();
        builder.Property(c => c.Codigo).HasColumnName("codigo").HasMaxLength(CodigoDeVerificacion.Largo).IsRequired();
        builder.Property(c => c.ContenidoHash).HasColumnName("contenido_hash").HasMaxLength(64).IsRequired();
        builder.Property(c => c.ReferenciaId).HasColumnName("referencia_id");
        builder.Property(c => c.EmitidaEn).HasColumnName("emitida_en").IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(c => c.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Expediente>().WithMany().HasForeignKey(c => c.ExpedienteId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => new { c.InstitucionId, c.Codigo }).IsUnique().HasDatabaseName("ux_constancias_institucion_codigo");
        builder.HasIndex(c => c.ExpedienteId).HasDatabaseName("ix_constancias_expediente");
    }
}

/// <summary>
/// Tabla <c>verificaciones_requisito</c> (FR-266): una fila por requisito del movimiento <c>verificado</c>. La clave foránea
/// compuesta hacia el movimiento, la RLS y la unicidad por movimiento y clave las crea la migración.
/// </summary>
public sealed class VerificacionDeRequisitoConfiguracion : IEntityTypeConfiguration<VerificacionDeRequisito>
{
    public void Configure(EntityTypeBuilder<VerificacionDeRequisito> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("verificaciones_requisito");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property(v => v.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(v => v.MovimientoId).HasColumnName("movimiento_id").IsRequired();
        builder.Property(v => v.RequisitoClave).HasColumnName("requisito_clave").HasMaxLength(60).IsRequired();
        builder.Property(v => v.Conforme).HasColumnName("conforme").IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(v => v.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Movimiento>().WithMany().HasForeignKey(v => v.MovimientoId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(v => new { v.MovimientoId, v.RequisitoClave }).IsUnique().HasDatabaseName("ux_verificaciones_requisito_movimiento_clave");
    }
}

/// <summary>
/// Tabla <c>observaciones</c> (FR-231, FR-263): varias por expediente y solo una pendiente a la vez. El motivo va cifrado;
/// «vencida» se deriva al leer y no se guarda.
/// </summary>
public sealed class ObservacionConfiguracion : IEntityTypeConfiguration<Observacion>
{
    public void Configure(EntityTypeBuilder<Observacion> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("observaciones", tabla => tabla.HasCheckConstraint(
            "ck_observaciones_estado", $"estado IN ('{EstadoDeObservacion.Pendiente}', '{EstadoDeObservacion.Subsanada}')"));
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Ignore(o => o.Motivo);

        builder.Property(o => o.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(o => o.ExpedienteId).HasColumnName("expediente_id").IsRequired();
        builder.Property(o => o.MovimientoId).HasColumnName("movimiento_id").IsRequired();
        builder.Property(o => o.MotivoCifrado).HasColumnName("motivo").IsRequired();
        builder.Property(o => o.RequisitosObservados).HasColumnName("requisitos_observados").HasColumnType("text[]")
            .HasConversion(
                lista => lista.ToArray(),
                arreglo => (IReadOnlyList<string>)arreglo.ToList(),
                new ValueComparer<IReadOnlyList<string>>(
                    (a, b) => a!.SequenceEqual(b!),
                    lista => lista.Aggregate(0, (hash, clave) => HashCode.Combine(hash, clave.GetHashCode(StringComparison.Ordinal))),
                    lista => lista.ToList()))
            .IsRequired();
        builder.Property(o => o.PlazoSubsanacionHasta).HasColumnName("plazo_subsanacion_hasta").IsRequired();
        builder.Property(o => o.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired();
        builder.Property(o => o.ObservadaEn).HasColumnName("observada_en").IsRequired();
        builder.Property(o => o.SubsanadaEn).HasColumnName("subsanada_en");

        // Enmienda 19 (T399, FR-292): los documentos enviados con la subsanación y el movimiento subsanado.
        builder.Property(o => o.AdjuntosDeSubsanacion).HasColumnName("adjuntos_subsanacion").HasColumnType("uuid[]")
            .HasConversion(
                lista => lista.ToArray(),
                arreglo => (IReadOnlyList<Guid>)arreglo.ToList(),
                new ValueComparer<IReadOnlyList<Guid>>(
                    (a, b) => a!.SequenceEqual(b!),
                    lista => lista.Aggregate(0, (hash, id) => HashCode.Combine(hash, id.GetHashCode())),
                    lista => lista.ToList()))
            .IsRequired();
        builder.Property(o => o.MovimientoSubsanadoId).HasColumnName("movimiento_subsanado_id");

        builder.HasOne<Institucion>().WithMany().HasForeignKey(o => o.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Expediente>().WithMany().HasForeignKey(o => o.ExpedienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Movimiento>().WithMany().HasForeignKey(o => o.MovimientoId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(o => new { o.InstitucionId, o.ExpedienteId }).IsUnique()
            .HasFilter($"estado = '{EstadoDeObservacion.Pendiente}'")
            .HasDatabaseName(IndicesDeGestion.ObservacionPendienteUnica);
    }
}

/// <summary>Nombres de índices que la gestión reconoce al guardar (otra solicitud ganó).</summary>
internal static class IndicesDeGestion
{
    public const string SecuenciaDeMovimiento = "ux_movimientos_expediente_secuencia";

    public const string ObservacionPendienteUnica = "ux_observaciones_pendiente_por_expediente";
}

/// <summary>Restricciones compartidas por varias tablas.</summary>
internal static class ReglasDeColumnas
{
    public static readonly string Relacion =
        $"relacion IN ('{RelacionConElBeneficiario.Propio}', '{RelacionConElBeneficiario.Padre}', " +
        $"'{RelacionConElBeneficiario.Madre}', '{RelacionConElBeneficiario.Apoderado}')";

    /// <summary>La columna tiene uno de los nueve estados del expediente.</summary>
    public static string EstadoEn(string columna)
        => $"{columna} IN ({string.Join(", ", EstadoDeExpediente.Todos.Select(e => $"'{e}'"))})";
}

/// <summary>
/// Serialización del trámite congelado a <c>jsonb</c>: nombres en camelCase y el costo como número con dos decimales. La
/// comparación es por contenido, para que EF Core detecte un cambio aunque el objeto sea otro.
/// </summary>
internal static class TramiteCongeladoEnJson
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web) { Converters = { new DineroEnJson() } };

    public static readonly ValueComparer<TramiteCongelado> Comparador = new(
        (a, b) => Escribir(a!) == Escribir(b!),
        t => Escribir(t).GetHashCode(StringComparison.Ordinal),
        t => Leer(Escribir(t)));

    public static string Escribir(TramiteCongelado tramite) => JsonSerializer.Serialize(tramite, Opciones);

    public static TramiteCongelado Leer(string json)
        => JsonSerializer.Deserialize<TramiteCongelado>(json, Opciones)
            ?? throw new InvalidOperationException("El trámite congelado del expediente está vacío.");

    private sealed class DineroEnJson : JsonConverter<Dinero>
    {
        public override Dinero Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => Dinero.Crear(reader.GetDecimal()).Valor;

        public override void Write(Utf8JsonWriter writer, Dinero value, JsonSerializerOptions options)
            => writer.WriteNumberValue(decimal.Round(value.Monto, 2));
    }
}
