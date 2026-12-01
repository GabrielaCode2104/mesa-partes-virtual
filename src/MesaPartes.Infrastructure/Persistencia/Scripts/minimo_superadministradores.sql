-- Mínimo de superadministradores (T065, FR-044, R-19, P026). Idempotente.
--
-- Una restricción a nivel de datos impide dejar a la plataforma con menos de dos superadministradores activos cuando ya hay
-- dos: bloquea desactivar, dar de baja, degradar o borrar a un superadministrador si hay exactamente dos activos. Con menos de
-- dos (el arranque, antes de activar las invitaciones iniciales) no bloquea, porque la regla protege un estado ya alcanzado.
--
-- Los superadministradores tienen `institucion_id` nulo, así que solo son visibles en el contexto «plataforma» (RLS de
-- `usuarios`): el disparador cuenta bajo esa misma visibilidad y las filas de instituciones no le afectan.

CREATE OR REPLACE FUNCTION impedir_menos_de_dos_superadministradores()
RETURNS trigger
LANGUAGE plpgsql
SET search_path = public, pg_temp
AS $$
DECLARE
    activos integer;
BEGIN
    -- Solo importa si la fila actual era un superadministrador activo y deja de serlo.
    IF NOT (OLD.es_superadministrador AND OLD.estado = 'activo') THEN
        RETURN CASE TG_OP WHEN 'DELETE' THEN OLD ELSE NEW END;
    END IF;

    IF TG_OP = 'UPDATE' AND NEW.es_superadministrador AND NEW.estado = 'activo' THEN
        RETURN NEW;
    END IF;

    SELECT count(*) INTO activos FROM usuarios WHERE es_superadministrador AND estado = 'activo';
    IF activos = 2 THEN
        RAISE EXCEPTION 'minimo_superadministradores: la plataforma debe conservar al menos dos superadministradores activos'
            USING ERRCODE = 'P0001';
    END IF;

    RETURN CASE TG_OP WHEN 'DELETE' THEN OLD ELSE NEW END;
END;
$$;

DROP TRIGGER IF EXISTS tr_minimo_superadministradores ON usuarios;
CREATE TRIGGER tr_minimo_superadministradores
    BEFORE UPDATE OR DELETE ON usuarios
    FOR EACH ROW EXECUTE FUNCTION impedir_menos_de_dos_superadministradores();
