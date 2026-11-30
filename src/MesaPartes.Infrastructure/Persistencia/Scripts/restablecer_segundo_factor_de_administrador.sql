-- Restablecimiento del segundo factor del administrador de una institución por la plataforma (T114, FR-040, RNF-13). Idempotente.
--
-- El superadministrador actúa en el contexto «plataforma», que por RLS no lee ni escribe ninguna tabla de institución. Para que pueda
-- restablecer el segundo factor del administrador sin ver nada de la institución, la API usa esta función SECURITY DEFINER, que:
--   * solo funciona desde el contexto «plataforma» (si no, 42501) y exige que quien la usa sea un superadministrador activo (42501);
--   * cambia el contexto de la transacción a la institución solo durante sus lecturas y escrituras (las políticas tienen FORCE ROW
--     LEVEL SECURITY y aplican también al dueño de la función) y lo restaura siempre, incluso si algo falla;
--   * solo actúa si la institución tiene UN SOLO administrador activo (T156, P074, FR-040 d): con varios se niega con
--     `varios_administradores` (P0001) sin cambiar nada, porque restablecer a todos debilitaría la seguridad de quienes no lo pidieron
--     y debe hacerlo otro administrador de la institución desde su panel;
--   * restablece el segundo factor de ese administrador: borra la clave del autenticador y los códigos de recuperación, renueva el
--     sello de seguridad, revoca sus sesiones y deja un evento en la auditoría de la institución con la referencia de la solicitud
--     como motivo;
--   * devuelve solo los identificadores de las sesiones revocadas, para que la API invalide su caché: ningún dato de la persona ni de
--     la institución llega al superadministrador;
--   * se niega con `institucion_inexistente` o `administrador_inexistente` (P0002) si no hay a quién restablecer, y con
--     `sin_segundo_factor` (P0001) si ningún administrador lo tiene activo; en ambos casos no cambia nada.
-- Corre con los privilegios de su dueño (el migrador) y con una ruta de búsqueda fija. Solo la ejecuta el rol de la API.

CREATE OR REPLACE FUNCTION restablecer_segundo_factor_de_administrador(
    p_institucion_id uuid,
    p_actor_id uuid,
    p_referencia text,
    p_ahora timestamptz)
RETURNS SETOF uuid
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
DECLARE
    contexto_previo text := coalesce(current_setting('app.contexto', true), '');
    institucion_previa text := coalesce(current_setting('app.institucion_id', true), '');
    administradores uuid[];
    con_segundo_factor uuid[];
    administrador uuid;
    sesiones_del_administrador uuid[];
    revocadas uuid[] := ARRAY[]::uuid[];
BEGIN
    IF contexto_previo <> 'plataforma' THEN
        RAISE EXCEPTION 'contexto_no_permitido: solo el contexto de plataforma puede restablecer el segundo factor de un administrador'
            USING ERRCODE = '42501';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM usuarios WHERE id = p_actor_id AND es_superadministrador AND estado = 'activo') THEN
        RAISE EXCEPTION 'actor_no_autorizado: quien restablece debe ser un superadministrador activo'
            USING ERRCODE = '42501';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM instituciones WHERE id = p_institucion_id) THEN
        RAISE EXCEPTION 'institucion_inexistente: la institución no existe'
            USING ERRCODE = 'P0002';
    END IF;

    PERFORM set_config('app.contexto', 'institucion', true);
    PERFORM set_config('app.institucion_id', p_institucion_id::text, true);
    BEGIN
        SELECT coalesce(array_agg(DISTINCT i.usuario_id), ARRAY[]::uuid[]) INTO administradores
        FROM invitaciones i
        JOIN usuarios u ON u.id = i.usuario_id
        WHERE i.institucion_id = p_institucion_id AND i.rol = 'administrador_institucion'
          AND i.usada_en IS NOT NULL AND u.estado = 'activo';
        IF cardinality(administradores) = 0 THEN
            RAISE EXCEPTION 'administrador_inexistente: la institución no tiene administrador'
                USING ERRCODE = 'P0002';
        END IF;

        IF cardinality(administradores) > 1 THEN
            RAISE EXCEPTION 'varios_administradores: la institución tiene varios administradores; debe restablecerlo otro administrador de la institución'
                USING ERRCODE = 'P0001';
        END IF;

        SELECT coalesce(array_agg(id), ARRAY[]::uuid[]) INTO con_segundo_factor
        FROM usuarios WHERE id = ANY (administradores) AND segundo_factor_activo;
        IF cardinality(con_segundo_factor) = 0 THEN
            RAISE EXCEPTION 'sin_segundo_factor: el administrador no tiene el segundo factor activo'
                USING ERRCODE = 'P0001';
        END IF;

        FOREACH administrador IN ARRAY con_segundo_factor LOOP
            UPDATE usuarios
            SET segundo_factor_activo = false, clave_autenticador = NULL, ultimo_paso_totp = NULL,
                sello_seguridad = gen_random_uuid()::text
            WHERE id = administrador;

            DELETE FROM tokens_usuario WHERE usuario_id = administrador;

            WITH cerradas AS (
                UPDATE sesiones
                SET estado = 'revocada', revocada_en = p_ahora, motivo_revocacion = 'segundo_factor_restablecido'
                WHERE usuario_id = administrador AND estado <> 'revocada'
                RETURNING id)
            SELECT coalesce(array_agg(id), ARRAY[]::uuid[]) INTO sesiones_del_administrador FROM cerradas;
            revocadas := revocadas || sesiones_del_administrador;

            INSERT INTO auditoria (id, institucion_id, ocurrio_en, actor_usuario_id, actor_rol, accion, entidad_tipo, entidad_id,
                                   resultado, motivo)
            VALUES (gen_random_uuid(), p_institucion_id, p_ahora, p_actor_id, 'superadministrador',
                    'segundo_factor.restablecido_por_superadministrador', 'usuario', administrador, 'exito', p_referencia);
        END LOOP;
    EXCEPTION WHEN OTHERS THEN
        PERFORM set_config('app.contexto', contexto_previo, true);
        PERFORM set_config('app.institucion_id', institucion_previa, true);
        RAISE;
    END;
    PERFORM set_config('app.contexto', contexto_previo, true);
    PERFORM set_config('app.institucion_id', institucion_previa, true);

    RETURN QUERY SELECT unnest(revocadas);
END;
$$;

-- Solo la aplicación puede ejecutarla; ningún otro rol (incluido PUBLIC) tiene acceso.
REVOKE ALL ON FUNCTION restablecer_segundo_factor_de_administrador(uuid, uuid, text, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION restablecer_segundo_factor_de_administrador(uuid, uuid, text, timestamptz) TO mpv_app;
