# Modelo de datos: Módulo 2 — Trámites TUPA, pagos y derivación de expedientes

**Fecha**: 2026-12-01 | **Especificación**: [spec.md](./spec.md) | **Investigación**: [research.md](./research.md) | **Base**: [data-model.md del módulo 1](../001-instituciones-auth-casilla/data-model.md)

Este documento describe el modelo lógico **planificado**. No incluye migraciones ni código. Hereda las convenciones del módulo 1: nombres en `snake_case` en español, identificadores `uuid` v7 generados por la aplicación, fechas `timestamptz` en UTC, **[C]** = columna cifrada con AES-256-GCM y sobre por institución, **[I]** = índice ciego HMAC-SHA256, estados con restricción `CHECK`, ninguna columna cifrada se usa en `WHERE` ni se ordena en la base de datos.

**Reglas comunes a todas las tablas nuevas**: llevan `institucion_id`, implementan `IPerteneceAInstitucion`, tienen filtro global de EF Core y política RLS con `ENABLE` y `FORCE ROW LEVEL SECURITY` (falla cerrada sin variable de sesión, R-02 del módulo 1). Las tablas **de solo inserción** (`movimientos`, `firmas`, `constancias`, `eventos_pago`) no dan `UPDATE` ni `DELETE` al rol `mpv_app`.

## Diagrama entidad-relación

