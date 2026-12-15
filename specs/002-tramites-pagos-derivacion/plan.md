# Plan de implementación: Módulo 2 — Trámites TUPA, pagos y derivación de expedientes

**Rama**: `002-tramites-pagos-derivacion` | **Fecha**: 2026-12-01 | **Especificación**: [spec.md](./spec.md)

**Entrada**: especificación aprobada del módulo 2 (FR-201 a FR-274, RNF-18 a RNF-26 y sus enmiendas 1 a 5; 13 historias de usuario), lienzo de prototipos versión 37 (pantallas 37 a 60, [docs/prototipos/README.md](../../docs/prototipos/README.md)) y constitución v1.1.0.

**Estado**: borrador para revisión. Este plan no implementa código ni instala paquetes; la implementación se hace solo con tareas aprobadas de `tasks.md` (principio IX), que todavía no existe.

## Resumen

El módulo 2 convierte la plataforma en una mesa de partes que funciona de punta a punta: cada institución publica su catálogo TUPA, el administrado presenta un trámite desde su casilla (para sí mismo o en representación de un estudiante), paga con Mercado Pago Checkout Pro cuando el trámite tiene costo, y el expediente recorre una hoja de ruta (mesa de partes, área, director) con observaciones, derivación, firma electrónica simple y notificación de la respuesta en la casilla con su constancia, todo con plazos en días hábiles y con el aislamiento, el cifrado y la auditoría del módulo 1.

**Enfoque técnico** (detalle en [research.md](./research.md), decisiones R-201 a R-220):

- **Reutiliza sin cambios la arquitectura del módulo 1**: monolito modular en capas con puertos y adaptadores, Aspire 13, API en el mismo origen de cada institución servida por el Worker de Cloudflare, institución por subdominio, filtros globales de EF Core y RLS, sesión de servidor, cifrado de sobre AES-256-GCM con claves por institución, auditoría sin datos personales, HybridCache, Hangfire con bandeja de salida y los mensajes de RNF-16 y RNF-17.
- **Mercado Pago con cliente HTTP tipado propio** detrás del puerto `IPasarelaDePagos`, sin SDK (R-201). El webhook valida `x-signature` con HMAC-SHA256 en tiempo constante y tolerancia de ±5 minutos, consulta el pago a la API con el token de la institución, comprueba referencia, monto y moneda, y aplica una transición condicionada e idempotente (R-202). El monto sale del costo congelado del expediente; el contrato de creación del pago no acepta monto ni moneda.
- **Credenciales de Mercado Pago por institución**, cifradas con su sobre, nunca devueltas por la API y verificadas al guardarlas (R-203).
- **Número de expediente `AAAA-NNNNNN`** con una tabla de contadores incrementada dentro de la misma transacción que el expediente: sin huecos ni duplicados (R-204); el trabajo lento (validar, cifrar y subir adjuntos) ocurre antes, contra un borrador.
- **Adjuntos y respuestas** cifrados en la aplicación con AES-256-GCM y guardados en un bucket privado de R2; descarga solo a través de la API (R-205).
- **Constancias en HTML imprimible** con código de verificación no secuencial y huella SHA-256: sin biblioteca de PDF (R-206).
- **Plazos** con una calculadora pura de Domain sobre `ICalendarioInstitucional`, con suspensión por observación y recálculo al cambiar el horario (R-208); **trabajos** de Hangfire por barrido, no uno por expediente (R-209).
- **Simulador local de webhooks** firmados (solo `Development` y `Testing`) y **túnel de Cloudflare** para la demostración con la misma topología que producción (R-210).
- **Enmienda cruzada al horario**: `409 horario_con_tramites_activos`, con un puerto en Application del módulo 1 que implementa el módulo 2 (R-215).
- **Ningún paquete nuevo**, NuGet ni npm (R-216).
- **Interfaz**: 24 pantallas nuevas (37 a 60) con los tokens de diseño de RNF-14, presentación en cuatro pasos y estados vacío, cargando, error y éxito.

## Alcance de la entrega

**La entrega es el 11 de diciembre de 2026 y el objetivo es tener todo listo el 9** (decisión de la aprobación del plan, enmienda 5 del spec). El plan se aprueba el 1 de diciembre, así que hay unos ocho días de trabajo. **Con esta fecha entran todas las historias P1** (1 a 9, 12 y 13). El módulo se implementa igualmente en **cortes verticales**, que se pueden entregar por separado, en este orden; el orden de recorte solo se usa **si hay retraso** y va de abajo hacia arriba:

| Corte | Contenido | Historias |
|-------|-----------|-----------|
| 1 | Catálogo TUPA, semilla y horario con trámites activos | 1 |
| 2 | Presentación (borrador, adjuntos, beneficiario, número, constancia) | 2 |
| 3 | Pago con Mercado Pago, webhook, simulador, credenciales | 3 |
| 4 | Bandejas, verificación, derivación, observación, subsanación y hoja de ruta | 4, 5, 9, 12 |
| 5 | Firma, notificación en casilla, constancias y avisos | 6, 7 |
| 6 | Plazos, alertas, barrido (aviso del tercer día y archivo automático) | 8 |
| 7 | Pagos por reembolsar y reembolso manual | 13 |
| 8 (opcional) | Verificación pública de constancias | 10 (P2) |

**Corte 8 (opcional, P2)**: verificación pública de constancias (historia 10; el endpoint ya está en el contrato como `x-prioridad: P2`). Se hace solo si, terminados los cortes 1 a 7, sobra tiempo antes del 9 de diciembre; su pantalla pública no está en el lienzo y habría que diseñarla y aprobarla antes. **Fuera de este plan**: la conciliación completa con contrastación (historia 11, P2). El asistente virtual y los reportes son del módulo 4.

**Orden de recorte si hay retraso** (de lo primero que se recorta a lo último): corte 8; recordatorios del barrido (corte 6, sin el aviso del tercer día ni el archivo automático, que son requisitos); alertas de vencimiento con caché; reembolso manual de la historia 13 (corte 7, pero se conserva el aviso del pago tardío). Nunca se recortan los cortes 1 a 5, que contienen los tres flujos críticos de la constitución (presentar, pagar y notificar).

**Ajuste de orden**: la calculadora pura de plazos (`CalculadoraDePlazos`) se construye en los fundamentos, antes del corte 1, porque la usan los cortes 2 (plazo del trámite gratuito), 3 (inicio del plazo al aprobarse el pago), 4 (suspensión por observación) y 5 (cómputo de la notificación); el corte 6 conserva lo que depende del tiempo: barrido, recálculo y alertas.

## Convención de identificadores de commit

Igual que en el módulo 1: los commits del proceso de especificación (especificación, plan, tareas y enmiendas) usan el prefijo **P** y los de implementación el prefijo **T** con el identificador de su tarea de `tasks.md`; la numeración de cada prefijo es continua y no se reutiliza. Las tareas del módulo 2 se numeran **T201 a T345** (el módulo 1 llegó a T178; la primera versión de la lista, T142 a T286, chocaba y se corrigió en P110). Los artefactos de este plan se confirmaron como P093 (`research.md`), P094 (`data-model.md`), P095 (`contracts/openapi.yaml`), P096 (`quickstart.md`), este plan y la documentación de arquitectura, cada uno por separado.

