# Modelo de datos: Módulo 1 — Instituciones, autenticación y casilla electrónica

**Fecha**: 2026-11-22 | **Especificación**: [spec.md](./spec.md) | **Investigación**: [research.md](./research.md)

Este documento describe el modelo lógico. No incluye migraciones ni código. Los nombres de tablas y columnas usan `snake_case` en español; los identificadores son `uuid` (UUID versión 7, ordenable por tiempo). Todas las fechas y horas son `timestamptz` en UTC.

## Convenciones

- **Ámbito**: *Institución* = la tabla lleva `institucion_id`, tiene filtro global de EF Core y política RLS (R-02). *Plataforma* = global, sin `institucion_id`.
- **Cifrado**: las columnas marcadas **[C]** guardan el valor cifrado con AES-256-GCM y sobre por institución (R-05). Las marcadas **[I]** son un índice ciego HMAC-SHA256 del valor normalizado (no reversible), calculado con la clave de índice de la institución. Ninguna columna cifrada se usa en `WHERE` salvo por su índice, **ni se puede ordenar en la base de datos**: los listados que muestran nombres o correos se ordenan en memoria, tras descifrar. Los datos asociados de cada valor cifrado son `institucion|tabla|columna|fila`; el identificador de la fila (UUID v7) lo genera la aplicación antes de guardar (R-04, R-05).
- **Auditoría**: toda tabla con cambios sensibles genera eventos en `auditoria` (catálogo al final).
- **Estados**: columnas de texto con una restricción `CHECK` sobre un conjunto cerrado de valores.

## Diagrama entidad-relación

