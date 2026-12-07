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

---

# Módulo 2 (planificado)

Fuente: [data-model.md del módulo 2](../../specs/002-tramites-pagos-derivacion/data-model.md). **Estado** (actualizado en P138): de las tablas de esta sección, 17 ya tienen migración y código, con filtro global y RLS forzada. Son las de los cortes 1 a 4 (con `verificaciones_requisito`, `observaciones` y la subsanación por requisito de la enmienda 19), `notificaciones_casilla` de la enmienda 20 y `ejecuciones_unicas` de la enmienda 10. Siguen **planificadas** `firmas` y `reembolsos`, de los cortes 5 y 7. Mismas convenciones del módulo 1 (`uuid` v7, `timestamptz` en UTC, `snake_case` en español, `C` columna cifrada, `I` índice ciego). Las entidades del módulo 1 que se referencian aparecen sin atributos.

## 5.2 Trámites, expedientes, pagos y notificaciones

```mermaid
erDiagram
    INSTITUCIONES ||--o{ TRAMITES : "publica"
    INSTITUCIONES ||--|| CONFIGURACION_TRAMITES : "configura"
    INSTITUCIONES ||--o| CREDENCIALES_PAGO : "conecta con Mercado Pago"
    INSTITUCIONES ||--o{ CONTADORES_EXPEDIENTE : "numera por año"
    AREAS ||--o{ TRAMITES : "es responsable de"
    TRAMITES ||--o{ REQUISITOS_TRAMITE : "exige"
    TRAMITES ||--o{ PASOS_RUTA : "sugiere"
    AREAS ||--o{ PASOS_RUTA : "interviene en"
    TRAMITES ||--o{ BORRADORES_PRESENTACION : "se prepara en"
    USUARIOS ||--o{ BORRADORES_PRESENTACION : "prepara"
    TRAMITES ||--o{ EXPEDIENTES : "origina"
    USUARIOS ||--o{ EXPEDIENTES : "presenta como solicitante"
    EXPEDIENTES ||--|| BENEFICIARIOS : "se refiere a"
    EXPEDIENTES ||--o{ ADJUNTOS : "contiene"
    BORRADORES_PRESENTACION ||--o{ ADJUNTOS : "contiene antes de enviarse"
    EXPEDIENTES ||--o{ MOVIMIENTOS : "registra la hoja de ruta"
    MOVIMIENTOS ||--o{ VERIFICACIONES_REQUISITO : "resulta en"
    EXPEDIENTES ||--o{ OBSERVACIONES : "recibe"
    MOVIMIENTOS ||--o| OBSERVACIONES : "el movimiento observado abre"
    OBSERVACIONES |o--o| NOTIFICACIONES_CASILLA : "se notifica como"
    INSTITUCIONES ||--o{ EJECUCIONES_UNICAS : "registra tareas de una sola vez"
    EXPEDIENTES ||--o{ PAGOS : "se paga con"
    PAGOS ||--o{ EVENTOS_PAGO : "recibe notificaciones"
    PAGOS ||--o{ REEMBOLSOS : "se devuelve con"
    EXPEDIENTES ||--o{ FIRMAS : "se resuelve con"
    ADJUNTOS ||--o{ FIRMAS : "es el documento firmado"
    EXPEDIENTES ||--o{ CONSTANCIAS : "emite"
    EXPEDIENTES ||--o{ NOTIFICACIONES_CASILLA : "notifica"
    CASILLAS ||--o{ NOTIFICACIONES_CASILLA : "recibe"
    NOTIFICACIONES_CASILLA |o--o{ MENSAJES_SALIENTES : "avisa por correo y SMS"
    USUARIOS ||--o{ MOVIMIENTOS : "actúa (nulo es el sistema)"
    USUARIOS ||--o{ AUDITORIA : "actúa en"

    TRAMITES {
        uuid id PK
        text nombre "único por institución"
        numeric costo "S/, 0 si es gratuito"
        int plazo_dias_habiles
        uuid area_id FK
        bool activo
    }
    REQUISITOS_TRAMITE {
        uuid id PK
        text texto
        text modalidad "adjuntar o declarar"
        text condicion "siempre o representante_no_padre_madre"
    }
    PASOS_RUTA {
        uuid id PK
        int orden
        text accion "revisar, atender, aprobar_firmar, notificar"
    }
    CONFIGURACION_TRAMITES {
        uuid institucion_id PK
        int plazo_subsanacion_dias "por defecto 2"
    }
    CONTADORES_EXPEDIENTE {
        uuid institucion_id PK
        int anio PK
        int ultimo
    }
    BORRADORES_PRESENTACION {
        uuid id PK
        text para_quien "propio o representacion"
        text beneficiario_nombres "C"
        text beneficiario_dni "C"
        text beneficiario_dni_idx "I"
        timestamptz expira_en
    }
    EXPEDIENTES {
        uuid id PK
        int anio
        int numero "AAAA-NNNNNN único"
        text estado
        jsonb tramite_congelado
        numeric costo_congelado
        timestamptz vence_en
        timestamptz por_vencer_desde
        uuid clave_solicitud "idempotencia"
        int version "control optimista"
    }
    BENEFICIARIOS {
        uuid expediente_id PK
        text nombres "C"
        text dni "C"
        text dni_idx "I"
        text relacion "propio, padre, madre, apoderado"
    }
    ADJUNTOS {
        uuid id PK
        text rol "requisito, subsanacion, respuesta"
        uuid requisito_id "requisito de la copia congelada, sin FK (enmienda 19)"
        text nombre_original "C"
        text sha256
        text clave_objeto "R2, contenido cifrado"
    }
    MOVIMIENTOS {
        uuid id PK
        int secuencia
        text accion
        uuid actor_id FK "nulo es el sistema"
        text comentario "C"
        bool es_desvio
    }
    VERIFICACIONES_REQUISITO {
        uuid id PK
        uuid movimiento_id FK "el movimiento verificado"
        text requisito_clave "único por movimiento, incluye la relación"
        bool conforme
    }
    OBSERVACIONES {
        uuid id PK
        uuid movimiento_id FK "el movimiento observado"
        text motivo "C"
        text[] requisitos_observados
        timestamptz observada_en
        timestamptz plazo_subsanacion_hasta "desde que surte efecto la notificación"
        text estado "pendiente o subsanada, una pendiente por expediente"
        timestamptz subsanada_en
        uuid[] adjuntos_subsanacion "documentos enviados al subsanar"
        uuid movimiento_subsanado_id
    }
    EJECUCIONES_UNICAS {
        uuid institucion_id PK
        text clave PK "por ejemplo plazos.dias_habiles_r223"
        timestamptz ejecutada_en
        int cantidad "expedientes cambiados"
    }
    PAGOS {
        uuid id PK
        numeric monto "el costo congelado"
        text estado "pendiente, aprobado, rechazado, reembolsado"
        text preferencia_id
        text proveedor_pago_id
        bool requiere_revision
    }
    EVENTOS_PAGO {
        uuid id PK
        text x_request_id
        text resultado "aplicado, duplicado, ignorado, discrepancia"
    }
    REEMBOLSOS {
        uuid id PK
        text motivo "C"
        uuid clave_idempotencia
        text estado "solicitado, confirmado, fallido"
    }
    CREDENCIALES_PAGO {
        uuid institucion_id PK
        text access_token "C"
        text webhook_secret "C"
        text token_fin
    }
    FIRMAS {
        uuid id PK
        text resultado "aprobado o denegado"
        text sha256 "del documento al firmar"
        timestamptz firmado_en
    }
    CONSTANCIAS {
        uuid id PK
        text tipo "presentacion, pago, notificacion"
        text codigo "único por institución"
        text contenido_hash
    }
    NOTIFICACIONES_CASILLA {
        uuid id PK
        uuid casilla_id FK
        uuid expediente_id FK
        text tipo "respuesta, aviso u observacion"
        text titulo
        uuid observacion_id FK "solo y siempre en las de tipo observacion"
        uuid adjunto_id FK "la respuesta firmada"
        timestamptz depositada_en
        timestamptz surte_efecto_en "mayor o igual que depositada_en"
        timestamptz primera_lectura_en "acuse automático, una sola vez"
        timestamptz plazo_confirmacion_hasta
        text aviso_correo "pendiente, enviado o fallido"
        text aviso_sms "pendiente, enviado o fallido"
    }
```