## Contexto técnico

**Lenguaje y versión**: C# sobre .NET 10 (backend); TypeScript con React y Vite (frontend). Sin cambios.

**Dependencias principales**: **todas las del módulo 1; ninguna nueva** (ver R-216). El módulo usa, ya aprobadas y presentes en `Directory.Packages.props` y `web/package.json`: EF Core 10 con Npgsql, FluentValidation, `Microsoft.Extensions.Http.Resilience`, HybridCache con Redis, Hangfire con `Hangfire.PostgreSql`, `AWSSDK.S3`, y en el frontend React, React Router, TanStack Query, React Hook Form, Zod y `openapi-fetch`/`openapi-typescript`. Sin MediatR ni AutoMapper (principio VI).

**Almacenamiento**: PostgreSQL (19 tablas nuevas, con RLS), Redis (caché de alertas y calendario), Cloudflare R2 (un **bucket privado nuevo** para documentos, además del de logotipos, que se crea en la fase de despliegue; en desarrollo y pruebas los documentos van cifrados en el almacén local `.dev-datos/documentos`, como los logotipos, R-205). La clave maestra sale de Azure Key Vault o, desde la enmienda 24 (P156), de una variable de entorno secreta de Render elegida de forma explícita (R-227). Las credenciales de Mercado Pago van cifradas en la base, no en la bóveda ni en variables de entorno.

**Servicios externos nuevos**: Mercado Pago (API de **Orders** de Checkout Pro: crear, consultar y reembolsar la orden; webhooks del tópico de órdenes; enmienda P111, R-222: el panel de Mercado Pago advierte que la API de Preferences será descontinuada). Detrás del puerto `IPasarelaDePagos`; el simulador reemplaza al proveedor en desarrollo y pruebas. Checkout Pro de Perú ofrece tarjeta de crédito o débito, cuenta de Mercado Pago y Yape sin integración adicional; el sistema no distingue el medio (R-221).

**Pruebas**: xUnit, integración con Testcontainers, NetArchTest, Playwright con axe, Coverlet con el umbral de 90 % por grupo (R-218). Los flujos críticos de la constitución para el módulo son **presentar un trámite, pagar y notificar en la casilla**.

**Validación del contrato OpenAPI**: el contrato del módulo 2 ([contracts/openapi.yaml](./contracts/openapi.yaml), 48 operaciones, 39 esquemas) se validó al planificar con `openapi-typescript`. El linter de la integración continua del módulo 1 se extenderá al segundo contrato con la misma regla de datos personales y tokens fuera de rutas y consulta; la herramienta ya está aprobada.

**Plataforma de destino**: ~~backend en Azure Container Apps~~. **Enmienda 24 (P156, 2026-12-13)**: por el bloqueo de la cuenta de Azure, el backend corre como contenedor Docker en **Render** (plan gratuito para la entrega y después la instancia de pago más pequeña), con PostgreSQL en Neon, Redis en Upstash y el frontend, el Worker, el DNS, la CDN y R2 en Cloudflare, sin cambios de arquitectura (R-227). El plan gratuito de Render apaga el servicio tras 15 minutos sin solicitudes, con el mismo efecto que las réplicas mínimas 0: el barrido de expedientes corre al volver el tráfico (R-209). En producción, la instancia de pago no se apaga y cumple lo que T317 pedía con la réplica mínima.

**Tipo de proyecto**: aplicación web (API más aplicación de una sola página) con orquestación. Sin cambios.

**Objetivos de rendimiento** (propuestos, a validar con k6):

- Catálogo público y seguimiento del administrado: p95 menor de 300 ms.
- Bandeja del personal con 5 000 expedientes de una institución: menos de 2 s (RNF-22).
- Webhook de pago: p95 menor de 2 s, incluida la consulta a Mercado Pago (la espera máxima de esa consulta es de 8 s).
- Presentación de un trámite (transacción final): menos de 500 ms sin contar la subida de adjuntos.
- Presentación de un trámite gratuito en cuatro pasos y menos de 5 minutos (SC-201).

**Restricciones**:

- Aislamiento total entre instituciones verificado con pruebas, también en el webhook (SC-207).
- Ningún dato de tarjeta, token, secreto ni dato personal en registros ni trazas (SC-204, SC-007).
- Un pago solo se confirma por webhook con firma válida y consulta; nunca por la redirección (FR-219, FR-220).
- El monto lo fija el servidor (FR-217).
- Backend sin estado; WCAG 2.1 AA; diseño primero para celular; la solución abre y compila en Visual Studio 2026.

**Escala y alcance**: de 3 a 50 instituciones, decenas de presentaciones por hora y por institución, hasta 5 000 expedientes abiertos por institución; 24 pantallas nuevas; 74 requerimientos funcionales (FR-201 a FR-274) y 9 no funcionales (RNF-18 a RNF-26). Los valores de escala son supuestos de dimensionamiento.

## Verificación contra la constitución

*Puerta: debe aprobarse antes de la fase 0 y re-evaluarse tras el diseño de la fase 1.*

Resultado de la evaluación inicial y de la posterior al diseño: **sin violaciones y sin excepciones**. Se registran cinco tensiones que el diseño resolvió (última sección de la tabla). La enmienda 24 (P156) agrega una desviación aprobada del principio III para el despliegue en Render, justificada en «Desviación aprobada». La enmienda 30 (P164) agrega una desviación aprobada del principio I (alertas por SMS de la Ley 31736) mientras el canal SMS esté apagado, justificada en «Desviación aprobada (enmienda 30)».

