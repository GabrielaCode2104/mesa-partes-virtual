# Investigación técnica: Módulo 1 — Instituciones, autenticación y casilla electrónica

**Fecha**: 2026-11-22 | **Especificación**: [spec.md](./spec.md) | **Plan**: [plan.md](./plan.md)

Este documento resuelve las incógnitas técnicas del plan. Cada decisión indica qué se eligió, por qué y qué alternativas se descartaron. Las decisiones sobre paquetes y servicios externos son propuestas: por la regla de consultar antes de instalar paquetes (`CLAUDE.md`) y por el principio IX (SDD estricto), su instalación solo ocurre dentro de tareas aprobadas.

## Índice

- R-01 API en el mismo origen o en un subdominio propio
- R-02 Resolución de la institución, filtros de EF Core y Row-Level Security
- R-03 Sesiones, cookies y protección contra CSRF
- R-04 ASP.NET Core Identity con datos personales cifrados
- R-05 Cifrado de sobre AES-256-GCM e índices ciegos
- R-06 Contraseñas, bloqueo y códigos de un solo uso (parámetros)
- R-07 Segundo factor TOTP y restablecimientos (la recuperación con espera de 24 horas está diferida)
- R-08 Mensajería: puertos, bandeja de salida y proveedores de correo y SMS
- R-09 Logotipos en Cloudflare R2
- R-10 Caché con HybridCache y Redis
- R-11 Limitación de solicitudes
- R-12 Auditoría
- R-13 Tareas en segundo plano con Hangfire
- R-14 Orquestación con Aspire 13
- R-15 Validación, contrato de la API y frontend
- R-16 Estrategia de pruebas
- R-17 Despliegue y secretos
- R-18 Calendario institucional y zona horaria
- R-19 Superadministradores iniciales
- R-20 Observabilidad sin datos personales
- R-21 Conservación de datos
- R-22 Resumen de parámetros que la especificación dejó para el plan
- R-23 Decisiones de infraestructura en la nube (Neon y Upstash); la parte de Neon la cerró T040 y la de Upstash, T058 de `tasks.md`

---

## R-01 API en el mismo origen o en un subdominio propio

**Opciones evaluadas**

- **A**: API en `api.mesadepartesvirtual.win`, consumida con CORS desde cada `institucion.mesadepartesvirtual.win`.
- **B**: API servida en el mismo origen de cada institución (`institucion.mesadepartesvirtual.win/api`). El Worker de Cloudflare reenvía las rutas `/api/*` al backend en Azure Container Apps.

| Criterio | A: `api.` con CORS | B: mismo origen vía Worker |
|----------|-------------------|----------------------------|
| Sesiones que no se trasladan entre subdominios (clarificación 3) | Exige cookie con `Domain=.mesadepartesvirtual.win` (compartida por todos los subdominios, contradice la clarificación) o cookie propia de `api.` más un parámetro de institución en cada llamada | La cookie es `__Host-` (sin atributo `Domain`): queda atada al subdominio exacto. Un subdominio nuevo nunca recibe la sesión del anterior |
| Aislamiento entre instituciones | La institución llega como encabezado o ruta controlados por el cliente: un error permite pedir datos de otra | La institución sale del `Host` que fija el Worker; el cliente no la elige |
| CORS y verificaciones previas | Necesarias; más superficie de configuración y errores | Ninguna: no hay llamadas entre orígenes |
| CSRF | `SameSite=None` si hay orígenes distintos (más débil) | `SameSite=Strict` posible |
| Latencia y puntos de fallo | Una llamada directa al backend | Un salto extra por el Worker; el Worker pasa a ser dependencia crítica |
| Complejidad operativa | DNS y certificado de `api.` | Reglas de enrutamiento del Worker y cierre del origen para que solo el Worker llegue al backend |

**Decisión: opción B (mismo origen).**

**Justificación**: es la única opción que cumple por construcción que las sesiones no se trasladan entre subdominios, incluida la futura corrección del subdominio (FR-042, diferida): al cambiar de subdominio el navegador no envía la cookie y la persona inicia sesión otra vez. Además elimina CORS y permite `SameSite=Strict`. El costo (un salto por el Worker) es aceptable para la carga prevista.

**Condiciones de la decisión**

1. El Worker agrega `X-Forwarded-Host` (subdominio original) y un encabezado de autenticación hacia el origen (secreto compartido rotable guardado en Key Vault y en los secretos del Worker). El backend rechaza toda solicitud sin ese secreto, con comparación de tiempo constante, y rechaza `Host` o `X-Forwarded-Host` ajenos al dominio de la plataforma.
2. El backend no es accesible desde Internet sin pasar por el Worker (restricción de ingreso en Container Apps al rango de Cloudflare más el secreto). **Enmienda 24 (P156)**: en Render no se puede restringir el ingreso por IP; queda el secreto de origen (R-227 del módulo 2).
3. El Worker envía la IP original en `CF-Connecting-IP`; el backend solo la confía si el secreto es válido. **Enmienda 24 (P156)**: Cloudflare sobrescribe `CF-Connecting-IP` en subsolicitudes entre zonas, así que el Worker la envía en `X-Visitor-IP` y la API la toma solo con el secreto válido (R-227 del módulo 2, T453 y T454).
4. *(Diferido, FR-042)* El Worker resolverá las redirecciones permanentes del subdominio anterior con la respuesta del backend (`/api/institucion/actual` devolvería `redirigirA`) usando `308`. En esta entrega el Worker no redirige.
5. Los logotipos se sirven desde `static.mesadepartesvirtual.win` (subdominio reservado, dominio personalizado del bucket de R2). Las páginas declaran `img-src 'self' blob: https://static.mesadepartesvirtual.win`. El esquema `blob:` se permite solo en `img-src` (P051) y únicamente para la vista previa del logotipo que la persona acaba de elegir en la pantalla 8 y en la edición de la institución: son direcciones creadas por la propia página con `URL.createObjectURL` y no cargan nada de otro origen. No se permite en ninguna otra directiva (`script-src`, `connect-src`, etc.) ni `data:`.

**Alternativa descartada**: A con cookie compartida entre subdominios. Rompe la clarificación 3 y haría que una vulnerabilidad en una institución afecte a todas.

---

## R-02 Resolución de la institución, filtros de EF Core y Row-Level Security

**Decisión**

1. **Middleware de resolución** (primero en la canalización, antes de autenticación): lee `X-Forwarded-Host`, extrae el subdominio y lo resuelve con el servicio `IResolutorDeInstitucion`.
   - `admin` → contexto **plataforma** (solo superadministradores).
   - Subdominio vigente de una institución activa → contexto **institución** con su `institucion_id`.
   - *(Diferido, FR-042)* Subdominio anterior (histórico) → respuesta de redirección permanente hacia el vigente. En esta entrega no hay historial de subdominios.
   - Subdominio desconocido → `404` con código `institucion_no_encontrada`.
   - Institución desactivada → `403` con código `institucion_no_disponible`, sin permitir iniciar sesión, registrarse ni consultar datos (FR-005).
   - Los demás nombres reservados (`www`, `api`, `app`, `mail`, `static`, `status`) no resuelven institución.
2. **Contexto de tenant** (`IContextoDeInstitucion`, con ámbito de solicitud): guarda `institucion_id` o el modo plataforma. Es la única fuente del identificador de institución en todo el backend.
3. **Filtros globales de EF Core**: todas las entidades con `institucion_id` tienen un filtro `e.InstitucionId == contexto.InstitucionId`. Los modelos las marcan con una interfaz `IPerteneceAInstitucion`; una prueba de arquitectura verifica que ninguna entidad con `institucion_id` quede sin filtro. `IgnoreQueryFilters()` está prohibido fuera de una lista corta y revisada (migraciones, trabajos de limpieza), verificado con NetArchTest y revisión.
4. **Row-Level Security (RLS)** de PostgreSQL como segunda capa independiente:
   - La aplicación se conecta con un rol sin atributo `BYPASSRLS` y sin ser dueño de las tablas (`mpv_app`). Las migraciones usan otro rol (`mpv_migrador`).
   - Todas las tablas con `institucion_id` tienen `ENABLE` y `FORCE ROW LEVEL SECURITY` y una política `USING (institucion_id = current_setting('app.institucion_id', true)::uuid)` con la misma condición en `WITH CHECK`.
   - Si la variable no está definida o vacía, la política no devuelve filas (falla cerrada).
