-- Roles de base de datos de Mesa de Partes Virtual (T031, R-02). Idempotente: se puede ejecutar varias veces.
-- Se ejecuta con el rol propietario de la base de datos, una vez en cada base (Neon, desarrollo, pruebas).
--
--   mpv_migrador : ejecuta las migraciones; es el dueño de las tablas y de sus políticas RLS.
--   mpv_app      : lo usa la API; sin BYPASSRLS y sin ser dueño de ninguna tabla; solo lee y escribe datos.
--   mpv_hangfire : lo usa Hangfire; solo ve su propio esquema `hangfire`, nunca las tablas de la aplicación.
--   mpv_cifrado  : lo usa solo el servicio de cifrado (P022, T038); es el único rol con permisos sobre
--                  `claves_institucion` (SELECT e INSERT); sin BYPASSRLS y sin ser dueño de ninguna tabla.
--
-- Lo puede ejecutar un superusuario (Testcontainers, PostgreSQL local) o el propietario de la base sin ser superusuario
-- (Neon): en ese caso no puede cambiar atributos como NOSUPERUSER ni fijar privilegios por defecto de un rol del que no es
-- miembro, así que el script comprueba los atributos al final en lugar de reafirmarlos y se otorga la membresía necesaria.
--
-- LAS CONTRASEÑAS NO VAN EN ESTE ARCHIVO. Se asignan aparte, una distinta por rol, con
--   ALTER ROLE mpv_app PASSWORD '...';
-- (generadas con un gestor de contraseñas y guardadas en User Secrets o Key Vault; ver T039 y T044).

DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'mpv_migrador') THEN
        CREATE ROLE mpv_migrador LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'mpv_app') THEN
        CREATE ROLE mpv_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'mpv_hangfire') THEN
        CREATE ROLE mpv_hangfire LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'mpv_cifrado') THEN
        CREATE ROLE mpv_cifrado LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;

    EXECUTE format(
        'GRANT CONNECT ON DATABASE %I TO mpv_migrador, mpv_app, mpv_hangfire, mpv_cifrado', current_database());
END
$$;

-- Si los roles ya existían, un superusuario reafirma sus atributos de seguridad. Quien no lo es (el propietario en Neon) no
-- puede ejecutar ALTER ROLE ... NOSUPERUSER ni NOBYPASSRLS ni NOREPLICATION, pero tampoco hace falta: un rol creado por un
-- no superusuario nunca recibe esos atributos.
DO $$
BEGIN
    IF (SELECT rolsuper FROM pg_roles WHERE rolname = current_user) THEN
        ALTER ROLE mpv_migrador NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
        ALTER ROLE mpv_app NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
        ALTER ROLE mpv_hangfire NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
        ALTER ROLE mpv_cifrado NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;
END
$$;

-- Falla cerrada: en cualquier caso, ningún rol puede quedar con atributos que lo saltarían RLS o le darían control.
DO $$
DECLARE
    inseguros text;
BEGIN
    SELECT string_agg(rolname, ', ' ORDER BY rolname) INTO inseguros
    FROM pg_roles
    WHERE rolname IN ('mpv_migrador', 'mpv_app', 'mpv_hangfire', 'mpv_cifrado')
      AND (rolsuper OR rolbypassrls OR rolreplication OR rolcreaterole OR rolcreatedb);
    IF inseguros IS NOT NULL THEN
        RAISE EXCEPTION 'Los roles % tienen atributos no permitidos (SUPERUSER, BYPASSRLS, REPLICATION, CREATEROLE o CREATEDB).', inseguros;
    END IF;
END
$$;

-- Quien ejecuta el script sin ser superusuario necesita ser miembro (con herencia y SET ROLE) de mpv_migrador, para fijar sus
-- privilegios por defecto, y de mpv_hangfire, para crear el esquema `hangfire` a su nombre. Al crear los roles recibió
-- ADMIN OPTION sobre ellos, que es lo que permite este GRANT; repetirlo no cambia nada.
DO $$
BEGIN
    IF NOT (SELECT rolsuper FROM pg_roles WHERE rolname = current_user) THEN
        EXECUTE format('GRANT mpv_migrador, mpv_hangfire TO %I WITH INHERIT TRUE, SET TRUE', current_user);
    END IF;
END
$$;

-- Esquema de la aplicación: el migrador crea objetos; la API solo los usa.
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
GRANT USAGE, CREATE ON SCHEMA public TO mpv_migrador;
GRANT USAGE ON SCHEMA public TO mpv_app;
GRANT USAGE ON SCHEMA public TO mpv_cifrado;

-- Las tablas y secuencias que cree el migrador quedan disponibles para la API sin darle propiedad ni DDL.
ALTER DEFAULT PRIVILEGES FOR ROLE mpv_migrador IN SCHEMA public
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO mpv_app;
ALTER DEFAULT PRIVILEGES FOR ROLE mpv_migrador IN SCHEMA public
    GRANT USAGE, SELECT ON SEQUENCES TO mpv_app;

-- Objetos que ya existieran en la base.
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO mpv_app;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO mpv_app;

-- Las claves de las instituciones (envueltas con la clave maestra) solo las toca el servicio de cifrado (P022). Si la
-- tabla ya existe, se retira de nuevo cualquier permiso que la concesión de arriba le haya dado a la API o a Hangfire.
DO $$
BEGIN
    IF to_regclass('public.claves_institucion') IS NOT NULL THEN
        REVOKE ALL ON TABLE public.claves_institucion FROM PUBLIC, mpv_app, mpv_hangfire;
        GRANT SELECT, INSERT ON TABLE public.claves_institucion TO mpv_cifrado;
    END IF;
END
$$;

-- La auditoría es de solo inserción (T049, R-12): se retira de nuevo cualquier permiso de modificar o borrar que la
-- concesión general de arriba le haya devuelto a la API, y la vista de plataforma queda de solo lectura.
DO $$
BEGIN
    IF to_regclass('public.auditoria') IS NOT NULL THEN
        REVOKE UPDATE, DELETE, TRUNCATE ON TABLE public.auditoria FROM PUBLIC, mpv_app, mpv_hangfire;
    END IF;
    IF to_regclass('public.auditoria_plataforma') IS NOT NULL THEN
        REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON TABLE public.auditoria_plataforma FROM mpv_app;
    END IF;
END
$$;

-- Hangfire: su propio esquema, sin acceso a las tablas de la aplicación.
CREATE SCHEMA IF NOT EXISTS hangfire AUTHORIZATION mpv_hangfire;