| Principio | Cumple | Evidencia y mitigación |
|-----------|--------|------------------------|
| **I. Cumplimiento normativo** | Sí | Normas identificadas en el spec: Ley 27444 (observación y subsanación con 2 días hábiles por defecto, suspensión del plazo, plazos en días hábiles), Ley 31736 (alertas por correo y SMS, notificación solo en día hábil y horario, `surte_efecto_en` a primera hora del siguiente día hábil, constancia y cinco días hábiles para confirmar, R-212), Ley 29733 (cifrado del beneficiario y de los documentos, minimización) y Decreto Legislativo 1246 (no se exige copia del DNI, advertencia en el editor de trámites, R-214). **Pendientes de verificación en El Peruano** (no bloquean el plan): el número del artículo de observaciones del TUO (PA-01) y el literal exacto del Decreto Legislativo 1246; la interfaz no cita números. La convención de cómputo de plazos (día cero no contado, vencimiento al cierre del último tramo) es una decisión de diseño sujeta a validación legal (R-208). **Desviación aprobada (enmienda 30, P164)**: con el canal SMS apagado las notificaciones alertan solo por correo (ver «Desviación aprobada (enmienda 30)» y R-232) |
| **II. Aislamiento multiinstitucional** | Sí | Las 19 tablas nuevas llevan `institucion_id`, filtro global y RLS forzada (data-model). El webhook no tiene sesión, pero la institución sale del `Host` que fija el Worker y la firma se valida con las credenciales de **esa** institución antes de tocar datos (R-202). Ningún endpoint recibe el identificador de institución del cliente. Pruebas de aislamiento por cada tabla nueva (R-218). Los trabajos reciben el `institucion_id` y fijan el contexto |
| **III. Seguridad primero** | Sí | AES-256-GCM para los adjuntos, las respuestas, el beneficiario, los comentarios y las credenciales de pago, con el sobre por institución y claves en Key Vault (producción) o User Secrets (desarrollo) (R-203, R-205, R-214). **Desviación aprobada (enmienda 24, P156)**: mientras la API corra en Render, la clave maestra está en una variable de entorno secreta de Render y no en Key Vault (ver «Desviación aprobada» más abajo y R-227). Ningún secreto en el código ni en el repositorio. Registros sin datos personales, tokens ni cuerpos del webhook (R-202, R-20 del módulo 1). Descargas con `nosniff` y `no-store` |
| **IV. Pagos seguros** | **Sí (aplica por primera vez)** | Monto calculado por el servidor a partir del TUPA congelado; el contrato del pago no tiene campos de monto ni moneda (FR-217, `contracts/openapi.yaml`). Pago válido solo tras verificar la firma del webhook y consultar el pago directamente a Mercado Pago (R-202). Idempotencia en tres capas: clave única del evento, transición condicionada con bloqueo de fila y clave de idempotencia en reembolsos (R-202, R-201). El navegador nunca confirma un pago (FR-220) |
| **V. Pruebas obligatorias** | Sí | xUnit para cada regla (plazos, transiciones, firma del webhook, monto, número de expediente, hash); integración con Testcontainers para cada endpoint; NetArchTest para las capas y para que el simulador no llegue a producción; Playwright en los tres flujos críticos; cobertura de 90 % por grupo con Coverlet (R-218). El adaptador simulado permite probar el webhook sin red |
| **VI. Arquitectura** | Sí | Domain sin dependencias (calculadora de plazos, transiciones, firma de webhook, reglas de archivos), Application con casos de uso y puertos nuevos (`IPasarelaDePagos`, `IAlmacenDeDocumentos`, `IConsultaDeTramitesActivos`), Infrastructure con los adaptadores, Api solo con controladores. Sin MediatR ni AutoMapper. Backend sin estado: el borrador vive en la base y los trabajos hacen barrido sobre columnas. Solución `.slnx` para Visual Studio 2026 |
| **VII. Accesibilidad y simplicidad** | Sí | Presentación en **cuatro pasos** (máximo cinco): elegir trámite, ¿para quién?, adjuntar, declarar y enviar. Lienzo con etiquetas reales, foco en errores y contraste verificados. La complejidad añadida (beneficiario, requisitos condicionales, lista de verificación) responde a requerimientos explícitos |
| **VIII. Trazabilidad** | Sí | Matriz de la sección «Trazabilidad» (FR → componentes → pruebas); las tareas y los commits llevarán su identificador |
| **IX. SDD estricto** | Sí | Este plan no implementa código ni instala nada; espera la aprobación para generar `tasks.md`. Cada artefacto del plan se confirmó por separado |
| **Restricciones técnicas y de seguridad** | Sí | Consulta previa antes de instalar paquetes (ninguno), borrar archivos o cambiar la arquitectura; respuestas y comentarios en español; sin datos personales en registros; tratamiento conforme a la Ley 29733 |
| **Flujo y puertas de calidad** | Sí | Compilación, pruebas unitarias, de integración y de arquitectura en verde, cobertura de 90 % por grupo, revisión de secretos y Playwright de presentar, pagar y notificar antes de la entrega (ver [quickstart.md](./quickstart.md)) |

**Tensiones resueltas en el diseño**

1. **Endpoint público con aislamiento por RLS**: el webhook no tiene sesión que fije la institución, pero la resuelve el `Host` del Worker y la firma se valida con las credenciales de esa institución antes de cualquier lectura o escritura de datos.
2. **Dependencia circular entre módulos**: el horario (módulo 1) debe saber si hay trámites activos (módulo 2). Se resuelve con un puerto en Application del módulo 1 que el módulo 2 implementa; una prueba de arquitectura impide que el módulo 1 referencie tipos del módulo 2 (R-215).
3. **Confirmación solo por webhook frente a la pérdida de un webhook**: un trabajo marca para revisión los pagos pendientes antiguos pero **no aprueba**; el administrador los contrasta (historia 11, P2) (R-202).
4. **Cifrado de documentos con GCM sin partir el archivo**: viable por el límite de 5 MB y 20 MB por expediente; se lee con tope de bytes y no se confía en `Content-Length` (R-205).
5. **Simulador de pagos y producción**: el adaptador simulado y las rutas `/dev/mercadopago/*` solo se registran en `Development` y `Testing`; si el modo es `Simulado` en otro entorno la aplicación no arranca y una prueba lo verifica (R-210, FR-262).

**Desviación aprobada (enmienda 24, P156, 2026-12-13)**

- **Principio afectado**: III. Seguridad primero, «las claves de cifrado DEBEN residir en Azure Key Vault en producción».
- **Desviación**: mientras la API corra en Render, la clave maestra (KEK) de 256 bits está en la variable de entorno secreta `Cifrado__ClaveMaestra` de Render. La API la usa solo si `Cifrado__Proveedor` vale `VariableDeEntorno`. Sin ese valor, fuera de desarrollo se sigue exigiendo Key Vault (falla cerrada), y la clave local de desarrollo y la bóveda falsa se siguen rechazando.
- **Justificación**: la cuenta de Azure está bloqueada por facturación y la entrega es el 15/12/2026. Render no tiene una bóveda de claves. Sus variables secretas se guardan cifradas, no aparecen en el repositorio ni en los registros, y solo las ve quien administra el servicio. Los demás secretos ya podían ir en variables de entorno según el mismo principio III.
- **Qué se pierde**: la KEK deja de ser no extraíble. Quien administre el servicio de Render puede leerla, y no hay registro de uso de la clave como el de Key Vault. Se mitiga con una KEK generada en el equipo de la persona responsable, sin pasar por la terminal ni por el repositorio, guardada solo en Render y en un gestor de contraseñas, y con la cuenta de Render protegida por un segundo factor (R-227).
- **Aprobación y salida**: la aprueba la persona responsable el 2026-12-13. Para volver a Key Vault hay que reenvolver con la KEK de Key Vault las claves de las instituciones (`claves_institucion`) y fijar como semilla de plataforma la clave maestra actual, envuelta con la KEK, para que los índices ciegos no cambien. Esa migración necesita su propia tarea (R-227). La constitución no se modifica en esta enmienda.

**Desviación aprobada (enmienda 30, P164, 2026-12-13)**

