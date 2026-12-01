-- Completa los perfiles de personal que faltan (T164, P079, FR-028, FR-029). Idempotente.
--
-- Una persona que activó una invitación de personal antes de que existiera el perfil de personal (T123) conserva su rol por la
-- invitación usada, pero no tiene fila en `perfiles_personal`: no aparecía en la lista de personal ni podía protegerse como
-- administrador. Este script crea, para cada cuenta con una invitación usada y sin perfil, un perfil activo con el rol y el área de
-- su invitación más reciente. No toca los perfiles que ya existen (activos, invitados o de baja) y no hace nada si no falta ninguno.
--
-- `perfiles_personal` e `invitaciones` tienen FORCE ROW LEVEL SECURITY (también para el dueño): el script fija el contexto de cada
-- institución solo mientras la completa y restaura el contexto anterior al terminar. Los cambios de contexto son locales a la
-- transacción, así que si algo falla se deshacen con ella.

DO $$
DECLARE
    contexto_previo text := coalesce(current_setting('app.contexto', true), '');
    institucion_previa text := coalesce(current_setting('app.institucion_id', true), '');
    todas uuid[];
    actual uuid;
BEGIN
    -- Las instituciones se leen antes de cambiar de contexto: su política es del contexto «plataforma».
    PERFORM set_config('app.contexto', 'plataforma', true);
    SELECT coalesce(array_agg(id), ARRAY[]::uuid[]) INTO todas FROM instituciones;

    FOREACH actual IN ARRAY todas LOOP
        PERFORM set_config('app.contexto', 'institucion', true);
        PERFORM set_config('app.institucion_id', actual::text, true);

        INSERT INTO perfiles_personal (id, institucion_id, usuario_id, rol, area_id, estado)
        SELECT gen_random_uuid(), actual, usada.usuario_id, usada.rol, usada.area_id, 'activo'
        FROM (
            SELECT DISTINCT ON (usuario_id) usuario_id, rol, area_id
            FROM invitaciones
            WHERE institucion_id = actual AND usada_en IS NOT NULL AND usuario_id IS NOT NULL
            ORDER BY usuario_id, usada_en DESC
        ) AS usada
        WHERE NOT EXISTS (SELECT 1 FROM perfiles_personal p WHERE p.usuario_id = usada.usuario_id)
          AND (usada.rol <> 'responsable_area' OR usada.area_id IS NOT NULL);
    END LOOP;

    PERFORM set_config('app.contexto', contexto_previo, true);
    PERFORM set_config('app.institucion_id', institucion_previa, true);
END
$$;
