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

---

# Módulo 2 (planificado)

Fuentes: [research.md del módulo 2](../../specs/002-tramites-pagos-derivacion/research.md) (R-202, R-204, R-205, R-208, R-209, R-211, R-212 y R-215), [data-model.md](../../specs/002-tramites-pagos-derivacion/data-model.md) y [contracts/openapi.yaml](../../specs/002-tramites-pagos-derivacion/contracts/openapi.yaml). Los flujos 4.5 a 4.9 se dibujaron como **planificados** y reutilizan las piezas del módulo 1 (Worker, resolución de institución, RLS, cifrado de sobre, bandeja de salida). La firma y la notificación de la respuesta de 4.7 siguen planificadas para el corte 5. Los flujos 4.10 a 4.12, agregados en P138, describen lo **implementado** en el corte 4 y en las enmiendas 10, 19 y 20.

## 4.5 Presentación de un trámite (borrador, adjuntos y envío con número)

```mermaid
sequenceDiagram
    autonumber
    actor C as Administrado
    participant S as SPA
    participant A as API
    participant R as R2 (bucket privado)
    participant P as PostgreSQL

    C->>S: Elige el trámite y «¿para quién es?»
    S->>A: POST /presentaciones/borradores (trámite, para quién, beneficiario y relación)
    A->>P: Valida y guarda el borrador con el beneficiario cifrado (24 horas)
    A-->>S: 201 con los requisitos que corresponden (la carta poder solo si es apoderado)
    loop Por cada documento
        C->>S: Elige un archivo
        S->>A: POST /presentaciones/borradores/{id}/adjuntos (multipart)
        A->>A: Firma de bytes (PDF, JPG o PNG), 5 MB, 10 archivos y 20 MB
        A->>A: Cifra con AES-256-GCM (clave de la institución)
        A->>R: Sube el objeto cifrado
        A->>P: Guarda la fila del adjunto con su SHA-256
    end
    C->>S: Declara la veracidad y envía
    S->>A: POST /presentaciones/borradores/{id}/enviar con Idempotency-Key
    A->>P: Inicia la transacción corta
    A->>P: Contador por institución y año: INSERT ... ON CONFLICT DO UPDATE RETURNING
    A->>P: Inserta el expediente con la copia congelada del trámite, el beneficiario y los adjuntos
    A->>P: Movimiento «presentado», constancia de presentación y mensajes de la bandeja de salida
    A->>P: Confirma (si algo falla, el contador también se revierte: sin huecos)
    A-->>S: 201 con el número AAAA-NNNNNN y la constancia (un reintento devuelve el mismo expediente)
```

**Explicación.** La presentación se divide para que la parte que bloquea sea mínima. Todo lo lento (validar la firma de bytes de cada archivo, cifrarlo y subirlo a R2) ocurre antes, contra un borrador que vive 24 horas. Cuando la persona declara y envía, una transacción corta toma el siguiente número del contador de la institución y el año, inserta el expediente con una copia congelada del trámite y mueve los adjuntos del borrador. Como el incremento del contador está en la misma transacción, si algo falla se revierte junto con todo lo demás y no quedan huecos; dos presentaciones simultáneas de la misma institución se serializan y reciben números consecutivos, mientras que las de otra institución o de otro año no se esperan. La clave de idempotencia hace que un doble clic o un reintento devuelvan el mismo expediente.

## 4.6 Pago con Mercado Pago y confirmación por webhook