- **Principio afectado**: I. Cumplimiento normativo, «Ley 31736 sobre la casilla electrónica: toda notificación DEBE generar alertas por correo electrónico y SMS, y estas son requisito de validez de la notificación».
- **Desviación**: con `Mensajeria:CanalSms = Apagado` (el valor por defecto), las notificaciones de la casilla generan solo la alerta por correo. El registro y la activación de invitaciones verifican solo el correo, y el celular del administrado es un dato de contacto opcional sin verificar.
- **Justificación**: la cuenta de Twilio es de prueba y rechaza los SMS con texto propio (código de error 572006, visto en los registros de Render gracias a T469). La persona responsable decide no pagar Twilio por ahora. Pedir y verificar un celular que no se usa contradice el principio de proporcionalidad de la Ley 29733. El sistema es una entrega académica: no emite notificaciones con efectos legales reales.
- **Qué se pierde**: con el canal apagado, una notificación sin alerta por SMS podría no cumplir el requisito de validez de la Ley 31736 si el sistema se usara con efectos legales. El canal se enciende con una variable, sin cambiar código, y el adaptador de Twilio y sus pruebas se conservan.
- **Aprobación y salida**: la aprueba la persona responsable el 2026-12-13. Antes de notificar con efectos legales hay que encender el canal (cuenta de pago de Twilio, `Mensajeria__CanalSms = Encendido`), implementar la verificación del celular definida en la spec (sesión de la enmienda 30) y publicar los textos legales definitivos (T096 del módulo 1), o validar con asesoría legal la notificación solo por correo. La constitución no se modifica en esta enmienda. Si la desviación se vuelve permanente, la persona responsable debe enmendarla (R-232).

### Re-evaluación tras el diseño de la fase 1

El [modelo de datos](./data-model.md) y el [contrato](./contracts/openapi.yaml) mantienen todas las conclusiones:

- Ninguna tabla de institución queda sin `institucion_id`, filtro y política RLS; las de solo inserción (`movimientos`, `firmas`, `constancias`, `eventos_pago`) no dan `UPDATE` ni `DELETE`.
- Ningún endpoint recibe el identificador de institución del cliente, ni el webhook. Ningún token ni dato personal viaja en la ruta ni en la consulta: la única excepción documentada es `data.id` del webhook (identificador de la orden de Mercado Pago, no es dato personal ni token).
- Ninguna respuesta devuelve credenciales de pago ni datos de tarjeta; el DNI del solicitante y del beneficiario se enmascaran en el personal.
- La creación del pago no tiene campos de monto, moneda ni trámite.

## Estructura del proyecto

### Documentación de esta funcionalidad

```text
specs/002-tramites-pagos-derivacion/
├── spec.md              # Especificación aprobada (enmiendas 1 a 4)
├── plan.md              # Este documento
├── research.md          # Decisiones técnicas (R-201 a R-220)
├── data-model.md        # Modelo de datos con diagrama entidad-relación
├── quickstart.md        # Guía de validación de punta a punta
├── contracts/
│   └── openapi.yaml     # Contrato de la API (OpenAPI 3.1)
├── checklists/
│   └── requirements.md  # Lista de calidad de la especificación
└── tasks.md             # Lo genera /speckit-tasks (no existe todavía)

docs/arquitectura/        # Actualizada con el módulo 2, marcando lo planificado
docs/prototipos/README.md # Lienzo versión 37
```

### Código fuente (carpetas nuevas, hermanas de las del módulo 1)

```text
src/
├── MesaPartes.Domain/
│   ├── Tramites/            # Trámite, Requisito (con condición), PasoDeRuta, reglas de costo, plazo y nombre
│   ├── Expedientes/         # Expediente, estados y tabla de transiciones, Movimiento, Observacion, regla del propio expediente, Beneficiario
│   ├── Plazos/              # CalculadoraDePlazos, Suspension (usa ICalendarioInstitucional)
│   ├── Pagos/               # Pago y sus estados, FirmaDeWebhook, traducción de estados del proveedor, Reembolso
│   ├── Documentos/          # Firma de bytes (PDF, JPG, PNG), límites de tamaño y cantidad, huella SHA-256
│   ├── Firmas/              # Firma electrónica simple y verificación del hash
│   ├── Constancias/         # Código de verificación, contenido canónico y huella
│   └── Notificaciones/      # Notificación en la casilla, surte efecto, plazo de confirmación
├── MesaPartes.Application/
│   ├── Tramites/            # Catálogo público, administración, semilla, configuración
│   ├── Presentacion/        # Borrador, adjuntos, envío idempotente, número de expediente
│   ├── Pagos/               # Iniciar pago, procesar notificación, credenciales, reembolsos
│   ├── Expedientes/         # Seguimiento del administrado, subsanación, constancias
│   ├── Gestion/             # Bandejas, alertas, verificar y derivar, observar, tomar, respuesta, devolver, resolver, notificar, archivar
│   ├── Notificaciones/      # Depósito y lectura en la casilla, avisos
│   ├── Plazos/              # Recálculo de vencimientos y barrido
│   └── Puertos/             # IPasarelaDePagos, IAlmacenDeDocumentos, IConsultaDeTramitesActivos, IGeneradorDeCodigos
├── MesaPartes.Infrastructure/
│   ├── Pagos/               # ClienteMercadoPago (HttpClient tipado), PasarelaSimulada (solo Development y Testing)
│   ├── Almacenamiento/      # AlmacenDeDocumentosLocal (desarrollo y pruebas, cifrado, en .dev-datos) y AlmacenDeDocumentosR2 (bucket privado, cifrado en la aplicación, despliegue)
│   ├── Persistencia/        # Configuraciones EF, migraciones y políticas RLS de las 19 tablas nuevas, consulta de trámites activos
│   └── TareasEnSegundoPlano/# BarridoDeExpedientes, RecalcularVencimientos, RevisarPagosPendientes, LimpiarBorradores
├── MesaPartes.Api/
│   ├── Controladores/       # Tramites, Presentaciones, Expedientes, Pagos, WebhookMercadoPago, CasillaNotificaciones, Gestion, AdminTramites, AdminPagos, DevMercadoPago (solo Development)
│   └── Configuracion/       # Registro condicional del simulador y límite de cuerpo para adjuntos
web/
├── src/areas/
│   ├── administrado/        # tramites, presentacion, pago, expedientes (casilla, seguimiento, subsanar, notificación, constancia)
│   ├── institucion/         # tupa, pagos (credenciales y por reembolsar)
│   └── personal/            # bandejas, expediente y hoja de ruta, verificar, observar, firmar, notificar
tests/                       # Las mismas cuatro carpetas del módulo 1, con pruebas del módulo 2
e2e/                         # Playwright: presentar, pagar y notificar
```