```mermaid
erDiagram
    INSTITUCIONES ||--o{ CLAVES_INSTITUCION : "protege con (una fila por version)"
    INSTITUCIONES ||--o{ AREAS : "organiza"
    INSTITUCIONES ||--o{ USUARIOS : "agrupa"
    INSTITUCIONES ||--o{ HORARIOS_TRAMOS : "define"
    INSTITUCIONES ||--o{ DIAS_INHABILES : "registra"
    INSTITUCIONES ||--o{ INVITACIONES : "emite"
    INSTITUCIONES ||--o{ REGISTROS_PENDIENTES : "recibe"
    USUARIOS ||--o| CASILLAS : "es titular de"
    USUARIOS ||--o| PERFILES_PERSONAL : "puede tener"
    AREAS ||--o{ PERFILES_PERSONAL : "asigna"
    USUARIOS ||--o{ ACEPTACIONES : "otorga"
    TEXTOS_LEGALES ||--o{ ACEPTACIONES : "versiona"
    USUARIOS ||--o{ SESIONES : "inicia"
    USUARIOS ||--o{ TOKENS_USUARIO : "guarda códigos de recuperación"
    USUARIOS ||--o{ CODIGOS_VERIFICACION : "recibe"
    USUARIOS ||--o{ MENSAJES_SALIENTES : "destina"
    USUARIOS ||--o{ AUDITORIA : "actua en"
    INSTITUCIONES ||--o{ AUDITORIA : "contiene"
    TEXTOS_LEGALES ||--o{ REGISTROS_PENDIENTES : "se acepta en (tres textos)"
    REGISTROS_PENDIENTES |o--o{ CODIGOS_VERIFICACION : "genera"
    INVITACIONES |o--o{ CODIGOS_VERIFICACION : "genera"
    USUARIOS |o--o{ INVITACIONES : "se vincula a (cuenta existente)"
    USUARIOS ||--o{ INVITACIONES : "emite (creada_por)"
    AREAS |o--o{ INVITACIONES : "asigna"

    INSTITUCIONES {
        uuid id PK
        text nombre
        text tipo "publica|privada"
        text subdominio "unico, fijo tras el registro"
        text estado "activa|desactivada"
        text logotipo_clave
        text color_institucional "hex #RRGGBB"
        timestamptz creada_en
        timestamptz actualizada_en
    }
    CLAVES_INSTITUCION {
        uuid institucion_id PK, FK
        int version PK
        bool es_activa "una sola activa por institucion"
        bytea dek_envuelta
        bytea clave_indice_envuelta
        timestamptz creada_en
        timestamptz retirada_en
    }
    AREAS {
        uuid id PK
        uuid institucion_id FK
        text nombre
        text descripcion
        bool activa
    }
    USUARIOS {
        uuid id PK
        uuid institucion_id FK "nulo = superadministrador"
        bytea dni "C"
        text dni_idx "I"
        bytea nombres "C"
        bytea correo "C"
        text correo_idx "I"
        bytea celular "C"
        bool correo_verificado
        bool celular_verificado
        text hash_contrasena
        text sello_seguridad
        bytea clave_autenticador "C"
        bool segundo_factor_activo
        int intentos_fallidos
        timestamptz bloqueado_hasta
        text estado "activo|de_baja"
        bool es_superadministrador
        timestamptz contrasena_cambiada_en
        timestamptz creado_en
    }
    CASILLAS {
        uuid id PK
        uuid institucion_id FK
        uuid usuario_id FK "unico"
        text estado "activa|cerrada"
        timestamptz activada_en
    }
    PERFILES_PERSONAL {
        uuid id PK
        uuid institucion_id FK
        uuid usuario_id FK "unico"
        text rol "mesa_partes|responsable_area|director|administrador_institucion"
        uuid area_id FK "opcional"
        text estado "invitado|activo|de_baja"
        timestamptz alta_en
        timestamptz baja_en
    }
    TEXTOS_LEGALES {
        uuid id PK
        text tipo "terminos_notificacion|datos_personales|declaracion_jurada"
        int version
        text titulo
        text contenido "texto que la API muestra"
        text contenido_hash "integridad del contenido"
        timestamptz vigente_desde
    }
    ACEPTACIONES {
        uuid id PK
        uuid institucion_id FK
        uuid usuario_id FK
        uuid texto_legal_id FK
        timestamptz aceptada_en
    }
    HORARIOS_TRAMOS {
        uuid id PK
        uuid institucion_id FK
        int dia_semana "1 lunes a 7 domingo"
        time hora_apertura
        time hora_cierre
    }
    DIAS_INHABILES {
        uuid id PK
        uuid institucion_id FK
        date fecha
        text motivo
    }
    INVITACIONES {
        uuid id PK
        uuid institucion_id FK
        uuid usuario_id FK "opcional"
        bytea nombres "C"
        bytea correo "C"
        text correo_idx "I"
        text rol
        uuid area_id FK "opcional"
        text token_hash
        timestamptz expira_en
        timestamptz usada_en
        uuid creada_por FK
    }
    REGISTROS_PENDIENTES {
        uuid id PK
        uuid institucion_id FK
        text dni_idx "I"
        text correo_idx "I"
        bytea datos "C"
        text hash_contrasena
        uuid texto_terminos_id FK
        uuid texto_datos_id FK
        uuid texto_declaracion_id FK
        timestamptz expira_en
    }
    CODIGOS_VERIFICACION {
        uuid id PK
        uuid institucion_id FK
        uuid usuario_id FK "opcional"
        uuid registro_pendiente_id FK "opcional"
        uuid invitacion_id FK "opcional"
        text canal "correo|sms"
        text proposito "registro|activacion_invitacion"
        text codigo_hash
        int intentos
        timestamptz expira_en
        timestamptz usado_en
    }
    SESIONES {
        uuid id PK
        uuid institucion_id FK "nulo = plataforma"
        uuid usuario_id FK
        text estado "pendiente_segundo_factor|pendiente_configurar|activa|revocada"
        timestamptz creada_en
        timestamptz ultimo_uso
        timestamptz expira_inactividad
        timestamptz expira_absoluta
        timestamptz revocada_en
        text motivo_revocacion
    }
    MENSAJES_SALIENTES {
        uuid id PK
        uuid institucion_id FK "opcional"
        text canal "correo|sms"
        text plantilla
        bytea destinatario "C"
        bytea parametros "C"
        text estado "pendiente|enviado|fallido"
        int intentos
        timestamptz creado_en
        timestamptz enviado_en
    }
    AUDITORIA {
        uuid id PK
        uuid institucion_id FK "opcional"
        timestamptz ocurrio_en
        uuid actor_usuario_id
        text actor_rol
        text accion
        text entidad_tipo
        uuid entidad_id
        text resultado
        text motivo
        text huella_origen "HMAC con clave de plataforma; nunca la IP en claro"
        text correlacion_id
    }
```