**Explicación.** El centro del módulo es `expedientes`, que nace de un `tramites` pero guarda una **copia congelada** (`tramite_congelado` y `costo_congelado`), de modo que cambiar el TUPA después no altera lo ya presentado, y que lleva el número `AAAA-NNNNNN` tomado de `contadores_expediente` en la misma transacción. El solicitante es la cuenta dueña de la casilla; el beneficiario (el estudiante o exalumno) vive en su propia tabla con nombres y DNI cifrados y un índice ciego del DNI, que permite comprobar sin descifrar que el personal no atiende un expediente propio. La hoja de ruta es `movimientos`, de solo inserción, junto con `verificaciones_requisito` (la lista de verificación, incluida la relación con el estudiante) y `observaciones` (con su plazo de subsanación). Los pagos cuelgan del expediente: cada intento es un `pagos` con el monto del servidor, `eventos_pago` guarda las notificaciones válidas con una clave única que sostiene la idempotencia, `reembolsos` registra los reembolsos manuales por Mercado Pago y `credenciales_pago` guarda cifradas las credenciales de cada institución. Los documentos están en `adjuntos` (el contenido cifrado en R2, no en la base) y `firmas` apunta al adjunto de respuesta con el SHA-256 calculado al firmar. `constancias` y `notificaciones_casilla` cierran el ciclo hacia la casilla del solicitante, con las fechas que exige la Ley 31736 (`depositada_en`, `surte_efecto_en`, `primera_lectura_en`). Todas las tablas llevan `institucion_id`, filtro global y RLS; `movimientos`, `firmas`, `constancias` y `eventos_pago` no admiten `UPDATE` ni `DELETE`.