```mermaid
sequenceDiagram
    autonumber
    actor C as Administrado
    participant S as SPA
    participant W as Worker
    participant A as API
    participant M as Mercado Pago
    participant P as PostgreSQL

    C->>S: Pulsa «Pagar» en su expediente pendiente
    S->>A: POST /expedientes/{id}/pagos (sin cuerpo: sin monto ni moneda)
    A->>P: Lee el costo congelado del expediente y crea el intento de pago
    A->>M: POST /checkout/preferences (monto del servidor, external_reference, notification_url)
    M-->>A: Preferencia con la dirección de pago
    A-->>S: 201 con la URL de pago
    S->>M: Redirige al administrado a la página de Mercado Pago
    C->>M: Paga con su tarjeta (el sistema nunca ve los datos de tarjeta)
    M-->>S: Redirige a /pago/retorno (el navegador no confirma nada)
    S->>A: GET /expedientes/{id}/pagos/estado (lee solo el estado guardado)
    M->>W: POST /api/pagos/notificaciones/mercadopago (webhook firmado)
    W->>A: Reenvía con X-Forwarded-Host de la institución
    A->>A: Valida x-signature (HMAC-SHA256, tiempo constante, ±5 minutos)
    A->>M: GET /v1/payments/{id} con el token de la institución
    M-->>A: Pago con referencia, monto, moneda y estado
    A->>A: Comprueba referencia, monto y moneda contra el intento guardado
    A->>P: Transacción: evento único, bloqueo del pago y UPDATE estado = aprobado WHERE estado <> aprobado
    A->>P: Solo si cambió una fila: expediente a revisión, inicio del plazo, comprobante, movimiento y avisos
    A-->>W: 200 (también si ya estaba aplicado)
    S->>A: GET /expedientes/{id}/pagos/estado (ahora «aprobado»)
    A-->>S: Estado y comprobante
```

**Explicación.** El diagrama muestra las dos reglas centrales del principio de pagos seguros. La primera, que el monto lo fija el servidor: la solicitud para iniciar el pago no lleva cuerpo, y el importe sale del costo congelado en el expediente al presentarlo. La segunda, que el navegador nunca confirma un pago: cuando el administrado vuelve de Mercado Pago, la pantalla solo lee el estado que el servidor ya tiene. La confirmación llega por el webhook, que entra por el Worker de la institución (así el backend sabe de qué institución es sin confiar en el emisor), se acepta únicamente con una firma válida calculada con el secreto de esa institución y, aun así, el servidor no se fía del cuerpo: consulta el pago a la API de Mercado Pago con el token de la institución y verifica que la referencia, el monto y la moneda coincidan. La aprobación es una actualización condicionada dentro de una transacción con la fila bloqueada, de manera que una notificación repetida cambia cero filas y no vuelve a producir comprobantes, avisos ni cambios de estado. Si la API de Mercado Pago no responde, el servidor devuelve un error para que el proveedor reintente y no cambia nada.

## 4.7 Observación, derivación, firma y notificación

```mermaid
sequenceDiagram
    autonumber
    actor MP as Mesa de partes
    actor AR as Responsable de área
    actor D as Director
    participant A as API
    participant P as PostgreSQL
    participant H as Hangfire y bandeja de salida
    actor C as Administrado

    MP->>A: POST verificar-y-derivar (una fila por requisito y la relación con el estudiante)
    A->>A: Comprueba rol, área y que no sea su propio expediente (solicitante o beneficiario)
    alt Todo conforme
        A->>P: UPDATE ... WHERE version = esperada; movimiento «verificado» y «derivado» (desvío con motivo si cambia la ruta)
    else Algún requisito no conforme
        MP->>A: POST observar (requisitos preseleccionados)
        A->>P: Observación con plazo de subsanación, suspensión del plazo y aviso a la casilla
        H-->>C: Correo y SMS
        C->>A: POST subsanar (documentos corregidos)
        A->>P: Reanuda el plazo con los días que quedaban y vuelve a revisión
    end
    AR->>A: Tomar, adjuntar la respuesta en PDF y enviar a aprobación
    A->>P: SHA-256 de la respuesta guardado; estado «para aprobación»
    D->>A: POST resolver (aprobar o denegar)
    A->>A: Recalcula el SHA-256 del documento vigente descifrado
    A->>P: Firma electrónica simple (quién, cuándo, resultado, SHA-256) y estado «resuelto»
    AR->>A: POST notificar
    A->>A: Calcula surte_efecto_en con el calendario (primera hora hábil si es fuera de horario)
    A->>P: Depósito en la casilla, constancia de notificación y mensajes de correo y SMS, en una transacción
    H-->>C: Alertas por correo y SMS (si una falla, el depósito se mantiene y se reintenta)
    C->>A: POST abrir notificación
    A->>P: Primera lectura registrada (acuse automático, sin botón de confirmación)
```