## Entidades

### instituciones *(Plataforma)*

Representa a una institución educativa (FR-001, FR-003).

| Campo | Regla |
|-------|-------|
| `nombre` | Obligatorio, 3 a 150 caracteres. Solo lo cambia el superadministrador |
| `tipo` | `publica` (usa TUPA) o `privada` (usa tarifario). Solo lo cambia el superadministrador |
| `subdominio` | Único globalmente; formato `[a-z0-9]([a-z0-9-]{1,28}[a-z0-9])`, de 3 a 30 caracteres, sin guiones al inicio ni al final; no puede ser `www`, `api`, `admin`, `app`, `mail`, `static` ni `status` (regla de Domain más una restricción `CHECK`) (FR-002). Queda fijo tras el registro: la corrección con redirección (FR-042) está diferida |
| `estado` | `activa` o `desactivada`. Desactivar bloquea el acceso, el registro y las sesiones; los datos se conservan; reactivar los restaura (FR-003, FR-005) |
| `logotipo_clave` | Clave del objeto en R2; PNG, JPEG o WebP de hasta 1 MB, sin SVG (R-09, P024) |
| `color_institucional` | Hexadecimal `#RRGGBB`. Debe tener razón de contraste ≥ 4,5:1 frente a `#F3EBDD` (FR-006) |

**Transiciones**: `activa → desactivada → activa`. No se elimina una institución en este módulo.

### subdominios *(DIFERIDO, FR-042)*

El historial de subdominios (tabla `subdominios` con `es_vigente` y `hasta`, subdominio anterior reservado con redirección permanente y sin traslado de sesiones) queda diferido por la enmienda 3. En esta entrega el subdominio es la columna única `instituciones.subdominio` y no se modifica tras el registro. La tabla se creará en la fase posterior que implemente FR-042, migrando el valor actual como subdominio vigente.

### claves_institucion *(Plataforma)*

Clave de datos (DEK) y clave de índice de cada institución, envueltas con la clave maestra de Key Vault (R-05). No contiene claves en claro.

- **Clave primaria**: `(institucion_id, version)`. Una institución tiene una fila por versión.
- **Versión activa**: `es_activa = true` en exactamente una versión por institución (índice único parcial sobre `institucion_id` donde `es_activa`). Los datos nuevos se cifran siempre con la versión activa.
- **Versiones anteriores**: tras una rotación la versión vieja pasa a `es_activa = false` con `retirada_en` y **se conserva** para descifrar los datos antiguos, cuyo valor guarda el número de versión con el que se cifró. Una versión solo se elimina cuando un trabajo de recifrado confirme que ya no queda ningún valor cifrado con ella (fuera del alcance del módulo 1).
- Los índices ciegos usan la clave de índice de la versión vigente al calcularlos; una rotación de la clave de índice exige recalcular los índices (también fuera del alcance del módulo 1, pero el esquema lo permite).

### areas *(Institución)*

Unidades organizativas (FR-027). `nombre` único por institución sin distinguir mayúsculas (índice único sobre `lower(nombre)` por `institucion_id`). Se desactivan, no se borran, para conservar el historial.

### usuarios *(Institución; filas con `institucion_id` nulo solo en contexto plataforma)*

Cuenta de acceso de Identity (FR-007 a FR-011, FR-018 a FR-023, FR-038, FR-044).