Las entidades del módulo 1 que se referencian aparecen sin atributos (`INSTITUCIONES`, `USUARIOS`, `AREAS`, `CASILLAS`, `MENSAJES_SALIENTES`, `AUDITORIA`).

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
    USUARIOS ||--o{ EXPEDIENTES : "presenta (solicitante)"
    EXPEDIENTES ||--|| BENEFICIARIOS : "se refiere a"
    EXPEDIENTES ||--o{ ADJUNTOS : "contiene"
    BORRADORES_PRESENTACION ||--o{ ADJUNTOS : "contiene antes de enviarse"
    EXPEDIENTES ||--o{ MOVIMIENTOS : "registra (hoja de ruta)"
    MOVIMIENTOS ||--o{ VERIFICACIONES_REQUISITO : "resulta en"
    EXPEDIENTES ||--o{ OBSERVACIONES : "recibe"
    EXPEDIENTES ||--o{ PAGOS : "se paga con"
    PAGOS ||--o{ EVENTOS_PAGO : "recibe notificaciones"
    PAGOS ||--o{ REEMBOLSOS : "se devuelve con"
    EXPEDIENTES ||--o{ FIRMAS : "se resuelve con"
    ADJUNTOS ||--o{ FIRMAS : "es el documento firmado"
    EXPEDIENTES ||--o{ CONSTANCIAS : "emite"
    EXPEDIENTES ||--o{ NOTIFICACIONES_CASILLA : "notifica"
    CASILLAS ||--o{ NOTIFICACIONES_CASILLA : "recibe"
    OBSERVACIONES ||--o| NOTIFICACIONES_CASILLA : "se notifica con (enmienda 20)"
    NOTIFICACIONES_CASILLA |o--o{ MENSAJES_SALIENTES : "avisa por correo y SMS"
    USUARIOS ||--o{ MOVIMIENTOS : "actua en (nulo = sistema)"
    USUARIOS ||--o{ AUDITORIA : "actua en"

    TRAMITES {
        uuid id PK
        uuid institucion_id FK
        text nombre "unico por institucion"
        text descripcion
        numeric costo "S/, >= 0, 2 decimales"
        int plazo_dias_habiles "> 0"
        uuid area_id FK "area responsable"
        bool activo
        int version
    }
    REQUISITOS_TRAMITE {
        uuid id PK
        uuid tramite_id FK
        int orden
        text texto
        bool obligatorio
        text modalidad "adjuntar|declarar"
        text nombre_documento
        text condicion "siempre|representante_no_padre_madre"
    }
    PASOS_RUTA {
        uuid id PK
        uuid tramite_id FK
        int orden
        uuid area_id FK
        text accion "revisar_requisitos|revisar_visto_bueno|aprobar_firmar|notificar"
    }
    CONFIGURACION_TRAMITES {
        uuid institucion_id PK
        int plazo_subsanacion_dias "por defecto 2"
        int umbral_por_vencer_dias "por defecto 0 (ultimo dia habil)"
    }
    CONTADORES_EXPEDIENTE {
        uuid institucion_id PK
        int anio PK
        int ultimo
    }
    BORRADORES_PRESENTACION {
        uuid id PK
        uuid tramite_id FK
        uuid solicitante_id FK
        text para_quien "propio|representacion"
        text beneficiario_nombres "C"
        text beneficiario_dni "C"
        text beneficiario_dni_idx "I"
        text situacion "estudiante|exalumno"
        text grado
        int anio_egreso
        text relacion "propio|padre|madre|apoderado"
        timestamptz expira_en
    }
    EXPEDIENTES {
        uuid id PK
        int anio
        int numero "AAAA-NNNNNN"
        uuid tramite_id FK
        jsonb tramite_congelado "nombre, requisitos, costo, plazo, ruta"
        uuid solicitante_id FK
        text estado
        uuid area_actual_id FK
        uuid persona_asignada_id FK
        int paso_ruta_actual
        numeric costo_congelado
        timestamptz presentado_en
        timestamptz inicio_plazo_en
        timestamptz vence_en
        timestamptz por_vencer_desde
        bool plazo_suspendido
        int dias_restantes_suspension
        timestamptz aviso_pago_en
        timestamptz archivo_pago_en
        uuid clave_solicitud
        int version "control optimista"
    }
    BENEFICIARIOS {
        uuid expediente_id PK
        text nombres "C"
        text dni "C"
        text dni_idx "I"
        text situacion "estudiante|exalumno"
        text grado
        int anio_egreso
        text relacion "propio|padre|madre|apoderado"
    }
    ADJUNTOS {
        uuid id PK
        uuid expediente_id FK
        uuid borrador_id FK
        text rol "requisito|subsanacion|respuesta"
        uuid requisito_id
        text nombre_original "C"
        text tipo_contenido "pdf|jpeg|png"
        int tamano_bytes
        text sha256
        text clave_objeto "R2"
        uuid subido_por FK
        timestamptz subido_en
    }
    MOVIMIENTOS {
        uuid id PK
        uuid expediente_id FK
        int secuencia
        text accion
        uuid actor_id FK "nulo = sistema"
        text actor_rol
        uuid desde_area_id FK
        uuid hacia_area_id FK
        uuid hacia_persona_id FK
        text estado_anterior
        text estado_nuevo
        text comentario "C"
        bool es_desvio
        timestamptz creado_en
    }
    VERIFICACIONES_REQUISITO {
        uuid movimiento_id PK
        text requisito_clave PK
        bool conforme
    }
    OBSERVACIONES {
        uuid id PK
        uuid expediente_id FK
        uuid movimiento_id FK
        text motivo "C"
        jsonb requisitos_observados
        timestamptz plazo_subsanacion_hasta
        text estado "pendiente|subsanada|vencida"
        timestamptz subsanada_en
    }
    PAGOS {
        uuid id PK
        uuid expediente_id FK
        numeric monto
        text moneda "PEN"
        text estado "pendiente|aprobado|rechazado|reembolsado"
        text modo "simulado|prueba|produccion"
        text orden_id "orden de Mercado Pago (R-222)"
        text pago_proveedor_id "transactions.payments[].id"
        text estado_proveedor
        text medio_pago "tipo, sin datos de tarjeta"
        bool requiere_revision
        bool requiere_reembolso
        timestamptz aprobado_en
    }
    EVENTOS_PAGO {
        uuid id PK
        uuid pago_id FK
        text orden_id
        text x_request_id
        text resultado "aplicado|duplicado|ignorado|discrepancia|error_consulta"
        timestamptz recibido_en
    }
    REEMBOLSOS {
        uuid id PK
        uuid pago_id FK
        text motivo "C"
        uuid solicitado_por FK
        uuid clave_idempotencia
        text estado "solicitado|confirmado|fallido"
        text proveedor_reembolso_id
    }
    CREDENCIALES_PAGO {
        uuid institucion_id PK
        text modo "prueba|produccion"
        text access_token "C"
        text webhook_secret "C"
        text token_fin
        timestamptz verificado_en
    }
    FIRMAS {
        uuid id PK
        uuid expediente_id FK
        uuid adjunto_id FK
        uuid firmante_id FK
        text resultado "aprobado|denegado"
        text motivo "C"
        text sha256
        timestamptz firmado_en
    }
    CONSTANCIAS {
        uuid id PK
        uuid expediente_id FK
        text tipo "presentacion|pago|notificacion"
        text codigo "unico por institucion"
        text contenido_hash
        uuid referencia_id
        timestamptz emitida_en
    }
    NOTIFICACIONES_CASILLA {
        uuid id PK
        uuid expediente_id FK
        uuid casilla_id FK
        text tipo "respuesta|aviso|observacion"
        text titulo
        uuid adjunto_id FK
        uuid observacion_id FK "enmienda 20"
        timestamptz depositada_en
        timestamptz surte_efecto_en
        timestamptz primera_lectura_en
        timestamptz plazo_confirmacion_hasta
        uuid mensaje_correo_id FK "enmienda 23"
        uuid mensaje_sms_id FK "enmienda 23"
    }
```

## Entidades

### tramites *(Institución)*

Trámite del TUPA de una institución (FR-201 a FR-206, FR-253, FR-260).

| Campo | Regla |
|-------|-------|
| `nombre` | Obligatorio, 3 a 150 caracteres; **único por institución sin distinguir mayúsculas** (índice único sobre `lower(nombre)` por `institucion_id`) (FR-203) |
| `descripcion` | Obligatoria, hasta 1 000 caracteres |
| `costo` | `numeric(10,2)`, mayor o igual que 0; 0 = gratuito (FR-203) |
| `plazo_dias_habiles` | Entero mayor que 0 (FR-203) |
| `area_id` | Área activa de **la misma institución** (clave foránea compuesta con `institucion_id`) |
| `activo` | Solo se puede poner en verdadero si la institución tiene horario de atención (FR-260; `horario_requerido`) |
| `version` | Aumenta con cada cambio; los expedientes guardan una **copia congelada** (no la versión) |

Reglas: no se elimina un trámite con expedientes; se desactiva. Cambiar costo, plazo o requisitos solo afecta a expedientes nuevos (FR-253, escenario 4 de la historia 1). Un trámite activo no se puede dejar sin al menos un requisito (FR-203).

### requisitos_tramite *(Institución)*

Condiciones del trámite (FR-202, FR-270). `texto` obligatorio (hasta 300 caracteres); `obligatorio`; `modalidad` = `adjuntar` (con `nombre_documento`, el documento que se espera) o `declarar` (se cumple con la declaración); `condicion` = `siempre` o `representante_no_padre_madre` (la carta poder simple se pide solo si la relación del solicitante con el beneficiario es `apoderado`). Al menos un requisito por trámite. El editor **advierte sin bloquear** si el texto o el nombre del documento mencionan el DNI (Decreto Legislativo 1246, FR-271): el servidor devuelve la advertencia al guardar (`advertencias`) y permite guardar.

### pasos_ruta *(Institución)*

Ruta sugerida de cada trámite (FR-204, FR-235): lista ordenada de pasos (`orden`) con un área activa de la misma institución y una acción (`revisar_requisitos`, `revisar_visto_bueno` (antes `atender`, enmienda 32), `aprobar_firmar`, `notificar`). Al menos un paso. Un paso cuya área se desactiva después sigue figurando en la ruta congelada de los expedientes existentes.

### configuracion_tramites *(Institución)*

Una fila por institución: `plazo_subsanacion_dias` (por defecto 2, de 1 a 10; PA-01) y `umbral_por_vencer_dias` (por defecto 0, que significa «el último día hábil», FR-256). Si no existe la fila, valen los valores por defecto.

### contadores_expediente *(Institución)*

Contador por `(institucion_id, anio)` con `ultimo` (R-204). Se incrementa dentro de la transacción de presentación con `INSERT ... ON CONFLICT DO UPDATE ... RETURNING`. No se borra ni se retrocede.

### borradores_presentacion *(Institución)*

Presentación en preparación (pasos 2 y 3 de la interfaz, R-204 y R-205). Guarda el trámite elegido, el solicitante, **para quién** (`propio` o `representacion`), los datos del beneficiario cifrados (`beneficiario_nombres` **[C]**, `beneficiario_dni` **[C]** con `beneficiario_dni_idx` **[I]**), la situación (`estudiante` con `grado`, o `exalumno` con `anio_egreso`) y la relación (`propio`, `padre`, `madre` o `apoderado`). `expira_en` = creación + 24 horas; un trabajo diario los elimina con sus adjuntos (R-209). Se elimina al presentarse. Un solicitante puede tener varios borradores (se permite presentar el mismo trámite varias veces, PA-06).

### expedientes *(Institución)*

La solicitud (FR-207 a FR-215, FR-228 a FR-243, FR-253, FR-258).

| Campo | Regla |
|-------|-------|
| `anio`, `numero` | Número `AAAA-NNNNNN`; **único `(institucion_id, anio, numero)`**; `numero` entre 1 y 999 999 (R-204) |
| `tramite_id` y `tramite_congelado` | Referencia al trámite y **copia congelada** (`jsonb`: nombre, descripción, requisitos con su condición, ruta y plazo) de la presentación; no es dato personal (FR-253) |
| `costo_congelado` | Costo del trámite al presentarse; es el único monto que usa el pago (FR-217) |
| `solicitante_id` | Cuenta dueña de la casilla que presentó |
| `estado` | Uno de los de la tabla de transiciones de abajo |
| `area_actual_id`, `persona_asignada_id`, `paso_ruta_actual` | Dónde está el expediente; `persona_asignada_id` solo cuando alguien lo tomó |
| `presentado_en` | Fecha y hora de la presentación; se conserva aun si se subsana (FR-231) |
| `inicio_plazo_en` | Gratuito: la presentación; con costo: la aprobación del pago (PA-03); nulo mientras no empieza |
| `vence_en`, `por_vencer_desde` | Resultado de `CalculadoraDePlazos` (R-208); `por_vencer_desde` es el inicio del día del vencimiento |
| `plazo_suspendido`, `dias_restantes_suspension` | Estado de la suspensión por observación (FR-243) |
| `aviso_pago_en`, `archivo_pago_en` | Instantes del aviso del tercer día hábil y del archivo automático (FR-258), solo mientras esté `pendiente_pago` |
| `clave_solicitud` | UUID del envío; **único `(institucion_id, solicitante_id, clave_solicitud)`** para que un reintento devuelva el mismo expediente (FR-212) |
| `borrador_origen_id` | Enmienda 9 (FR-285). UUID del borrador del que salió el expediente, sin clave foránea porque el borrador se borra al enviar. Índice `(institucion_id, solicitante_id, borrador_origen_id)` para responder `borrador_ya_enviado`. Nulo en los expedientes anteriores a la enmienda |
| `version` | Control optimista de concurrencia (R-207) |

Índices: `(institucion_id, estado, area_actual_id, vence_en)`, `(institucion_id, estado, por_vencer_desde)`, `(institucion_id, solicitante_id, presentado_en desc)`.

### beneficiarios *(Institución)*

Una fila por expediente (FR-269, FR-273). `nombres` **[C]**, `dni` **[C]** con `dni_idx` **[I]** (clave de índice de la institución, comparable con el del personal sin descifrar), `situacion` (`estudiante` o `exalumno`), `grado` (obligatorio si es estudiante), `anio_egreso` (obligatorio si es exalumno, entre 1950 y el año actual) y `relacion`. Si el trámite es para sí mismo, los datos son los del propio solicitante y `relacion = propio`. En una representación, `dni_idx` no puede ser igual al del solicitante.

### adjuntos *(Institución)*

Documentos del expediente (FR-209, FR-214, FR-239). Pertenece a un `borrador_id` **o** a un `expediente_id` (restricción `CHECK`: exactamente uno). `rol`: `requisito`, `subsanacion` o `respuesta`; `requisito_id` apunta al requisito del trámite congelado al que responde. `nombre_original` **[C]**, `tipo_contenido` (`pdf`, `jpeg` o `png`, **por firma de bytes**), `tamano_bytes` (hasta 5 242 880), `sha256` del contenido en claro, `clave_objeto` en R2. Límites por expediente: 10 archivos y 20 MB (FR-209). El contenido, cifrado, vive en R2 (R-205). Los adjuntos del solicitante y los de respuesta son de solo inserción; un reemplazo crea un adjunto nuevo. Restricción `UNIQUE uq_adjuntos_institucion_expediente_id_rol` `(institucion_id, expediente_id, id, rol)` (T303), destino de la clave foránea compuesta de `firmas` (ver `firmas`).

### movimientos *(Institución, solo inserción)*

La **hoja de ruta** (FR-230, R-207). `(expediente_id, secuencia)` único. `accion`: `presentado`, `pago_aprobado`, `verificado`, `derivado`, `tomado`, `observado`, `subsanado`, `devuelto`, `enviado_a_aprobacion`, `resuelto`, `notificado`, `archivado`, `plazo_recalculado`, `plazo_suspendido`, `plazo_reanudado`. `actor_id` es nulo cuando actúa el sistema (pago por webhook, archivo automático, recálculo); `actor_rol` guarda el rol del momento. `comentario` **[C]** (puede contener datos personales). `es_desvio` marca una derivación a un área distinta del paso sugerido y `comentario` lleva el motivo (FR-236).

### verificaciones_requisito *(Institución)*

Resultado por requisito de una verificación (FR-266): `(movimiento_id, requisito_clave)` con `conforme`. `requisito_clave` es el identificador del requisito dentro del trámite congelado, o `relacion_estudiante` para la fila «Relación con el estudiante verificada con los registros de la institución» (solo en representaciones). Un movimiento `verificado` o `observado` no puede tener filas incompletas: Application exige una fila por requisito que corresponda.

### observaciones *(Institución)*

Una por observación (FR-231, FR-263). `motivo` **[C]**, `requisitos_observados` (lista de claves), `plazo_subsanacion_hasta` (calculado con la calculadora, `plazo_subsanacion_dias` de la institución), `estado` (`pendiente`, `subsanada`, `vencida`). «Vencida» se **deriva al leer** (`pendiente` con el plazo pasado); no hay trabajo que la marque. Varias por expediente; solo una `pendiente` a la vez. Enmienda 19 (FR-292): `adjuntos_subsanacion` (`uuid[]`, vacío hasta subsanar) guarda los documentos enviados con la subsanación y `movimiento_subsanado_id` el movimiento `subsanado`; los dos se escriben una sola vez, al subsanar. Un adjunto de subsanación lleva el `requisito_id` del requisito observado que corrige. Enmienda 20 (FR-294): `plazo_subsanacion_hasta` se calcula desde el `surte_efecto_en` de la notificación de la observación, que es el día cero y no se cuenta.

### pagos *(Institución)*

Un intento de pago de un expediente (FR-216 a FR-225). `monto` = `expedientes.costo_congelado` (**nunca** un valor del cliente), `moneda` siempre `PEN`, `estado` (`pendiente`, `aprobado`, `rechazado`, `reembolsado`), `modo` (`simulado`, `prueba`, `produccion`), `orden_id` (la orden de Mercado Pago, único por institución; enmienda P111, R-222), `pago_proveedor_id` (el `id` de `transactions.payments[]` de la orden, único por institución cuando existe), `estado_proveedor` (el `status` y `status_detail` de la orden tal cual, sin datos del pagador), `medio_pago` (tipo, por ejemplo `credit_card`, **sin ningún dato de tarjeta**, FR-216), `requiere_revision` y `requiere_reembolso`. Varios intentos por expediente; a lo sumo **un** pago `aprobado` que hace avanzar el expediente (los demás aprobados quedan con `requiere_reembolso`, R-202).

**Enmienda 9**: `url_de_pago` (la dirección de la página de pago de la orden, para devolver el mismo intento mientras siga vigente, FR-277; no es un secreto ni lleva datos personales), `estado_cambiado_en` (último cambio de estado, para el historial de intentos, FR-284; al crear es igual a `creado_en`) y la vigencia de la orden, que no se guarda porque es `creado_en` más 24 horas (R-222). El `medio_pago` guardado se traduce a `tarjeta`, `yape`, `dinero_en_cuenta` u `otro` al mostrarlo (FR-283).

**Enmienda 10**: índice único parcial `ux_pagos_pendiente_con_orden` sobre `(institucion_id, expediente_id)` donde `estado = 'pendiente' AND url_de_pago IS NOT NULL`, para un solo intento pendiente con orden por expediente (FR-277). Al crear un intento nuevo, el pendiente vencido queda con `url_de_pago` nula, sale del índice y sigue `pendiente` por si llega una aprobación tardía.

### ejecuciones_unicas *(Institución, solo inserción)*

Registro de las tareas que deben correr una sola vez por institución (enmienda 10, FR-276, R-226): `institucion_id`, `clave` (texto corto, por ejemplo `plazos.dias_habiles_r223`), `ejecutada_en` y `cantidad` (expedientes cambiados). **Clave primaria `(institucion_id, clave)`**. Se escribe en la misma transacción que los cambios de la tarea. Sin datos personales.

**Transiciones**: `pendiente → aprobado | rechazado`; `rechazado → aprobado` solo si el proveedor aprueba el mismo pago después (reintento del medio de pago); `aprobado → reembolsado` solo por confirmación del proveedor. No se retrocede. La transición a `aprobado` es una actualización condicionada (R-202).

### eventos_pago *(Institución, solo inserción)*

Cada notificación válida recibida (R-202, R-222): `orden_id`, `x_request_id`, `resultado` (`aplicado`, `duplicado`, `ignorado`, `discrepancia`, `error_consulta`) y la hora. **Único `(institucion_id, orden_id, x_request_id)`**. No guarda el cuerpo del mensaje ni datos del pagador (R-20). Las notificaciones con firma inválida **no** generan fila: solo un evento de auditoría con límite de solicitudes.

### reembolsos *(Institución)*

Reembolso manual por Mercado Pago (FR-227, FR-267). `motivo` **[C]** obligatorio, `solicitado_por`, `clave_idempotencia` (UUID enviado como `X-Idempotency-Key`), `estado` (`solicitado`, `confirmado`, `fallido`) y `proveedor_reembolso_id`. Único por pago activo (`solicitado` o `confirmado`): no se reembolsa dos veces. El pago pasa a `reembolsado` solo cuando el webhook confirma. **No existe** ninguna fila ni columna para registrar una devolución hecha por otro medio (enmienda 2 del spec).

**Vista `pagos_por_reembolsar`** (FR-265, FR-267): pagos `aprobado` de expedientes `archivado` o con `requiere_reembolso`, sin reembolso `solicitado` ni `confirmado`.

### credenciales_pago *(Institución)*

Una fila por institución (R-203): `modo`, `access_token` **[C]**, `webhook_secret` **[C]**, `token_fin` (últimos 4), `verificado_en`, `actualizado_por`, `actualizado_en`. Solo el administrador de la institución la escribe; nunca se devuelve el valor en la API.

### firmas *(Institución, solo inserción)*

Firma electrónica simple (FR-246, R-211): `expediente_id`, `adjunto_id` (el documento de respuesta vigente), `firmante_id`, `resultado` (`aprobado` o `denegado`), `motivo` **[C]** (obligatorio si deniega), `sha256` recalculado al firmar y `firmado_en`. Un expediente puede tener varias firmas si se devolvió para corregir (FR-234); la vigente es la última. Una restricción impide firmar un adjunto cuyo `rol` no sea `respuesta`.

Implementación (T303): el motivo se guarda en la columna `motivo_cifrado` (`bytea`, nula), con `CHECK ck_firmas_motivo` `(resultado = 'denegado') = (motivo_cifrado IS NOT NULL)`. La restricción del rol es la columna `adjunto_rol` (siempre `respuesta`, con `CHECK ck_firmas_adjunto_rol`) y la clave foránea compuesta `fk_firmas_documento_de_respuesta` `(institucion_id, expediente_id, adjunto_id, adjunto_rol)` hacia `adjuntos`, que apunta a la restricción `UNIQUE uq_adjuntos_institucion_expediente_id_rol` `(institucion_id, expediente_id, id, rol)` agregada a `adjuntos` en la misma migración. Así la firma solo apunta a un adjunto de respuesta de su propio expediente y de su institución, aunque se escriba SQL directo. La clave foránea `fk_firmas_expediente_institucion` `(institucion_id, expediente_id)` va hacia `expedientes`.

### constancias *(Institución, solo inserción)*

Constancia de presentación, de pago o de notificación (FR-211, FR-225, FR-244; R-206): `tipo`, `codigo` (12 caracteres base32 de Crockford, **único por institución**), `contenido_hash` (SHA-256 del contenido canónico), `referencia_id` (el pago o la notificación, si corresponde) y `emitida_en`. No guarda datos personales: la vista pública (P2) solo muestra tipo, número, fecha y hora e institución. Enmienda 20 (FR-250, FR-294): el contenido canónico de la constancia de notificación incluye `surteEfectoEn`, que se lee de la notificación de su `referencia_id`.

### notificaciones_casilla *(Institución)*

Depósito en la casilla del solicitante (FR-248 a FR-251; R-212). `tipo`: `respuesta` (con `adjunto_id`) o `aviso` (aviso del sistema: tercer día hábil, pago recibido con expediente archivado, observación, recordatorios). `depositada_en`; `surte_efecto_en` (primera hora hábil siguiente si se depositó fuera de horario, Ley 31736); `primera_lectura_en` (acuse automático, PA-12); `plazo_confirmacion_hasta` (cinco días hábiles, solo para `respuesta`); `aviso_correo` y `aviso_sms` (`pendiente`, `enviado`, `fallido`, copiados del estado de los mensajes de la bandeja de salida). Solo el titular de la casilla la lee.

Enmienda 20 (FR-294): `tipo` admite además `observacion`, con `observacion_id` (clave foránea compuesta con `institucion_id` hacia `observaciones`, única cuando no es nula). Se deposita al observar, en la misma transacción que la observación, su constancia de notificación y los mensajes. `titulo` es «Observación del expediente AAAA-NNNNNN», sin el motivo. `plazo_confirmacion_hasta` queda nulo (solo es para `respuesta`). `aviso_correo` y `aviso_sms` empiezan en `pendiente`, y su copia desde la bandeja de salida llega con T303. Restricción `CHECK`: `observacion_id` no nulo si y solo si `tipo = 'observacion'`. Índice `(institucion_id, casilla_id, depositada_en desc)` para la lista de la casilla.

Enmienda 23 (FR-305, FR-306): `aviso_correo` y `aviso_sms` se reemplazan por `mensaje_correo_id` y `mensaje_sms_id`, claves foráneas nulas hacia `mensajes_salientes` (el SMS es nulo si el solicitante no tiene celular). El estado de cada aviso se lee de su mensaje, sin copias: `enviado` si el mensaje se envió, `fallido` si tiene al menos un intento fallido o quedó `fallido`, y `pendiente` en otro caso. Una notificación `respuesta` lleva `adjunto_id` (CHECK: no nulo si y solo si `tipo = 'respuesta'`) y `plazo_confirmacion_hasta`, cinco días hábiles contados desde `surte_efecto_en`. Su `titulo` es «Respuesta del expediente AAAA-NNNNNN», sin el resultado. Índice único parcial `ux_notificaciones_casilla_respuesta` en `(institucion_id, expediente_id) WHERE tipo = 'respuesta'` (FR-307): una sola notificación de respuesta por expediente. Si el guardado choca con él (`23505`), se descarta todo lo de esa solicitud y responde `409 conflicto_de_estado`, igual que con el control por versión.

## Estados del expediente y transiciones permitidas

Estados (FR-228): `pendiente_pago`, `en_revision`, `observado`, `derivado`, `en_atencion`, `para_aprobacion`, `resuelto` (con resultado `aprobado` o `denegado` en la firma), `notificado` y `archivado`. «Registrado» es el estado instantáneo de la presentación: se escribe en el movimiento `presentado` y el expediente pasa en la misma transacción a `pendiente_pago` (con costo) o a `en_revision` (gratuito).

| De | Acción | Quién | A | Efectos |
|----|--------|-------|---|---------|
| — | Presentar | Administrado | `pendiente_pago` o `en_revision` | Número, constancia de presentación, plazo si es gratuito |
| `pendiente_pago` | Pago aprobado | Sistema (webhook) | `en_revision` | Inicia el plazo, constancia de pago |
| `pendiente_pago` | Archivo automático (5 días hábiles) | Sistema (barrido) | `archivado` | Aviso, movimiento a nombre del sistema |
| `en_revision` | Verificar y derivar (todos conformes) | Mesa de partes | `derivado` | Área destino y, si cambia la ruta, desvío con motivo |
| `en_revision` | Observar | Mesa de partes | `observado` | Suspende el plazo; plazo de subsanación; aviso |
| `observado` | Subsanar | Administrado (solicitante) | `en_revision` | Reanuda el plazo; conserva la fecha de presentación |
| `observado` | Archivar como no presentado | Mesa de partes | `archivado` | Solo con la subsanación vencida; aviso |
| `derivado` | Tomar | Responsable de área o director (del área) | `en_atencion` | `persona_asignada_id` |
| `derivado` o `en_atencion` | Devolver al área anterior | Responsable de área o director (del área) | `derivado` o `en_revision` | Motivo obligatorio |
| `en_atencion` | Adjuntar respuesta y enviar a aprobación | Responsable de área o director (del área) | `para_aprobacion` | Hash de la respuesta |
| `en_atencion` | Derivar a otra área o persona | Responsable de área o director (del área) | `derivado` | Desvío con motivo si no es el paso sugerido; el área destino debe tener quien la atienda (`area_sin_personal`) |
| `para_aprobacion` | Aprobar o denegar y firmar | Director | `resuelto` | Firma electrónica simple |
| `para_aprobacion` | Devolver | Director | `en_atencion` | Motivo obligatorio |
| `resuelto` | Notificar | Personal del área notificadora | `notificado` | Depósito en la casilla, constancia, avisos |
| `resuelto` | Devolver para corregir | Personal | `en_atencion` | Conserva la firma anterior (FR-234) |
| `notificado` | Archivar | Personal | `archivado` | — |

Enmienda 19 (FR-237, FR-293): el director actúa sobre `derivado` y `en_atencion` solo si el expediente está en su área, igual que el responsable de área. Verificar y derivar también exige que el área destino tenga quien la atienda (una persona con perfil activo de responsable de área o de director con esa área).

Enmienda 23 (FR-302 a FR-304): resolver no cambia el área actual ni la persona asignada; el resuelto queda en el área que preparó la respuesta. Notificar lo hace mesa de partes en toda la institución o el responsable de área solo si es el área actual. Archivar un notificado lo hace mesa de partes, o el responsable de área o el director del área actual. Antes de notificar, Application recalcula el SHA-256 del documento firmado; si no coincide con `firmas.sha256` de la última firma, responde `409 documento_alterado` sin cambiar nada.

Cualquier otra combinación responde `409 transicion_no_permitida`. **Regla transversal**: ninguna transición del personal se permite si el actor es el solicitante o el beneficiario del expediente (FR-240).

## Catálogo de acciones de auditoría (nuevas)

| Acción | Requerimiento |
|--------|---------------|
| `tramite.creado`, `tramite.editado`, `tramite.activado`, `tramite.desactivado`, `tramite.semilla_cargada` | FR-201, FR-206 |
| `tramite.advertencia_dni` (el trámite se guardó con un requisito que menciona el DNI) | FR-271 |
| `horario.actualizacion_rechazada` (motivo `horario_con_tramites_activos`) | FR-264 |
| `expediente.presentado`, `expediente.presentacion_rechazada` (institución desactivada o sin horario) | FR-207, FR-260, FR-261 |
| `adjunto.subido`, `adjunto.descargado`, `adjunto.rechazado` | FR-209, FR-214, FR-252 |
| `pago.iniciado`, `pago.aprobado`, `pago.rechazado`, `pago.pendiente`, `pago.requiere_revision`, `pago.tardio_registrado` | FR-216 a FR-222, FR-265 |
| `pago.webhook_rechazado` (firma inválida o fuera de tolerancia; sin cuerpo) | FR-219 |
| `pago.webhook_discrepancia` (referencia, monto o moneda distintos) | FR-219 |
| `credenciales_pago.actualizadas` (sin valores) | FR-223 |
| `reembolso.solicitado`, `reembolso.confirmado`, `reembolso.fallido` | FR-227, FR-267 |
| `expediente.verificado`, `expediente.derivado`, `expediente.desvio`, `expediente.tomado`, `expediente.devuelto`, `expediente.enviado_a_aprobacion` (enmienda 12), `expediente.observado`, `expediente.subsanado`, `expediente.resuelto`, `expediente.notificado`, `expediente.archivado`, `expediente.archivado_automatico` | FR-228 a FR-236 |
| `expediente.transicion_rechazada`, `expediente.conflicto_de_estado` | FR-232, FR-238 |
| `expediente.acceso_denegado_propio` | FR-240 |
| `firma.registrada`, `firma.alteracion_detectada` | FR-246 |
| `constancia.emitida` | FR-244 |
| `notificacion.depositada`, `notificacion.leida`, `notificacion.aviso_fallido` | FR-248 a FR-251 |
| `plazo.recalculado` | FR-257 |

Ninguna acción escribe DNI, nombres, correo, celular, tokens, secretos ni comentarios; las entidades se referencian por identificador.

## Reglas de validación (resumen)

| Regla | Origen |
|-------|--------|
| Costo mayor o igual que 0 con dos decimales; plazo entero mayor que 0; nombre único por institución; al menos un requisito; área y ruta de la misma institución | FR-203, FR-204 |
| Activar un trámite exige horario de atención; no se puede vaciar el horario con trámites activos | FR-260, FR-264 |
| Requisito con condición `representante_no_padre_madre` solo se exige si la relación es `apoderado` | FR-270 |
| DNI del beneficiario de 8 dígitos y distinto del solicitante en una representación; grado o año de egreso según la situación | FR-269 |
| Adjuntos: PDF, JPG o PNG por firma de bytes, 5 MB por archivo, 10 archivos y 20 MB por expediente | FR-209 |
| Declaración de veracidad obligatoria para enviar | FR-208 |
| Un solo expediente por envío (clave de solicitud) | FR-212 |
| El monto del pago es el costo congelado; moneda PEN | FR-217 |
| Un pago solo se aprueba por webhook con firma válida y consulta que coincide en referencia, monto y moneda | FR-219 |
| Una transición solo si está en la tabla; la versión esperada debe coincidir | FR-232, FR-238 |
| Observación con plazo de subsanación configurable (por defecto 2 días hábiles) | FR-231 |
| El director no firma sin documento de respuesta; el hash se recalcula al firmar | FR-246 |
| Motivo obligatorio en devolver, denegar, desvío, archivar y reembolsar | FR-234, FR-236, FR-267 |
| Un reembolso solo se solicita una vez por pago y solo a través de Mercado Pago | FR-267 |

## Políticas de seguridad de datos (RLS)

| Tabla | Política |
|-------|----------|
| Todas las tablas del módulo 2 | `institucion_id = app.institucion_id`; sin variable definida, sin filas; `FORCE ROW LEVEL SECURITY` (como el módulo 1) |
| `movimientos`, `firmas`, `constancias`, `eventos_pago` | Además, sin `UPDATE` ni `DELETE` para `mpv_app` |
| `credenciales_pago` | Solo lee y escribe el contexto de institución con rol administrador de la institución (comprobado también en Application); el contexto de plataforma no tiene acceso |
| `adjuntos`, `beneficiarios`, `observaciones`, `notificaciones_casilla` | Además del aislamiento por institución, Application limita por titular o por área; RLS no cubre esa segunda condición y la cubren las pruebas de integración |
| `contadores_expediente` | Aislamiento por institución; actualización permitida solo con la sentencia de incremento (R-204) |
| Endpoint del webhook | Sin sesión: el contexto de institución sale del `Host` (R-02) y la firma se valida con las credenciales de esa institución antes de tocar datos |

Las pruebas de aislamiento del módulo 1 (lectura y escritura cruzada, `IgnoreQueryFilters` con RLS, SQL directo, variable ausente) se repiten **para cada tabla nueva** (R-218).
