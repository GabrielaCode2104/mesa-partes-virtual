-- Invitación del primer administrador de una institución (T080 y T143, FR-001, FR-026, RNF-13). Idempotente.
--
-- El superadministrador actúa en el contexto «plataforma», que por RLS no lee ni escribe ninguna tabla de institución. Para que
-- pueda designar al primer administrador sin ver nada de la institución, la API usa esta función SECURITY DEFINER: es la ÚNICA
-- vía por la que el contexto de plataforma deja una fila en `invitaciones`. La función:
--   * solo funciona desde el contexto «plataforma» (si no, 42501) y exige que quien invita sea un superadministrador activo;
--   * recibe los nombres y el correo YA CIFRADOS con la clave de la institución y su índice ciego (la base de datos nunca los ve
--     en claro), y no devuelve nada: el superadministrador no puede leer la invitación que acaba de crear;
--   * fija el rol en `administrador_institucion`: no sirve para invitar a nadie con otro rol;
--   * T143: sirve también para REENVIAR. Invalida las invitaciones anteriores de administrador sin usar de esa institución (con
--     el reloj de la aplicación, `p_ahora`) y se niega (`administrador_existente`) si ya hay una invitación de administrador usada,
--     es decir, si la institución ya tiene administrador;
--   * cambia el contexto de la transacción a la institución solo durante esas escrituras (la política de `invitaciones` tiene
--     FORCE ROW LEVEL SECURITY y aplica también al dueño de la función) y lo restaura siempre, incluso si algo falla.
-- Corre con los privilegios de su dueño (el migrador) y con una ruta de búsqueda fija. Solo la ejecuta el rol de la API.

-- La firma anterior (T080, sin p_ahora) deja de existir.
DROP FUNCTION IF EXISTS invitar_primer_administrador(uuid, uuid, uuid, bytea, bytea, text, text, timestamptz);

CREATE OR REPLACE FUNCTION invitar_primer_administrador(
    p_id uuid,
    p_institucion_id uuid,
    p_creada_por uuid,
    p_nombres bytea,
    p_correo bytea,
    p_correo_idx text,
    p_token_hash text,
    p_expira_en timestamptz,
    p_ahora timestamptz)
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
DECLARE
    contexto_previo text := coalesce(current_setting('app.contexto', true), '');
    institucion_previa text := coalesce(current_setting('app.institucion_id', true), '');
BEGIN
    IF contexto_previo <> 'plataforma' THEN
        RAISE EXCEPTION 'contexto_no_permitido: solo el contexto de plataforma puede invitar al primer administrador'
            USING ERRCODE = '42501';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM usuarios WHERE id = p_creada_por AND es_superadministrador AND estado = 'activo') THEN
        RAISE EXCEPTION 'creador_no_autorizado: quien invita debe ser un superadministrador activo'
            USING ERRCODE = '42501';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM instituciones WHERE id = p_institucion_id) THEN
        RAISE EXCEPTION 'institucion_inexistente: la institución no existe'
            USING ERRCODE = 'P0002';
    END IF;

    PERFORM set_config('app.contexto', 'institucion', true);
    PERFORM set_config('app.institucion_id', p_institucion_id::text, true);
    BEGIN
        IF EXISTS (SELECT 1 FROM invitaciones
                   WHERE institucion_id = p_institucion_id AND rol = 'administrador_institucion' AND usada_en IS NOT NULL) THEN
            RAISE EXCEPTION 'administrador_existente: la institución ya tiene administrador'
                USING ERRCODE = 'P0001';
        END IF;

        UPDATE invitaciones SET expira_en = p_ahora
        WHERE institucion_id = p_institucion_id AND rol = 'administrador_institucion' AND usada_en IS NULL AND expira_en > p_ahora;

        INSERT INTO invitaciones (id, institucion_id, nombres, correo, correo_idx, rol, token_hash, expira_en, creada_por)
        VALUES (p_id, p_institucion_id, p_nombres, p_correo, p_correo_idx, 'administrador_institucion', p_token_hash,
                p_expira_en, p_creada_por);
    EXCEPTION WHEN OTHERS THEN
        PERFORM set_config('app.contexto', contexto_previo, true);
        PERFORM set_config('app.institucion_id', institucion_previa, true);
        RAISE;
    END;
    PERFORM set_config('app.contexto', contexto_previo, true);
    PERFORM set_config('app.institucion_id', institucion_previa, true);
END;
$$;

-- Solo la aplicación puede ejecutarla; ningún otro rol (incluido PUBLIC) tiene acceso.
REVOKE ALL ON FUNCTION invitar_primer_administrador(uuid, uuid, uuid, bytea, bytea, text, text, timestamptz, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION invitar_primer_administrador(uuid, uuid, uuid, bytea, bytea, text, text, timestamptz, timestamptz) TO mpv_app;