**Desviación de ruta (T285, 2026-12-06)**: las pruebas de Playwright viven en `web/e2e/`, con `web/playwright.config.ts`, y no en `e2e/` en la raíz. `@playwright/test` y `@axe-core/playwright` se instalaron en `web/` (T387), y solo desde ahí se resuelven sin un `package.json` nuevo en la raíz. Se corren con `npm run e2e` en `web/` contra el stack de Aspire. La dirección y las cuentas van por variables de entorno (`web/e2e/apoyo.ts`), y sin ellas las pruebas se omiten. Las tareas que nombran `e2e/…` (T267 y siguientes) usan `web/e2e/…`.

**Decisión de estructura**: se agrupa por funcionalidad dentro de cada capa, igual que en el módulo 1, sin crear proyectos nuevos. Los trabajos de segundo plano viven en Infrastructure y solo llaman a casos de uso de Application. El simulador vive en Infrastructure y su registro condicional en Api.

### Reglas de capas que se verifican con NetArchTest

Las seis del módulo 1 más cuatro nuevas:

7. Application del módulo 1 no referencia tipos del módulo 2 (el puerto `IConsultaDeTramitesActivos` es la única conexión).
8. El adaptador simulado, el firmador de webhooks de prueba y los controladores `/dev/mercadopago/*` no son alcanzables desde el registro de producción.
9. Ningún tipo fuera de `Infrastructure.Pagos` llama a la API de Mercado Pago, y ningún DTO de creación de pago tiene propiedades de monto o moneda.
10. Toda entidad nueva con `institucion_id` implementa `IPerteneceAInstitucion` y tiene filtro global; las tablas de solo inserción no exponen operaciones de actualización.

## Referencias de interfaz

Las 24 pantallas nuevas del lienzo versión 37 y su correspondencia con el diseño (nombres de endpoints del [contrato](./contracts/openapi.yaml)):

| Pantalla | Área del frontend | Endpoints principales |
|----------|-------------------|-----------------------|
| 37 Catálogo público, 38 Detalle del trámite | `administrado/tramites` | `listarTramitesPublicos`, `obtenerTramitePublico` |
| 60 ¿Para quién?, 39 Adjuntar, 40 Declarar y enviar | `administrado/presentacion` | `crearBorrador`, `obtenerBorrador`, `subirAdjuntoDeBorrador`, `quitarAdjuntoDeBorrador`, `enviarBorrador` |
| 41 Pago, antes; 42 Pago, durante; 43 Pago, resultado | `administrado/pago` | `iniciarPago`, `obtenerEstadoDelPago` (el retorno de Mercado Pago solo consulta el estado guardado) |
| 44 Casilla, 45 Seguimiento, 46 Subsanar | `administrado/expedientes` | `listarMisExpedientes`, `obtenerMiExpediente`, `subirAdjuntoDeSubsanacion`, `subsanarExpediente`, `descargarAdjunto` |
| 47 Notificación recibida, 48 Constancia | `administrado/expedientes` | `listarNotificaciones`, `abrirNotificacion`, `listarConstancias`, `obtenerConstancia` |
| 49 Lista de trámites, 50 Formulario de trámite | `institucion/tupa` | `listarTramitesDeAdministracion`, `crearTramite`, `editarTramite`, `activarTramite`, `desactivarTramite`, `cargarTupaDeEjemplo` |
| 51 Pagos en línea y pagos por reembolsar | `institucion/pagos` | `obtenerEstadoDeCredencialesDePago`, `guardarCredencialesDePago`, `listarPagosPorReembolsar`, `solicitarReembolso` |
| 26 Horario (módulo 1, ampliada) | `institucion/*` | `actualizarHorarioConTramites` (409 `horario_con_tramites_activos`) |
| 52 a 54 Bandejas | `personal/bandejas` | `obtenerBandeja`, `obtenerAlertas` |
| 55 Expediente y hoja de ruta | `personal/expediente` | `obtenerExpedienteDeGestion`, `tomarExpediente`, `adjuntarRespuesta`, `enviarAAprobacion`, `devolverExpediente`, `archivarExpediente` |
| 57 Verificar y derivar, 56 Observar | `personal/expediente` | `verificarYDerivar`, `observarExpediente`, `obtenerAreasDeGestion` (enmienda 14, P130), `observacion` y `plazoSubsanacionDias` de `obtenerExpedienteDeGestion` (enmienda 17, P133) |
| 58 Aprobar y firmar, 59 Notificar | `personal/expediente` | `resolverExpediente`, `notificarExpediente` |

**Reglas de interfaz heredadas**: tokens de RNF-14 (Tailwind 4), mensajes claros y foco en errores (RNF-16, lo verifican las pruebas de interfaz), encabezado institucional (RNF-17), `CampoDeContrasena` en los campos de credenciales de pago (RNF-15), subida de archivos con progreso mediante `XMLHttpRequest` (sin paquetes nuevos).

**Pantallas de escritorio del lienzo versión 41 (enmienda 21, RNF-31)**: las 14 pantallas de `docs/prototipos/v41` no cambian los endpoints ni las áreas de la tabla anterior. Solo cambia la presentación de las pantallas del administrado (`administrado/*`, ingreso, segundo factor e invitación en `comun/*`) y la lista de personal y la bandeja de mesa de partes (`institucion`, `personal/bandejas`), con un ancho de contenido propio por pantalla dentro del tope de 72 rem de RNF-30. La base compartida (ancho por pantalla, botones al ancho de su texto y migas de pan) está en `web/src/componentes` y `web/src/rutas/disenos.tsx`. La pestaña «En trámite» y las acciones «Reenviar invitación» y «Cancelar invitación» no están en el contrato y quedan fuera de esta entrega.

**Diferencias detectadas entre el lienzo y la especificación** (a resolver en las tareas, sin cambiar el alcance):

- La pantalla 48 dice «Descargar en PDF»; con la decisión de R-206 el botón dice «Imprimir o guardar como PDF» (HTML imprimible).
- La pantalla 41 muestra el aviso de entorno de prueba solo con el selector `entorno`; en la implementación depende del modo de la credencial guardada.
- El lienzo no dibuja la página de pago simulada (`/dev/mercadopago/checkout/...`): es de desarrollo y no forma parte del producto.
- El rótulo se adapta al tipo de institución, **confirmado** en la aprobación del plan: «TUPA» en las públicas y «Tarifario» en las privadas, con un solo catálogo (R-220, FR-274). El lienzo muestra siempre «TUPA».
- La pantalla 41 (lienzo versión 37) anuncia «Puede pagar con tarjeta o Yape» (FR-216, R-221).
- Enmienda 23 (prototipos de `docs/prototipos/cortes5a7`, P149): las pantallas 58 y 59 leen `firma.sha256Actual`, `notificacionPrevista` y `notificacion` de `obtenerExpedienteDeGestion`, y la bandeja agrega las vistas `por_notificar` y `notificados` (FR-302 a FR-306). No se implementan «Reintentar el SMS ahora», «adjuntado por» ni la frase del reembolso en la notificación denegada. «Devolver a Dirección, para corregir la respuesta» se escribe «Devolver para corregir la respuesta». Mandan RNF-31 y las reglas de texto sobre el dibujo (sin dos puntos en medio, fechas dd/mm/aaaa, horas con a. m. y p. m.). El estado de los avisos se lee de `mensajes_salientes` por `mensaje_correo_id` y `mensaje_sms_id`, así que el módulo 1 no conoce las notificaciones (regla de arquitectura 7).

