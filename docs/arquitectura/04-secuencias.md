# 4. Diagramas de secuencia

Fuentes: [research.md](../../specs/001-instituciones-auth-casilla/research.md) (R-01, R-02, R-03, R-05, R-06, R-08, R-13), [plan.md](../../specs/001-instituciones-auth-casilla/plan.md) y el código de `RegistroController`, `AutenticacionController`, `ResolucionDeInstitucionMiddleware`, `InterceptorDeConexion` y `web/worker/src/index.ts`.

**Estado**: el flujo descrito está implementado. Los adaptadores reales de correo (Resend) y SMS (Twilio) están **planificados** (T099 a T102); hasta entonces los mensajes llegan al buzón de desarrollo. Key Vault se usa en producción (planificado); en desarrollo la clave maestra sale de User Secrets.

## 4.1 Registro del ciudadano

```mermaid
sequenceDiagram
    autonumber
    actor C as Ciudadano
    participant S as SPA
    participant W as Worker
    participant A as API
    participant P as PostgreSQL
    participant H as Hangfire
    participant M as Correo y SMS

    C->>S: Completa los 3 pasos del registro
    S->>W: GET /api/textos-legales
    W->>A: GET /textos-legales (con encabezados de confianza)
    A-->>S: Los tres textos legales vigentes
    S->>W: POST /api/registro/validar-datos
    W->>A: reenvía
    A-->>S: 204 si DNI y correo no tienen cuenta en la institución
    S->>W: POST /api/registro (datos y tres aceptaciones)
    W->>A: reenvía
    A->>A: Valida, calcula el hash de contraseña e índices ciegos
    A->>P: Guarda registro pendiente cifrado (1 hora), hashes de códigos y mensajes salientes, en una transacción
    A-->>S: 202 con el identificador del registro
    H->>P: Toma los mensajes pendientes de la bandeja de salida
    H->>M: Envía el código por correo y el código por SMS
    M-->>C: Recibe ambos códigos
    C->>S: Ingresa los dos códigos
    S->>W: POST /api/registro/{id}/verificar
    W->>A: reenvía
    A->>P: Transacción: crea usuario, casilla y aceptaciones, y borra el registro pendiente
    A->>P: Registra auditoría usuario.registrado y usuario.casilla_activada
    A-->>S: 201 con la sesión abierta (cookie __Host-mpv_sesion)
```

**Explicación.** El registro del ciudadano se realiza en tres pasos de la interfaz y se apoya en un registro pendiente que no reserva el DNI ni el correo: la unicidad se aplica sobre las cuentas reales, de modo que nadie puede bloquear la identidad de otra persona. Al enviar los datos, la API valida, genera el hash de la contraseña, cifra los datos personales con la clave de la institución y guarda en una sola transacción el registro pendiente, los hashes de los códigos de verificación y los mensajes de la bandeja de salida; este patrón evita perder mensajes si falla el envío. Hangfire entrega después el código por correo y el código por SMS con reintentos. Cuando la persona confirma ambos códigos, otra transacción crea la cuenta, la casilla electrónica y las aceptaciones de los tres textos legales, deja constancia en la auditoría y abre la sesión.

## 4.2 Inicio de sesión con segundo factor

```mermaid
sequenceDiagram
    autonumber
    actor U as Persona
    participant S as SPA
    participant A as API
    participant P as PostgreSQL
    participant K as Key Vault

    U->>S: Ingresa DNI y contraseña
    S->>A: POST /api/auth/iniciar-sesion (vía Worker)
    A->>A: Calcula el índice ciego del DNI (HMAC con la clave de la institución)
    A->>P: Busca el usuario por institución e índice ciego
    A->>A: Verifica el hash y el bloqueo por intentos fallidos
    alt Contraseña incorrecta o cuenta bloqueada
        A->>P: Auditoría sesion.fallida o sesion.bloqueo
        A-->>S: Error de credenciales
    else Contraseña correcta con segundo factor activo
        A->>P: Crea sesión en estado pendiente_segundo_factor
        A-->>S: Cookie __Host-mpv_sesion y paso siguiente
        U->>S: Ingresa el código de la aplicación autenticadora
        S->>A: POST /api/auth/segundo-factor
        A->>K: Obtiene la clave de datos de la institución (si no está en memoria)
        A->>A: Descifra la clave TOTP y valida el código sin reutilizar pasos anteriores
        alt Código TOTP válido
            A->>P: Sesión pasa a activa y auditoría sesion.iniciada
            A-->>S: Sesión activa
        else Persona sin su aplicación
            U->>S: Usa un código de recuperación
            S->>A: POST /api/auth/segundo-factor/recuperacion
            A->>P: Compara el índice HMAC, consume el código y audita su uso
            A-->>S: Sesión pendiente_configurar, debe configurar de nuevo el segundo factor
        end
    else Personal o superadministrador sin segundo factor configurado
        A->>P: Crea sesión pendiente_configurar
        A-->>S: Solo se permite configurar el segundo factor
    end
```