5. **Variable de sesión por conexión**: un `DbConnectionInterceptor` de EF Core ejecuta `SELECT set_config('app.institucion_id', @id, false)` y `set_config('app.contexto', 'institucion'|'plataforma', false)` al abrir la conexión, con parámetros (nunca concatenados). Al devolver la conexión al grupo, Npgsql reinicia el estado de sesión (`RESET ALL`/`DISCARD ALL` por defecto); la configuración `No Reset On Close` queda prohibida y se verifica con una prueba de integración que comprueba que la variable no sobrevive entre solicitudes.
6. **Contexto plataforma** (superadministrador): no puede leer filas de tablas de institución. Solo accede a:
   - `instituciones` (políticas específicas que permiten el contexto plataforma; en esta entrega el subdominio es una columna única de `instituciones`).
   - Filas de `usuarios` con `institucion_id IS NULL` (los propios superadministradores).
   - `auditoria` (solo columnas sin datos personales, vía vista).
   - Dos funciones `SECURITY DEFINER` con alcance mínimo: `invitar_primer_administrador(...)` (crea la invitación con nombres y correo ya cifrados, sin leer ninguna otra cosa) y `restablecer_segundo_factor_de_administrador(usuario_id, motivo)` (borra solo la clave del autenticador y los códigos de recuperación de un usuario con rol administrador de la institución y escribe la auditoría). Ninguna devuelve datos personales.
   - Esto cumple FR-026 y FR-040: el superadministrador actúa sin ver datos de la institución.
7. **Resolución previa a conocer la institución**: la búsqueda del subdominio ocurre antes de existir contexto. Se hace con la función `SECURITY DEFINER` `resolver_subdominio(texto)` que devuelve solo `institucion_id`, `estado`, `es_vigente` y `subdominio_vigente`.
8. **Trabajos en segundo plano**: cada trabajo recibe el `institucion_id` y establece el contexto explícitamente antes de abrir la conexión; un trabajo sin contexto falla.

**Justificación**: el principio II exige dos capas verificadas con pruebas. Los filtros evitan olvidos en consultas normales; RLS protege aun si alguien escribe SQL directo o desactiva un filtro.

**Alternativas descartadas**

- Una base de datos o un esquema por institución: aislamiento fuerte pero costo operativo y de migraciones alto para decenas de instituciones; no necesario con RLS.
- Variable de sesión solo por transacción (`SET LOCAL`): obliga a envolver cada solicitud en una transacción; se evaluará si la prueba de reinicio del grupo de conexiones falla.

---

## R-03 Sesiones, cookies y protección contra CSRF

**Decisión**

- **Sesión de servidor opaca**: cookie `__Host-mpv_sesion` (`HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/`, sin `Domain`) con un identificador aleatorio de 256 bits. La sesión vive en la tabla `sesiones` (PostgreSQL) y se valida con HybridCache (L1 en memoria con TTL de 30 s, L2 Redis). El backend no guarda estado de sesión en memoria propia: cualquier réplica atiende cualquier solicitud (principio VI).
- **Revocación**: cambiar la contraseña, restablecer el segundo factor, dar de baja a una persona o desactivar la institución marca como revocadas las sesiones correspondientes e invalida su caché por etiqueta (`sesion:usuario:{id}`). Así se cumple FR-045 (cerrar las demás sesiones) y el caso límite de institución desactivada con sesiones activas.
- **Doble paso de inicio de sesión**: la contraseña correcta crea una sesión en estado `pendiente_segundo_factor` que solo permite completar ese paso; pasa a `activa` al validar el código. El personal y los superadministradores sin segundo factor configurado reciben una sesión `pendiente_configurar_segundo_factor` que solo permite configurarlo (FR-022, FR-043).
- **Aislamiento entre instituciones**: la sesión guarda el `institucion_id`; el middleware rechaza si no coincide con el contexto resuelto del `Host`. La cookie `__Host-` nunca viaja a otro subdominio (R-01).
- **Vigencias** (resuelven lo diferido en la especificación): administrado, inactividad 30 minutos y duración máxima 12 horas; personal, inactividad 20 minutos y duración máxima 8 horas; superadministrador, inactividad 15 minutos y duración máxima 8 horas.
- **Tokens de un solo uso**: nunca en la ruta ni en la consulta; los enlaces de correo y SMS los llevan en el fragmento de la URL y la interfaz los envía en el cuerpo (ver "Enlaces con token" en `plan.md`). Páginas con `Referrer-Policy: no-referrer`.
- **CSRF**: `SameSite=Strict` más un encabezado obligatorio `X-Requested-With: mpv` en solicitudes que modifican datos y verificación del encabezado `Origin`/`Sec-Fetch-Site` (debe ser `same-origin`). Se descarta el token antifalsificación por formulario porque la interfaz es una aplicación de una sola página.

**Alternativas descartadas**: JWT en cabecera (difícil de revocar y la cookie `HttpOnly` es más segura para el navegador); cookie de autenticación cifrada de ASP.NET sin tabla de sesiones (la revocación masiva exige validar contra un almacén de todos modos).

---

## R-04 ASP.NET Core Identity con datos personales cifrados

**Problema**: Identity guarda `UserName`, `Email` y `PhoneNumber` en claro y busca por `NormalizedUserName` y `NormalizedEmail`. La constitución (principio III) y FR-034 exigen cifrar los datos personales.

**Decisión**

*(Enmienda del plan P016, tras la prueba de concepto de T026: la decisión original, activar `Stores.ProtectPersonalData` con un `ILookupProtector`, se descartó; ver "Resultado de la prueba de concepto". Se aplica la variante de la contingencia prevista, con un almacén propio sobre los componentes de Identity.)*

- **Alcance de Identity**: se usa solo para contraseña (`PasswordHasher<TUsuario>`), bloqueo, TOTP (proveedor `Authenticator`) y códigos de recuperación. **No se activa `Stores.ProtectPersonalData` ni se registra ningún `ILookupProtector` ni `IPersonalDataProtector`.**
- **Nombre de usuario**: `UserName` y `NormalizedUserName` guardan el **índice ciego HMAC-SHA256 del DNI** (solo dígitos), codificado en base64url sin relleno para ser un nombre de usuario válido. Son una sola columna, `dni_idx`: `UserName` es una propiedad calculada sobre `NormalizedUserName`, ignorada por EF Core. `ILookupNormalizer` no transforma el valor: el índice se calcula antes de llamar a Identity. El índice usa la **clave de índice de la institución** del contexto (no hay clave global: el mismo DNI produce índices distintos en instituciones distintas) y la plataforma usa la suya.
- **Correo y celular**: `Email`, `PhoneNumber` y sus confirmaciones de Identity no se usan, quedan nulos y no tienen columna. El correo, el celular, los nombres y el DNI viven en columnas propias **[C]** cifradas con AES-256-GCM y datos asociados completos `institucion|tabla|columna|fila` (R-05, sin cambios). El identificador de la fila (UUID v7) lo genera la aplicación antes de guardar, porque el cifrado lo necesita. El correo es único por institución mediante `correo_idx`. El envío de correos y SMS lo hace nuestro sistema de mensajería, no Identity.
- **Mecanismo de cifrado en EF Core**: interceptores de `SaveChanges` y de materialización, **registrados como singleton** (EF Core crea un proveedor interno por cada instancia distinta y uno con ámbito de solicitud agota el límite), que toman el protector y la institución del `DbContext` en uso. Un convertidor de valor no sirve: no conoce la fila.
- **Índices únicos**: se elimina el índice único global de Identity sobre el nombre de usuario normalizado y se reemplaza por uno compuesto `(institucion_id, dni_idx)` con la condición `institucion_id IS NOT NULL`; igual para `(institucion_id, correo_idx)` (FR-010, FR-038). Como PostgreSQL trata los nulos como distintos, el superadministrador (`institucion_id` nulo) usa índices únicos parciales propios (`WHERE institucion_id IS NULL`); `NULLS NOT DISTINCT` exige PostgreSQL 15 o superior y no se usa.
- **Clave del autenticador TOTP**: columna `clave_autenticador`, cifrada con datos asociados completos (el almacén propio sustituye el guardado en la tabla de tokens).
- **Reuso del TOTP** (enmienda P018): Identity no impide aceptar dos veces el mismo código dentro de su ventana. Se guarda por usuario el último paso de tiempo TOTP aceptado (`ultimo_paso_totp`) y se rechaza cualquier código de ese paso o de uno anterior; la actualización del paso es condicional (`UPDATE ... WHERE ultimo_paso_totp < @paso`) para que dos solicitudes simultáneas con el mismo código no lo acepten ambas. Requisito explícito de T063, con su prueba.
- **Códigos de recuperación** (enmienda P018): 10 códigos propios de 16 caracteres en base32 (unos 80 bits, con un guion en medio para legibilidad) generados con `RandomNumberGenerator`, en lugar de los de 8 hexadecimales de Identity (unos 32 bits), que serían fáciles de adivinar si se filtrara la clave de índice. Se guardan como **índice HMAC** (por usuario e institución), nunca cifrados: solo se comparan y no se leen de vuelta; son de un solo uso y se muestran una única vez al generarlos. La entrada se normaliza (mayúsculas, sin guion ni espacios) antes de calcular el índice. **Al usar un código de recuperación (P027)**: el código se consume, el segundo factor queda desactivado (hay que configurarlo de nuevo), la sesión actual pasa a `pendiente_configurar` y **se revocan todas las demás sesiones del usuario**, porque quien lo usa perdió su dispositivo y pudo ser un intruso; queda en la auditoría. Implementación en T063.
- **Falla cerrado**: si no hay institución fijada ni un ámbito de plataforma declarado de forma explícita, cualquier cifrado, descifrado o cálculo de índice lanza `InvalidOperationException`; nunca se usa la clave de plataforma por defecto.
- **Consecuencia para los listados**: las columnas cifradas no se pueden filtrar ni ordenar en la base de datos (solo se buscan por igualdad de su índice); los listados con nombres o correos se ordenan en memoria, tras descifrar.
- Contraseñas con `PasswordHasher<TUsuario>` de Identity (principio III). Política y bloqueo en R-06 (hay que desactivar las reglas de composición por defecto). Recuperación de contraseña con `GeneratePasswordResetTokenAsync` y `DataProtectorTokenProvider`, entregada por nuestra mensajería; las claves de Data Protection se guardan en PostgreSQL protegidas con la clave de Key Vault.
- Los usuarios con `institucion_id` distinto no comparten tablas lógicas de Identity: toda consulta pasa por los filtros y RLS de R-02.