## Enmienda 32: legajo, flujo por instancias, entregable firmado y botones (P166)

Decisiones en `spec.md` (sesión 2026-12-14, enmienda 32, FR-308 a FR-325 y RNF-32), `research.md` (R-234) y los contratos. Sin cambios de arquitectura en capas.

- **Domain.** `RolDeAdjunto.Interno`. La acción de ruta `revisar_visto_bueno` (antes `atender`). El visto bueno como movimiento sin valor de firma. Reglas de quién ve el legajo y de cuándo se devuelve (nunca después de firmar).
- **Application.** Casos de uso de legajo, documentos internos, dar visto bueno y derivar, seguimiento, reconsulta de pago y generación del entregable detrás del puerto `IGeneradorDeEntregable`. Sin MediatR ni AutoMapper.
- **Infrastructure.** Adaptador del entregable con PDFsharp 6.2.4 (MIT) para unir y QuestPDF (R-224) para la hoja de firma, **sujeto a la aprobación de la persona responsable (T494)**. Migraciones: rol `interno`, acción `revisar_visto_bueno`, huella del entregable e índice de movimientos para el seguimiento.
- **Api.** Rutas nuevas bajo `/gestion/expedientes/{id}` para documentos del legajo, documentos internos, `dar-visto-bueno-y-derivar` y la vista `seguimiento`, y `POST /expedientes/{id}/pagos/reconsultar`.
- **Componente de botón compartido (RNF-32, FR-325).** Se amplía `web/src/componentes/Boton.tsx`, que ya garantiza 44 px, foco visible y `cargando`. Variantes `principal` (relleno), `secundario` (con borde) y `devolucion` (con borde y color de advertencia, nueva). Propiedad `razonDeshabilitado`, un texto cercano enlazado con `aria-describedby` que se muestra cuando el botón está deshabilitado. `cargando` deshabilita el botón y evita el doble clic. `asChild` permite que un enlace de navegación (por ejemplo «Abrir» hacia el expediente) tome el aspecto de botón sin dejar de ser un enlace accesible. Un componente `EnlaceDeNavegacion` es la única forma de un enlace subrayado y solo sirve para navegar (Volver a mi bandeja, Volver al expediente). Una prueba de arquitectura de la web prohíbe un `<a>` o `<Link>` con subrayado fuera de ese componente y de los textos corridos, y otra comprueba un solo botón `principal` por pantalla.
- **Alcance del Bloque 3 (diferible).** Sesión por inactividad con aviso (FR-323) y «Mi cuenta» del superadministrador (FR-324). Si se difieren, no bloquean la entrega.

| Riesgo de la enmienda 32 | Impacto | Mitigación |
|---|---|---|
| El paquete de PDF no se aprueba o su licencia cambia (PDFsharp 6.5.0 figura como AGPL) | Alto: sin entregable firmado | Fijar 6.2.4, confirmar la licencia al instalar (T494) y dejar el puerto para cambiar de biblioteca |
| Un PDF subido por Dirección no se puede unir (cifrado o dañado) | Medio | Rechazarlo al subir con `422 pdf_no_procesable`, antes de firmar |
| El visto bueno se confunde con una firma | Alto (valor probatorio) | Se guarda sin hash de documento ni valor de firma y la interfaz lo llama «visto bueno» |
| Renombrar la acción `atender` rompe rutas ya guardadas y el contrato generado | Medio | Migración del dato, esquemas del cliente regenerados y prueba de conformidad con el contrato |
| La reconsulta de pago abre un camino distinto al webhook | Alto (principio IV) | Mismo procesamiento idempotente, credencial de la institución y límite de una consulta cada 5 segundos |

## Enlaces con token (correo y SMS)

Este módulo **no introduce enlaces con token**. Los avisos por correo y SMS (observación, aviso del tercer día, pago recibido, respuesta depositada, recordatorios) llevan un enlace a una ruta fija de la interfaz que exige sesión (por ejemplo `/casilla/notificaciones`), sin token ni dato personal en la ruta ni en la consulta (RNF-12, FR-035). La única dirección que recibe un parámetro en la consulta es el webhook de Mercado Pago (`data.id`, identificador de pago) y su seguridad es la firma.

## Enmienda cruzada al módulo 1: `horario_con_tramites_activos` (FR-264)

Detalle técnico en [research.md R-215](./research.md) y contrato en [contracts/openapi.yaml](./contracts/openapi.yaml) (`actualizarHorarioConTramites`).

| Elemento | Decisión |
|----------|----------|
| Regla | No se puede guardar un horario sin tramos mientras exista un trámite activo; se puede vaciar cuando no queda ninguno |
| Respuesta | `409 horario_con_tramites_activos` con `totalTramitesActivos` y hasta 20 `tramitesActivos` (`id`, `nombre`); el `detail` lista los trámites y dice qué hacer (RNF-16); nada cambia ni se cierran sesiones |
| Auditoría | `horario.actualizacion_rechazada` con resultado `fallo` y el código como motivo |
| Capas | Puerto `IConsultaDeTramitesActivos` en Application del módulo 1 (implementación por defecto: lista vacía); implementación real en Infrastructure del módulo 2 con el filtro global y RLS |
| Concurrencia | `pg_advisory_xact_lock` por institución en el caso de uso de horario y en la activación de un trámite |
| Pantalla | 26, estado `errorTramitesActivos` |
| Pruebas | Integración con y sin trámites activos, lista sin trámites de otra institución, concurrencia y regla de arquitectura (R-215) |
| Cambios en el módulo 1 | Solo el puerto, la rama del caso de uso `ActualizarHorario` y la ampliación del contrato; el spec del módulo 1 ya lo anota (enmienda 11) |

## Enmienda 34: pruebas de extremo a extremo y de carga (P168)

No cambia la arquitectura, el contrato ni el modelo de datos, y no agrega paquetes (principios V y VI). Solo agrega archivos de prueba y documentación.