- **Identity** se usa solo para contraseña, bloqueo, TOTP y códigos de recuperación (R-04). Su `UserName` y su `NormalizedUserName` son el mismo valor que `dni_idx`, en una sola columna (`UserName` no tiene columna propia). `Email`, `NormalizedEmail`, `EmailConfirmed`, `PhoneNumber` y `PhoneNumberConfirmed` de Identity no se usan ni tienen columna; sus equivalentes son `correo`, `correo_idx`, `correo_verificado`, `celular` y `celular_verificado`.
- `dni` **[C]** y `dni_idx` **[I]**: índice único `(institucion_id, dni_idx)` para las cuentas de institución, que reemplaza al índice único global de Identity sobre el nombre de usuario. Un mismo DNI puede existir en instituciones distintas, con cuentas independientes (FR-011); como la clave de índice es por institución, su `dni_idx` es distinto en cada una.
- `correo` **[C]** y `correo_idx` **[I]**: índice único `(institucion_id, correo_idx)` para las cuentas de institución (FR-038).
- **Superadministradores (`institucion_id` nulo)**: PostgreSQL trata los valores nulos como distintos entre sí, así que un índice único con `institucion_id` nulo no impediría duplicados. Por eso se definen **índices únicos parciales** propios de la plataforma: `(dni_idx)` y `(correo_idx)` con la condición `institucion_id IS NULL`, y los índices de institución llevan la condición `institucion_id IS NOT NULL`. Alternativa equivalente: `NULLS NOT DISTINCT` (PostgreSQL 15 o superior); se elige la opción de índices parciales porque no depende de la versión del servidor. Una prueba de integración comprueba que no se pueden crear dos superadministradores con el mismo DNI ni con el mismo correo.
- `nombres` **[C]**, `celular` **[C]**.
- `correo_verificado` y `celular_verificado` deben ser verdaderos para activar la casilla (FR-009, FR-013).
- **Enmienda 30 del módulo 2 (P164)**: `celular` admite nulo (migración `CelularOpcional`, sin borrar ni cambiar los datos existentes). El personal y los superadministradores no tienen celular. El del administrado es un celular de contacto opcional, que se guarda sin verificar (`celular_verificado` falso). La casilla se activa con solo `correo_verificado`. Solo un celular con `celular_verificado` verdadero recibe avisos por SMS, y solo con el canal SMS encendido.
- `hash_contrasena`: hash de ASP.NET Core Identity; `sello_seguridad` cambia al cambiar la contraseña o restablecer el segundo factor.
- `clave_autenticador` **[C]**, `segundo_factor_activo` y `ultimo_paso_totp`: TOTP (FR-023). La clave se guarda en esta columna y no en la tabla de tokens de Identity. `ultimo_paso_totp` (entero largo, nulo mientras no se haya aceptado ningún código) guarda el último paso de tiempo TOTP aceptado; se rechaza cualquier código de ese paso o de uno anterior, de modo que el mismo código no se acepta dos veces en la misma ventana. Los códigos de recuperación (10, de 16 caracteres en base32) se guardan en la tabla de tokens de Identity como **índice HMAC** (por usuario e institución), no cifrados: solo se comparan y nunca se leen de vuelta.
- `es_superadministrador` solo con `institucion_id` nulo; el DNI y el celular de un superadministrador se registran al activar su invitación; en esa fila los índices usan la clave de plataforma.
- **Perfiles**: una cuenta puede tener perfil de administrado (existe una `casillas`), de personal (existe un `perfiles_personal`) o ambos (clarificación 1).
- Nombres y DNI no son editables por el usuario. La corrección por el administrador de la institución (FR-046) está diferida.

**Estados**: `activo`, `de_baja`. La baja impide iniciar sesión y conserva el historial (FR-029). El bloqueo temporal por intentos fallidos usa `bloqueado_hasta`, no el estado.

### tokens_usuario *(Institución; hereda el aislamiento de `usuarios`)*