**Riesgo**: es la parte técnicamente más delicada del módulo. Se mitigó con una tarea inicial de prueba de concepto (T026) antes de construir el resto.

**Alternativas descartadas**: cifrado transparente de disco o de base de datos como única medida (no protege frente a lectura con credenciales de base de datos y no cumple el cifrado por campo de la especificación); no usar Identity y escribir todo (mayor riesgo de errores de seguridad); **`Stores.ProtectPersonalData` con `ILookupProtector`** (descartada por la prueba de concepto: `UserManager` vuelve a cifrar los valores normalizados y busca cifrando el valor buscado, lo que exige cifrado determinista, descartado en R-05; el protector no recibe tabla, columna ni fila, por lo que los datos asociados quedarían reducidos a la institución; y sus convertidores quedan atados al protector de la primera solicitud por la caché del modelo).

### Resultado de la prueba de concepto (T026) y puerta de decisión (T027)

**Primera prueba (descartada)**: con `Stores.ProtectPersonalData` y un `ILookupProtector` los criterios básicos se cumplían, pero con tres hallazgos que la hacían inviable sin debilitar R-05: (1) `UserManager` vuelve a pasar los valores normalizados por el protector y busca cifrando el valor buscado, lo que exige cifrado determinista; (2) el protector y el normalizador no reciben tabla, columna ni fila, así que los datos asociados quedaban reducidos a la institución; (3) la caché del modelo de EF Core fija los convertidores al protector de la primera solicitud. La solución de (1) (un prefijo en el índice ciego que el protector dejaba pasar sin cifrar) se rechazó. Se rehízo la prueba con el diseño de la decisión de arriba.

**Entorno de la prueba definitiva**: PostgreSQL 18 real en contenedor (Testcontainers), Identity y EF Core 10.0.15, Npgsql 10.0.4, clave maestra aleatoria generada en cada ejecución y mantenida solo en memoria (nunca en archivos, configuración ni repositorio). Código provisional en `src/MesaPartes.Infrastructure/Identidad/`; pruebas en `tests/MesaPartes.Api.IntegrationTests/PocIdentidad/PocIdentidadTests.cs` (13 pruebas, todas correctas).

| Criterio | Resultado | Evidencia |
|----------|-----------|-----------|
| Alta con DNI como nombre de usuario y campos cifrados (FR-007, FR-034) | Cumple | `El_alta_guarda_datos_cifrados_sin_columnas_de_identity...`: la lectura cruda no contiene DNI, correo, celular ni nombres en claro; no existen las columnas `UserName`, `Email`, `NormalizedEmail` ni `PhoneNumber`; el identificador es UUID v7; la lectura descifra |
| Búsqueda por DNI y por correo con clave de índice por institución (FR-010, FR-011) | Cumple | `La_busqueda_por_dni_y_por_correo_usa_la_clave_de_cada_institucion...`: el mismo DNI produce índices distintos en dos instituciones; un DNI de A no se encuentra desde B |
| El mismo DNI en dos instituciones, no dos veces en la misma (FR-011) | Cumple | `El_mismo_dni_se_registra_en_dos_instituciones_pero_no_dos_veces_en_la_misma`: Identity lo rechaza y, sin validador, el índice `ux_usuarios_institucion_dni` también; no queda índice único global (`UserNameIndex`) |
| Correo único por institución (FR-038) | Cumple | `Un_correo_repetido_en_la_misma_institucion...`: índice `ux_usuarios_institucion_correo` |
| `institucion_id` nulo (FR-044) | Cumple | `Las_cuentas_de_plataforma_requieren_el_ambito_explicito...`: índice parcial `ux_usuarios_plataforma_dni`; clave de índice propia de la plataforma |
| Aislamiento criptográfico (FR-033) | Cumple | Un valor copiado a otra institución, a otra fila de la misma institución o a otra columna de la misma fila no descifra (`CryptographicException`); la fila original sigue descifrando |
| Falla cerrado | Cumple | `Sin_institucion_fijada_ni_ambito_de_plataforma_todo_falla_cerrado`: índice, cifrado, lectura y guardado lanzan `InvalidOperationException` y no se escribe nada |
| Contraseña con `PasswordHasher` y bloqueo tras 5 intentos durante 15 minutos (FR-018, FR-020) | Cumple | `La_contrasena_se_verifica...`, `Cinco_intentos_fallidos_bloquean...` |
| TOTP con clave cifrada y datos asociados completos (FR-023, FR-038) | Cumple | `El_totp_usa_una_clave_cifrada...`: la clave no es legible en `clave_autenticador`, no se guarda en la tabla de tokens y solo descifra con la fila, la columna y la tabla exactas |
| Códigos de recuperación de un solo uso, sin códigos legibles ni descifrables en la base (FR-023) | Cumple | `Los_codigos_de_recuperacion_son_de_un_solo_uso...`: el segundo canje falla; los valores almacenados no contienen ningún código, son índices HMAC de 32 bytes y no se pueden descifrar |

**Mediciones** (equipo de desarrollo, contenedor local, una sola ejecución; son orientativas): alta de usuario completa (hash, cifrado e inserción) de 155 a 187 ms en tres ejecuciones; verificación de contraseña de 70 a 87 ms; búsqueda por DNI con descifrado de 1,9 a 2,1 ms de promedio en 25 búsquedas.

**Hallazgos de implementación** (no cambian el diseño; pasan a las tareas indicadas)
1. Los interceptores de EF Core deben ser singleton (T043); con ámbito de solicitud EF Core agota su límite de proveedores internos. El `DbContext` recibe el protector y lo expone a los interceptores.
2. El `RedeemCodeAsync` base de Identity vuelve a llamar a `ReplaceCodesAsync`; al sobrescribir este último hay que reimplementar el canje, o los códigos restantes se transforman dos veces (T035).
3. El nombre de usuario en base64url exige permitir `-` y `_` en `AllowedUserNameCharacters` y un normalizador que no cambie mayúsculas (T035, T063).
4. Identity exige por defecto mayúscula, dígito y símbolo: se desactivan para cumplir R-06 (T063). Los proveedores de tokens necesitan Data Protection con claves persistidas.
5. `Ignore` de `UserName`, `Email` y `PhoneNumber` en el modelo y `UserName` calculado sobre `NormalizedUserName` funcionan con Identity (T035).
6. El cifrado de campos es del `UserStore` propio y de los interceptores; los índices del correo (`correo_idx`) se calculan al crear el usuario (T043 los pasará al interceptor).

**Decisión**: continuar con Identity en el alcance indicado arriba, sin `Stores.ProtectPersonalData`. R-05 no cambia.

**Estado de T027**: aprobada por la persona responsable con las condiciones de P018: el criterio 9 se verifica en T068 y T133; el criterio 10, en la prueba de rendimiento con k6 (T132, con 10 000 usuarios); el rechazo del reuso de TOTP y los códigos de recuperación propios son requisitos de T063 (con `ultimo_paso_totp` en T035). T035 en adelante pueden comenzar.

---

## R-05 Cifrado de sobre AES-256-GCM e índices ciegos

**Decisión**