**Explicación.** El recorrido del expediente combina tres controles. El primero, de concurrencia: cada comando del personal lleva la versión del expediente que la persona vio y la actualización solo prospera si coincide, de modo que dos personas que actúan a la vez no producen un estado inconsistente. El segundo, de transparencia: antes de cada acción se comprueba que quien actúa no sea el solicitante ni el beneficiario del expediente. El tercero, de integridad: la firma electrónica simple no confía en el hash guardado al adjuntar la respuesta, sino que recalcula el SHA-256 del documento vigente al firmar, y la misma verificación puede repetirse después para detectar una alteración. La notificación cumple la Ley 31736 depositando la respuesta con su constancia, calculando el momento en que surte efecto según el horario de la institución y encargando los avisos por correo y SMS a la bandeja de salida en la misma transacción, de forma que un fallo del proveedor no deshace el depósito.

## 4.8 Barrido de expedientes: aviso del tercer día y archivo por falta de pago

```mermaid
sequenceDiagram
    autonumber
    participant J as Hangfire (cada 10 minutos)
    participant U as Caso de uso del barrido
    participant P as PostgreSQL
    participant H as Bandeja de salida
    actor C as Administrado

    J->>U: Barrido de una institución (solo recibe su identificador)
    U->>P: Fija el contexto de institución y abre la conexión
    U->>P: Expedientes pendiente_pago con aviso_pago_en vencido (FOR UPDATE SKIP LOCKED)
    U->>P: Notificación de aviso en la casilla y marca aviso_pago_enviado_en
    U->>H: Mensajes de correo y SMS con la fecha de archivo
    H-->>C: Aviso del tercer día hábil
    U->>P: Expedientes pendiente_pago con archivo_pago_en vencido (FOR UPDATE SKIP LOCKED)
    U->>P: Movimiento «archivado» a nombre del sistema y estado archivado
    Note over U,P: Si más tarde llega un pago de ese expediente, el webhook lo registra sin reabrir y lo deja en «Pagos por reembolsar»
    Note over J,U: Con réplicas en cero el barrido corre al volver el tráfico (límite conocido de pruebas)
```

**Explicación.** Los avisos y el archivo automático no son un trabajo por expediente: el instante de cada uno se calcula al presentar (con la calculadora de plazos y el calendario de la institución) y queda guardado en columnas del expediente. Un barrido recurrente toma por institución las filas cuya hora ya venció, con bloqueo de filas para que dos ejecuciones no se pisen, y marca en la misma transacción lo que ya hizo, de modo que repetirlo no produce avisos ni archivos duplicados. Este diseño es el mismo patrón del barrido de la bandeja de salida del módulo 1 y soporta la escala a cero de la API: no se pierde nada, solo se retrasa hasta que vuelve el tráfico, y en producción una réplica mínima lo hace puntual.

## 4.9 Horario sin tramos con trámites activos (enmienda cruzada al módulo 1)

```mermaid
sequenceDiagram
    autonumber
    actor A as Administrador de la institución
    participant API as API (módulo 1)
    participant PT as Puerto IConsultaDeTramitesActivos
    participant P as PostgreSQL
    participant AU as Auditoría

    A->>API: PUT /admin/horario (sin ningún tramo)
    API->>P: Bloqueo consultivo por institución (el mismo que usa activar un trámite)
    API->>PT: ¿Hay trámites activos?
    PT->>P: Consulta con filtro global y RLS (implementada por el módulo 2)
    P-->>PT: Trámites activos de la institución
    PT-->>API: Lista de trámites activos
    alt Hay trámites activos
        API->>AU: horario.actualizacion_rechazada (resultado fallo, motivo horario_con_tramites_activos)
        API-->>A: 409 con la lista de trámites afectados y qué hacer
    else No hay ninguno
        API->>P: Reemplaza el horario y registra horario.actualizado
        API-->>A: 200
    end
```

