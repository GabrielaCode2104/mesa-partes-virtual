-- Instituciones que ya tienen administrador (T149, P064, FR-003, FR-026). Idempotente.
--
-- La lista de instituciones que ve el superadministrador informa si cada una tiene administrador, para ofrecer «Reenviar invitación»
-- solo cuando no lo tiene. El criterio es el mismo con el que `invitar_primer_administrador` se niega (`administrador_existente`): existe
-- una invitación de administrador ya activada.
--
-- El superadministrador actúa en el contexto «plataforma», que por RLS no lee `invitaciones`, y la política de esa tabla tiene FORCE ROW
-- LEVEL SECURITY (también aplica al dueño de la función). Por eso la función recorre las instituciones y fija el contexto de cada una
-- solo mientras comprueba su invitación, y lo restaura siempre, incluso si algo falla. Devuelve únicamente identificadores de
-- institución: ningún dato de la persona (FR-026). Solo funciona desde el contexto «plataforma» y solo la ejecuta el rol de la API.

CREATE OR REPLACE FUNCTION instituciones_con_administrador()
RETURNS SETOF uuid
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
DECLARE
    contexto_previo text := coalesce(current_setting('app.contexto', true), '');
    institucion_previa text := coalesce(current_setting('app.institucion_id', true), '');
    todas uuid[];
    con_administrador uuid[] := ARRAY[]::uuid[];
    actual uuid;
BEGIN
    IF contexto_previo <> 'plataforma' THEN
        RAISE EXCEPTION 'contexto_no_permitido: solo el contexto de plataforma puede consultar qué instituciones tienen administrador'
            USING ERRCODE = '42501';
    END IF;

    -- Se leen todas las instituciones antes de cambiar de contexto: la política de `instituciones` es del contexto «plataforma».
    SELECT coalesce(array_agg(id), ARRAY[]::uuid[]) INTO todas FROM instituciones;

    BEGIN
        FOREACH actual IN ARRAY todas LOOP
            PERFORM set_config('app.contexto', 'institucion', true);
            PERFORM set_config('app.institucion_id', actual::text, true);
            IF EXISTS (SELECT 1 FROM invitaciones
                       WHERE institucion_id = actual AND rol = 'administrador_institucion' AND usada_en IS NOT NULL) THEN
                con_administrador := con_administrador || actual;
            END IF;
        END LOOP;
    EXCEPTION WHEN OTHERS THEN
        PERFORM set_config('app.contexto', contexto_previo, true);
        PERFORM set_config('app.institucion_id', institucion_previa, true);
        RAISE;
    END;

    PERFORM set_config('app.contexto', contexto_previo, true);
    PERFORM set_config('app.institucion_id', institucion_previa, true);
    RETURN QUERY SELECT unnest(con_administrador);
END;
$$;

-- Solo la aplicación puede ejecutarla; ningún otro rol (incluido PUBLIC) tiene acceso.
REVOKE ALL ON FUNCTION instituciones_con_administrador() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION instituciones_con_administrador() TO mpv_app;