Tabla de tokens de ASP.NET Core Identity (`IdentityUserToken<Guid>`), prevista por R-04: guarda **solo los códigos de recuperación del segundo factor** como índice HMAC por usuario e institución (nunca en claro ni cifrados, porque solo se comparan). La clave del autenticador **no** va aquí sino en `usuarios.clave_autenticador`.

| Columna | Tipo | Descripción |
|---------|------|-------------|
| `usuario_id` | uuid, FK a `usuarios` | Cuenta dueña del token. Al borrar la cuenta se borran sus tokens |
| `proveedor` | texto (≤ 128) | Proveedor de Identity (`[AspNetUserStore]`) |
| `nombre` | texto (≤ 128) | Nombre del token (`RecoveryCodes`) |
| `valor` | texto | Códigos de recuperación como índices HMAC separados por `;` |

- **Clave primaria**: `(usuario_id, proveedor, nombre)`. No hay otros índices.
- **No lleva `institucion_id`.** Es la entidad `IdentityUserToken<Guid>` de Identity, sin lugar para una columna propia: agregarla obligaría a reemplazar el tipo de token de todo el almacén de Identity por uno propio, sin ganancia de seguridad, porque la institución ya está en el usuario dueño.
- **Aislamiento (dos capas)**: (1) **filtro global de EF Core** que solo deja ver los tokens cuyo usuario es visible para el contexto (el usuario ya está filtrado por institución o por plataforma); (2) **RLS** forzada con una política por usuario dueño: una fila es visible solo si su usuario lo es bajo la política de `usuarios`. Sin contexto o sin variable de sesión no se ve ninguna fila (falla cerrada). La migración inicial (T038) ya la crea; no hace falta una migración nueva.
- La prueba estructural de aislamiento exige que esta tabla tenga filtro de consulta propio aunque no tenga `institucion_id` (lista de «dependientes de usuario»).

### casillas *(Institución)*

Casilla electrónica gratuita, única por persona e institución (FR-014, FR-016, FR-017). Restricción única en `usuario_id`. Se crea en la misma transacción que activa la cuenta (administrado) o que activa el perfil de administrado de una cuenta de personal (FR-010). En este módulo no tiene contenido: solicitudes, notificaciones y documentos llegan en módulos posteriores; la API devuelve contadores en cero y listas vacías.

### perfiles_personal *(Institución)*

Perfil de personal de una cuenta (FR-024, FR-028, FR-029). Un único rol y a lo sumo un área (suposición aprobada). `area_id` es obligatorio para `responsable_area` y opcional en los demás roles. **Estados**: `invitado → activo → de_baja`. La baja conserva el perfil de administrado y la casilla si existen.

### textos_legales *(Plataforma)* y aceptaciones *(Institución)*

`textos_legales` versiona el texto de los términos de notificación electrónica (Ley 31736), el tratamiento de datos personales (Ley 29733) y la declaración jurada de veracidad y mayoría de edad. Cada versión guarda `titulo` y `contenido` (el texto que la API muestra en `GET /textos-legales` y que la persona acepta) y `contenido_hash`, que sirve para verificar la integridad del texto aceptado, no para mostrarlo. Una versión publicada no se modifica: un cambio de texto crea una versión nueva; la `aceptaciones` apunta a la versión exacta aceptada. Único por `(tipo, version)`; una sola versión vigente por tipo. `aceptaciones` guarda una fila por texto aceptado con la versión, la fecha y la hora y la cuenta (FR-015); es de solo inserción. Una cuenta con casilla debe tener las tres aceptaciones.

### horarios_tramos *(Institución)*

Tramos de atención por día de la semana (FR-030). Reglas: `hora_cierre > hora_apertura`; sin tramos superpuestos en el mismo día; un día sin tramos es un día sin atención. Se reemplaza el horario completo en una sola operación. Un día puede tener **varios tramos** (por ejemplo, 08:00 a 13:00 y 14:00 a 17:00 por el refrigerio): hay una fila por tramo y la hora de apertura entra en el horario mientras que la de cierre no (P080; sin cambios en las tablas).