**Explicación.** La regla impide dejar a una institución sin horario mientras tenga trámites activos, porque los plazos de esos trámites se cuentan con el horario. El módulo 1 no conoce los trámites, así que consulta un puerto que declara él mismo y que el módulo 2 implementa; sin el módulo 2 el puerto devuelve una lista vacía y el horario se comporta como antes. Un bloqueo consultivo por institución, compartido con la activación de un trámite, evita la carrera en la que alguien activa un trámite al mismo tiempo que otra persona vacía el horario. Una operación rechazada no cambia nada y queda en la auditoría con el mismo patrón del código `ultimo_administrador` del módulo 1.

## 4.10 Verificación de requisitos, observación y su notificación en la casilla (corte 4 y enmienda 20)

```mermaid
sequenceDiagram
    autonumber
    actor MP as Mesa de partes
    participant A as API
    participant P as PostgreSQL
    participant H as Hangfire y bandeja de salida
    actor C as Administrado

    alt Todos los requisitos conformes
        MP->>A: POST /gestion/expedientes/{id}/verificar-y-derivar (filas por requisito, área, versión)
        A->>A: Rol, transición permitida y que el área tenga quien la atienda (409 area_sin_personal)
        A->>P: UPDATE expediente WHERE version = esperada
        A->>P: Movimientos «verificado» y «derivado» y una fila de verificaciones_requisito por requisito
    else Algún requisito no conforme
        MP->>A: POST /gestion/expedientes/{id}/observar (motivo, requisitos observados, versión)
        A->>P: Lee el expediente, la casilla activa y el celular del solicitante
        A->>A: surte_efecto_en = ahora si es horario de un día hábil, si no la apertura del siguiente día hábil (FR-250)
        A->>A: Plazo de subsanación contado desde surte_efecto_en (Ley 31736)
        A->>P: Una transacción con la versión esperada
        Note over A,P: Movimientos «observado» y «plazo_suspendido», la observación con el motivo cifrado,<br/>la notificación de tipo observacion con su constancia, la auditoría<br/>y el correo y el SMS en mensajes_salientes, sin el motivo
        A->>H: Publica los mensajes después de confirmar
        H-->>C: Correo y SMS con el número y cuándo surte efecto
    end
    C->>A: GET /casilla/notificaciones (pestaña Avisos)
    A->>P: Notificaciones de su casilla con filtro global y RLS
    A-->>C: Lista con sinLeer, sin el estado de los avisos
    C->>A: POST /casilla/notificaciones/{id}/abrir
    A->>P: primera_lectura_en solo si estaba vacía y auditoría notificacion.leida
    A-->>C: La notificación (la de otro titular responde 404)
```

**Explicación.** La verificación deja constancia requisito por requisito en `verificaciones_requisito`, ligada al movimiento `verificado`, y la derivación se rechaza con `409 area_sin_personal` si nadie atiende el área (FR-293). Cuando hay algo que corregir, observar es un único comando con control optimista por versión. En la misma transacción se guarda la hoja de ruta, la observación, la notificación en la casilla con su constancia, la auditoría y los mensajes de la bandeja de salida. Si otra persona cambió el expediente antes, no queda nada de eso. La notificación surte efecto según el horario de la institución, y el plazo para subsanar empieza en ese momento y no en el del clic. Los avisos solo dicen que hay una observación, el número y cuándo surte efecto; el motivo se lee en la casilla. Los mensajes se publican a Hangfire después de confirmar, y si el proceso cae antes, el barrido de la bandeja de salida los publica. Abrir la notificación es el acuse automático (PA-12): registra la primera lectura una sola vez, sin botón de confirmación.