**Explicación.** El inicio de sesión se hace en dos pasos. Con el DNI y la contraseña, la API localiza la cuenta mediante el índice ciego del DNI (el DNI nunca se busca en claro), verifica el hash de Identity y aplica el bloqueo temporal por intentos fallidos. Si la contraseña es correcta y la cuenta tiene el segundo factor activo, se crea una sesión de servidor en estado `pendiente_segundo_factor`, que solo permite completar ese paso; al validar el código TOTP (que no puede reutilizarse en la misma ventana de tiempo) la sesión pasa a `activa`. Si la persona perdió su aplicación puede usar uno de sus códigos de recuperación, que se consume y la deja en `pendiente_configurar` para configurar de nuevo el segundo factor; la recuperación por autoservicio con espera de 24 horas está diferida. El personal y los superadministradores sin segundo factor reciben una sesión `pendiente_configurar`, porque para ellos es obligatorio, mientras que para el ciudadano es opcional. La sesión vive en PostgreSQL y se valida con HybridCache, por lo que cualquier réplica puede atender cualquier solicitud.

## 4.3 Resolución de la institución por subdominio a través del Worker

```mermaid
sequenceDiagram
    autonumber
    actor U as Persona
    participant W as Worker de Cloudflare
    participant M as ResolucionDeInstitucionMiddleware
    participant C as Caché (HybridCache)
    participant P as PostgreSQL
    participant X as Controlador

    U->>W: GET https://colegio.mesadepartesvirtual.win/api/institucion/actual
    W->>W: Descarta X-Forwarded-Host y X-Origin-Secret enviados por el visitante
    W->>W: Quita el prefijo /api y fija X-Forwarded-Host, X-Origin-Secret y CF-Connecting-IP
    W->>M: GET /institucion/actual
    M->>M: Compara el secreto de origen en tiempo constante
    alt Secreto ausente o incorrecto, o anfitrión ajeno al dominio
        M-->>W: Rechazo (RFC 9457)
    else Subdominio admin
        M->>X: Contexto de plataforma
    else Subdominio de institución
        M->>C: Busca el subdominio
        alt Fallo de caché
            C->>P: Resuelve el subdominio con script SQL propio
            P-->>C: Institución y estado
        end
        C-->>M: Institución resuelta o ninguna
        alt Subdominio desconocido
            M-->>W: 404 institucion_no_encontrada
        else Institución desactivada
            M-->>W: 403 institucion_no_disponible
        else Institución activa
            M->>M: Fija IContextoDeInstitucion con institucion_id
            M->>X: Continúa la canalización
            X-->>W: Datos de identidad visual de la institución
        end
    end
    W->>W: Agrega Referrer-Policy, Content-Security-Policy y X-Content-Type-Options
    W-->>U: Respuesta
```

**Explicación.** La institución no la elige el cliente: se deduce del subdominio que atiende el Worker de Cloudflare. El Worker descarta cualquier encabezado de confianza que traiga el visitante, retira el prefijo `/api` y agrega el anfitrión original, el secreto de origen y la IP real. El primer middleware de la API compara ese secreto en tiempo constante, valida que el anfitrión pertenezca al dominio de la plataforma y distingue el subdominio reservado `admin`, que fija el contexto de plataforma, de los subdominios de institución, que se resuelven con una consulta cacheada. Un subdominio desconocido responde `404` y una institución desactivada responde `403`, sin dejar ningún contexto fijado. Cuando la institución está activa, su identificador queda en el contexto de la solicitud y alimenta el filtro global de EF Core y las políticas RLS. Finalmente el Worker agrega las cabeceras de seguridad a toda respuesta. La redirección por corrección de subdominio (FR-042) está diferida, por lo que el Worker aún no redirige.

## 4.4 Aislamiento con RLS

```mermaid
sequenceDiagram
    autonumber
    participant X as Controlador y caso de uso
    participant D as DbContext (EF Core)
    participant I as InterceptorDeConexion
    participant P as PostgreSQL (rol mpv_app, sin BYPASSRLS)

    X->>D: Consulta, por ejemplo la lista de áreas
    D->>D: Aplica el filtro global institucion_id = contexto activo
    D->>I: Abre la conexión
    I->>P: set_config('app.institucion_id', id, false) y set_config('app.contexto', 'institucion', false)
    D->>P: SELECT ... FROM areas WHERE institucion_id = id
    P->>P: Política RLS (FORCE ROW LEVEL SECURITY): institucion_id = app.institucion_id
    P-->>D: Solo filas de la institución activa
    D-->>X: Resultado

    Note over D,P: Segunda capa independiente: aunque se use IgnoreQueryFilters o SQL directo, RLS devuelve cero filas de otra institución
    Note over I,P: Sin institución fijada: app.contexto = ninguno, variable vacía y cero filas (falla cerrada)
    Note over I,P: Las variables se reinician al devolver la conexión al grupo. La cadena de conexión no puede usar No Reset On Close
```

**Explicación.** El aislamiento entre instituciones tiene dos capas independientes. La primera es el filtro global de EF Core, que agrega `institucion_id` a toda consulta de las entidades de institución. La segunda es la seguridad por filas de PostgreSQL: cada conexión que abre EF Core recibe, mediante un interceptor, las variables de sesión `app.institucion_id` y `app.contexto` fijadas con `set_config` y parámetros (nunca concatenadas); las políticas RLS, forzadas incluso para el propietario y aplicadas a un rol sin `BYPASSRLS`, solo dejan ver las filas cuyo `institucion_id` coincide con esa variable. Si no hay institución fijada, la base no devuelve filas, por lo que el sistema falla cerrado. Así, un olvido del filtro, el uso de `IgnoreQueryFilters` o una consulta SQL directa con otra institución siguen sin exponer datos ajenos. El interceptor rechaza además la opción `No Reset On Close`, que dejaría las variables vivas al reutilizar la conexión, y por esa razón la aplicación usa la conexión directa de Neon y no su pooler.
