# 5. Modelo entidad-relación

Fuente: [data-model.md](../../specs/001-instituciones-auth-casilla/data-model.md) (modelo lógico del módulo 1). Los identificadores son `uuid` v7, las fechas son `timestamptz` en UTC y los nombres usan `snake_case` en español.

**Convenciones del diagrama**: `C` marca una columna cifrada con AES-256-GCM y sobre por institución; `I` marca un índice ciego HMAC-SHA256 del valor normalizado. `PK` es clave primaria y `FK` es clave foránea.

**Estado**: todas las entidades del diagrama pertenecen al alcance de la entrega del módulo 1 (enmienda 3) y sus migraciones están implementadas. Las entidades diferidas **no se dibujan** porque no existen en esta entrega: `subdominios` (FR-042, el subdominio es hoy la columna única `instituciones.subdominio`) y `recuperaciones_segundo_factor` (FR-023 parcial).

**Diferencias con el diagrama original de `data-model.md`**: se agregaron `TOKENS_USUARIO` e `INVITACIONES_PLATAFORMA`, que el texto del modelo describe pero el diagrama original no dibuja, y la columna `ultimo_paso_totp` de `USUARIOS`, también descrita en el texto. El resto es idéntico.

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
        bigint ultimo_paso_totp "anti reutilizacion del codigo TOTP"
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

    TOKENS_USUARIO {
        uuid usuario_id PK, FK
        text proveedor PK
        text nombre PK
        text valor "indices HMAC de codigos de recuperacion"
    }
    INVITACIONES_PLATAFORMA {
        uuid id PK
        bytea nombres "C"
        bytea correo "C"
        text correo_idx "I"
        text token_hash
        timestamptz expira_en
        timestamptz usada_en
        uuid usuario_id "cuenta creada al activar"
        timestamptz creada_en
    }
```

**Explicación.** El modelo gira en torno a `instituciones`, de la que depende toda tabla de institución mediante `institucion_id`; esa columna alimenta tanto el filtro global de EF Core como las políticas RLS de PostgreSQL. Las cuentas (`usuarios`) pertenecen a una institución, salvo las de los superadministradores, que tienen `institucion_id` nulo y solo son visibles en el contexto de plataforma. Una cuenta puede ser titular de una casilla electrónica (`casillas`, única por persona), tener un perfil de personal con un único rol y a lo sumo un área (`perfiles_personal`), o ambos. Los datos personales (DNI, nombres, correo y celular) se guardan cifrados, y las búsquedas y la unicidad se resuelven con índices ciegos. `claves_institucion` conserva las claves de datos y de índice envueltas con la clave maestra de Key Vault, una fila por versión. Los textos legales están versionados y cada `aceptaciones` apunta a la versión exacta que la persona aceptó, como constancia de la Ley 31736. `registros_pendientes`, `codigos_verificacion` e `invitaciones` sostienen la verificación del registro y la activación del personal; `sesiones` guarda las sesiones de servidor; `mensajes_salientes` es la bandeja de salida que Hangfire entrega por correo y SMS; y `auditoria` es un historial de solo inserción sin datos personales en claro.