- **Jerarquía de claves**: una clave maestra (KEK) en Azure Key Vault (clave RSA o AES gestionada, operaciones `wrapKey`/`unwrapKey`); una clave de datos (DEK) AES-256 **por institución**, generada al registrar la institución, guardada cifrada ("envuelta") en la tabla `claves_institucion` con clave primaria `(institucion_id, version)` y una sola versión activa por institución (las versiones anteriores se conservan para descifrar datos antiguos tras una rotación); una clave de índice HMAC de 256 bits por institución, guardada también envuelta.
- **Cifrado de campo**: AES-256-GCM con nonce aleatorio de 96 bits por valor, y datos asociados autenticados (AAD) = `institucion_id|tabla|columna|id_fila`, de modo que un valor copiado a otra fila o institución no descifra. Formato del valor almacenado: `versión | id_de_clave | nonce | texto_cifrado | etiqueta` en `bytea`.
- **Descifrado**: el servicio `IProtectorDeDatos` obtiene la DEK de la institución desde un caché **solo en memoria** con TTL corto (por ejemplo 10 minutos); las DEK nunca se guardan en Redis ni en registros.
- **Índice ciego**: `HMAC-SHA256(clave_de_índice_de_la_institución, valor_normalizado)` para DNI y correo; permite búsqueda exacta y unicidad por institución sin descifrar. Normalización: DNI solo dígitos, correo en minúsculas sin espacios.
- **Rotación**: cada valor lleva el identificador de versión de su DEK; rotar la KEK solo vuelve a envolver las DEK; rotar una DEK se hace con un trabajo de recifrado por lotes (fuera del alcance del módulo 1, pero el formato lo permite).
- **Desarrollo y pruebas**: la KEK sale de User Secrets (clave local de 256 bits) detrás del mismo puerto `IProveedorDeClaves`; producción usa Key Vault con identidad administrada. Nunca hay claves en el código ni en el repositorio. **Enmienda 24 (P156)**: mientras la API corra en Render, la KEK sale de la variable de entorno secreta `Cifrado__ClaveMaestra` con `Cifrado:Proveedor = VariableDeEntorno` (desviación aprobada del principio III; R-227 del módulo 2).
- **Claves de plataforma (P023)**: los superadministradores (`usuarios.institucion_id` nulo) y los mensajes de plataforma no tienen institución, y `claves_institucion` exige una (clave foránea a `instituciones`). Sus claves no se guardan en esa tabla: se **derivan** de la clave de plataforma con **HKDF-SHA256** (RFC 5869), sal vacía y una etiqueta de contexto distinta para cada uso: `mesapartes|plataforma|datos` para la clave de cifrado de campo (AES-256) y `mesapartes|plataforma|indice` para la clave del índice ciego (HMAC-SHA256), ambas de 256 bits. Las etiquetas distintas garantizan que la clave de cifrado y la del índice no coincidan, y ninguna coincide con la de una institución, que son aleatorias e independientes. El ámbito de plataforma solo se usa cuando se declara de forma explícita (`IContextoDeInstitucion.EsPlataforma`); sin él se falla cerrado y nunca se usa la clave de plataforma por defecto. La versión de la clave de datos de plataforma es siempre 1.
  - **Desarrollo y pruebas** (`EnvolturaLocalDeClaveMaestra`): la entrada de HKDF es la clave maestra local (`Cifrado:ClaveMaestraLocal`). Rotarla cambia las claves de plataforma y deja ilegibles los datos de plataforma ya guardados; en desarrollo se acepta (se borran y se vuelven a crear los datos de prueba).
  - **Rotación de la clave maestra en producción y T047**: con Key Vault la KEK es una clave RSA que solo envuelve y desenvuelve; no entrega material para HKDF, y si se derivara de la KEK, rotarla invalidaría los datos de plataforma. Por eso T047 guardará una **semilla de plataforma** aleatoria de 256 bits envuelta con la KEK (en un secreto de Key Vault, `plataforma-semilla-envuelta`), la desenvolverá al arrancar con la identidad administrada y la usará como entrada de HKDF con las mismas etiquetas. Rotar la KEK solo vuelve a envolver la semilla, y las claves de plataforma y los datos cifrados con ellas no cambian. La semilla se genera **una sola vez** con el modo de línea de comandos `--generar-semilla-de-plataforma` (P039), que imprime la semilla envuelta para que la persona responsable la guarde en el secreto con `az keyvault secret set`; el backend solo la lee (*Secrets User*) y nunca crea secretos. Rotar la propia semilla exigirá un trabajo de recifrado de los datos de plataforma (fuera del alcance del módulo 1), igual que rotar una DEK de institución.
- **Campos cifrados**: DNI, nombres, correo, celular, clave del autenticador, códigos de recuperación, destinatario y parámetros de mensajes salientes, y el dato anterior de una corrección de identidad. **No cifrados** (no son datos personales de personas): nombre, tipo, subdominio y color de la institución, nombres de áreas, horarios y días inhábiles.

**Alternativas descartadas**: cifrado determinista (permite búsqueda pero filtra igualdad entre filas); una sola DEK global (una fuga afecta a todas las instituciones); usar Key Vault para cada cifrado de campo (latencia y costo).

---

## R-06 Contraseñas, bloqueo y códigos de un solo uso (parámetros)

La especificación dejó estos valores para el plan. Se proponen los siguientes, apoyados en los prototipos aprobados (contraseña de 12 caracteres como mínimo, códigos de 6 dígitos con vigencia de 10 minutos, enlace de recuperación válido por 30 minutos, reenvío tras 45 segundos):

| Parámetro | Valor propuesto |
|-----------|-----------------|
| Contraseña | Mínimo 12 caracteres, máximo 128, sin reglas de composición; rechazar contraseñas de una lista de contraseñas comunes y las que contienen el DNI. Se admiten frases |
| Bloqueo de cuenta | 5 intentos fallidos consecutivos; bloqueo de 15 minutos; el bloqueo se reinicia al iniciar sesión correctamente. El mensaje de error no revela si el DNI existe |
| Código de verificación (correo, SMS y cambio de contacto) | 6 dígitos, generado con generador criptográfico, guardado como hash, vigencia 10 minutos, máximo 5 intentos, un solo uso, el nuevo invalida el anterior |
| Reenvío de códigos | Espera de 45 segundos entre reenvíos; máximo 5 reenvíos por hora por destino |
| Enlace de recuperación de contraseña | Vigencia 30 minutos, un solo uso, respuesta idéntica exista o no el correo (FR-019) |
| Invitación de personal | Vigencia 72 horas, un solo uso; se puede reenviar |
| Registro pendiente | Se elimina a la hora si no se verifica |
| Códigos de recuperación del segundo factor | 10 códigos de un solo uso, propios, de 16 caracteres en base32 (unos 80 bits) con un guion en medio, guardados como HMAC (R-04) |

Los valores viven en configuración (`SeguridadOptions`) y se cubren con pruebas unitarias; cambiarlos no exige cambiar el código.

---

## R-07 Segundo factor TOTP y restablecimientos (la recuperación con espera de 24 horas está diferida)

**Decisión**

- **TOTP** (aplicación autenticadora) con el proveedor de Identity; códigos de 6 dígitos de 30 segundos con tolerancia de una ventana; el código ya usado no se acepta de nuevo en la misma ventana. El correo y el SMS no son segundo factor (FR-023).
- **Configuración**: el servidor genera la clave, devuelve el URI `otpauth://` para el código QR y la clave en texto para ingreso manual; el factor queda activo solo al confirmar un código válido; en ese momento se entregan los 10 códigos de recuperación (se muestran una sola vez).
- **Obligatoriedad**: personal (FR-022) y superadministrador (FR-043) no pueden usar ninguna función hasta configurarlo. Si una cuenta tiene perfil de personal, el segundo factor es obligatorio también al usar el perfil de administrado.
- **DIFERIDO (enmienda 3) — recuperación por autoservicio del administrado** (parte de FR-023). El diseño queda documentado para una fase posterior; no se implementa en esta entrega:
  1. La persona informa DNI y contraseña actual; el sistema envía un código a su correo verificado y otro a su celular verificado.
  2. Con ambos códigos válidos, se crea una fila en `recuperaciones_segundo_factor` con `ejecutar_despues_de = ahora + 24 h`, se envían alertas por correo y SMS con un enlace de cancelación de un solo uso, y se programa un trabajo de Hangfire con retraso de 24 horas. Se envían recordatorios por correo y SMS a las 12 horas y a la hora previa al vencimiento.
  3. Durante la espera, la persona puede cancelar desde el enlace; la cancelación anula el trabajo y queda en la auditoría. El segundo factor sigue activo durante toda la espera.
  4. Al cumplirse el plazo, el trabajo revisa que la solicitud siga pendiente, desactiva el segundo factor, revoca las sesiones y avisa por correo y SMS. La persona inicia sesión con su contraseña y se le invita a configurar el factor de nuevo.
  5. Una nueva solicitud mientras hay una pendiente no se acepta; se informa el estado.
- **Recuperación del personal** (en esta entrega): la hace el administrador de la institución. **Recuperación del administrador de la institución** (en esta entrega): la hace el superadministrador mediante la función `SECURITY DEFINER` de R-02. **Recuperación de un administrado** y **recuperación del superadministrador por otro superadministrador**: diferidas; los dos superadministradores iniciales se crean en la configuración inicial y el sistema impide, con una restricción de datos, dejar menos de dos superadministradores activos (FR-044 parcial).
- **Administrado sin aplicación ni códigos de recuperación**: el administrador de la institución puede restablecerle el segundo factor, ante solicitud de la persona y con registro en la auditoría, con el mismo endpoint y la misma tarea del personal. La persona se localiza con una búsqueda por DNI exacto cuyo DNI viaja en el cuerpo de una solicitud POST (nunca en la ruta ni en la consulta), con límite de solicitudes y auditoría, solo para el administrador de la institución y solo con ese fin.