- **Extremo a extremo (T300)**. Se extiende `web/e2e/` en lugar de duplicar. Ya existen `hoja-de-ruta.spec.ts` (derivación, observación, desvío y expediente propio, T285) y `apoyo.ts` (inicio de sesión con TOTP calculado, axe y presentación por la API). Se agregan `acceso.spec.ts` (consulta pública del TUPA, ingreso, rutas protegidas y accesibilidad), `presentar-tramite.spec.ts` (presentar con PDF por la pantalla y archivo inválido) y `notificar-casilla.spec.ts` (resolver, firmar, notificar y abrir en la casilla, T300). `playwright.config.ts` lee las variables de `web/.env.e2e`, que git ignora, y deja el informe JSON completo en `web/test-results/` (también ignorado, porque el registro de un fallo puede citar lo que la prueba escribió). `e2e/criterio.mjs` y `e2e/evaluar-criterio.mjs` aplican el criterio de FR-330 con Node, sin paquetes, y guardan la evidencia, que solo lleva identificadores y estados, en `docs/evidencias/e2e/criterio.json`.
- **Carga (T519)**. Scripts de k6 en `tools/carga/`, con librerías propias en `tools/carga/lib/`. El generador del resumen (`lib/resumen.js`) es una función pura, sin módulos de k6, para probarla con `node --test`. Hay tres scripts. `humo.js` es breve, `local-estres.js` sube por etapas con lectura y escritura contra el stack de Aspire, y `demo-render.js` es solo de lectura contra la demostración. El tráfico local entra por el Worker de desarrollo (`127.0.0.1:8787`), que agrega el secreto de origen y el anfitrión de la institución, como en producción. Las escrituras usan una sola sesión iniciada en `setup()`, porque el inicio de sesión tiene un límite de 10 por minuto por IP e institución.
- **Escalado**. Cómo escala el sistema y cómo se interpretan los resultados está en `docs/pruebas-de-carga.md`.

## Trazabilidad (principio VIII)

| Historias y requerimientos | Requerimientos funcionales | Componentes principales | Pruebas obligatorias |
|----------------------------|----------------------------|-------------------------|----------------------|
| Historia 1 (catálogo TUPA) | FR-201 a FR-206, FR-253, FR-260, FR-271 | `Tramites` (Domain, Application), semilla, advertencia de DNI | Unitarias de costo, plazo, nombre, condición y semilla idempotente; integración de CRUD, catálogo público sin sesión y activación sin horario; Playwright de la portada |
| Historia 2 (presentar) | FR-207 a FR-215, FR-258 (aviso), FR-268 a FR-273 | `Presentacion`, `Documentos`, contadores, R2, `Beneficiarios` | Unitarias de firma de bytes, límites y número; integración de borrador, envío doble, concurrencia de números, instituciones independientes y año nuevo; Playwright de presentación (propio y en representación) |
| Historia 3 (pago) | FR-216 a FR-225, FR-254, FR-255, FR-259, FR-261, FR-262 | `Pagos`, `ClienteMercadoPago`, simulador, credenciales | Unitarias de firma de webhook y de traducción de estados; integración de firma válida e inválida, discrepancia, repetición x10, monto del servidor, redirección sin efecto, institución desactivada; Playwright de pago con el simulador |
| Historias 4, 5 y 12 (hoja de ruta) | FR-228 a FR-240, FR-263, FR-266 | `Expedientes`, `Gestion`, `Observacion` | Unitarias de la tabla de transiciones y de la regla del propio expediente; integración de cada movimiento, conflicto de versión, bandejas por rol y área; Playwright de derivación |
| Historia 6 (firma) | FR-246, FR-247 | `Firmas`, recálculo de hash | Unitarias del hash y de la alteración; integración de aprobar, denegar y expediente propio |
| Historia 7 (notificación) | FR-248 a FR-252 | `Notificaciones`, `Constancias`, bandeja de salida | Unitarias de `surte_efecto_en` y del plazo de confirmación; integración de depósito, lectura idempotente y aviso fallido; Playwright de notificación |
| Historia 8 (plazos) | FR-241 a FR-243, FR-256, FR-257, FR-258 | `Plazos`, barrido, recálculo | Tabla de casos de la calculadora (SC-206); integración de recálculo al cambiar el horario y del barrido idempotente; humo de k6 de bandejas |
| Historia 9 (seguimiento del administrado) | FR-215, FR-231, FR-233 | `Expedientes` | Integración del resumen sin datos internos y de la subsanación con plazo vencido |
| Historia 13 (reembolso manual) | FR-227, FR-265, FR-267 | `Pagos` (reembolsos), vista `pagos_por_reembolsar` | Integración de pago tardío, aviso, reembolso idempotente y confirmación por webhook |
| Historia 10 (verificación pública, P2) | FR-244, FR-245 | `Constancias` | Integración de código válido, inexistente y límite de solicitudes (solo si se implementa) |
| Enmienda al horario | FR-264 | Puerto `IConsultaDeTramitesActivos` | Ver la sección anterior |
| RNF-18 a RNF-26 | Todos | Filtros, RLS, cifrado, redacción de registros, límites y pruebas | Pruebas de aislamiento por tabla; revisión de registros (SC-007); NetArchTest; cobertura por grupo; axe; k6 |

Cada tarea de `tasks.md` citará su requerimiento y cada commit llevará el identificador de su tarea.

## Riesgos y decisiones abiertas