## 4.11 Subsanación por requisito (enmienda 19)

```mermaid
sequenceDiagram
    autonumber
    actor C as Administrado
    participant A as API
    participant R as R2 (bucket privado)
    participant P as PostgreSQL
    actor MP as Mesa de partes

    loop Por cada requisito observado que pide documento
        C->>A: POST /expedientes/{id}/adjuntos (multipart con requisitoId)
        A->>P: Observación pendiente y no vencida del expediente del solicitante
        A->>A: El requisito es uno de los observados que piden documento, firma de bytes y cupo
        A->>R: Sube el objeto cifrado
        A->>P: Adjunto de rol subsanacion con requisito_id (si falla el guardado, borra el objeto)
    end
    C->>A: POST /expedientes/{id}/subsanar (adjuntoIds, comentario)
    A->>A: Los documentos son correcciones de esta observación
    A->>P: UPDATE expediente WHERE version = esperada, vuelve a revisión y reanuda el plazo
    A->>P: Movimientos «subsanado» (con el comentario) y «plazo_reanudado»
    A->>P: Observación subsanada con adjuntos_subsanacion y movimiento_subsanado_id
    MP->>A: GET /gestion/expedientes/{id}
    A->>P: Adjuntos y observaciones del expediente
    A-->>MP: Por requisito, el último documento enviado como vigente y los anteriores como reemplazados
```

**Explicación.** Cada documento corregido declara qué requisito corrige, y la API solo lo acepta si ese requisito es uno de los observados que piden documento. Si la observación fue solo sobre la relación con el estudiante, el documento va sin requisito. Subir no cambia el estado del expediente. Lo que cuenta es el envío de la subsanación, que guarda en la observación los documentos enviados y el movimiento `subsanado`. Por eso el personal nunca ve un documento subido y no enviado, y para cada requisito ve como vigente el último documento enviado, sea el original o una corrección. La hoja de ruta muestra en «Observado» los requisitos observados y en «Subsanado» los documentos adjuntados. Si la subsanación pierde la carrera de versión, responde `conflicto_de_estado` sin guardar nada.

## 4.12 Recálculo de plazos de una sola vez por institución (enmienda 10)

```mermaid
sequenceDiagram
    autonumber
    participant I as Arranque de la API (segundo plano)
    participant U as Recálculo de plazos
    participant P as PostgreSQL

    loop Por cada institución, en su propio ámbito con su contexto fijado
        I->>U: Recalcular
        U->>P: ¿Existe ejecuciones_unicas (institución, plazos.dias_habiles_r223)?
        alt Ya existe
            U-->>I: 0 cambios
        else No existe
            U->>P: Expedientes con plazo en curso (filtro global y RLS)
            U->>U: Recalcula cada vencimiento con el calendario vigente
            U->>P: Un guardado con los expedientes que cambiaron, plazo.recalculado y la fila de ejecuciones_unicas
            Note over U,P: Si otra instancia insertó la fila antes, la clave primaria rechaza el guardado y no se aplica dos veces
        end
    end
```

**Explicación.** Cuando cambia la regla de cómputo de plazos, los vencimientos ya guardados se recalculan una sola vez por institución. Cada institución se procesa con su contexto fijado, así que el filtro global y RLS limitan el recálculo a sus expedientes, y la auditoría (`plazo.recalculado`, a nombre del sistema, con la fecha anterior y la nueva) queda en esa institución. La fila de `ejecuciones_unicas` se escribe en el mismo guardado que los cambios. Su clave primaria impide que dos réplicas que arrancan a la vez apliquen el recálculo dos veces. Si algún vencimiento no se pudo calcular, por ejemplo por falta de horario, se guarda lo que cambió pero no la fila, y la institución se reintenta en el siguiente arranque. Un error no detiene la API.