---

## R-08 Mensajería: puertos, bandeja de salida y proveedores de correo y SMS

**Decisión de diseño**

- Puertos en Application: `IEnviadorDeCorreo` e `IEnviadorDeSms`. Adaptadores reales en Infrastructure y **adaptadores falsos** para desarrollo y pruebas que guardan el mensaje en memoria o en una tabla de desarrollo y lo exponen en un endpoint solo de `Development` (para que las pruebas lean códigos de verificación sin proveedor).
- **Patrón de bandeja de salida (outbox)**: el caso de uso escribe el mensaje en `mensajes_salientes` (destinatario y parámetros cifrados) dentro de la misma transacción del cambio de negocio; un trabajo de Hangfire lo envía con reintentos y retroceso exponencial. Los argumentos de Hangfire llevan solo el identificador del mensaje, nunca datos personales (FR-035).
- `Microsoft.Extensions.Http.Resilience` en los clientes HTTP de los adaptadores: tiempo de espera, reintentos con *jitter* y cortacircuitos. **Enmienda 25 del módulo 2 (P157, R-228 del módulo 2)**: los envíos son `POST` y el cliente no los reintenta; el único reintento es el de la bandeja de salida, para no duplicar un mensaje aceptado. Se conservan el tiempo de espera y el cortacircuitos.
- Plantillas de mensajes en español dentro de Application (texto sin datos personales innecesarios; los códigos se envían una vez y se guardan como hash).

**Decisión de proveedores** (propuesta, a confirmar con cotización antes de contratar)

| Canal | Propuesta | Alternativas |
|-------|-----------|--------------|
| SMS | **Twilio**, en **cuenta de prueba** mientras dure el desarrollo (**P069**): solo envía a números verificados en la cuenta, lo que basta para probar y demostrar. Su guía de Perú documenta cobertura del código +51 y uso de remitente alfanumérico; no hay SMS bidireccional en Perú, lo que no se necesita porque los códigos y alertas son de una sola vía. Pasar a una cuenta de pago (cualquier destinatario) es una decisión previa a producción | Plivo (cobertura móvil en Perú), Infobip |
| Correo transaccional | **Resend** (**P069**, reemplaza a Azure Communication Services Email): plan gratuito, API HTTP sencilla y dominio propio `mesadepartesvirtual.win` verificado con registros DNS (SPF y DKIM) en Cloudflare. Se descarta Azure Communication Services Email porque exige crear dos recursos en Azure y su dominio administrado limita las pruebas; el resto del backend sigue en Azure, pero el correo no depende de ello porque está detrás del puerto `IEnviadorDeCorreo` | Amazon SES, Azure Communication Services Email |

**Diferido (P069)**: la contratación e implementación de los proveedores reales (T099 a T102) pasa a la fase de despliegue. Mientras tanto, el desarrollo y las pruebas usan el buzón de desarrollo (adaptadores falsos); los SMS reales siguen siendo requisito de validez de la notificación (Ley 31736) antes de publicar. **Enmienda 25 del módulo 2 (P157)**: T099 a T102 se hacen para el despliegue en Render, con Resend y Twilio llamados por HTTP sin SDK, el remitente en `mesadepartesvirtual.win`, el celular en E.164 (`+51`) y las credenciales de la plataforma en variables de entorno secretas de Render (R-228 del módulo 2). **Enmienda 26 del módulo 2 (P158, R-229)**: el remitente queda en el subdominio verificado `correo.mesadepartesvirtual.win` y, como la cuenta de prueba de Twilio no permite *Messaging Services*, el SMS puede salir de un número `From` en E.164.

**Verificaciones pendientes antes de contratar** (la búsqueda realizada no dio cifras oficiales confiables): tarifas por SMS a Perú y condiciones de remitente alfanumérico en Twilio; límites del plan gratuito de Resend (envíos diarios y mensuales) frente al volumen esperado. Como el proveedor está detrás de un puerto, cambiarlo solo implica un adaptador nuevo; el riesgo se limita a una tarea.