### dias_inhabiles *(Institución)*

Fechas sin atención (FR-031). Único por `(institucion_id, fecha)`. No se pueden crear, editar ni eliminar con fecha anterior a hoy en `America/Lima` (R-18).

### invitaciones *(Institución)*

Invitación de activación del personal y del primer administrador (FR-001, FR-028). Contiene nombres y correo cifrados, el rol y el área, el hash del token de un solo uso y la vigencia de 72 horas. El token se guarda solo como hash y viaja siempre en el cuerpo de las solicitudes; en el enlace del correo va en el fragmento de la URL (`/invitacion#token=...`). Si el correo de la invitación coincide (por índice ciego) con el correo verificado de una cuenta existente de la institución, `usuario_id` apunta a ella y la activación agrega el perfil de personal sin duplicarla, pero **solo con una sesión activa de esa misma cuenta** (contraseña y, si lo tiene activo, segundo factor): el token por sí solo no basta. Si la sesión es de otra cuenta, o el correo de la invitación no coincide con el correo verificado de la cuenta, la activación se rechaza (`invitacion_no_corresponde`). Para el primer administrador, el superadministrador solo conoce nombres y correo; el DNI y el celular los completa la persona al activar (clarificación 5).

### invitaciones_plataforma *(Plataforma)*

Invitaciones de los superadministradores (FR-044, P026). Es una tabla de plataforma, sin `institucion_id`: `invitaciones.institucion_id` sigue siendo obligatorio. Campos: `id`, `nombres` **[C]** (por defecto «Superadministrador»), `correo` **[C]**, `correo_idx` (índice ciego con la clave de plataforma), `token_hash`, `expira_en` (72 horas), `usada_en`, `usuario_id` (cuenta creada al activarla) y `creada_en`. Cifrada con la clave de plataforma. Solo existe en el contexto `plataforma`: la política RLS exige `app.contexto = 'plataforma'` y la entidad falla cerrada fuera de él.

**Comando de configuración inicial** (un solo uso, no un endpoint): `dotnet MesaPartes.Api.dll --configuracion-inicial` lee `Plataforma:SuperadministradoresIniciales` (exactamente dos correos distintos, separados por coma; cada uno puede escribirse `Nombres Apellidos <correo>`), crea las dos invitaciones y envía sus enlaces a `admin.{dominio}/invitacion#token=...`. Falla sin crear nada si ya existe algún superadministrador o si la configuración no tiene exactamente dos correos. Si se repite antes de activar las invitaciones, las anteriores sin usar quedan invalidadas.

**Activación**: en el acceso de plataforma el token se busca en esta tabla (en una institución, en `invitaciones`). La persona informa DNI y celular y crea su contraseña; no hay códigos por SMS ni por correo (el token enviado al correo verifica el correo; el celular queda sin verificar). Se crea la cuenta de plataforma con `es_superadministrador`, la invitación queda usada y la sesión nace `pendiente_configurar`: el segundo factor es obligatorio (FR-043). **Enmienda 30 del módulo 2 (P164)**: la persona ya no informa su celular; la cuenta queda sin él.

**Mínimo de superadministradores**: un disparador sobre `usuarios` impide desactivar, dar de baja, degradar o borrar a un superadministrador activo cuando hay exactamente dos activos (dejaría menos de dos). Con menos de dos, que es el arranque, no bloquea.

### registros_pendientes *(Institución)*

Datos de un registro de administrado que aún no verificó correo y celular (FR-007 a FR-013). Guarda los datos cifrados, el hash de contraseña y los textos aceptados. Expira a la hora. No bloquea el DNI ni el correo reales: la unicidad (FR-010, FR-038) se aplica sobre `usuarios`, de modo que quien teclee el DNI de otra persona no puede reservarlo. Se convierte en `usuarios` y `casillas` en una transacción al verificar ambos códigos; un envío doble simultáneo termina en una sola cuenta gracias a los índices únicos.