| Riesgo o decisión | Impacto | Tratamiento |
|-------------------|---------|-------------|
| Plazo de entrega (11 de diciembre, objetivo el 9: unos 8 días de trabajo) frente al alcance (19 tablas, 48 operaciones, 24 pantallas) | Alto | Cortes verticales y orden de recorte (sección «Alcance»); todas las historias P1 entran; la verificación pública es un corte opcional y la conciliación completa queda fuera; las acciones manuales se hacen en paralelo |
| Yape en Checkout Pro de Perú: disponibilidad en el sandbox, tope por transacción y reembolsos no documentados (R-221) | Medio | Se verifica en el sandbox en una tarea manual del corte 3 y del corte 7; el sistema no distingue el medio y solo guarda su tipo; si un medio no permite reembolso, la pantalla lo dice y el pago sigue en la lista |
| La documentación de Orders **no publica la plantilla de la firma** (se usa la de pagos como suposición), y falta confirmar la unidad de `ts`, `data.id` alfanumérico y la tolerancia; Yape no aparece en Checkout Pro Orders (R-222) | Alto: bloquea el pago real | El simulador permite avanzar; la comprobación en el sandbox de Mercado Pago es una tarea explícita y el código acepta las variantes documentadas (R-202) |
| Disponibilidad de medios de pago y tarjetas de prueba de Mercado Pago en Perú | Medio | Verificar al implementar el corte 3; el modo simulado cubre el recorrido de la demostración si hiciera falta |
| Worker sin desplegar (T088) impide el túnel real | Medio | La demostración usa el modo simulado; el túnel se ensaya cuando el Worker esté desplegado (R-210) |
| Escala a cero retrasa el barrido (aviso del tercer día, archivo) | Medio | Aceptado en pruebas; en producción, una réplica mínima (R-209). Enmienda 24: en el plan gratuito de Render el servicio se apaga tras 15 minutos sin solicitudes; en producción, la instancia de pago no se apaga |
| Cuenta de Azure bloqueada por facturación (enmienda 24, P156) | Alto | La API pasa a Render con la clave maestra en una variable de entorno secreta (desviación aprobada del principio III); la arquitectura no cambia y el adaptador de Key Vault se conserva (R-227) |
| Sin correo ni SMS reales en el entorno desplegado (enmienda 25, P157) | Alto: no llegan códigos, invitaciones ni avisos (Ley 31736) | Resend y Twilio por HTTP detrás de los puertos de siempre, sin paquetes nuevos; la bandeja de salida sigue siendo el único reintento; los adaptadores falsos solo en `Development` y `Testing` y falla cerrada sin la configuración. La cuenta de prueba de Twilio puede no permitir textos libres: se comprueba en el panel (R-228) |
| Órdenes de Mercado Pago duplicadas por reintentos del cliente HTTP (enmienda 26, P158) | Alto: dos órdenes para un mismo intento de pago | El cliente reemplaza el manejador de ServiceDefaults por uno propio que no reintenta el `POST` y conserva `X-Idempotency-Key` con el identificador del pago; las consultas `GET` sí se reintentan (R-229) |
| Remitentes reales distintos de los previstos (enmienda 26, P158) | Medio: la API no arranca o Resend rechaza el correo | Remitente en el subdominio verificado `correo.mesadepartesvirtual.win`; en Twilio, número `From` en E.164 como alternativa al *Messaging Service*, que la cuenta de prueba no permite crear (R-229) |
| La dirección `*.onrender.com` es pública y Render gratuito no limita el ingreso por IP (R-01, condición 2 del módulo 1) | Medio | El secreto de origen del Worker sigue siendo obligatorio en toda ruta salvo `/alive` y `/health`, con comparación en tiempo constante; sin él la API responde `403 origen_no_autorizado` (R-227) |
| Render gratuito no tiene consola para el comando de configuración inicial (enmienda 27, P161) | Alto: sin superadministradores nadie puede registrar instituciones | `--configuracion-inicial` se ejecuta una vez desde el equipo de la persona responsable con `tools/produccion/Configuracion-Inicial-Produccion.ps1`, que lee las credenciales de un archivo fuera del repositorio, las carga solo en su proceso, no imprime valores y las borra al terminar (R-227) |
| Archivo de credenciales de producción en el equipo (enmienda 27, P161) | Alto: contiene la clave maestra y las cadenas de la base | El script se niega a correr si el archivo está dentro del repositorio; la persona responsable lo borra después de usarlo |
| Una institución con el subdominio `correo` chocaría con el subdominio de envío de Resend (enmienda 27, P161) | Bajo | `correo` pasa a ser un nombre reservado (FR-002 del módulo 1), con su migración de la restricción de la base |
| Una imagen válida se rechaza como «formato inválido» por tamaño o proporción, y el servidor no registra el motivo (enmienda 28, P162) | Medio: quien registra una institución no sabe qué corregir | El navegador ajusta el logotipo a un lienzo cuadrado de 512 × 512 antes de subirlo y muestra la vista previa; el servidor conserva su validación y responde con un código por causa, y registra solo la regla, las dimensiones y el tamaño (R-230) |
| Un SMS rechazado por Twilio no deja su causa en los registros (enmienda 29, P163) | Medio: el SMS de activación no llega y no se sabe por qué | El adaptador registra solo el estado HTTP y el código numérico de error de Twilio, sin celular, texto ni cuerpo; con el código se consulta la tabla pública de errores de Twilio (R-231) |
| La cuenta de prueba de Twilio rechaza los SMS con texto propio (código 572006) y no se pagará Twilio por ahora (enmienda 30, P164) | Alto: no llegan los códigos ni los avisos por SMS y se bloquea la activación de cuentas | Canal SMS configurable (`Mensajeria:CanalSms`, apagado por defecto): códigos solo por correo, avisos solo por correo, Twilio no obligatorio para arrancar; celular de contacto opcional sin verificar y sin celular para el personal. Desviación aprobada del principio I (R-232) |
| Textos copiados a mano de una regla del sistema se desalinean (el subdominio `correo` faltaba en la ayuda, enmienda 30, P164) | Bajo | La ayuda del subdominio se genera de la lista de reservados de la web y una prueba de arquitectura la compara con la del dominio (R-232) |
| R2 rechaza la subida de un adjunto y la causa no se ve en el registro (enmienda 31, P165) | Alto: la presentación no puede adjuntar documentos | El adaptador registra estado, código y bucket y la API responde `503 almacenamiento_no_disponible` (R-233); el sospechoso es el firmado por bloques del contenido y se corrige cuando el código lo confirme |
| Convención de cómputo de plazos y plazos de conservación sin validación legal | Medio | Documentadas como provisionales (R-208, R-219); validar con asesoría antes de producción |
| Artículo del TUO (PA-01) y literal del Decreto Legislativo 1246 por verificar | Bajo para el plan, alto para la entrega | La interfaz no cita números; verificación en El Peruano antes de la entrega |
| El simulador llega a producción por error | Alto | Registro condicional, arranque fallido y pruebas de arquitectura e integración (R-210) |
| Dos pagos aprobados o pago tardío | Medio | Reglas y pantalla de «Pagos por reembolsar» (R-202); reembolsos solo por Mercado Pago |
| Bloqueo del contador de expedientes bajo mucha carga | Bajo | Transacción corta; subidas fuera de ella; prueba de 50 presentaciones concurrentes (R-204) |
| Dependencia del módulo 1 sin implementar para el horario y la casilla | Medio | Se amplían puntos concretos y se prueban con el módulo 1 ya integrado |

## Seguimiento de complejidad

La verificación de la constitución no tiene violaciones; las desviaciones son las aprobadas en la enmienda 24 (P156) y en la enmienda 30 (P164). Complejidad que el módulo añade y por qué se acepta:

| Complejidad | Por qué es necesaria | Alternativa más simple descartada porque |
|-------------|----------------------|------------------------------------------|
| Cliente HTTP propio de Mercado Pago y validación de firma | Credenciales por institución sin estado global y pruebas sin red | El SDK oficial: configuración global de credenciales y una dependencia más (R-201) |
| Transición de pago condicionada con bloqueo de fila e idempotencia en tres capas | Principio IV: reintentos y duplicados no producen efectos repetidos | Solo clave única del evento: un mensaje distinto para el mismo pago repetiría efectos |
| Contador de expedientes transaccional | Sin huecos ni duplicados bajo concurrencia | Secuencias de PostgreSQL: dejan huecos al revertir (R-204) |
| Borrador de presentación con adjuntos antes del expediente | Mantiene corta la transacción que bloquea el contador | Subir los archivos dentro de la transacción final: serializa instituciones por segundos |
| Cifrado de adjuntos en la aplicación | Datos personales de menores y de familias (principio III) | Solo cifrado de R2: el proveedor vería el contenido |
| Constancia como HTML imprimible | Sin dependencias ni accesibilidad extra | Biblioteca de PDF: paquete nuevo y licencia a evaluar |
| Puerto entre módulos para el horario | Respeta las capas sin acoplar el módulo 1 al 2 | Consulta directa a las tablas del módulo 2: rompe la regla de capas |
| Simulador de webhooks firmados | Probar el flujo crítico sin red ni cuenta del proveedor | Pruebas manuales contra el sandbox: lentas, no repetibles y sin CI |
| Control optimista de versión en el expediente | Dos personas no pueden mover el mismo expediente a la vez (FR-238) | Bloqueos de larga duración: mala experiencia y riesgo de bloqueos olvidados |