**Corte 4 y enmiendas 10, 19 y 20 (implementadas).**

- **Verificación y observación.** Verificar y derivar escribe el movimiento `verificado` y una fila de `verificaciones_requisito` por cada requisito que corresponde al expediente, incluida la relación con el estudiante. Cada fila dice si el requisito está conforme, y la clave del requisito es única por movimiento. Observar abre una fila de `observaciones` ligada al movimiento `observado`, con el motivo cifrado, las claves de los requisitos observados y el plazo de subsanación. Un índice único filtrado permite una sola observación pendiente por expediente. «Vencida» no se guarda: se deriva al leer, comparando el plazo con el reloj.
- **Subsanación por requisito (enmienda 19, FR-292).** Cada documento corregido es un `adjuntos` de rol `subsanacion` con el `requisito_id` del requisito observado que corrige. Ese identificador sale de la copia congelada del trámite, por eso no lleva clave foránea. Al subsanar, la observación guarda en `adjuntos_subsanacion` los documentos que se enviaron y en `movimiento_subsanado_id` el movimiento `subsanado`. Así el personal ve como vigente el último documento enviado de cada requisito y los anteriores como reemplazados. Un documento subido y no enviado no aparece en ese arreglo, de modo que el personal no lo ve.
- **Notificación de la observación (enmienda 20, FR-294).** Con la observación se inserta en la misma transacción una fila de `notificaciones_casilla` de tipo `observacion`, con `observacion_id`. Un CHECK exige ese campo en las de este tipo y lo prohíbe en las demás, y un índice único admite una sola notificación por observación. Se inserta además su constancia de notificación y los avisos de correo y SMS de `mensajes_salientes`. `surte_efecto_en` es el instante del depósito si cae dentro del horario de un día hábil y, si no, la apertura del siguiente día hábil (FR-250). `plazo_subsanacion_hasta` se cuenta desde ese momento. Las claves foráneas hacia la casilla, el expediente y la observación son compuestas con `institucion_id`, para que una notificación no pueda apuntar a filas de otra institución.
- **Ejecuciones únicas (enmienda 10, R-226).** `ejecuciones_unicas` es de solo inserción, con clave primaria `(institucion_id, clave)`. El recálculo de plazos del arranque escribe su fila en el mismo guardado que los expedientes recalculados, y la clave primaria impide que dos instancias lo apliquen dos veces.