### codigos_verificacion *(Institución)*

Códigos de un solo uso por canal y propósito (FR-001, FR-009, FR-013). Los propósitos de cambio de correo o celular (FR-041) y de recuperación del segundo factor (FR-023 parcial) están diferidos. Los códigos de la activación de una invitación se asocian a `invitacion_id` y se envían (`POST /invitaciones/codigos`) antes de la activación (`POST /invitaciones/activar`); solo aplican a personas que aún no tienen cuenta. Se guarda el hash, nunca el código. Parámetros: 6 dígitos, vigencia 10 minutos, máximo 5 intentos (R-06). Un código nuevo para el mismo propósito y canal invalida el anterior. **Enmienda 30 del módulo 2 (P164)**: el registro y la activación de invitaciones emiten solo códigos del canal `correo`; el canal `sms` se conserva en la tabla para la verificación futura del celular.

### sesiones *(Institución o plataforma)*

Sesión de servidor (R-03). `institucion_id` nulo solo para el superadministrador. **Estados**: `pendiente_segundo_factor`, `pendiente_configurar`, `activa`, `revocada`. Se revocan en bloque al cambiar la contraseña, restablecer el segundo factor, dar de baja o desactivar la institución.

### recuperaciones_segundo_factor *(DIFERIDO, FR-023 parcial)*

La tabla del proceso de recuperación del segundo factor del administrado con espera de 24 horas (estados `pendiente`, `cancelada` y `completada`; una sola pendiente por usuario; `ejecutar_despues_de = iniciada_en + 24 h`) queda diferida por la enmienda 3 y no se crea en esta entrega.

### mensajes_salientes *(Institución)*

Bandeja de salida de correo y SMS (R-08). `publicado_en` (nulo hasta que se publica el trabajo de envío) permite que un barrido recurrente (R-13) vuelva a publicar los mensajes pendientes sin trabajo (P025). Destinatario y parámetros cifrados mientras el mensaje espera en la cola. Los parámetros (el código de verificación o el enlace con el token de una invitación) se borran (`parametros` nulo) en cuanto el mensaje se envía o agota sus intentos y queda `fallido` (P044), sin esperar a la purga; mientras se reintenta siguen cifrados. El destinatario se elimina a los 30 días (R-21).

### auditoria *(Institución o plataforma)*

Historial de solo inserción (FR-036, R-12). Sin datos personales en claro.

- `huella_origen` **no guarda la dirección IP en claro**, porque la IP puede ser dato personal (Ley 29733). Guarda un HMAC-SHA256 de la IP (truncado) calculado con una **clave de plataforma** (secreto en Key Vault, distinto de las claves de cada institución). Sirve para correlacionar intentos desde un mismo origen sin poder recuperar la IP. La rotación de esa clave rompe la correlación entre períodos distintos, lo que se acepta.
- `dato_anterior_protegido` (cifrado con el sobre de la institución, solo para correcciones de DNI y nombres) está diferido con FR-046 y no se incluye en esta entrega.

## Catálogo de acciones de auditoría

| Acción | Requerimiento |
|--------|---------------|
| `institucion.registrada`, `institucion.editada`, `institucion.desactivada`, `institucion.reactivada` | FR-001, FR-003 |
| `usuario.registrado`, `usuario.casilla_activada`, `usuario.aceptaciones_registradas` | FR-007, FR-014, FR-015 |
| `usuario.registro_rechazado_por_dni`, `usuario.registro_rechazado_por_correo` (sin el DNI ni el correo; la entidad es la cuenta existente) | FR-010, FR-038, FR-049 |
| `sesion.iniciada`, `sesion.fallida`, `sesion.bloqueo`, `sesion.cerrada`, `sesion.revocada` | FR-018, FR-020 |
| `contrasena.cambiada`, `contrasena.restablecida` | FR-019, FR-045 |
| `segundo_factor.activado`, `segundo_factor.desactivado`, `segundo_factor.codigo_recuperacion_usado` | FR-021 a FR-023 |
| `personal.invitacion_activada`, `personal.invitacion_rechazada` (sesión o correo que no corresponden) | FR-028 |
| `segundo_factor.restablecido_por_administrador`, `.restablecido_por_superadministrador` | FR-023, FR-040 |
| `administrado.busqueda_para_restablecimiento` (búsqueda por DNI del administrador de la institución; sin el DNI en la fila) | FR-023 |
| `personal.alta`, `personal.modificado`, `personal.baja`, `personal.rol_cambiado` | FR-028, FR-029 |
| `area.creada`, `area.editada`, `area.desactivada` | FR-027 |
| `horario.actualizado`, `dia_inhabil.creado`, `.editado`, `.eliminado` | FR-030, FR-031 |

