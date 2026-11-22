-- Función de resolución previa de institución (T032, R-02 punto 7). Idempotente.
--
-- La búsqueda del subdominio ocurre ANTES de que exista contexto de institución, así que no puede pasar por la
-- política RLS de `instituciones`. Se resuelve con esta función SECURITY DEFINER, que corre con los privilegios de su
-- dueño (el migrador) y devuelve únicamente lo imprescindible: identificador, estado y subdominio vigente. No devuelve
-- nombre, logotipo ni ningún otro dato, y no lee ninguna otra tabla.
--
-- `es_vigente` es siempre verdadero en esta entrega: el historial de subdominios y la redirección están diferidos
-- (FR-042); la columna queda para la fase posterior sin cambiar el contrato.
--
-- Se ejecuta con el rol migrador (dueño de `instituciones`), dentro de la migración inicial (T038). La política RLS de
-- `instituciones` (T080) debe seguir permitiendo que el dueño lea la tabla para esta función.

CREATE OR REPLACE FUNCTION resolver_subdominio(p_subdominio text)
RETURNS TABLE (institucion_id uuid, estado text, es_vigente boolean, subdominio_vigente text)
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
    SELECT i.id, i.estado, true, i.subdominio
    FROM instituciones AS i
    WHERE i.subdominio = lower(p_subdominio)
    LIMIT 1;
$$;

-- Solo la aplicación puede ejecutarla; ningún otro rol (incluido PUBLIC) tiene acceso.
REVOKE ALL ON FUNCTION resolver_subdominio(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION resolver_subdominio(text) TO mpv_app;