**Fuentes consultadas**: [guía de SMS para Perú de Twilio](https://www.twilio.com/en-us/guidelines/pe/sms), [cobertura de Plivo en Perú](https://www.plivo.com/sms/coverage/pe/), [Infobip con Azure Communication Services](https://www.infobip.com/news/infobip-microsoft-azure), [comparación de correo transaccional](https://www.courier.com/integrations/compare/amazon-ses-vs-resend).

**Alternativa descartada**: enviar directamente desde el caso de uso sin bandeja de salida (pierde mensajes si el proveedor falla y mezcla fallos externos con la transacción).

---

## R-09 Logotipos en Cloudflare R2

**Decisión**

- Almacén `IAlmacenDeLogotipos` (puerto) con adaptador de R2 por la API compatible con S3 (SDK de AWS S3 para .NET), con credenciales en Key Vault y User Secrets.
- Clave de objeto: `instituciones/{institucion_id}/logotipo/{sha256}.{ext}`; el nombre contiene el hash del contenido, así que cada logotipo nuevo tiene URL nueva y se evita invalidar cachés.
- **Validación** (FR-006, FR-047; enmienda P024): solo **PNG, JPEG o WebP**, máximo 1 MB. El formato se decide por la **firma de bytes** (PNG `89 50 4E 47 0D 0A 1A 0A`; JPEG `FF D8 FF`; WebP `RIFF` + tamaño + `WEBP`), nunca por la extensión ni por el `Content-Type` declarado. Las dimensiones se leen del encabezado sin paquetes nuevos (PNG: bloque `IHDR`; JPEG: marcador `SOFn`; WebP: bloque `VP8 `, `VP8L` o `VP8X`) y deben ser de como máximo 1024 × 1024 con proporción cuadrada o casi cuadrada. **No se aceptan SVG**: un SVG puede contener scripts y su saneamiento es una fuente común de XSS. La clave de objeto usa la extensión que corresponde al formato detectado.
- **Servicio**: el bucket es privado; el dominio personalizado `static.mesadepartesvirtual.win` lo expone en solo lectura con `Cache-Control: public, max-age=31536000, immutable`, `X-Content-Type-Options: nosniff` y el `Content-Type` fijado por el servidor según el formato detectado (nunca el declarado por quien sube el archivo).
- El color institucional se valida en Domain: razón de contraste frente al pergamino `#F3EBDD` de al menos 4,5:1 (WCAG 2.1 AA para texto), calculada con la fórmula de luminancia relativa de WCAG; el mismo cálculo se usa en el cliente para la vista previa (la regla definitiva es la del servidor).
- Cuota por institución: un logotipo vigente; los anteriores se eliminan con un trabajo diferido tras 24 horas.

**Alternativas descartadas**: guardar el logotipo en la base de datos (aumenta el tamaño y complica el servido); aceptar JPG o WebP (no pedidos por el prototipo).

---

## R-10 Caché con HybridCache y Redis

**Qué se cachea** (con claves siempre calificadas por institución cuando corresponde):

| Elemento | Clave | TTL | Invalida |
|----------|-------|-----|----------|
| Resolución de subdominio | `sub:{subdominio}` | 60 s | Alta, desactivación, reactivación y corrección de subdominio |
| Identidad visual pública | `ident:{institucion_id}` | 5 min | Cambio de logotipo o color (FR-047) |
| Validación de sesión | `ses:{sesion_id}` | 30 s | Revocación (etiqueta por usuario) |
| DEK descifrada | Solo L1 (memoria), nunca Redis | 10 min | Rotación |
| Horario y días inhábiles | `cal:{institucion_id}` | 10 min | Cambios de configuración |

**Reglas**: nunca se cachean datos personales; toda clave de datos de institución incluye el `institucion_id`; la caída de Redis degrada al caché L1 y a la base de datos, sin interrumpir el servicio; la invalidación usa etiquetas de HybridCache.

**Prefijo por entorno (P040)**: todas las claves del nivel distribuido (también las etiquetas de invalidación de HybridCache) llevan el prefijo `mpv:{entorno}:`, donde `{entorno}` es el nombre del entorno de la aplicación (`ASPNETCORE_ENVIRONMENT`) en minúsculas y con cualquier carácter distinto de letras, dígitos, guion y guion bajo cambiado por un guion; si queda vacío, la aplicación no arranca. El prefijo anterior, `mpv:` fijo, hacía que dos entornos que compartieran un mismo Redis (por ejemplo, el de Upstash) mezclaran sus entradas: la resolución `sub:{subdominio}` guarda un identificador de institución que solo existe en la base de datos de su propio entorno, y una entrada de otro entorno (o de otra prueba) hacía fallar con claves foráneas inexistentes. El prefijo separa entornos, **no** instancias del mismo entorno: dos instancias con bases de datos distintas no deben compartir Redis (el AppHost de Aspire da uno propio a cada ejecución de desarrollo).

---

## R-11 Limitación de solicitudes

- Se usa el limitador nativo de ASP.NET Core (`RateLimiter`), con políticas por ruta y por clave: IP original e institución para inicio de sesión, registro y recuperación; usuario y destino para solicitud de códigos.
- **Aviso de diseño**: los contadores del limitador nativo viven en la memoria de cada réplica, lo que no es estado de negocio pero sí limita su eficacia con varias réplicas. Por eso los límites críticos para la seguridad (intentos de código, reenvíos por destino, bloqueo de cuenta, recuperación del segundo factor) se aplican con contadores en PostgreSQL, y el limitador nativo queda como defensa en profundidad contra ráfagas.
- Respuesta `429` con `Retry-After`. Cloudflare aporta además su protección contra abuso delante del Worker.

---

## R-12 Auditoría

- Tabla propia `auditoria`, de solo inserción: el rol `mpv_app` tiene permiso `INSERT` y `SELECT` pero no `UPDATE` ni `DELETE`.
- Columnas: identificador, `institucion_id` (nulo para eventos de plataforma), fecha y hora, actor (`usuario_id` y rol), acción (catálogo cerrado), entidad afectada (tipo e identificador), resultado, motivo (texto libre acotado), `dato_anterior_protegido` (cifrado, solo para correcciones de DNI y nombres; diferido con FR-046), huella de origen (HMAC-SHA256 truncado de la IP calculado con una clave de plataforma guardada en Key Vault; la IP en claro nunca se guarda porque puede ser dato personal, Ley 29733) e identificador de correlación.
- **Sin datos personales en claro**: no se escribe DNI, nombres, correo, celular, contraseñas ni códigos. Las entidades se referencian por identificador.
- RLS: el administrador de la institución lee la auditoría de su institución; la plataforma lee solo eventos de plataforma y, mediante vista, los eventos de institución sin el campo protegido.
- La lista de eventos cubre FR-036, FR-040, FR-044 (parcial), FR-045 y FR-048 (catálogo en `data-model.md`); los eventos de FR-041, FR-042, FR-046 y FR-047 quedan diferidos.

---

## R-13 Tareas en segundo plano con Hangfire

- Almacenamiento en PostgreSQL con el paquete `Hangfire.PostgreSql` en un esquema separado `hangfire`, con rol propio.
- Trabajos (en esta entrega): envío de mensajes, **barrido de mensajes pendientes cada 5 minutos por institución (P025: vuelve a publicar los pendientes sin trabajo con más de 10 minutos; el envío es idempotente con `FOR UPDATE SKIP LOCKED`)**, limpieza de registros pendientes y códigos vencidos y eliminación diferida de logotipos. Los trabajos de la recuperación del segundo factor con espera de 24 horas (ejecución, recordatorios y revisión) están diferidos con FR-023 parcial.
- Los argumentos de los trabajos solo contienen identificadores; el trabajo establece el contexto de institución antes de abrir la conexión (R-02).
- El panel de Hangfire no se expone públicamente: solo disponible en desarrollo y, en producción, detrás de la identidad de plataforma con segundo factor, o desactivado.
- Los trabajos son idempotentes (se reintentan sin repetir efectos).

---

## R-14 Orquestación con Aspire 13

- **En desarrollo la API usa siempre el PostgreSQL y el Redis de Aspire, y nunca un superusuario (P041, T142)**: el AppHost define las contraseñas de los roles `mpv_*` como parámetros secretos (en sus User Secrets), ejecuta un recurso de un solo uso que aplica `roles.sql` con el superusuario de Aspire y migra con `mpv_migrador` (modo `--preparar-base-de-datos` de la API), y a la API solo le inyecta las cadenas de `mpv_app`, `mpv_cifrado` y `mpv_hangfire`, sin la del superusuario. Las cadenas de Neon y Upstash no entran por ahí: son claves propias (`Neon:Directo:*`, `Neon:Pooler:*`, `Upstash:Redis`) de las pruebas de la categoría `Cloud` y de los scripts (R-23).
- `AppHost` declara PostgreSQL (con volumen de desarrollo), Redis, la API, el frontend de Vite y los parámetros de configuración; `ServiceDefaults` aporta OpenTelemetry (trazas, métricas y logs), comprobaciones de salud y resiliencia por defecto.
- En desarrollo, los adaptadores falsos de correo y SMS están activos y la KEK sale de User Secrets; los subdominios locales usan `*.mpv.localhost` (los navegadores resuelven `*.localhost` a la máquina local) con un proxy de desarrollo que reproduce la inyección de `X-Forwarded-Host` del Worker.
- Para pruebas de integración se usa Testcontainers con PostgreSQL real (no se mockea la base de datos, porque RLS solo se verifica con PostgreSQL real).
- La solución usa el formato `.slnx` y debe abrir y compilar en Visual Studio 2026.

---

## R-15 Validación, contrato de la API y frontend

- **Validación en el servidor**: FluentValidation en la capa Application para cada comando (formato del DNI de 8 dígitos, correo, celular peruano, reglas de contraseña, fechas pasadas en días inhábiles, solapamiento de horarios). Las reglas de dominio (mayoría de edad declarada, contraste, unicidad) viven en Domain.
- **Validación en el cliente**: Zod con React Hook Form, con las mismas reglas de formato, solo como ayuda de usabilidad; el servidor es la autoridad.
- **Contrato**: OpenAPI 3.1 en `contracts/openapi.yaml` (ver `plan.md`). Los errores usan RFC 9457 (`application/problem+json`) con un campo `codigo` estable que la interfaz traduce a mensajes en español. Los mensajes nunca incluyen datos personales (FR-035).
- **Tipos del cliente**: se generan desde OpenAPI para que el frontend y el backend no se desvíen.
- **Frontend**: React Router define tres áreas (administrado, personal de la institución y plataforma) según el contexto que devuelve `/api/institucion/actual` y la sesión; TanStack Query para datos del servidor; shadcn/ui sobre Tailwind CSS con los tokens de RNF-14 (definidos en `plan.md`); formularios accesibles (etiquetas reales, errores asociados, foco administrado); diseño primero para celular; sin datos personales en el almacenamiento del navegador.
- **Tailwind**: se propone la versión 4 con configuración en CSS (`@theme`), compatible con shadcn/ui.

---

## R-16 Estrategia de pruebas

| Nivel | Herramienta | Qué cubre |
|-------|-------------|-----------|
| Unitarias | xUnit | Reglas de Domain y Application: contraste, subdominio, mayoría de edad declarada, unicidad, horarios, días inhábiles pasados, parámetros de bloqueo y códigos y la restricción de al menos dos superadministradores (la regla de espera de 24 horas está diferida) |
| Integración | `WebApplicationFactory` + Testcontainers (PostgreSQL real) | Cada endpoint del contrato; aislamiento entre instituciones (filtros y RLS por separado); cifrado de campos y unicidad con índice ciego; sesiones y revocación; datos personales ausentes de registros |
| Arquitectura | NetArchTest | Domain sin dependencias; Application solo depende de Domain; Infrastructure implementa interfaces de Application; Api solo expone endpoints; ningún uso de MediatR ni AutoMapper; toda entidad con `institucion_id` filtrada; `IgnoreQueryFilters` solo en la lista autorizada |
| Extremo a extremo | Playwright (carpeta `e2e/`) | Flujos críticos: registro completo, inicio de sesión con segundo factor, recuperación de contraseña, registro de institución por el superadministrador, aislamiento visible entre dos subdominios (recuperación con espera y cambio de logotipo por el administrador, diferidos) |
| Accesibilidad | axe con Playwright | Pantallas del prototipo contra WCAG 2.1 AA |
| Cobertura | Coverlet | Mínimo 90 % de líneas, medido por separado en Domain y Application, y en Infrastructure y Api (principio V); un cambio que reduzca cualquiera de los dos grupos por debajo se bloquea; la cobertura de ramas solo se reporta |
| Carga | k6 (carpeta `load/`, herramienta nueva a aprobar) | Prueba de humo del inicio de sesión y del registro para validar objetivos de rendimiento |

**Pruebas de aislamiento específicas** (principio II): con dos instituciones y datos de prueba, (1) lectura y escritura cruzada por la API; (2) la misma consulta con `IgnoreQueryFilters` debe seguir devolviendo cero filas gracias a RLS; (3) SQL directo con el rol de aplicación y variable de sesión de otra institución; (4) variable de sesión ausente devuelve cero filas; (5) el contexto plataforma no puede leer tablas de institución.

---

## R-17 Despliegue y secretos

> **Enmienda 24 (P156, 2026-12-13)**: la cuenta de Azure está bloqueada por facturación. El backend corre como contenedor Docker en Render y los secretos, incluida la clave maestra, van en variables de entorno secretas de Render. El frontend, el Worker y R2 siguen en Cloudflare. La arquitectura no cambia y la API puede volver a Azure (`specs/002-tramites-pagos-derivacion/research.md`, R-227).

- **Backend**: Azure Container Apps (imagen de contenedor); ingreso restringido al Worker; identidad administrada para Key Vault. Réplicas sin estado.
- **Frontend**: Cloudflare Workers con activos estáticos, con ruta comodín `*.mesadepartesvirtual.win`; el Worker enruta `/api/*` al backend (R-01) y sirve la aplicación para el resto de rutas. El certificado comodín lo gestiona Cloudflare.
- **Secretos**: Azure Key Vault en producción (claves de cifrado, secreto del Worker, credenciales de R2, de correo y de SMS, cadena de conexión); User Secrets y variables de entorno en desarrollo; ningún secreto en el código ni en el repositorio (principio III). Los secretos del Worker se definen en Cloudflare, no en el repositorio.
- **Base de datos**: PostgreSQL gestionado con roles separados (`mpv_migrador`, `mpv_app`, `mpv_hangfire` y, desde P022, `mpv_cifrado`, el único con acceso a `claves_institucion`), copias de seguridad y cifrado en reposo del proveedor.

---

## R-18 Calendario institucional y zona horaria

- Todas las fechas y horas se guardan en UTC; el horario de atención y los días inhábiles se interpretan en `America/Lima` (UTC−5 sin horario de verano).
- El módulo expone el puerto `ICalendarioInstitucional` (¿es hábil esta fecha?, próxima hora hábil, ¿está dentro del horario?) para que los módulos de notificaciones y plazos lo usen sin conocer las tablas (FR-032, Ley 31736).
- "Fecha pasada" (FR-031) se compara con la fecha actual en `America/Lima`; un reloj abstraído (`IReloj`) permite probarlo.

---

## R-19 Superadministradores iniciales

- FR-044 (parcial) exige al menos dos superadministradores activos; en esta entrega no hay gestión de superadministradores por la interfaz. Los dos primeros se crean con un procedimiento de arranque (comando de línea de la API, ejecutado una vez) que genera una invitación de activación para cada uno en la tabla de plataforma `invitaciones_plataforma` (P026), solo si no existe ningún superadministrador; ambos deben configurar el segundo factor al activar. La activación pide DNI, celular y contraseña, sin códigos por SMS (el token del correo verifica el correo).
- Altas posteriores de superadministradores las hace otro superadministrador desde el acceso de administración (`admin.mesadepartesvirtual.win`); toda alta, baja o restablecimiento queda en la auditoría.
- La regla del último superadministrador activo se aplica en Domain y se refuerza con una restricción en la base de datos (disparador) para que ni un error de aplicación la rompa. Semántica (P026): impide desactivar, dar de baja, degradar o borrar a un superadministrador cuando hay exactamente dos activos; con menos de dos (el arranque) no bloquea.

---

## R-20 Observabilidad sin datos personales

- OpenTelemetry (trazas, métricas, logs) con Aspire; atributos de institución por identificador, nunca por nombre de persona.
- Un procesador de redacción elimina de los registros y trazas cuerpos de solicitud, parámetros de consulta, encabezados `Cookie`/`Authorization` y cualquier campo con nombre de dato personal; el registro HTTP no incluye cuerpos (FR-035).
- Los mensajes de excepción se normalizan; una prueba de integración revisa los registros producidos por todos los escenarios en busca de DNI, correos y celulares de prueba (SC-007).

---

## R-21 Conservación de datos

La especificación dejó los plazos de conservación y los derechos de la Ley 29733 para el plan. Se proponen valores **provisionales**, a validar con asesoría legal antes de producción:

| Dato | Conservación propuesta |
|------|------------------------|
| Registros pendientes de verificación | 1 hora |
| Códigos y tokens vencidos | 24 horas después del vencimiento |
| Sesiones revocadas o vencidas | 30 días |
| Mensajes salientes entregados | 90 días (el destinatario se elimina a los 30 días; los parámetros, con el código o el token, se borran al enviar el mensaje o al agotar los intentos, P044) |
| Auditoría | 5 años |
| Aceptaciones de términos y declaraciones | Mientras exista la casilla y 5 años después |

Los derechos de acceso, rectificación, cancelación y oposición no se implementan como flujo propio en el módulo 1 (la corrección de DNI y nombres, FR-046, y el cambio de contacto, FR-041, están diferidos por la enmienda 3); se registran como trabajo de una fase posterior.

---

## R-22 Resumen de parámetros que la especificación dejó para el plan

| Asunto diferido en la clarificación | Dónde se resuelve |
|-------------------------------------|-------------------|
| Duración de sesión y política de contraseñas | R-03 y R-06 |
| Vigencia de códigos y número de intentos antes del bloqueo | R-06 |
| Plazos de conservación y derechos de la Ley 29733 | R-21 |
| Acceso de administración propio de la plataforma | R-02 y R-01: contexto plataforma en el subdominio reservado `admin`, con sesión y segundo factor propios |
| Duración de la redirección y sesiones del subdominio anterior | Resueltas en la especificación (permanente; las sesiones no se trasladan); la implementación está diferida con FR-042 |

---

## R-23 Decisiones de infraestructura en la nube (Neon y Upstash)

T040 completó la parte de Neon y T058, la de Upstash.

> **Enmienda 24 (P156, 2026-12-13)**: donde esta sección dice Azure Container Apps, la API corre en Render, en su región de Virginia (US East), cerca de Neon y Upstash en AWS US East 1. El apagado del plan gratuito de Render tras 15 minutos sin solicitudes tiene el mismo efecto que las réplicas mínimas 0 de P035 (R-227 del módulo 2).

- **Región (P031)**: Neon en AWS US East 1 (N. Virginia) y Azure Container Apps en East US 2, por costo y por estar en la misma zona geográfica, de modo que las consultas de la API a la base recorren una distancia corta. Neon corre en AWS y la API en Azure, así que el tráfico entre ambas va por Internet cifrado con TLS (`sslmode=require`). La latencia desde Perú hasta Estados Unidos es mayor que hasta Sudamérica; se acepta por el costo en el entorno de pruebas. Upstash (T057) usa la región más cercana a la de Neon.
- **Cadenas de conexión (P031)**: las directas que usan las pruebas de la nube y los scripts son `Neon:Directo:Aplicacion` (rol `mpv_app`), `Neon:Directo:Cifrado` (rol `mpv_cifrado`), `Neon:Directo:Hangfire` (rol `mpv_hangfire`) y `Neon:Directo:Migrador` (rol `mpv_migrador`), y las del pooler van en `Neon:Pooler:*` (solo las usa T040). Desde P041 viven en el almacén de User Secrets del proyecto de pruebas y no en el de la API, y los nombres `ConnectionStrings:*` quedan reservados para lo que lee la API (en desarrollo, los inyecta el AppHost, T142; en la nube, los secretos de Container Apps, T138). La API nunca ve las cadenas de Neon ni la de Upstash (`Upstash:Redis`).
- **Pooler**: la aplicación y Hangfire usan siempre la conexión directa; el pooler de Neon trabaja en modo de transacción y no conserva las variables de sesión de RLS ni los bloqueos de Hangfire.
- **Resultado de T040 (2026-11-23, PostgreSQL 18.7 en Neon)**: las nueve pruebas de la categoría `Cloud` (`tests/MesaPartes.Api.IntegrationTests/Nube/NeonTests.cs`) pasan. Con la conexión directa: los cuatro roles se autentican sin `SUPERUSER` ni `BYPASSRLS`; la migración inicial se aplica con `mpv_migrador` (con RLS forzado en las tablas y la función `resolver_subdominio`) y no deja migraciones pendientes; `mpv_app` y `mpv_hangfire` no tocan `claves_institucion` y solo `mpv_cifrado` la lee (P022); con RLS cada institución ve y escribe solo sus filas, y sin institución o en contexto de plataforma no se devuelve ninguna; el interceptor fija `app.institucion_id` y `app.contexto` sin filtrarlos entre conexiones del grupo; y un servidor de Hangfire con el rol `mpv_hangfire` ejecuta un trabajo.
- **Decisión sobre el pooler**: con el pooler (modo de transacción) las variables de sesión **no son confiables**: con 12 conexiones concurrentes que fijan su propia variable con `set_config(..., false)` y la leen en la instrucción siguiente, la prueba observó lecturas que no coinciden con lo fijado; con la conexión directa no hubo ninguna. En cambio `set_config(..., true)` (equivalente a `SET LOCAL`) dentro de una transacción fue confiable también con el pooler. Por eso **la API y Hangfire usan siempre la conexión directa**. La alternativa, si algún día hace falta el pooler (muchas conexiones), es que el interceptor abra una transacción por solicitud y fije las variables con `set_config(..., true)`; no se implementa porque hoy no se necesita.
- **Límites del plan gratuito de Neon** (documentación consultada el 2026-11-23; pueden cambiar): 100 proyectos y 100 horas de cómputo (CU-hours) por proyecto y mes; 1 GB de almacenamiento por proyecto (20 GB en total); autoescalado hasta 2 CU (8 GB de RAM); el cómputo se **apaga tras 5 minutos de inactividad** y no se puede desactivar, y la primera conexión posterior tarda unos cientos de milisegundos o algunos segundos; al agotar las horas o la transferencia mensual el cómputo se suspende hasta el siguiente periodo, y al superar el almacenamiento fallan las operaciones que lo aumentan; el pooler admite hasta 10 000 conexiones de cliente y las directas están limitadas por `max_connections` según el tamaño del cómputo (112 con 0,25 CU según la documentación). Medido en este proyecto: `max_connections` = 901 (4 reservadas), `shared_buffers` = 230 MB, base de 9,5 MB con la migración aplicada. Fuentes: <https://neon.com/faqs/free-plan-limits-and-quotas> y <https://neon.com/docs/introduction/plans>.
- **Consecuencias para el entorno de pruebas**: (a) el servidor de Hangfire sondea la base cada segundo (`SchedulePollingInterval` de `HangfireConfiguracion`), lo que mantiene el cómputo despierto y consumiría unas 180 CU-hours al mes con 0,25 CU, más que las 100 del plan (estimación propia: se agotarían hacia el día 17), así que en Neon gratuito conviene ejecutar el servidor solo mientras se prueba o espaciar el sondeo; (b) la primera conexión tras el apagado por inactividad es lenta, y las pruebas de Nube y el arranque deben tolerarlo (tiempo de espera de conexión holgado); (c) las pruebas de Nube dejan en la base el esquema `hangfire` y el historial de migraciones, y borran su tabla temporal `nube_documentos`.
- **Mitigación del consumo de Neon (P035)**: (a) la aplicación de Azure Container Apps se despliega con **réplicas mínimas = 0** (escala a cero), de modo que el servidor de Hangfire, que vive en el mismo proceso que la API, solo corre mientras hay tráfico y el cómputo de Neon puede apagarse a los 5 minutos sin sondeos; (b) el intervalo de sondeo de la cola de Hangfire (`QueuePollInterval` de `Hangfire.PostgreSql`) se fija en **15 segundos** y es **configurable** (clave `Hangfire:QueuePollIntervalSegundos`, con 15 por defecto), en lugar del sondeo cada segundo de `SchedulePollingInterval` que hoy usa `HangfireConfiguracion` para que las pruebas sean rápidas; T137 revisa también este segundo intervalo para que producción no sondee cada segundo. Con una réplica activa el cómputo sigue despierto aunque el sondeo sea de 15 segundos: el ahorro de horas lo da la escala a cero, y el sondeo espaciado reduce la carga de la base mientras hay tráfico.
- **Redis en Upstash y límites del plan (P036, T057)**: base `mesa-partes-cache`, plan *Free*, AWS US East 1 (la misma región de Neon), TLS activado y expulsión de claves activada, en el puerto 6379. Límites anotados desde la consola de Upstash: **500 000 comandos al mes**, **10 GB de transferencia** y **250 MB** de almacenamiento. Con ese tope de comandos (unos 16 000 al día), T058 debe medir cuántos comandos consume cada operación de la caché de R-10 para saber si alcanza; si se agota, la caché degrada a memoria y a la base de datos, como ya define `CacheConfiguracion` (T056). La cadena se guarda con `tools/upstash/Configurar-RedisDeUpstash.ps1` como `Upstash:Redis` (P041; antes `ConnectionStrings:Redis`), en el almacén de User Secrets del proyecto de pruebas.
- **Resultado de T058 (2026-11-23, HybridCache 10 con StackExchange.Redis)**: las cinco pruebas de `tests/MesaPartes.Api.IntegrationTests/Nube/UpstashTests.cs` pasan contra Upstash: dos réplicas comparten la caché distribuida (una réplica nueva lee lo que otra creó y, tras invalidar la clave o la etiqueta, ya no lo encuentra), con una contraseña incorrecta la caché degrada a la fábrica sin interrumpir el servicio, la latencia es razonable y se respeta el presupuesto de comandos de abajo. **Latencia medida**: unos 207 a 213 ms por comando desde Lima; en producción (Azure East US 2 y Upstash en AWS US East 1, misma zona) se espera mucho menos, pero no se midió. Como `CacheConfiguracion` fija 500 ms de espera de conexión, una conexión TLS desde Perú (tres viajes de ida y vuelta) probablemente no cabe en ese plazo y degradaría a memoria: en desarrollo local conviene el Redis de Aspire y no Upstash (inferencia, no verificada).
- **Consumo de comandos de Upstash (T058, R-10)**: Upstash no entrega estadísticas por `INFO` (`commandstats` vacío), así que se cuentan en el cliente con los contadores del multiplexor, que incluyen los internos. Costo medido por réplica: **acierto en memoria, 0**; entradas solo en memoria, 0 (aciertos y fallos); **fallo en memoria y en Upstash, 4** (`HMGET`, `HGET`, `HMSET`, `EXPIRE`), más 2 la primera vez que esa réplica ve una etiqueta; **acierto en Upstash con la memoria vacía, hasta 2**; **invalidar una clave, 1** (`UNLINK`); **invalidar una etiqueta, 2** (`HMSET`, `EXPIRE`); **abrir la conexión, unos 22**; y **en reposo, 1 por minuto** (el `PING` de mantenimiento del cliente), unos 1 440 al día y 43 200 al mes por réplica encendida. Esas cotas están fijadas en las pruebas y fallan si una actualización encarece la caché.
- **Estimación frente al límite de 500 000 comandos al mes (T058)**: una entrada se rehace en Upstash al vencer su vigencia, así que el costo por hora de una réplica con tráfico continuo en una institución es 60 (mantenimiento) + 240 (`sub:`, 60 s) + 48 (`ident:`, 5 min) + 24 (`cal:`, 10 min) = 372, más **480 por cada usuario activo** (`ses:`, 30 s, 4 comandos cada 30 s). Con 8 horas de uso al día durante 22 días (176 horas) y la peor suposición, usuarios que nunca dejan pasar 30 s sin una solicitud: 1 usuario ≈ 150 000 comandos (30 %), 2 ≈ 234 000 (47 %), 3 ≈ 319 000 (64 %), 4 ≈ 403 000 (81 %) y 5 ≈ 488 000 (98 %). El uso real es menor porque las personas no hacen solicitudes sin pausa; cada ejecución completa de `UpstashTests` gasta del orden de 300 comandos (estimación). **Decisión**: usar Upstash como nivel distribuido del entorno de pruebas alcanza para hasta unos 3 o 4 usuarios activos a la vez; el costo lo domina la validación de sesión (92 % por usuario). Si hiciera falta más, las opciones son alargar la vigencia de la sesión (a 5 minutos baja a 48 por hora y usuario), validar la sesión solo en memoria mientras haya una sola réplica o pasar a un plan de pago; no se aplica ninguna todavía. Con réplicas mínimas 0 (P035) el reposo no cuesta nada mientras no hay réplica; con una réplica siempre encendida serían 43 200 al mes (8,6 %).
- **Las pruebas de carga con k6 no apuntan a Upstash (P038)**: las pruebas de rendimiento de T131 y T132 (`load/`) **no deben usar el Redis de Upstash** como nivel distribuido. Con el costo medido en T058, cada solicitud cuya sesión no está en la memoria de la réplica cuesta **4 comandos** (fallo en memoria y en Upstash), y k6 reparte las solicitudes entre miles de usuarios sembrados (10 000 en T132), de modo que casi todas son un fallo: unas **125 000 solicitudes** con sesiones distintas gastan los 500 000 comandos del mes, y k6 las genera en minutos (por ejemplo, 1 000 solicitudes por segundo durante 2 minutos). Una sola corrida dejaría a la caché sin cupo del mes (al agotarse el límite del plan, Upstash deja de atender los comandos o cobra el exceso; no se verificó cuál de las dos cosas) y afectaría también a la verificación de T058 y al entorno de pruebas compartido. Las corridas de k6 deben usar **el Redis de Aspire** (contenedor local, sin límite de comandos) o **un entorno de pruebas aparte** con su propio Redis, y la prueba de T132 anota qué Redis usó. La base de datos de esas corridas tampoco debe ser la de Neon gratuito sin revisar antes sus horas de cómputo (R-23, P035).
- **Efecto de la escala a cero (P035)**: mientras no hay réplica no se ejecuta ningún trabajo. Los reintentos programados de envíos (retrasos de 30 s a 32 min, R-13) y el barrido de mensajes pendientes cada 5 minutos (P025) **se ejecutan al volver a haber tráfico**, no a su hora; un correo o SMS que falló puede llegar más tarde, y un mensaje pendiente se recupera en la primera solicitud posterior. El primer envío de un mensaje nuevo no se ve afectado, porque el caso de uso lo publica durante la propia solicitud que despierta la réplica. La primera solicitud tras el apagado es más lenta: arranque de la réplica y despertar del cómputo de Neon.