Eventos diferidos por la enmienda 3 (no se implementan en esta entrega): `institucion.subdominio_corregido` (FR-042), `institucion.identidad_visual_cambiada` por el administrador de la institución (FR-047), `contacto.correo_cambiado` y `contacto.celular_cambiado` (FR-041), `segundo_factor.recuperacion_*` (FR-023 parcial), `.restablecido_por_par` y `superadministrador.alta` y `.baja` por la interfaz (FR-044 parcial) y `usuario.identidad_corregida` (FR-046).

## Reglas de validación (resumen)

| Regla | Origen |
|-------|--------|
| DNI: exactamente 8 dígitos | FR-008 |
| Correo: formato válido, único por institución | FR-008, FR-038 |
| Celular peruano: 9 dígitos que empiezan con 9 | FR-008 |
| Contraseña: 12 a 128 caracteres, fuera de la lista de comunes, sin contener el DNI | R-06 |
| Subdominio: formato válido, único, no reservado | FR-002 |
| Color: contraste ≥ 4,5:1 frente a `#F3EBDD` | FR-006 |
| Logotipo: PNG, JPEG o WebP por firma de bytes (nunca SVG), ≤ 1 MB, ≤ 1024 × 1024 | FR-006 |
| Tramos de horario sin solapamientos y con cierre posterior a la apertura | FR-030 |
| Día inhábil no puede ser de fecha pasada | FR-031 |
| Activar una invitación para una cuenta existente exige sesión activa de esa cuenta y correo de la invitación igual al correo verificado de la cuenta | FR-048 |
| Al menos dos superadministradores activos; una restricción de datos impide dejar menos de dos | FR-044 (parcial) |
| Aceptación de las tres declaraciones para crear cuenta y casilla | FR-015, FR-039 |

## Políticas de seguridad de datos (RLS)

| Tabla | Política |
|-------|----------|
| Todas las tablas de institución | `institucion_id = app.institucion_id`; sin variable definida, sin filas (falla cerrada); `FORCE ROW LEVEL SECURITY` |
| `instituciones` | Contexto institución: solo la fila propia; contexto plataforma: todas |
| `invitaciones_plataforma` | Solo contexto plataforma (`app.contexto = 'plataforma'`); sin filas en cualquier otro contexto (P026) |
| `claves_institucion` | Solo lectura desde el servicio de cifrado con rol propio; ni la plataforma ni los usuarios la consultan por la API |
| `usuarios` con `institucion_id` nulo | Solo contexto plataforma |
| `sesiones`, `mensajes_salientes` (institución opcional) | Contexto institución: solo las de esa institución; contexto plataforma: solo las de `institucion_id` nulo; `FORCE ROW LEVEL SECURITY` |
| `tokens_usuario` (sin `institucion_id`) | Visible solo si su usuario dueño es visible bajo la política de `usuarios`; `FORCE ROW LEVEL SECURITY` |
| `textos_legales` | Lectura para todos; escritura solo por migraciones |
| `auditoria` | Inserción para `mpv_app`; sin `UPDATE` ni `DELETE`; lectura por institución o por vista de plataforma sin columnas protegidas |
