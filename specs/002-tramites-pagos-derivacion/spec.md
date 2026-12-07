# Especificación de funcionalidad: Módulo 2 — Trámites TUPA, pagos y derivación de expedientes

**Rama de la funcionalidad**: `002-tramites-pagos-derivacion`

**Creada**: 2026-12-01

**Estado**: Aprobado el 2026-12-01 con las decisiones de la sección «Preguntas abiertas (resueltas)»; queda una sola verificación pendiente (PA-01, el artículo del TUO en El Peruano)

**Entrada**: Módulo 2: catálogo TUPA configurable por institución, presentación de trámites desde la casilla, pago con Mercado Pago Checkout Pro, hoja de ruta del expediente (derivación, observación, aprobación y firma), plazos en días hábiles, constancias con verificación pública y notificación de la respuesta en la casilla.

**Requerimientos cubiertos**: los del catálogo TUPA, la presentación de trámites, el pago, la derivación, los plazos, la firma electrónica simple y la notificación en casilla del documento de requerimientos del proyecto; el encargado del proyecto completa la tabla de trazabilidad RF ↔ FR en la fase de plan (principio VIII). Hereda RNF-14, RNF-15, RNF-16 y RNF-17 del módulo 1.

**Normas que afectan este módulo** (principio I de la constitución):

- TUO de la Ley 27444, Ley del Procedimiento Administrativo General (D.S. 006-2026-JUS): presentación de escritos, observaciones y subsanación, cómputo de plazos en días hábiles, suspensión del plazo, resolución y notificación.
- Ley 31736 (casilla electrónica): alertas por correo y SMS, notificación solo en días hábiles y dentro del horario, constancia de notificación y cinco días hábiles para confirmar la recepción.
- Ley 29733 (protección de datos personales): cifrado, minimización y que la verificación pública no exponga datos personales.
- Decreto Legislativo 1246 (medidas de simplificación administrativa): prohíbe que las entidades exijan a los administrados copia del DNI (artículo 5, literal a), según las resoluciones del Indecopi que lo aplican a los procedimientos del TUPA; **verificada la prohibición el 2026-12-01, queda por confirmar la redacción exacta del literal en el texto oficial de El Peruano** (misma regla que PA-01: no se cita el número en la interfaz).

**Fuera de este módulo**: el asistente virtual (chatbot) y los reportes (módulo 4); la firma digital con certificado acreditado (trabajo futuro, FR-247); la validación del DNI contra el RENIEC; el cobro de varios pagos fraccionados por expediente; los pagos con otros proveedores distintos de Mercado Pago.

**Reutiliza del módulo 1** (specs/001-instituciones-auth-casilla): instituciones y subdominios, cuentas, roles (administrado, mesa de partes, responsable de área, director, administrador de la institución), casilla electrónica, áreas, horario por tramos y días inhábiles (`ICalendarioInstitucional`), auditoría, aislamiento con filtros globales y RLS, cifrado de datos personales, segundo factor del personal, envío de correo y SMS (en desarrollo, al buzón `/dev/mensajes`), componente `CampoDeContrasena` y el estilo del lienzo de prototipos.

## Clarificaciones

### Sesión 2026-12-01 (decisiones de entrada)

- Decisión: el catálogo TUPA es configurable por institución y público en su portada, sin iniciar sesión. Se entrega una semilla de demostración con el TUPA de un colegio (FR-201 a FR-206).
- Decisión: el administrado presenta el trámite desde su casilla, recibe un número de expediente correlativo por institución y año (por ejemplo 2026-000123) y una constancia de presentación; si el trámite tiene costo, debe pagar antes de que el expediente pase a revisión (FR-207 a FR-215).
- Decisión: el pago se hace solo con Mercado Pago Checkout Pro; el sistema nunca recibe datos de tarjeta, el monto lo fija el servidor, el pago se confirma solo por webhook con firma validada y consulta del pago a la API del proveedor, el procesamiento es idempotente y las credenciales son por institución y cifradas (FR-216 a FR-227).
- Decisión: la hoja de ruta tiene diez estados y los movimientos derivar, observar, aprobar o denegar, firmar, devolver y archivar; cada movimiento queda registrado; cada trámite del TUPA trae una ruta sugerida que el personal puede desviar dejando registro (FR-228 a FR-240).
- Decisión: los plazos se cuentan en días hábiles con el horario por tramos y los días inhábiles de `ICalendarioInstitucional`; una presentación fuera de horario cuenta desde el siguiente momento hábil (FR-241 a FR-245).
- Decisión: la firma es electrónica simple (quién aprobó, cuándo y hash SHA-256 del documento de respuesta); la firma digital con certificado acreditado queda fuera y se documenta como trabajo futuro (FR-246, FR-247).
- Decisión: la respuesta se deposita en la casilla con su constancia, se avisa por correo y SMS, y se registran el depósito y la lectura con fecha y hora (FR-248 a FR-252).
- Decisión: **verificación del plazo de subsanación**. La búsqueda hecha el 2026-12-01 confirma que el TUO fija **dos días hábiles** como plazo máximo para subsanar las observaciones de requisitos, y que si se subsana a tiempo la solicitud conserva su fecha original y si no, se tiene por no presentada. **No se pudo confirmar el número del artículo en el texto oficial del D.S. 006-2026-JUS**: las fuentes lo citan como 125, 126, 134 o 136 según la versión del TUO. El valor por defecto es 2 días hábiles y la cita del artículo queda en la pregunta abierta PA-01, para verificarla en El Peruano antes de la fase de plan.

### Sesión 2026-12-01 (aprobación del spec y cierre de las preguntas abiertas)

- Decisión: se aprueba el spec y se cierran las doce preguntas abiertas, cada una con su decisión en la sección «Preguntas abiertas (resueltas)». Las decisiones cambian estos requerimientos y escenarios: FR-206, FR-209, FR-224, FR-227, FR-231, FR-239, FR-251, los escenarios 8 y 9 de la historia 1, 14 a 16 de la historia 2, 15 a 17 de la historia 3, 6 y 7 de la historia 4, 3 de la historia 7 y 5 y 8 de la historia 8, y se agregan FR-258 a FR-263.
- Decisión: la única verificación que queda abierta es el número del artículo del TUO de la Ley 27444 sobre observaciones y subsanación (PA-01): hasta confirmarlo en El Peruano, antes de la entrega, toda cita dice «el TUO de la Ley 27444» sin número.

### Sesión 2026-12-01 (enmienda 1: revisión de coherencia entre el spec y el lienzo, versión 32)

- Decisión: no se puede dejar a la institución sin horario de atención mientras tenga trámites activos; la API responde `409` con `horario_con_tramites_activos` y un mensaje que lista los trámites afectados, con el mismo patrón que `ultimo_administrador` del módulo 1. Es una **enmienda cruzada a FR-030 del módulo 1** (FR-264; enmienda 11 del spec 001).
- Decisión: cuando llega un pago tardío de un expediente archivado se avisa al administrado (casilla, correo y SMS) y al administrador de la institución, que ve la lista «Pagos por reembolsar»; el estado «pago recibido con expediente archivado» se muestra al administrado (FR-265).
- Decisión: sube a P1 la parte mínima de la conciliación: ver la lista «Pagos por reembolsar» y registrar el reembolso manual, auditado (nueva historia 13, FR-267). La contrastación con el proveedor y la conciliación completa siguen en P2 (historia 11).
- Decisión: la casilla «He verificado los requisitos» se reemplaza por una lista de verificación con una fila por cada requisito del trámite: si todos están conformes, se admite y se deriva; si alguno no, se observa con esos requisitos preseleccionados (FR-266).
- Decisión: al derivar se puede cambiar el área destino respecto de la ruta sugerida, con motivo obligatorio, y queda en la hoja de ruta como desvío; por eso la historia 12 pasa a P1 (FR-236).
- Decisión: la lista de requisitos de un trámite exige al menos uno y el mensaje «Agregue al menos un requisito» debe verse (FR-203). El aviso de institución no disponible para presentar o pagar reutiliza la pantalla 12 del módulo 1 (FR-261).

### Sesión 2026-12-01 (enmienda 2: el reembolso se hace solo por Mercado Pago)

- Decisión: todo reembolso se solicita y se confirma **únicamente a través de Mercado Pago**. El sistema NO registra devoluciones hechas por otros medios (efectivo, transferencia, ventanilla): si la institución devuelve el dinero fuera de Mercado Pago, el pago sigue figurando en «Pagos por reembolsar» y no hay forma de marcarlo como devuelto. Afecta FR-227, FR-267 y la historia 13; el plan documenta cómo la institución debe proceder en ese caso (devolver desde su cuenta de Mercado Pago).
- Decisión: el contrato de `horario_con_tramites_activos` para el horario del módulo 1 (FR-264) se detalla en el plan del módulo 2.

### Sesión 2026-12-01 (enmienda 3: solicitante y beneficiario)

- Decisión: el expediente distingue al **solicitante** (la persona dueña de la casilla, que presenta y recibe las notificaciones) del **beneficiario** (el estudiante o exalumno a quien se refiere el trámite). Al presentar, el administrado indica si el trámite es para sí mismo (estudiante mayor de edad, con su grado, o exalumno, con su año de egreso) o en representación de un estudiante; en ese caso registra los datos del beneficiario (nombres, DNI, grado o año de egreso) y su relación (padre, madre o apoderado) (FR-268, FR-269).
- Decisión: los requisitos del TUPA pueden ser condicionales. La carta poder simple solo se pide si quien presenta es apoderado, es decir, no es padre ni madre (FR-202, FR-270).
- Decisión: el sistema no pide copia del DNI, ni del solicitante (cuya identidad ya quedó registrada al crear su casilla, FR-012 del módulo 1) ni del beneficiario (se escribe su número). Verificado: el Decreto Legislativo 1246 prohíbe exigir copia del DNI a los administrados (FR-271).
- Decisión: la semilla usa costos aproximados (constancia de estudios S/ 15.00) y cada institución los configura (FR-206).
- Efecto en los pasos: la presentación pasa a cuatro pasos (elegir trámite, ¿para quién?, adjuntar, declarar y enviar), dentro del máximo de cinco (principio VII).

### Sesión 2026-12-01 (enmienda 4: ajustes a la enmienda 3)

- Decisión: el editor de trámites **no bloquea** los requisitos que mencionan el DNI: muestra una advertencia (según el Decreto Legislativo 1246 no se debe exigir copia del DNI) y permite guardar el trámite; la responsabilidad del requisito es de la institución (FR-271).
- Decisión: en la lista de verificación de mesa de partes (FR-266), cuando el trámite es en representación de un estudiante, hay una fila más: «Relación con el estudiante verificada con los registros de la institución». Si no está conforme, se observa como los demás requisitos. Por eso la relación ya no se acredita solo con la declaración: la declara el solicitante y la verifica mesa de partes (FR-270, FR-266).

### Sesión 2026-12-01 (enmienda 5: aprobación del plan)

- Decisión: **la entrega es el 11 de diciembre de 2026** (no el 6); el objetivo es tener todo listo el **9 de diciembre**. Con esta fecha entran todas las historias P1 (SC-210).
- Decisión: el catálogo es **uno solo** y su rótulo depende del tipo de institución: «TUPA» en las públicas y «Tarifario» en las privadas (FR-274, research R-220).
- Decisión: Checkout Pro de Mercado Pago Perú ofrece tarjeta de crédito o débito, cuenta de Mercado Pago y **Yape** sin integración adicional; el sistema no distingue el medio de pago y la pantalla de pago lo anuncia: «Puede pagar con tarjeta o Yape» (FR-216, pantalla 41, research R-221).

## Escenarios de usuario y pruebas *(obligatorio)*

### Sesión 2026-12-01 (enmienda 6: observaciones del recorrido del corte 1, lienzo versión 39)

- Decisión: en el editor de trámites (pantalla 50) cada requisito es un bloque con el título «Requisito N» (un grupo de campos con su leyenda) y etiquetas simples: «Descripción», «Cómo se cumple», «Cuándo se pide» y «Documento esperado», más «Es obligatorio». El número va solo en el título del bloque, no en cada etiqueta (RNF-16).
- Decisión: el plazo lleva la ayuda «Se cuentan desde la presentación, o desde el pago si tiene costo», igual que el costo lleva la suya. Regla general de la interfaz: los campos de una misma fila se alinean por abajo (RNF-27).
- Decisión: regla general de la interfaz para todo el sistema: al **crear** algo en una pantalla propia, se vuelve a la lista de lo creado con el mensaje de éxito y, si la hay, la advertencia (por ejemplo, la del DNI). Se aplica al trámite nuevo (de la pantalla 50 a la 49) y a la institución registrada (de la pantalla 8 a la 14); invitar personal ya lo hacía. Las altas que se hacen dentro de la misma lista (áreas, días inhábiles) ya cumplen (RNF-27).
- Decisión: en el detalle público del trámite (pantalla 38), el aviso «No necesita adjuntar copia de su DNI» solo se muestra cuando ningún requisito menciona el DNI; si alguno lo menciona, el aviso no aparece para no contradecir la lista. La advertencia legal del Decreto Legislativo 1246 es para el administrador en el editor, no para el ciudadano (FR-271).
- Decisión: el detalle público marca «Opcional» en los requisitos que no son obligatorios, y en el catálogo (pantalla 37) el enlace de cada trámite dice «Ver detalle y requisitos» (FR-205).
- Decisión: en el horario de atención (pantalla 26), «Agregar tramo» queda deshabilitado en los días que no están marcados, como ya muestra el lienzo; antes la implementación lo dejaba activo.

### Sesión 2026-12-01 (enmienda 7: regla única al guardar y orden de los requisitos, lienzo versión 40)

- Decisión: la regla de volver a la lista de la enmienda 6 se amplía a una **regla única al guardar** en todo el sistema (módulos 1 y 2): (1) crear **o editar** algo en una pantalla propia (trámite, institución, invitación de personal…) vuelve a la lista correspondiente con el mensaje de éxito y, si la hay, la advertencia; (2) las altas y cambios que se hacen dentro de la misma lista o en un diálogo sobre ella (áreas, días inhábiles, rol o área del personal, instituciones) se quedan en la lista con el mensaje; (3) las pantallas de configuración que no tienen lista (Horario de atención, Mi cuenta) se quedan en la pantalla con el mensaje; (4) si el guardado falla, la persona se queda en el formulario con lo que escribió y el mensaje de error (RNF-16). Hoy editar un trámite se quedaba en el formulario: pasa a volver a la pantalla 49 con «Trámite «…» actualizado» y la advertencia del DNI si la hay (RNF-27).
- Decisión: los requisitos (y los pasos de la ruta) se muestran siempre en el **orden que definió la institución** al guardar el trámite, nunca en orden alfabético ni en el orden en que los devuelve la base de datos: en el detalle público (pantalla 38), en el editor (pantalla 50) y en los formularios de presentación del corte 2 (FR-202, FR-205).

### Sesión 2026-12-03 (enmienda 8: privacidad en los registros, hallazgo de T265)

- Hallazgo: con el nivel `Trace`, ASP.NET Core MVC registra los argumentos de cada acción con su `ToString()`; `IniciarSesionSolicitud` y otros contratos sin `ToString` propio dejan ver el DNI y la contraseña. Hoy no se emite porque el nivel por defecto es `Information`, pero bastaría un `appsettings` o una variable de entorno con `Trace` para exponerlos.
- Decisión: el nivel mínimo de las categorías de MVC que registran los argumentos de las acciones (`Microsoft.AspNetCore.Mvc` y sus subcategorías) se fija **por código** en `Information` o superior, en todos los entornos y para todos los proveedores de registros; ninguna configuración (`appsettings`, variables de entorno, reglas por proveedor) puede bajarlo. El resto de categorías sigue configurable para diagnosticar. Se comprueba con una prueba de integración que activa `Trace` en todo lo demás y recorre el inicio de sesión, el registro y la presentación de un trámite (RNF-28).

### Sesión 2026-12-03 (enmienda 9: recorrido manual del módulo 2, lienzo versión 41)

La persona responsable recorrió el módulo 2 en Chrome el 03/12/2026 y dejó 25 observaciones. Las numeradas abajo siguen su lista. Las propuestas 24 y 25 quedan en `research.md` (R-224 y R-225) a la espera de su aprobación; no se instala nada.

**Defectos de prioridad alta**

- Observación 1 (vencimiento en domingo). Hallazgo: `CalculadoraDePlazos` trata como hábil cualquier día que tenga un tramo en el horario de la institución y no esté entre sus días inhábiles propios. No excluye por regla los sábados, los domingos ni los feriados nacionales, que el módulo 1 dejó a cargo de cada institución («no se precargan feriados nacionales»). Así, un horario con tramos en fin de semana o una institución que no registró los feriados produce vencimientos en sábado, domingo o feriado. Con el horario de demostración (lunes a viernes) y sin los feriados el caso del recorrido vence el jueves 10. El domingo 13 que vio la persona responsable sale de un horario con tramos en fin de semana, pero sin la base de datos del recorrido no se pudo reproducir la configuración exacta. Decisión: un **día hábil** es de lunes a viernes, no es feriado nacional (FR-275), no es día inhábil de la institución y la institución atiende ese día según su horario (FR-241). Ningún plazo en días hábiles puede vencer en sábado, domingo o feriado. Caso de prueba obligatorio: pago confirmado el jueves 03/12/2026 dentro del horario, trámite de 5 días hábiles, vence el lunes 14/12/2026 al cierre (cuentan el 4, 7, 10, 11 y 14; el 8 y el 9 son feriados).
- Observación 1 (plazos ya guardados). Decisión: al desplegar la corrección, una tarea única e idempotente recalcula el vencimiento de cada expediente abierto con plazo en curso (no suspendido, no resuelto, notificado ni archivado) desde su `inicio_plazo_en` con la regla nueva. Si la fecha cambia, guarda el vencimiento nuevo y registra la auditoría `plazo.recalculado` con la fecha anterior y la nueva. Como la regla nueva solo quita días hábiles, el vencimiento corregido nunca es anterior al guardado y nadie pierde plazo. Los plazos suspendidos conservan sus días restantes y se calculan con la regla nueva al reanudarse. La tarea corre una sola vez por institución y deja registro de que corrió. Un feriado agregado después al catálogo trae una clave de recálculo nueva (enmienda 10, FR-276).
- Observación 2 (doble pago). Decisión: mientras el último intento de pago del expediente esté `pendiente` y su orden siga vigente (24 horas desde su creación, la vigencia de la orden en R-222), `iniciarPago` **no crea otra orden**: devuelve el mismo intento y la misma dirección de pago con `reutilizado = true` y estado `200`. Pasada la vigencia, la orden ya no se puede pagar y se permite un intento nuevo. La capa 3 de R-202 (`requiere_reembolso`) sigue cubriendo el caso extremo de dos aprobaciones. El seguimiento (pantalla 45) y la tarjeta del expediente en la casilla (pantalla 44) muestran el intento pendiente con el sello «Pago en curso», la misma advertencia que la pantalla de retorno («Si ya pagó, espere la confirmación. No pague otra vez porque el cobro podría repetirse.») y el botón «Continuar el pago», que lleva a la misma orden (FR-277, FR-278).
- Observación 3 (presentar otro trámite). Decisión: la casilla tiene arriba el botón principal «Presentar un trámite», que lleva al catálogo, y la navegación del administrado tiene tres opciones, Casilla, Trámites y Mi cuenta. El estado vacío de la casilla invita a presentar el primer trámite con el botón «Presentar mi primer trámite» (FR-279).
- Observación 4 (pestaña Documentos). Decisión: la pestaña lista cada constancia del titular (de presentación, de pago y de notificación) con su tipo, número de expediente, fecha de emisión y enlace, la más reciente primero, con el endpoint nuevo `listarMisConstancias`. El contador y la lista salen de los mismos datos (FR-280).
- Observación 5 (retorno que no deja de girar). Hallazgo: la pantalla contaba consultas (10 cada 3 segundos) y no tiempo. Las consultas automáticas se detienen cuando la pestaña no está al frente y el contador vive en la caché, así que la espera podía alargarse sin límite. Decisión: la pantalla de retorno deja de esperar a los **60 segundos** medidos con el reloj desde que se abre, haya o no consultas, esté o no la pestaña al frente y sin recargar. Entonces muestra «Su pago aún no se confirma». Mientras espera consulta cada 3 segundos, también en segundo plano. Cada visita empieza su propia cuenta (FR-281).

**Enmienda del contrato (una sola vez)**

- Observación 6. Decisión: `ExpedienteDelAdministrado` declara `costo` y `debePagar`, que la API ya devolvía. La pantalla 41 muestra siempre el monto en grande junto al número de expediente y el trámite, sin depender de la pantalla anterior (FR-282).
- Observación 7. Decisión: la constancia de pago y la pantalla 43 muestran el monto, la fecha y la hora de aprobación, el medio de pago en lenguaje simple (tarjeta, Yape, dinero en cuenta de Mercado Pago u otro medio) y el número de operación de Mercado Pago, sin datos personales. En toda la interfaz, los textos, el contrato y la documentación se dice «constancia de pago», nunca «comprobante», que en el Perú es término de la SUNAT. La constancia de pago lleva la línea «Esta constancia no reemplaza la boleta o el recibo de la institución.» (FR-283).
- Observación 8. Decisión: el seguimiento muestra el historial de intentos de pago, del más reciente al más antiguo, en oraciones como «Pago rechazado por el banco el 03/12/2026 a las 3:39 p. m.» con el motivo en lenguaje simple. El historial viene en `obtenerEstadoDelPago` (FR-284).
- Contrato, además: el problema `borrador_ya_enviado` (observación 15), `listarMisConstancias` (observación 4), `reutilizado` en `PagoIniciado` (observación 2), `pagoEnCurso` en `ExpedienteResumen` (observaciones 2 y 16) y, en el contrato del módulo 1, `avisosPorSms` en `GET /institucion/actual` (observación 20).

**Diseño y textos**

- Observación 9. Decisión: en pantallas de 1024 px o más, las pantallas del administrado dejan la columna de celular. El encabezado ocupa todo el ancho y lleva la navegación (Casilla, Trámites y Mi cuenta) en lugar de la barra inferior. El contenido se ordena en columnas dentro de un ancho máximo de 72 rem (por ejemplo, detalle del trámite a la izquierda y requisitos con el botón a la derecha; datos del expediente a la izquierda y avance, pagos y constancias a la derecha). Los párrafos no pasan de unos 70 caracteres por línea y la página reserva siempre el espacio de la barra de desplazamiento para que el ancho no salte (RNF-30).
- Observación 10. Decisión: ningún texto de la aplicación (interfaz, mensajes de la API, correos, SMS, constancias y simulador) usa dos puntos ni punto y coma **dentro de una oración**. Se reescriben como dos oraciones o con otra construcción. Valen los dos puntos de las horas, de las direcciones y de los rótulos de un dato aislado en una lista de definición. Una prueba automática revisa los textos de la web y de la API (RNF-29).
- Observación 11. Decisión: todas las fechas que ve una persona se escriben en formato corto peruano `dd/mm/aaaa` (30/11/2026), incluido el sello «Casilla activa». Las horas van sin cero inicial y con «a. m.» o «p. m.» (3:27 p. m.), siempre en la hora de Lima (RNF-29).
- Observación 12. Decisión: el error de un campo que devuelve la API (por ejemplo, el DNI del beneficiario) se muestra junto a ese campo y el foco pasa a él, como los errores que detecta la interfaz (RNF-16, RNF-29).
- Observación 13. Decisión: un nombre de archivo largo se acorta en el medio con puntos suspensivos y conserva la extensión (`partida-de-naci….pdf`). El nombre completo sigue disponible para lectores de pantalla y al pasar el puntero (RNF-29).
- Observación 14. Decisión: en «Trámite presentado» (pantalla 40) solo «Pagar ahora» es botón principal. «Ver constancia de presentación» pasa a secundario. En un trámite gratuito el botón principal es «Ir a mi casilla».
- Observación 15. Decisión: volver atrás a un paso de la presentación de una solicitud ya enviada muestra «Este trámite ya fue presentado» con el número de expediente y el enlace a su seguimiento, en lugar de «Esta solicitud ya no está disponible». La API responde `409 borrador_ya_enviado` con `expedienteId` y `numero` cuando el borrador pedido fue enviado por la misma persona (FR-285).
- Observación 16. Decisión: la tarjeta del expediente pendiente de pago en la casilla muestra el botón «Pagar ahora» (o «Continuar el pago» con un intento pendiente) en lugar de la nota «Puede pagarlo desde su casilla». La nota pasa a «Falta pagar el trámite para que empiece la atención.» (FR-278).
- Observación 17. Decisión: el avance del seguimiento se dibuja como línea de tiempo vertical con un marcador por paso (hecho, en curso y pendiente, con texto además del color). El paso «Pago» está «en curso» solo si hay un intento de pago pendiente. Si no, está «pendiente» (FR-286).
- Observación 18. Decisión: «Actualizar estado» muestra «Consultando…» mientras consulta, después «Última consulta a las 3:27 p. m.» y queda deshabilitado 5 segundos entre un clic y el siguiente (FR-281).
- Observación 19. Decisión: el recuadro del motivo de rechazo sigue recibiendo el foco al aparecer, pero el foco se ve con un solo borde discreto del color del recuadro, sin el doble borde (RNF-15).
- Observación 20. Decisión: los textos mencionan el SMS solo si el envío por SMS está activo. Hoy no hay ajuste por institución: los avisos por SMS están activos cuando el despliegue los activa en la configuración (`Mensajeria:AvisosPorSms`, falso por defecto). `GET /institucion/actual` lo informa en `avisosPorSms` (FR-287). Los códigos de verificación por SMS del registro (módulo 1) no cambian.
- Observación 21. Decisión: al imprimir una constancia se ve el escudo (logotipo) de la institución arriba y no salen la fecha, el título ni la dirección que agrega el navegador. La hoja usa márgenes propios (FR-288).
- Observación 22. Decisión: el simulador de pago (solo Development y Testing) usa los colores y tipografías de la aplicación y una franja visible «Simulación. No se cobra dinero real.» en todo el ancho, y «Elija el resultado» sin dos puntos. «Pagar con Mercado Pago» abre la página de pago en la misma pestaña (FR-289).

**Pantalla 51 (Pagos en línea)**

- Observación 23. Decisión: los campos del token y del secreto no ofrecen contraseñas guardadas del navegador (`autocomplete="new-password"`, sin nombres que el navegador asocie a una cuenta). Después de guardar, los dos campos vuelven a ocultar su valor y el ícono del ojo muestra el estado oculto. Los botones dicen «Mostrar credencial» y «Ocultar credencial» (FR-290).

**Propuestas que esperan aprobación**

- Observación 24. La descarga «Descargar constancia en PDF» generado por el servidor queda propuesta en R-224 con tres librerías, su licencia, su costo y su versión exacta. No se escribe tarea hasta que la persona responsable elija una.
- Observación 25. `@playwright/test` y `@axe-core/playwright` quedan propuestos en R-225 con versiones de al menos 7 días de publicadas. La persona responsable los instala y después se hace T267.

### Sesión 2026-12-03 (enmienda 10: ajustes a T361 y T362)

- Ajuste 1 (carrera de solicitudes simultáneas en `iniciarPago`). Hallazgo: T362 reutiliza el intento vigente, pero dos solicitudes que llegan al mismo tiempo pueden no ver ninguna el intento de la otra y crear dos órdenes. Decisión: PostgreSQL garantiza **un solo intento pendiente con orden por expediente** con el índice único parcial `ux_pagos_pendiente_con_orden` sobre `(institucion_id, expediente_id)` donde `estado = 'pendiente' AND url_de_pago IS NOT NULL`. La solicitud que pierde la carrera no recibe un error: el servidor lee el intento que ganó y lo devuelve con `reutilizado = true` y `200`, sin auditar otro `pago.iniciado`. La orden que la perdedora alcanzó a crear en Mercado Pago no se guarda ni se muestra a nadie y vence sola a las 24 horas sin poder pagarse. Cuando el intento pendiente ya venció (24 horas), el servidor le borra la dirección de pago antes de crear el nuevo, así deja de ocupar el índice y sigue pendiente por si llega una aprobación tardía (FR-277).
- Ajuste 2 (recálculo de plazos una sola vez). Hallazgo: T361 recalcula en cada arranque de la API, y un arranque no es un despliegue (reinicios, más de una instancia). Decisión: cada recálculo de FR-276 tiene una clave (la de la regla R-223 es `plazos.dias_habiles_r223`) y corre **una sola vez por institución**. Al terminar guarda una fila en `ejecuciones_unicas` con la institución, la clave, la hora y la cantidad de expedientes cambiados, en la misma transacción que los vencimientos nuevos y su auditoría. Al arrancar, el servidor solo comprueba esa fila y no recalcula nada si existe. Un cambio futuro del cálculo o del catálogo de feriados viene con una clave nueva. Los cambios de horario o de días inhábiles de la institución siguen su propia regla (FR-257). El porqué está en research R-226.

### Sesión 2026-12-03 (enmienda 11: aprobación de R-224 y R-225)

- Observación 24. Decisión: se aprueba QuestPDF 2026.9.2 para la descarga «Descargar constancia en PDF» generada por el servidor (FR-291, R-224). La licencia es la QuestPDF Community License v3.0, que excluye al sector público salvo las instituciones académicas. La licenciataria es la persona responsable del proyecto como operadora del servicio en la nube, con ingresos anuales menores a USD 1 000 000. Si algún día el sistema se instala en servidores de una institución pública, se revisa la licencia o se pasa a PDFsharp-MigraDoc 6.2.4 (MIT). La constancia en HTML imprimible (R-206, FR-288) se mantiene como vista accesible principal.
- Observación 25. Decisión: se aprueban `@playwright/test` 1.65.1 y `@axe-core/playwright` 4.14.1 tal como están en R-225.

### Sesión 2026-12-06 (enmienda 19: defectos del recorrido T294)

- Defecto G (el documento corregido no queda atado al requisito). Hallazgo: al subsanar, el documento corregido no responde a ningún requisito. La verificación sigue mostrando el archivo anterior y mesa de partes puede marcar conforme sin ver la corrección. Decisión: el administrado sube cada documento corregido para un requisito observado que pide documento (`requisitoId` de `subirAdjuntoDeSubsanacion`, que ya está en el contrato). Al enviar la subsanación, la observación guarda qué documentos la subsanaron y el movimiento `subsanado`. Para el personal, el documento vigente de un requisito es el último presentado para él, del requisito original o de una subsanación enviada. Los anteriores quedan visibles como «Reemplazado». Un documento subido y no enviado no lo ve el personal. En la hoja de ruta, «Observado» muestra los requisitos observados y «Subsanado» los documentos adjuntados (FR-292).
- Defecto H (expediente derivado a un área sin quien lo atienda). Hallazgo: el director con área asignada solo ve «Para aprobación y firma», así que lo derivado a su área no lo ve nadie. Decisión: el director con área ve además las bandejas «Derivados» y «En atención» de su área y puede tomar, devolver, enviar a aprobación y derivar como el responsable de área, solo en su área (FR-237). Un área la atiende una persona con perfil activo de responsable de área o de director con esa área. El sistema no permite derivar a un área que nadie atiende y responde `409 area_sin_personal`. La pantalla 57 marca esas áreas y avisa antes de enviar. El administrador ve en «Áreas» una alerta por cada área activa sin quien la atienda (FR-293).
- Plazo (suspensión sin tiempo hábil). Hallazgo: un expediente que vencía el 28/12/2026 se observó y se subsanó el domingo 06/12/2026, día no hábil, y quedó venciendo el 29/12/2026. Los días restantes se contaban desde el día de la observación (el domingo), y la reanudación cuenta desde el siguiente momento hábil (el lunes, día cero). La suspensión sumaba un día sin que pasara tiempo hábil, contra FR-263. Decisión: los días restantes se cuentan desde el día cero de la observación, que es el día del siguiente momento hábil (la misma regla que al reanudar). Observar y subsanar sin tiempo hábil de por medio no cambia el vencimiento (FR-243, R-208).
- Respuestas sin `null` (enmienda 18). Hallazgo: la regla de no escribir `null` es global y el contrato del módulo 1 define `Invitacion.institucion` como obligatorio y anulable. La invitación de un superadministrador dejó de traerlo y la pantalla de activación lo leía como de una institución. Decisión: un campo que el contrato declara obligatorio y anulable se escribe siempre, también en `null`. Los demás campos ausentes se omiten. La persona responsable instala los dos paquetes, QuestPDF y el navegador Chromium de Playwright (T387). Después se hacen T267 y T388.

### Sesión 2026-12-06 (enmienda 20: la observación se notifica en la casilla)

- Hallazgo: al observar, el administrado solo recibe un correo con el número del expediente. La observación no queda en su casilla, no tiene constancia, no hay SMS y nada dice desde cuándo corre el plazo de subsanación. El escenario 3 de la historia 4 pide que la reciba en su casilla con aviso por correo y SMS, y la Ley 31736 la trata como una notificación. Decisión: al observar, en la misma transacción, el sistema deposita la observación en la casilla del solicitante como notificación de tipo `observacion`, emite su constancia de notificación y encola el correo y el SMS `expediente_observado` con el número del expediente y la fecha y hora en que surte efecto, sin el motivo (FR-249).
- Fecha de efecto. Decisión: la notificación surte efecto en el instante del depósito si ocurre dentro del horario de atención de un día hábil y, si no, a primera hora del siguiente día hábil, con el mismo cálculo del siguiente momento hábil de `CalculadoraDePlazos` (FR-250). La constancia de notificación dice cuándo surte efecto, y esa fecha forma parte de su contenido canónico y de su huella.
- Plazo de subsanación. Decisión: el plazo corre desde que la notificación surte efecto. Ese día es el día cero y no se cuenta (Ley 31736, FR-294). La suspensión del plazo de atención sigue empezando en el instante de observar (FR-243).
- Casilla. Decisión: la pestaña Avisos lista las notificaciones del titular. Abrir una registra la primera lectura una sola vez (acuse automático, PA-12) y lleva al seguimiento del expediente. El contador `notificaciones` de la casilla es el total de sus notificaciones. El seguimiento del administrado y el expediente del personal muestran cuándo surte efecto la observación vigente.
- Alcance. Se adelantan del corte 5 la tabla `notificaciones_casilla` y los endpoints `listarNotificaciones` y `abrirNotificacion`. Siguen en el corte 5 (T301 a T305) la notificación de la respuesta (tipo `respuesta`), el plazo de cinco días hábiles para confirmar la recepción con sus recordatorios y la copia del estado de los avisos desde la bandeja de salida. Mientras tanto, la API omite `avisoCorreo` y `avisoSms`. Las observaciones anteriores a esta enmienda no tienen notificación, y sus vistas no traen la fecha de efecto.

### Sesión 2026-12-07 (enmienda 21: pantallas de escritorio del lienzo versión 41)

- Hallazgo: el lienzo versión 41 trae 14 pantallas de escritorio aprobadas (`docs/prototipos/v41`, P139) que la implementación aún no sigue: botones a todo el ancho, formularios sin tarjeta angosta, asistente sin indicador numerado, constancia sin hoja A4 y un solo ancho de 72 rem para todas las pantallas. Decisión: se agrega RNF-31 con las 14 reglas de diseño de escritorio y el ancho de contenido de cada pantalla. RNF-30 sigue vigente y 72 rem es el tope; cada pantalla usa su ancho propio dentro de ese tope (ingreso 28 rem, segundo factor e invitación 35 rem, asistente, trámite presentado, resultado del pago y constancia 45 rem, casilla 50 rem y catálogo y detalle 65 rem).
- Constancia. El prototipo dice «Descargar en PDF». Decisión: se conserva la de R-206, porque el sistema no genera el PDF en el servidor y el botón dice «Imprimir o guardar como PDF». La hoja A4 se ve en pantalla y se imprime con `impresion.css`.
- Fuera de alcance. El prototipo dibuja la pestaña «En trámite» de la bandeja de mesa de partes y las acciones «Reenviar invitación» y «Cancelar invitación» del personal. El contrato no las tiene: `obtenerBandeja` no admite la vista `en_tramite` (hoy son `en_revision`, `observados`, `derivados`, `en_atencion` y `para_aprobacion`) y no hay endpoints para reenviar ni cancelar la invitación de un miembro del personal (solo existe el reenvío del primer administrador, `reenviarInvitacionPrimerAdministrador`). Decisión: no se implementan en este bloque. Quedan pendientes de una enmienda aparte que defina el contrato, el dominio y las pruebas.

### Sesión 2026-12-07 (enmienda 22: bandeja «En trámite», invitaciones del personal y datos que faltaban a la presentación)

- Hallazgo: al llevar las pantallas de escritorio del lienzo versión 41 a la web (enmienda 21) quedaron cinco diferencias que el contrato no permite cerrar sin inventar datos. (1) La bandeja de mesa de partes dibuja la pestaña «En trámite» y `obtenerBandeja` no admite esa vista. (2) La lista de personal dibuja «Reenviar invitación» y «Cancelar invitación» y no hay endpoints para ello. (3) El paso 4 de la presentación dibuja en «Para» el nombre y el grado del estudiante y el borrador no los devuelve. (4) «Su trámite fue presentado» dibuja la fecha y la hora de la presentación y la respuesta del envío no las trae, así que hoy se usa el reloj del navegador. (5) La activación de la invitación dibuja el área de la persona invitada y `Invitacion` no la trae. Decisión: esta enmienda los especifica, solo como artefactos (especificación, contrato y tareas), sin implementarlos. Los implementa una sesión aparte, con pruebas primero (principios VI y IX).
- Pestaña «En trámite» (FR-295). Decisión: es una vista nueva `en_tramite` de la bandeja, solo para mesa de partes, de solo lectura. Lista los expedientes de la institución que mesa de partes ya derivó y que siguen en manos de un área o de la dirección, es decir los que están `derivado`, `en_atencion` o `para_aprobacion`, ordenados por vencimiento como las demás vistas. Cada elemento trae además `areaActual` con el nombre del área que lo tiene. La fila no ofrece acciones y se escribe «Sin acciones» (RNF-31, regla 13). Un expediente solo aparece en una vista a la vez. Los otros roles piden esta vista y reciben `403 sin_permiso`.
- Invitaciones del personal (FR-296, FR-297). Decisión: el administrador de la institución puede reenviar y cancelar la invitación de un miembro del personal que sigue `invitado`. Reenviar invalida la invitación anterior sin usar y envía una nueva con vigencia de 72 horas, como el reenvío del primer administrador (FR-001); el correo y el rol no cambian. Cancelar no borra la invitación: queda marcada como `cancelada`, el enlace enviado deja de servir y responde «invitación no válida», la acción se registra en la auditoría y la persona deja de figurar como invitada en la lista de personal. Si la persona ya tenía cuenta de administrado, esa cuenta no cambia. Ninguna de las dos acciones aplica a una persona activa o de baja (`409 invitacion_no_pendiente`) ni al propio administrador (`409 no_puede_actuar_sobre_si_mismo`). Las dos quedan en la auditoría y ninguna escribe tokens en los registros (RNF-28). Los endpoints pertenecen a la administración del personal y se agregan al contrato del módulo 1 (`/admin/personal/{usuarioId}/reenviar-invitacion` y `/admin/personal/{usuarioId}/cancelar-invitacion`). Espera mínima: entre dos reenvíos a la misma persona deben pasar al menos 60 segundos; antes responde `429 espera_requerida` sin cambiar nada.
- Datos del estudiante en el borrador (FR-298). Decisión: cuando el trámite es en representación, `GET /presentaciones/borradores/{borradorId}` devuelve `beneficiario` con `nombres`, `situacion`, `grado` y `anioEgreso`, para mostrar «Luis Quispe Ramos · 3.º de primaria» en «Para» del paso 4. Nunca devuelve el DNI del estudiante. Son datos personales: se descifran solo para el solicitante dueño del borrador y no se escriben en los registros ni en la auditoría (RNF-20, RNF-28).
- Hora de la presentación (FR-299). Decisión: la respuesta del envío (`ExpedientePresentado`) trae `presentadoEn` con la hora del servidor, y un reintento con la misma clave de idempotencia devuelve la misma hora guardada. La interfaz deja de usar el reloj del navegador en «Su trámite fue presentado».
- Área de la invitación (FR-300). Decisión: `Invitacion` trae `areaNombre` (nulo si el rol no tiene área) para mostrar «Área» en la activación, como en el prototipo. Es el nombre del área, nunca su identificador interno.
- Lista de alertas de plazo (FR-301). Hallazgo: `GET /gestion/alertas` solo devuelve los totales `porVencer` y `vencidos`, y la bandeja no filtra por plazo, así que listar los expedientes por vencer y vencidos desde la página visible dejaría vencidos fuera. Decisión: la lista sale del mismo endpoint de alertas, nunca de la página visible. `obtenerAlertas` devuelve además `expedientesPorVencer` y `expedientesVencidos`, cada uno con `id` y `numero`, con el mismo alcance que los totales y ordenados por vencimiento, sin tope para que ningún vencido quede fuera. La interfaz de mesa de partes, que ya tiene tarjetas de resumen con esos números, oculta la región «Alertas de plazo». El responsable de área y la dirección conservan sus totales y, cuando se implemente esta enmienda, también la lista con su número enlazado. Mientras tanto la web muestra solo los totales (T436). Punto abierto para el plan: si la lista de una institución grande hace la respuesta demasiado pesada (RNF-22), se pagina o se agrega un índice sin dejar vencidos fuera.
- Alcance. Esta enmienda no cambia la presentación, el pago ni las constancias ya aprobadas. Reemplaza el párrafo «Fuera de alcance» de la enmienda 21 desde que se implemente: hasta entonces la web no muestra la pestaña «En trámite», las acciones de invitación ni la fila «Área», y «Para» y la hora siguen como en T416 y T424.

### Historia de usuario 1 - El administrador de la institución configura su catálogo TUPA y el público lo consulta (Prioridad: P1)

El administrador de la institución crea, edita, activa y desactiva los trámites de su TUPA: nombre, descripción, requisitos (lista, con indicación de qué documento adjuntar), costo en soles (0 si es gratuito), plazo de atención en días hábiles, área responsable y ruta sugerida. Cualquier persona ve en la portada de la institución los trámites activos, sin iniciar sesión. Una semilla de demostración carga el TUPA de ejemplo de un colegio.

**Por qué esta prioridad**: sin catálogo no hay qué presentar; es la base de pago, plazos y derivación, y es lo primero que muestra la demostración.

**Prueba independiente**: el administrador crea un trámite con dos requisitos, costo y ruta; se abre la portada sin sesión y se ve el trámite con su costo, plazo y requisitos; se desactiva y deja de verse.

**Escenarios de aceptación**:

1. **Dado** un administrador de la institución autenticado, **cuando** crea un trámite con nombre, descripción, al menos un requisito, costo (0 o más), plazo en días hábiles mayor que cero, área responsable y ruta sugerida, **entonces** el trámite queda guardado en su institución y activo.
2. **Dado** una institución con trámites activos, **cuando** una persona abre su portada sin iniciar sesión, **entonces** ve el catálogo con nombre, descripción, requisitos, costo (o «Gratuito»), plazo y área de cada trámite activo, y ninguno de otra institución.
3. **Dado** un trámite activo, **cuando** el administrador lo desactiva, **entonces** deja de aparecer en la portada y de poder presentarse, y los expedientes ya presentados conservan los datos del trámite tal como estaban al presentarse.
4. **Dado** un trámite con expedientes presentados, **cuando** el administrador cambia su costo, plazo o requisitos, **entonces** el cambio rige solo para los expedientes nuevos; los existentes conservan el costo y el plazo con los que se presentaron.
5. **Dado** un trámite en edición, **cuando** el administrador lo guarda con el costo negativo, el plazo en cero, sin requisitos, sin área o con una ruta que incluye un área inexistente o de otra institución, **entonces** el sistema lo rechaza con un mensaje que indica qué corregir.
6. **Dado** una institución sin trámites activos, **cuando** una persona abre la portada, **entonces** ve un mensaje que indica que la institución aún no publicó trámites, sin error.
7. **Dado** un usuario con rol distinto del administrador de la institución (administrado, mesa de partes, responsable de área, director), **cuando** intenta crear o editar un trámite, **entonces** el sistema lo rechaza por falta de permisos.
8. **Dado** la ejecución de la semilla de demostración en una institución, **cuando** termina, **entonces** existen los cinco trámites de ejemplo (constancia de estudios, certificado de estudios, constancia de matrícula, traslado y duplicado de libreta de notas) con requisitos, costo, plazo y ruta sugerida, y ejecutarla otra vez no los duplica.
9. **Dado** una institución sin horario de atención configurado, **cuando** el administrador de la institución intenta activar un trámite del TUPA (al crearlo activo o al reactivarlo), **entonces** el sistema lo rechaza con un mensaje claro que dice que los plazos se cuentan con el horario de atención y lo lleva a configurarlo; el trámite queda inactivo (PA-07, FR-260).
10. **Dado** una institución sin horario cuando se ejecuta la semilla de demostración, **cuando** termina, **entonces** la semilla creó antes un horario de demostración (lunes a viernes, 8:00 a 13:00 y 14:00 a 17:00) para poder activar los cinco trámites, y lo informa; si la institución ya tenía horario, no lo cambia.
11. **Dado** una institución con al menos un trámite activo, **cuando** el administrador de la institución intenta guardar un horario sin ningún tramo (por la interfaz o llamando directamente a la API), **entonces** la API responde `409` con `horario_con_tramites_activos`, el mensaje lista los trámites activos afectados y dice que debe desactivarlos antes de vaciar el horario, no cambia nada y el intento queda en la auditoría con resultado `fallo`; **y cuando** no quedan trámites activos, **entonces** el horario se puede vaciar (FR-264, enmienda cruzada a FR-030 del módulo 1).
12. **Dado** un trámite sin ningún requisito, **cuando** el administrador intenta guardarlo, **entonces** el sistema no lo guarda y muestra, junto a la lista de requisitos, el mensaje «Agregue al menos un requisito» (FR-203).
13. **Dado** un administrador de la institución que crea el requisito «Carta poder simple» con la condición «solo si el representante no es padre ni madre», **cuando** guarda el trámite, **entonces** ese requisito solo se exige a quienes presentan el trámite como apoderados; a un padre o una madre no se les pide (FR-202, FR-270).
14. **Dado** un administrador de la institución que agrega un requisito que pide copia del DNI, **cuando** intenta guardar el trámite, **entonces** el sistema muestra una advertencia, en lenguaje simple, de que según el Decreto Legislativo 1246 no se debe exigir copia del DNI y de que la identidad del solicitante ya está registrada en su casilla, y permite guardar el trámite (FR-271).
15. **Dado** un administrador de la institución que guarda un trámite **nuevo**, **cuando** el guardado termina, **entonces** vuelve a la lista de trámites con el mensaje «Trámite «…» creado» y, si un requisito menciona el DNI, también la advertencia (RNF-27, enmienda 6).
16. **Dado** un trámite activo con un requisito que menciona el DNI, **cuando** una persona abre su detalle público, **entonces** no ve el aviso «No necesita adjuntar copia de su DNI»; **y dado** un trámite sin ningún requisito que lo mencione, **entonces** sí lo ve (FR-271, enmienda 6).
17. **Dado** un trámite con un requisito no obligatorio, **cuando** una persona abre su detalle público, **entonces** ese requisito aparece marcado «Opcional» (FR-205, enmienda 6).
18. **Dado** un administrador de la institución que edita un trámite, **cuando** el guardado termina, **entonces** vuelve a la lista de trámites con el mensaje «Trámite «…» actualizado» y, si un requisito menciona el DNI, también la advertencia; **y si** el guardado falla, se queda en el formulario con lo que escribió y el mensaje de error (RNF-27, RNF-16, enmienda 7).
19. **Dado** un trámite cuyos requisitos la institución ordenó «Solicitud dirigida al director», «Carta poder simple» y «Declaración de no tener deuda», **cuando** una persona abre su detalle público o el administrador lo edita, **entonces** los requisitos aparecen en ese mismo orden y no en orden alfabético (FR-202, FR-205, enmienda 7).

---

### Historia de usuario 2 - El administrado presenta un trámite desde su casilla y recibe su número de expediente (Prioridad: P1)

El administrado elige un trámite del catálogo, ve los requisitos y el costo, adjunta los documentos requeridos (PDF, JPG o PNG, validados por su contenido y con límite de tamaño), declara bajo su responsabilidad la veracidad de lo presentado y envía. Recibe un número de expediente correlativo por institución y año y una constancia de presentación.

**Por qué esta prioridad**: es el flujo principal del ciudadano y el origen de todo el módulo; es parte de los flujos críticos de la constitución (registro de trámite).

**Prueba independiente**: un administrado con casilla presenta un trámite gratuito con sus documentos, recibe el número `AAAA-NNNNNN` y la constancia, y ve el expediente en su casilla.

**Escenarios de aceptación**:

1. **Dado** un administrado con sesión iniciada y casilla activa, **cuando** elige un trámite activo, adjunta un archivo por cada requisito de documento, marca la declaración de veracidad y envía, **entonces** el sistema crea el expediente con un número correlativo de su institución y año (por ejemplo 2026-000123), emite la constancia de presentación y lo muestra en la casilla; todo en no más de cinco pasos.
2. **Dado** dos presentaciones simultáneas en la misma institución y año, **cuando** ambas se confirman, **entonces** reciben números distintos y consecutivos, sin repetir ni saltar números por la concurrencia.
3. **Dado** que la institución A y la institución B presentan su primer expediente del año, **cuando** se crean, **entonces** ambos empiezan en `2026-000001` de forma independiente.
4. **Dado** un archivo cuyo contenido real no es PDF, JPG ni PNG aunque su extensión o su tipo declarado lo sea, **cuando** se adjunta, **entonces** el sistema lo rechaza e indica los formatos permitidos y el límite de tamaño.
5. **Dado** un archivo que supera el límite de tamaño, **cuando** se adjunta, **entonces** el sistema lo rechaza e indica el límite y cómo reducirlo.
6. **Dado** un requisito de documento sin archivo adjunto, o la declaración de veracidad sin marcar, **cuando** el administrado intenta enviar, **entonces** el sistema no crea el expediente e indica qué falta, y le mueve el foco al primer campo con error (RNF-16).
7. **Dado** un envío doble del mismo formulario (doble clic o reintento de red), **cuando** llega dos veces, **entonces** se crea un solo expediente.
8. **Dado** un trámite con costo, **cuando** el administrado envía, **entonces** el expediente queda en estado «pendiente de pago», recibe su número y su constancia de presentación, y la casilla le ofrece pagar (historia 3); no pasa a revisión hasta que el pago se confirme.
9. **Dado** un trámite gratuito, **cuando** el administrado envía, **entonces** el expediente pasa directamente a «en revisión» en la bandeja de mesa de partes, sin paso de pago.
10. **Dado** un trámite desactivado entre que el administrado lo eligió y envió, **cuando** envía, **entonces** el sistema lo rechaza con un mensaje que explica que el trámite ya no está disponible.
11. **Dado** una persona con perfil de personal y de administrado, **cuando** presenta un trámite, **entonces** puede hacerlo desde su casilla, y la regla heredada del módulo 1 le impide atender, derivar o resolver ese expediente (FR-240).
12. **Dado** un administrado de la institución A, **cuando** intenta ver o presentar sobre un trámite o expediente de la institución B manipulando identificadores, **entonces** el sistema lo rechaza sin revelar si existe.
13. **Dado** un documento adjunto, **cuando** se guarda, **entonces** queda cifrado en reposo y solo lo pueden descargar el titular del expediente y el personal con acceso a él según su rol y su bandeja.
14. **Dado** una institución desactivada por el superadministrador, **cuando** un administrado intenta presentar un trámite, **entonces** el sistema lo rechaza con el aviso de institución no disponible del módulo 1 y no crea ningún expediente (PA-08, FR-261).
15. **Dado** un administrado que ya presentó un trámite, **cuando** presenta el mismo trámite otra vez, **entonces** el sistema crea un expediente nuevo con su propio número, sin límite de repeticiones ni advertencia previa (PA-06).
16. **Dado** un administrado que intenta adjuntar más de 10 archivos o superar 20 MB en total en un mismo expediente, **cuando** lo intenta, **entonces** el sistema rechaza el archivo que excede el límite y dice cuál es el límite y cuánto queda disponible (PA-05).
17. **Dado** un administrado que elige un trámite, **cuando** en «¿Para quién es el trámite?» indica «Para mí» y su condición (estudiante mayor de edad, con su grado, o exalumno, con su año de egreso), **entonces** el beneficiario es él mismo, el sistema no le pide datos de otra persona ni documentos de representación y sigue al siguiente paso (FR-268).
18. **Dado** un administrado que indica que presenta en representación de un estudiante, **cuando** registra los nombres, el DNI (8 dígitos), la situación (grado que cursa o año de egreso) y su relación (padre, madre o apoderado), **entonces** el expediente guarda por separado al solicitante (dueño de la casilla) y al beneficiario, y la constancia, el seguimiento y la notificación llegan a la casilla del solicitante (FR-269, FR-273).
19. **Dado** un administrado que deja incompleto algún dato del beneficiario, escribe un DNI que no tiene 8 números o escribe su propio DNI como el del estudiante, **cuando** intenta continuar, **entonces** el sistema no avanza, dice qué dato corregir (si es su propio DNI, le sugiere elegir «Para mí») y le mueve el foco al primer dato con error (RNF-16).
20. **Dado** que la relación es «padre» o «madre», **cuando** el administrado llega a adjuntar documentos, **entonces** el sistema no pide carta poder simple ni otro documento de representación; **y dado** que la relación es «apoderado», **entonces** exige la carta poder simple y no deja enviar sin ella (FR-270).
21. **Dado** cualquier trámite, **cuando** el administrado lo presenta, **entonces** el sistema no le pide copia de su DNI ni la del beneficiario; la identidad del solicitante es la que registró al crear su casilla y el DNI del beneficiario se escribe como dato (FR-271).

---

### Historia de usuario 3 - El administrado paga el trámite con Mercado Pago de forma segura (Prioridad: P1)

Si el trámite tiene costo, el administrado paga desde su casilla en la página de Mercado Pago (Checkout Pro). El sistema nunca recibe ni guarda datos de tarjeta. El pago solo se confirma por notificaciones (webhooks) validadas en el servidor; la redirección del navegador nunca confirma. Al aprobarse, el expediente pasa a revisión y la casilla muestra la constancia de pago.

**Por qué esta prioridad**: es el punto crítico de seguridad que evalúa el docente y un flujo crítico de la constitución (pago); sin pago no avanzan los trámites con costo.

**Prueba independiente**: con credenciales y una tarjeta de prueba, el administrado paga un expediente pendiente, el webhook llega, el sistema lo valida y consulta, el expediente pasa a «en revisión» y la constancia de pago aparece en la casilla.

**Escenarios de aceptación**:

1. **Dado** un expediente en «pendiente de pago», **cuando** el administrado elige pagar, **entonces** el sistema crea la orden de pago con el monto leído del TUPA guardado en el expediente (nunca de la solicitud del cliente), con `external_reference` ligado a ese intento de pago y, por él, a ese expediente, y redirige a la página de Mercado Pago.
2. **Dado** una solicitud de pago que trae un monto, una moneda o un trámite enviado por el cliente, **cuando** llega al servidor, **entonces** el sistema ignora esos valores y usa los del expediente.
3. **Dado** que Mercado Pago envía un webhook con firma válida, **cuando** el servidor lo recibe, **entonces** consulta el pago a la API de Mercado Pago, comprueba que su `external_reference`, su monto y su moneda coinciden con los del expediente y su estado es aprobado, y recién entonces marca el pago como aprobado y pasa el expediente a «en revisión».
4. **Dado** un webhook con firma ausente, inválida o con marca de tiempo fuera de tolerancia, **cuando** llega, **entonces** el sistema lo rechaza, no consulta ni modifica nada, y el intento queda en la auditoría sin datos sensibles.
5. **Dado** un webhook con firma válida cuyo pago consultado a la API no coincide en referencia, monto o moneda con el expediente, **cuando** se procesa, **entonces** el sistema no aprueba el pago, lo marca para revisión y lo registra en la auditoría.
6. **Dado** que el navegador del administrado regresa de Mercado Pago con el parámetro de estado «aprobado», **cuando** abre la página de retorno, **entonces** la pantalla solo informa «estamos confirmando su pago» y consulta el estado guardado en el servidor; la redirección nunca cambia el estado del pago ni del expediente.
7. **Dado** el mismo webhook entregado varias veces o en paralelo, **cuando** se procesa, **entonces** el pago se aprueba una sola vez, el expediente pasa a revisión una sola vez, se emite una sola constancia de pago y se registra un solo efecto.
8. **Dado** un webhook de un pago rechazado, **cuando** se procesa, **entonces** el pago queda «rechazado», el expediente sigue en «pendiente de pago», el administrado ve el motivo en lenguaje simple y puede pagar de nuevo sin crear otro expediente.
9. **Dado** un pago aprobado, **cuando** se confirma, **entonces** la casilla muestra la constancia de pago con el número de expediente, el monto, la fecha y hora, el medio de pago sin datos de tarjeta y un código de verificación.
10. **Dado** que el sistema recibe un webhook de un pago cuya `external_reference` no corresponde a ningún expediente de la institución cuyas credenciales se usaron para validarlo, **cuando** se procesa, **entonces** lo ignora y lo registra, sin revelar datos.
11. **Dado** que la API de Mercado Pago no responde al consultar el pago, **cuando** el webhook llega, **entonces** el sistema responde de modo que Mercado Pago reintente, no aprueba nada y el expediente sigue pendiente.
12. **Dado** una institución sin credenciales de Mercado Pago configuradas, **cuando** un administrado intenta pagar un trámite con costo, **entonces** el sistema informa que la institución aún no habilitó pagos en línea e indica cómo comunicarse con ella, y no se crea ninguna orden de pago.
13. **Dado** el administrador de la institución, **cuando** configura las credenciales de Mercado Pago de su institución, **entonces** se guardan cifradas, nunca se muestran completas después de guardarlas, y el cambio queda en la auditoría.
14. **Dado** que en desarrollo o en la presentación se usan credenciales de prueba, **cuando** se paga con una tarjeta de prueba, **entonces** el flujo completo funciona igual que en producción y la pantalla indica que el entorno es de prueba.
15. **Dado** un expediente con costo, **cuando** el administrado ve el resumen antes de pagar, **entonces** la pantalla le informa, antes del botón de pago, que si el trámite se deniega el pago no se devuelve automáticamente y que la devolución solo la puede evaluar la institución de forma manual (PA-11, FR-259).
16. **Dado** una institución desactivada con pagos ya iniciados, **cuando** llega el webhook de uno de esos pagos, **entonces** el sistema lo valida, lo procesa y lo registra como cualquier otro (el pago queda aprobado y el expediente conserva su estado hasta que se reactive la institución), y no permite crear pagos nuevos (PA-08, FR-261).
17. **Dado** las pruebas automatizadas y la integración continua, **cuando** se prueba el flujo de pago, **entonces** un simulador local envía webhooks con firma válida (y también inválida o repetida) sin necesidad de dirección pública; **y dado** la demostración en vivo, **entonces** un túnel de Cloudflare (`cloudflared`) expone la dirección de notificación, y en el despliegue se usa la dirección pública real (PA-10, FR-224).
18. **Dado** un expediente archivado por falta de pago (FR-258), **cuando** llega y se valida el webhook de un pago aprobado de ese expediente, **entonces** el expediente sigue archivado, el pago queda aprobado y registrado, el administrado recibe en su casilla, por correo y por SMS el aviso de que se recibió su pago pero el expediente ya estaba archivado y que la institución evaluará la devolución, y el administrador de la institución recibe un aviso y ve el pago en «Pagos por reembolsar» (FR-265, FR-267).
19. **Dado** el mismo webhook tardío entregado varias veces, **cuando** se procesa, **entonces** los avisos se envían una sola vez y el pago aparece una sola vez en la lista (FR-221).

---

### Historia de usuario 4 - Mesa de partes recibe el expediente, verifica los requisitos y lo observa, lo deriva o lo rechaza (Prioridad: P1)

La mesa de partes tiene una bandeja con los expedientes «en revisión». Verifica que se cumplan los requisitos. Si falta algo, observa el expediente y lo devuelve al administrado para subsanar dentro de un plazo, con el plazo del trámite suspendido. Si todo está bien, lo deriva al área indicada por la ruta sugerida.

**Por qué esta prioridad**: es el primer filtro del expediente y el que habilita la derivación; sin él no hay hoja de ruta.

**Prueba independiente**: una persona de mesa de partes abre su bandeja, observa un expediente con un comentario, el administrado lo ve y subsana, y mesa de partes lo deriva al área.

**Escenarios de aceptación**:

1. **Dado** una persona de mesa de partes autenticada (con segundo factor), **cuando** abre su bandeja, **entonces** ve solo los expedientes «en revisión» de su institución con número, trámite, fecha de presentación y plazo restante.
2. **Dado** un expediente en revisión, **cuando** mesa de partes verifica los requisitos y lo deriva a un área (por defecto, la siguiente de la ruta sugerida) con una indicación, **entonces** pasa a «derivado», registra el movimiento (quién, cuándo, de dónde a dónde, la acción y el comentario) y aparece en la bandeja del área.
3. **Dado** un expediente con requisitos incompletos o ilegibles, **cuando** mesa de partes lo observa indicando qué debe subsanar, **entonces** pasa a «observado», el administrado recibe la observación en su casilla con aviso por correo y SMS, se le fija el plazo de subsanación, y el plazo de atención del trámite queda suspendido. La observación se deposita como notificación con su constancia, surte efecto según el horario hábil y el plazo de subsanación corre desde que surte efecto (enmienda 20, FR-294).
4. **Dado** un expediente observado, **cuando** el administrado subsana dentro del plazo adjuntando los documentos corregidos y un comentario, **entonces** el expediente vuelve a «en revisión», el plazo de atención se reanuda por los días que le quedaban y el plazo suspendido se registra en la hoja de ruta.
5. **Dado** un expediente observado cuyo plazo de subsanación vence sin que el administrado subsane, **cuando** pasa el plazo, **entonces** el sistema lo marca como vencido para subsanar y la mesa de partes lo archiva como no presentado, con aviso al administrado y registro en la hoja de ruta; la decisión de archivar sigue siendo una acción de una persona.
6. **Dado** que el plazo de subsanación es configurable por institución, **cuando** el administrador de la institución no lo cambia, **entonces** rige el valor por defecto de 2 días hábiles, y la interfaz y la documentación citan «el TUO de la Ley 27444» sin número de artículo (PA-01).
7. **Dado** un expediente que ya fue observado y subsanado, **cuando** el personal vuelve a observarlo, **entonces** el sistema lo permite sin límite de veces; cada observación queda registrada en la hoja de ruta con su comentario y su plazo de subsanación, y suspende el plazo de atención mientras dure (PA-02, FR-231).
8. **Dado** una persona de mesa de partes que además es la titular del expediente, **cuando** intenta abrirlo para atenderlo, **entonces** el sistema lo rechaza (FR-240).
9. **Dado** un usuario sin el rol de mesa de partes, **cuando** intenta acceder a su bandeja o ejecutar sus acciones, **entonces** el sistema lo rechaza por falta de permisos.
10. **Dado** un expediente en revisión, **cuando** mesa de partes lo abre para verificarlo, **entonces** ve una lista de verificación con una fila por cada requisito del trámite (con su documento adjunto a la vista) y marca cada uno como «conforme» o «no conforme»; si todos están conformes, el expediente se admite y se deriva; si alguno no está conforme, el sistema no deja derivar y lleva a observar con esos requisitos preseleccionados; si falta marcar alguno, indica cuál (FR-266). Si el trámite es en representación, la lista incluye la fila «Relación con el estudiante verificada con los registros de la institución»; si no es conforme, se observa con esa fila preseleccionada; si el trámite es para sí mismo, esa fila no aparece.
11. **Dado** un expediente con requisitos conformes, **cuando** mesa de partes cambia el área destino respecto del paso sugerido por la ruta, **entonces** el sistema exige un motivo, lo deriva y deja en la hoja de ruta el movimiento marcado como desvío con ese motivo (FR-236).

---

### Historia de usuario 5 - El expediente recorre su ruta: derivar, atender y devolver con hoja de ruta completa (Prioridad: P1)

El responsable de área recibe en su bandeja los expedientes derivados a su área, los pone «en atención», prepara el documento de respuesta y los deriva al siguiente paso o los devuelve al área anterior. La hoja de ruta completa es visible para el personal y un resumen de estado para el administrado.

**Por qué esta prioridad**: la hoja de ruta es el núcleo del módulo y su evidencia ante el docente: trazabilidad completa de quién hizo qué y cuándo.

**Prueba independiente**: un expediente derivado a Secretaría se atiende, se prepara la respuesta, se deriva a Dirección y se devuelve una vez a Secretaría; la hoja de ruta lista cada movimiento en orden.

**Escenarios de aceptación**:

1. **Dado** un responsable de área autenticado, **cuando** abre su bandeja, **entonces** ve los expedientes derivados a su área (y no los de otras áreas ni de otras instituciones), ordenados por vencimiento más próximo.
2. **Dado** un expediente derivado a su área, **cuando** lo toma, **entonces** pasa a «en atención», queda asignado a esa persona y el movimiento queda registrado.
3. **Dado** un expediente en atención, **cuando** el responsable adjunta el documento de respuesta (PDF) y lo deriva al director para aprobación, **entonces** pasa a «para aprobación y firma», el documento queda cifrado con su hash SHA-256 calculado al adjuntarlo y el movimiento queda registrado.
4. **Dado** un expediente en cualquier estado activo, **cuando** el personal autorizado lo devuelve al área anterior con un comentario obligatorio, **entonces** vuelve a la bandeja de esa área y el movimiento queda registrado con el motivo.
5. **Dado** cualquier movimiento, **cuando** se registra, **entonces** guarda quién (persona y rol), cuándo, de qué área o persona a cuál, la acción y el comentario, no puede modificarse ni eliminarse, y el estado del expediente solo cambia por las transiciones permitidas (FR-232).
6. **Dado** un intento de transición no permitida (por ejemplo, firmar un expediente «en revisión» o archivar uno «pendiente de pago»), **cuando** se solicita, **entonces** el sistema lo rechaza con un mensaje claro, no cambia nada y lo registra en la auditoría.
7. **Dado** personal de la institución, **cuando** abre un expediente al que tiene acceso, **entonces** ve la hoja de ruta completa con todos los movimientos, los documentos y los plazos; **y dado** el administrado titular, **cuando** abre su expediente, **entonces** ve solo un resumen de estado (estado actual, fecha de presentación, plazo, observaciones pendientes y fecha de respuesta), sin comentarios internos ni nombres del personal.
8. **Dado** dos personas que intentan tomar o mover el mismo expediente a la vez, **cuando** llegan las solicitudes, **entonces** solo una prospera y la otra recibe un mensaje claro de que el expediente ya cambió de estado.
9. **Dado** una persona del área A, **cuando** intenta mover un expediente que está en el área B, **entonces** el sistema lo rechaza por falta de permisos.

---

### Historia de usuario 6 - El director aprueba o deniega y firma con firma electrónica simple (Prioridad: P1)

El director recibe en su bandeja los expedientes «para aprobación y firma», revisa el documento de respuesta y decide aprobar o denegar. Al decidir, el sistema registra quién aprobó, cuándo y el hash SHA-256 del documento de respuesta. El expediente queda «resuelto».

**Por qué esta prioridad**: es la decisión con efectos jurídicos y el cierre del ciclo de resolución; sin ella no hay respuesta que notificar.

**Prueba independiente**: el director abre un expediente para aprobación, ve el documento, aprueba, y el expediente queda «resuelto (aprobado)» con la firma registrada; cambiar un byte del documento invalida la verificación del hash.

**Escenarios de aceptación**:

1. **Dado** un director autenticado (con segundo factor), **cuando** abre su bandeja, **entonces** ve los expedientes «para aprobación y firma» de su institución y, si tiene un área asignada, también los derivados y en atención de esa área (enmienda 19).
2. **Dado** un expediente con documento de respuesta, **cuando** el director aprueba, **entonces** el expediente pasa a «resuelto (aprobado)», se registra la firma electrónica simple (persona, fecha y hora, hash SHA-256 del documento y el resultado) y el movimiento queda en la hoja de ruta.
3. **Dado** un expediente con documento de respuesta, **cuando** el director deniega con un motivo obligatorio, **entonces** pasa a «resuelto (denegado)», se registra la firma del documento con el resultado «denegado» y el motivo, y el movimiento queda en la hoja de ruta.
4. **Dado** un expediente cuyo documento de respuesta fue reemplazado después de calcular su hash, **cuando** el director intenta firmar, **entonces** el sistema recalcula el hash sobre el documento vigente y firma ese; la firma de un documento anterior nunca se aplica a uno nuevo.
5. **Dado** un expediente ya firmado, **cuando** alguien intenta reemplazar su documento de respuesta, **entonces** el sistema lo rechaza; para corregir, el expediente debe devolverse según FR-234, generando una nueva firma y conservando la anterior en la hoja de ruta.
6. **Dado** un expediente sin documento de respuesta adjunto, **cuando** el director intenta aprobar, **entonces** el sistema lo rechaza e indica que falta el documento.
7. **Dado** un director que es además el titular del expediente, **cuando** intenta aprobarlo o denegarlo, **entonces** el sistema lo rechaza (FR-240).
8. **Dado** un usuario que no es director, **cuando** intenta aprobar, denegar o firmar, **entonces** el sistema lo rechaza por falta de permisos.
9. **Dado** una firma registrada, **cuando** se recalcula el hash del documento guardado, **entonces** coincide con el hash de la firma; si no coincide, el sistema lo informa como alteración y lo registra en la auditoría.

---

### Historia de usuario 7 - El administrado recibe la respuesta en su casilla con constancia y avisos (Prioridad: P1)

La secretaría notifica la respuesta: el sistema la deposita en la casilla del administrado con su constancia de notificación, avisa por correo y SMS y registra el depósito y la lectura con fecha y hora. La notificación se emite solo en días hábiles y dentro del horario.

**Por qué esta prioridad**: es el cierre del trámite y un flujo crítico de la constitución (notificación en casilla); la Ley 31736 condiciona su validez a las alertas por correo y SMS.

**Prueba independiente**: con un expediente resuelto, la secretaría notifica; la respuesta aparece en la casilla, los avisos llegan al buzón `/dev/mensajes`, el administrado la abre y queda la lectura registrada.

**Escenarios de aceptación**:

1. **Dado** un expediente «resuelto», **cuando** el personal autorizado lo notifica dentro del horario de atención de un día hábil, **entonces** el expediente pasa a «notificado», el documento de respuesta se deposita en la casilla del administrado, se emite la constancia de notificación con fecha y hora y el sistema envía una alerta por correo y otra por SMS.
2. **Dado** una notificación solicitada fuera del horario de atención o en un día inhábil, **cuando** se emite, **entonces** el sistema la deposita pero la constancia indica que surte efecto a primera hora del siguiente día hábil, según `ICalendarioInstitucional` (Ley 31736).
3. **Dado** un depósito en la casilla, **cuando** se registra, **entonces** guarda la fecha y hora de depósito, y cuando el administrado abre la notificación por primera vez, guarda la fecha y hora de lectura (acuse de recibo); la lectura repetida no cambia la primera. El administrado no tiene que pulsar ningún botón de confirmación: el acuse de recibo es automático (PA-12).
4. **Dado** una notificación depositada, **cuando** el administrado no la lee, **entonces** el sistema le recuerda por correo y SMS cerca del vencimiento de los cinco días hábiles para confirmar la recepción, y la casilla muestra los días hábiles que le quedan.
5. **Dado** el envío del correo o del SMS que falla, **cuando** ocurre, **entonces** el depósito en la casilla se mantiene, el fallo queda registrado, el sistema reintenta y el personal ve que el aviso no se entregó.
6. **Dado** un administrado, **cuando** abre su casilla, **entonces** ve en «solicitudes» sus expedientes, en «notificaciones» las respuestas y avisos, y en «documentos» sus constancias (de presentación, de pago y de notificación), y descarga cada documento.
7. **Dado** un expediente notificado, **cuando** el personal lo archiva, **entonces** pasa a «archivado» y deja de aparecer en las bandejas activas, conservando su hoja de ruta.
8. **Dado** un expediente resuelto sin notificar, **cuando** alguien intenta archivarlo, **entonces** el sistema lo rechaza e indica que primero debe notificarse.
9. **Dado** que los avisos se envían en desarrollo, **cuando** se emiten, **entonces** aparecen en el buzón `/dev/mensajes` y no salen a ningún destino real.

---

### Historia de usuario 8 - Los plazos se cuentan en días hábiles y el personal ve los expedientes por vencer y vencidos (Prioridad: P1)

El sistema calcula el vencimiento de cada expediente en días hábiles con el horario por tramos y los días inhábiles de la institución. Una presentación fuera del horario cuenta desde el siguiente momento hábil. El plazo se suspende durante una observación. El personal ve alertas de expedientes por vencer y vencidos.

**Por qué esta prioridad**: los plazos son una obligación legal de la entidad (TUO) y de ellos dependen la observación, la notificación y las alertas.

**Prueba independiente**: se presenta un expediente un viernes a las 18:00 con un plazo de 3 días hábiles; el sistema calcula el vencimiento desde el lunes en el primer momento hábil, saltando un feriado cargado como inhábil.

**Escenarios de aceptación**:

1. **Dado** un expediente presentado dentro del horario de atención de un día hábil, **cuando** el sistema calcula su plazo, **entonces** el cómputo empieza en ese momento y el vencimiento cae al cierre del último día hábil del plazo.
2. **Dado** una presentación fuera del horario (de noche, en fin de semana, en el refrigerio entre tramos o en un día inhábil), **cuando** se calcula el plazo, **entonces** cuenta desde el siguiente momento hábil de `ICalendarioInstitucional`.
3. **Dado** un plazo que cruza un día inhábil cargado por la institución, **cuando** se calcula, **entonces** ese día no cuenta.
4. **Dado** un expediente observado, **cuando** el administrado subsana, **entonces** el vencimiento se recalcula sumando solo los días hábiles que quedaban al momento de la observación, y el tiempo de suspensión no se descuenta.
5. **Dado** un trámite con costo, **cuando** el pago se aprueba, **entonces** el plazo de atención empieza desde ese momento y no desde la presentación; en un trámite gratuito empieza desde la presentación (PA-03).
6. **Dado** un expediente cuyo vencimiento está dentro de un umbral configurable (por defecto, el último día hábil), **cuando** el personal abre su bandeja, **entonces** el expediente aparece marcado «por vencer»; **y dado** un expediente pasado el vencimiento sin resolver, **entonces** aparece «vencido» y en las alertas de la institución.
7. **Dado** que la institución cambia su horario o agrega un día inhábil futuro, **cuando** hay expedientes abiertos, **entonces** el sistema recalcula los vencimientos que no hayan pasado y conserva el valor anterior en el registro del expediente.
8. **Dado** una institución sin horario configurado, **cuando** el administrador intenta activar un trámite, **entonces** el sistema lo rechaza (escenario 9 de la historia 1); **y dado** un trámite ya activo cuya institución queda sin horario, **cuando** un administrado intenta presentarlo, **entonces** el sistema no lo presenta y le dice, sin términos técnicos, que la institución no puede recibir trámites por ahora y a quién acudir, y el administrador de la institución ve el aviso de configurar el horario; nunca se calcula un plazo sin horario (PA-07, FR-260). Como defensa adicional, el administrador no puede dejar a la institución sin horario mientras tenga trámites activos (FR-264).

---

### Historia de usuario 9 - El administrado sigue su expediente y subsana las observaciones (Prioridad: P1)

El administrado ve el estado de sus expedientes en su casilla y, si lo observaron, ve qué debe corregir y cuánto tiempo tiene, y adjunta lo corregido.

**Por qué esta prioridad**: sin este seguimiento el administrado no puede reaccionar a una observación y el expediente se archivaría por falta de subsanación.

**Prueba independiente**: tras una observación, el administrado abre su casilla, ve la observación y el plazo, adjunta un documento corregido y el expediente vuelve a revisión.

**Escenarios de aceptación**:

1. **Dado** un administrado con expedientes, **cuando** abre su casilla, **entonces** ve la lista de sus expedientes con número, trámite, estado en lenguaje simple y fecha de la última actualización.
2. **Dado** un expediente observado, **cuando** el administrado lo abre, **entonces** ve el texto de la observación, la fecha límite de subsanación y los requisitos que debe reemplazar, y puede adjuntar los documentos corregidos con las mismas validaciones de la presentación (FR-209).
3. **Dado** el plazo de subsanación que vence en un día hábil, **cuando** se acerca el cierre, **entonces** el administrado recibe un recordatorio por correo y SMS.
4. **Dado** un administrado, **cuando** abre un expediente que no es suyo (otro administrado, otra institución), **entonces** el sistema lo rechaza sin revelar si existe.
5. **Dado** un expediente «pendiente de pago», **cuando** se cumple el tercer día hábil desde su presentación, **entonces** el administrado recibe en su casilla, por correo y por SMS el aviso con la fecha en que se archivará; **y cuando** se cumple el quinto día hábil sin pago, **entonces** el expediente figura como «archivado» en su casilla y en su seguimiento, con el motivo en lenguaje simple (FR-258).
6. **Dado** un expediente archivado cuyo pago llegó tarde, **cuando** el administrado abre el resultado del pago o el seguimiento, **entonces** ve el estado «pago recibido con expediente archivado», que la institución evaluará la devolución y que no necesita pagar otra vez (FR-265).

---

### Historia de usuario 10 - Cualquier persona verifica una constancia por su código (Prioridad: P2)

Las constancias de presentación, de pago y de notificación llevan un código de verificación. Una página pública permite comprobar que una constancia es auténtica, sin mostrar datos personales.

**Por qué esta prioridad**: da valor a las constancias frente a terceros y es deseable, pero el trámite funciona sin ella.

**Prueba independiente**: se ingresa el código de una constancia en la página pública y se ve su tipo, el número de expediente, la fecha y hora y la institución, sin nombres ni DNI.

**Escenarios de aceptación**:

1. **Dado** una constancia emitida, **cuando** una persona sin sesión ingresa su código en la página pública de verificación, **entonces** el sistema confirma que es válida y muestra el tipo, el número de expediente, la fecha y hora de emisión y el nombre de la institución, sin ningún dato personal.
2. **Dado** un código inexistente o mal escrito, **cuando** se ingresa, **entonces** el sistema responde que no corresponde a ninguna constancia, igual en todos los casos, sin pistas sobre códigos parecidos.
3. **Dado** varios intentos de adivinar códigos, **cuando** superan el límite de solicitudes, **entonces** el sistema los limita y registra el patrón en la auditoría.
4. **Dado** un código de una institución desactivada, **cuando** se verifica, **entonces** el sistema responde que no está disponible.
5. **Dado** un código con una constancia válida, **cuando** se consulta, **entonces** el código no permite deducir otros códigos ni números de expediente consecutivos (código no secuencial).

---

### Historia de usuario 11 - Conciliación de pagos y reembolsos (Prioridad: P2; el reembolso manual básico pasa a la historia 13, P1)

El administrador de la institución revisa una conciliación auditable de los pagos de su institución (pendientes, aprobados, rechazados, reembolsados), puede contrastar cada pago con Mercado Pago y ordenar el reembolso de un pago aprobado cuando corresponda.

**Por qué esta prioridad**: es deseable para el control financiero y para demostrar la seguridad del pago, pero la demostración funciona sin reembolsos.

**Prueba independiente**: el administrador abre la conciliación, ve un pago aprobado, ordena el reembolso, el webhook lo confirma y el pago pasa a «reembolsado».

**Escenarios de aceptación**:

1. **Dado** el administrador de la institución, **cuando** abre la conciliación, **entonces** ve los pagos de su institución con expediente, monto, estado, fechas e identificador del proveedor, filtrados por estado y fecha, y ninguno de otra institución.
2. **Dado** un pago, **cuando** el administrador pide contrastarlo, **entonces** el sistema lo consulta a la API del proveedor y muestra si el estado local coincide; si no coincide, lo señala sin corregirlo solo.
3. **Dado** un pago aprobado, **cuando** el administrador ordena el reembolso con un motivo, **entonces** el sistema lo solicita al proveedor, el pago pasa a «reembolsado» solo cuando el webhook lo confirma y el movimiento queda en la auditoría.
4. **Dado** un reembolso repetido o ya hecho, **cuando** se solicita de nuevo, **entonces** el sistema lo rechaza y no reembolsa dos veces.
5. **Dado** un usuario que no es administrador de la institución, **cuando** intenta ver la conciliación o reembolsar, **entonces** el sistema lo rechaza por falta de permisos.

---

### Historia de usuario 12 - El personal desvía la ruta sugerida y deja registro (Prioridad: P1)

La ruta sugerida de cada trámite guía la derivación, pero el personal autorizado puede derivar a un área o persona distinta de la sugerida, dejando el motivo registrado.

**Por qué esta prioridad**: sube a P1 (enmienda 1 del 2026-12-01) porque la pantalla de derivar permite cambiar el área destino con motivo obligatorio; sin esa regla el cambio quedaría sin trazabilidad.

**Prueba independiente**: mesa de partes deriva un expediente a un área distinta de la sugerida indicando el motivo, y la hoja de ruta marca el movimiento como «desvío».

**Escenarios de aceptación**:

1. **Dado** un expediente con ruta sugerida, **cuando** el personal autorizado deriva a un área o persona distinta del siguiente paso sugerido, **entonces** el sistema exige un motivo, ejecuta la derivación y marca el movimiento como «desvío de la ruta sugerida».
2. **Dado** un desvío, **cuando** se consulta la hoja de ruta, **entonces** muestra el paso sugerido y el paso real, con el motivo, y el administrado solo ve el estado resumido.
3. **Dado** una derivación a una persona de baja, a un área inactiva o de otra institución, **cuando** se solicita, **entonces** el sistema la rechaza.

---

### Historia de usuario 13 - El administrador de la institución ve los pagos por reembolsar y registra el reembolso manual (Prioridad: P1)

El administrador de la institución ve una lista de «Pagos por reembolsar» (por ejemplo, pagos que llegaron cuando el expediente ya estaba archivado) y registra el reembolso manual de cada uno, con motivo y confirmación explícita. El sistema lo solicita a Mercado Pago y el pago pasa a «reembolsado» cuando el proveedor lo confirma.

**Por qué esta prioridad**: PA-11 deja el reembolso siempre manual y FR-258 genera pagos tardíos; sin esta lista y esta acción el administrador no tendría cómo resolverlos en la entrega.

**Prueba independiente**: se simula un pago tardío de un expediente archivado, el administrador lo ve en la lista, registra el reembolso con su motivo y, al llegar el webhook de confirmación, el pago queda «reembolsado» y desaparece de la lista.

**Escenarios de aceptación**:

1. **Dado** un pago aprobado de un expediente archivado, **cuando** el administrador de la institución abre «Pagos en línea», **entonces** ve un aviso con la cantidad de pagos por reembolsar y la lista con expediente, monto, fecha del pago y motivo («pago recibido con el expediente archivado»), sin datos de tarjeta ni de otras instituciones.
2. **Dado** un pago de la lista, **cuando** el administrador elige «Registrar reembolso», **entonces** el sistema le pide un motivo obligatorio y una confirmación explícita que le informa el monto y que el pago pasa a «reembolsado» solo cuando Mercado Pago lo confirma.
3. **Dado** un reembolso confirmado por el administrador, **cuando** el sistema lo solicita al proveedor, **entonces** el pago queda «reembolso en proceso» y, al validarse el webhook de confirmación, pasa a «reembolsado», sale de la lista y el administrado recibe el aviso en su casilla, por correo y por SMS; todo queda en la auditoría con quién, cuándo y el motivo.
4. **Dado** un reembolso ya solicitado o hecho, **cuando** el administrador intenta registrarlo otra vez, **entonces** el sistema lo rechaza y no reembolsa dos veces.
5. **Dado** que Mercado Pago rechaza o no responde a la solicitud de reembolso, **cuando** ocurre, **entonces** el pago sigue en la lista, el sistema le dice al administrador qué pasó y que puede reintentar, y no se pierde el motivo escrito.
6. **Dado** un usuario que no es administrador de la institución, **cuando** intenta ver la lista o registrar un reembolso, **entonces** el sistema lo rechaza por falta de permisos.
7. **Dado** un pago de la lista que la institución devolvió por fuera de Mercado Pago (por ejemplo, en efectivo), **cuando** el administrador abre la lista, **entonces** el pago sigue apareciendo y la pantalla no ofrece ninguna acción para marcarlo como devuelto; el único camino es el reembolso por Mercado Pago (FR-267).
8. **Dado** una lista sin pagos por reembolsar, **cuando** el administrador la abre, **entonces** ve un mensaje que indica que no hay pagos pendientes de devolución, sin error.

---

### Casos límite

- Archivo con extensión `.pdf` pero con contenido ejecutable o de otro tipo (se rechaza por firma de bytes); archivo vacío, corrupto, con nombre con caracteres de ruta o con un nombre extremadamente largo.
- Número de expediente: dos presentaciones simultáneas; reinicio del servicio entre la reserva y la confirmación; cambio de año a las 00:00 del 1 de enero (la zona horaria es la de la institución, no la del servidor).
- Pago: webhook que llega antes de que la orden se guarde; webhook de un pago de un expediente de otra institución; pago aprobado tras haber archivado el expediente (se registra y queda para reembolso manual, FR-258); dos pagos aprobados para un mismo expediente (el segundo se marca para reembolso y se registra); monto de la API distinto del esperado; moneda distinta de soles; pago con estados intermedios (en proceso, pendiente) o contracargo.
- Cambio de credenciales de Mercado Pago mientras hay pagos pendientes con las credenciales anteriores.
- Relojes: webhook con marca de tiempo antigua (repetición de un mensaje capturado).
- Expediente derivado a un área sin personal activo; persona dada de baja con expedientes asignados (el expediente vuelve a la bandeja del área).
- Observar un expediente cuyo plazo de subsanación cae en un día inhábil que se agregó después.
- Institución desactivada con expedientes abiertos y pagos pendientes: no se aceptan nuevas presentaciones ni pagos y los webhooks de pagos en curso se siguen procesando y registrando (FR-261).
- Administrado que pierde acceso a su casilla con una notificación depositada pero no leída: el plazo de cinco días hábiles sigue corriendo.
- Trámite con ruta sugerida que referencia un área que luego se desactiva.
- Un mismo administrado presenta el mismo trámite dos veces: se permite, con números distintos y sin límite (PA-06).

## Requerimientos *(obligatorio)*

La numeración de este módulo empieza en FR-201 y RNF-18 para no chocar con la del módulo 1.

### Requerimientos funcionales

**Catálogo TUPA (historia 1)**

- **FR-201**: El sistema DEBE permitir al administrador de la institución crear, editar, activar y desactivar los trámites del TUPA de su institución, con nombre, descripción, requisitos, costo en soles (0 si es gratuito), plazo de atención en días hábiles, área responsable y ruta sugerida.
- **FR-202**: Cada requisito DEBE tener un texto, un indicador de si es obligatorio y un indicador de si se cumple adjuntando un documento (con el nombre del documento esperado) o solo declarándolo. Cada requisito DEBE tener además una condición de cuándo se pide: «siempre» o «solo si el representante no es padre ni madre» (FR-270). Los requisitos y los pasos de la ruta DEBEN conservar el orden en que la institución los definió, y toda pantalla y respuesta de la API que los liste DEBE respetarlo (enmienda 7).
- **FR-203**: El costo DEBE ser un monto en soles mayor o igual que cero con dos decimales; el plazo DEBE ser un entero mayor que cero de días hábiles; el nombre DEBE ser único entre los trámites de la institución. La lista de requisitos DEBE tener al menos uno; si falta, el mensaje «Agregue al menos un requisito» DEBE verse junto a la lista.
- **FR-204**: La ruta sugerida DEBE ser una lista ordenada de pasos, cada uno con un área y una acción (revisar requisitos, atender, aprobar y firmar, notificar), validada contra las áreas activas de la institución.
- **FR-205**: El sistema DEBE publicar el catálogo de trámites activos en la portada de la institución, accesible sin iniciar sesión, mostrando nombre, descripción, requisitos (con la marca «Opcional» en los que no son obligatorios, enmienda 6), costo («Gratuito» si es 0), plazo y área; NO DEBE mostrar trámites inactivos ni datos de otra institución ni la ruta interna.
- **FR-206**: El sistema DEBE incluir una semilla de demostración, idempotente, con el TUPA de ejemplo de un colegio: constancia de estudios, certificado de estudios, constancia de matrícula, traslado y duplicado de libreta de notas, con las áreas necesarias si no existen. Si la institución no tiene horario de atención, la semilla DEBE crear antes un horario de demostración (lunes a viernes, 8:00 a 13:00 y 14:00 a 17:00) para cumplir FR-260, y DEBE informarlo; si ya lo tiene, NO DEBE cambiarlo. Los costos y plazos de la semilla son aproximados y de ejemplo (constancia de estudios S/ 15.00, certificado de estudios S/ 30.00, constancia de matrícula gratuita, traslado S/ 20.00 y duplicado de libreta de notas S/ 20.00) y cada institución los configura según su TUPA (FR-201). Ningún requisito de la semilla pide copia del DNI (FR-271) y cada trámite incluye la carta poder simple como requisito condicional (FR-270).
- **FR-253**: Al presentarse un expediente, el sistema DEBE guardar una copia congelada de los datos del trámite (nombre, requisitos, costo, plazo y ruta) con los que se presentó; los cambios posteriores del TUPA NO DEBEN afectar a expedientes ya presentados.

**Presentación del trámite (historias 2 y 9)**

- **FR-207**: El sistema DEBE permitir al administrado con casilla activa elegir un trámite activo, adjuntar los documentos de sus requisitos, declarar la veracidad de lo presentado y enviarlo, en no más de cinco pasos (principio VII): elegir el trámite, indicar para quién es (FR-268), adjuntar los documentos, y declarar y enviar.
- **FR-208**: La declaración de veracidad DEBE ser expresa, quedar registrada (versión del texto, fecha, hora y cuenta) y ser obligatoria para enviar. Cubre los documentos, los datos del beneficiario y la relación declarada con él.
- **FR-209**: El sistema DEBE aceptar solo archivos PDF, JPG y PNG, identificados por su firma de bytes (no por la extensión ni por el tipo declarado), con un límite de 5 MB por archivo, 20 MB por expediente y 10 archivos como máximo por expediente (PA-05); DEBE rechazar los demás con un mensaje que indique el formato y el límite.
- **FR-210**: El sistema DEBE asignar a cada expediente un número correlativo por institución y año con el formato `AAAA-NNNNNN` (por ejemplo `2026-000123`), único, sin repetición por concurrencia y con el año calculado en la zona horaria de la institución.
- **FR-211**: El sistema DEBE emitir una constancia de presentación al crear el expediente, con el número, la fecha y hora, la institución, el trámite y un código de verificación (FR-244), y depositarla en la casilla.
- **FR-212**: El sistema DEBE crear un solo expediente por envío, aunque la solicitud se repita (idempotencia por clave de solicitud del cliente).
- **FR-213**: Un expediente de un trámite con costo DEBE quedar en «pendiente de pago» y NO DEBE pasar a «en revisión» hasta que el pago esté aprobado (FR-221); uno gratuito DEBE pasar directamente a «en revisión».
- **FR-214**: El sistema DEBE guardar los documentos adjuntos cifrados con AES-256-GCM, con su nombre original, tipo, tamaño y hash SHA-256, y permitir su descarga solo al titular y al personal autorizado de la institución.
- **FR-215**: El sistema DEBE permitir al administrado ver sus expedientes con un resumen de estado en lenguaje simple y, si están observados, subsanar adjuntando los documentos corregidos dentro del plazo (FR-231).

**Pago con Mercado Pago (historia 3)**

- **FR-216**: El sistema DEBE procesar los pagos solo mediante Mercado Pago Checkout Pro: el administrado paga en la página de Mercado Pago y el sistema NO DEBE recibir, transmitir ni guardar datos de tarjeta (número, vencimiento, código de seguridad ni titular). Checkout Pro de Mercado Pago Perú ofrece al pagador tarjeta de crédito o débito, cuenta de Mercado Pago y Yape sin integración adicional; el sistema NO DEBE distinguir el medio de pago (solo guarda su tipo, sin datos de tarjeta ni el celular de Yape) y la pantalla previa al pago DEBE anunciar «Puede pagar con tarjeta o Yape». Un medio que no se acredita al instante deja el pago «pendiente» y se aprueba después por el mismo webhook (FR-219, FR-222).
- **FR-217**: El monto de cada pago DEBE determinarlo el servidor a partir del costo congelado del expediente (FR-253); el sistema NO DEBE aceptar ni usar monto, moneda o trámite enviados por el cliente (principio IV).
- **FR-218**: La orden de pago (API de Orders de Mercado Pago, enmienda P111) DEBE llevar `external_reference` ligada de forma única al intento de pago y, por él, al expediente de la institución, el monto en soles y las URL de retorno; la URL de notificación de esa institución se registra en el panel de Webhooks de su aplicación.
- **FR-219**: El sistema DEBE confirmar un pago únicamente por webhook: DEBE validar la firma del mensaje con el secreto de la institución y una marca de tiempo dentro de la tolerancia, y DEBE consultar el pago a la API de Mercado Pago con las credenciales de esa institución, comprobando que la referencia, el monto, la moneda y el estado coinciden con el expediente (principio IV).
- **FR-220**: La redirección del navegador desde Mercado Pago NO DEBE confirmar, rechazar ni cambiar el estado de un pago ni de un expediente; solo DEBE mostrar el estado que el servidor ya tiene.
- **FR-221**: El procesamiento de pagos y webhooks DEBE ser idempotente: un mismo evento o un mismo pago repetido o concurrente produce un solo cambio de estado, un solo paso del expediente a revisión y una sola constancia de pago.
- **FR-222**: El pago DEBE tener los estados pendiente, aprobado, rechazado y reembolsado, con las transiciones permitidas y cada cambio registrado con su origen (webhook, conciliación) y su hora.
- **FR-223**: El sistema DEBE guardar las credenciales de Mercado Pago (token de acceso y secreto del webhook) por institución, cifradas con AES-256-GCM, sin escribirlas en el código ni en el repositorio ni mostrarlas completas, y DEBE permitir al administrador de la institución registrarlas y rotarlas, con registro en la auditoría.
- **FR-224**: En desarrollo y en la presentación, el sistema DEBE funcionar con credenciales y tarjetas de prueba de Mercado Pago, y DEBE señalar en pantalla que el entorno es de prueba cuando lo sea. Para las pruebas automatizadas y la integración continua DEBE existir un simulador local de webhooks que genere mensajes con firma válida (y también inválida o repetida); para la demostración en vivo se usa un túnel de Cloudflare (`cloudflared`) que expone la dirección de notificación, y en el despliegue la dirección pública real (PA-10).
- **FR-225**: El sistema DEBE emitir una constancia de pago (enmienda 9, FR-283) al aprobarse, depositarlo en la casilla y registrarlo en la hoja de ruta, con número de expediente, monto, fecha y hora, medio de pago sin datos de tarjeta y código de verificación.
- **FR-226**: El sistema DEBE ofrecer al administrador de la institución una conciliación auditable de los pagos de su institución y la contrastación de un pago con la API del proveedor (historia 11, P2).
- **FR-227**: El sistema DEBE permitir al administrador de la institución ordenar el reembolso de un pago aprobado, que pasa a «reembolsado» solo cuando el proveedor lo confirma por webhook (historia 13, P1). NO DEBE haber reembolso automático, ni siquiera cuando el trámite se deniega: el reembolso es siempre una acción manual del administrador de la institución, con motivo y registrada en la auditoría (PA-11, FR-259).
- **FR-254**: El sistema DEBE responder al webhook de manera que el proveedor reintente ante fallos transitorios, y NO DEBE revelar en la respuesta información sobre la existencia de expedientes o pagos.
- **FR-255**: El sistema NO DEBE incluir en registros, trazas ni mensajes de error los tokens de acceso, los secretos de webhook ni los datos del pagador que el proveedor devuelva más allá de lo necesario para la conciliación (FR-035 del módulo 1).

**Hoja de ruta del expediente (historias 4, 5, 6, 12)**

- **FR-228**: El expediente DEBE tener estos estados: registrado, pendiente de pago, en revisión (mesa de partes), observado, derivado, en atención, para aprobación y firma, resuelto (aprobado o denegado), notificado y archivado.
- **FR-229**: El sistema DEBE ofrecer los movimientos derivar (a un área o persona, con indicación), observar, aprobar o denegar, firmar, devolver al área anterior y archivar.
- **FR-230**: Cada movimiento DEBE registrar quién lo hizo (persona y rol), cuándo, de qué área o persona a cuál, la acción y el comentario; los movimientos NO DEBEN poder modificarse ni eliminarse.
- **FR-231**: Al observar, el sistema DEBE devolver el expediente al administrado para subsanar dentro de un plazo configurable por institución, con valor por defecto de 2 días hábiles según el TUO de la Ley 27444, citado sin número de artículo hasta verificarlo en El Peruano (PA-01); DEBE permitir varias observaciones en un mismo expediente, registrar cada una en la hoja de ruta con su comentario y su plazo, y suspender el plazo de atención del trámite mientras dure cada una (PA-02); si se subsana en plazo, el expediente vuelve a revisión conservando su fecha original de presentación; si el plazo vence sin subsanar, el expediente se puede archivar como no presentado.
- **FR-232**: El sistema DEBE permitir solo las transiciones de estado definidas en una tabla de transiciones versionada con la especificación y rechazar toda otra con un mensaje claro y un evento de auditoría.
- **FR-233**: El personal con acceso DEBE ver la hoja de ruta completa del expediente; el administrado DEBE ver solo un resumen de estado, sin comentarios internos ni nombres del personal.
- **FR-234**: El sistema DEBE permitir al personal autorizado devolver un expediente al área anterior con un comentario obligatorio, incluida la devolución de un expediente firmado para su corrección, conservando la firma anterior en la hoja de ruta.
- **FR-235**: Cada trámite DEBE traer una ruta sugerida (por ejemplo: mesa de partes → secretaría → dirección (aprueba y firma) → secretaría → notifica) que el sistema propone como siguiente paso en cada derivación.
- **FR-236**: El personal autorizado DEBE poder desviar la ruta sugerida derivando a otra área o persona activa de su institución, con un motivo obligatorio y con el movimiento marcado como desvío (historia 12, P1).
- **FR-237**: El sistema DEBE ofrecer bandejas por rol: mesa de partes (recibir y verificar requisitos), responsable de área (los expedientes de su área) y director (aprobar y firmar), cada una limitada a lo que su rol y su área permiten. El director con área asignada DEBE ver además los expedientes derivados y en atención de su área y atenderlos como el responsable de área, solo en su área (enmienda 19).
- **FR-238**: El sistema DEBE controlar la concurrencia de los movimientos para que dos acciones simultáneas sobre un mismo expediente no produzcan un estado inconsistente: solo una prospera.
- **FR-239**: El sistema DEBE permitir adjuntar el documento de respuesta (PDF) al responsable del expediente antes de pasarlo a aprobación, con las mismas validaciones de FR-209 y cifrado de FR-214. La generación del documento desde plantillas queda como trabajo futuro (PA-09).
- **FR-240**: El sistema NO DEBE permitir que una persona con perfil de personal y de administrado atienda, derive, apruebe, firme ni notifique un expediente del que ella es la solicitante o la beneficiaria, esta última comparando el DNI del beneficiario con el suyo (regla heredada del módulo 1, ampliada); el intento DEBE rechazarse y quedar en la auditoría.

**Plazos en días hábiles (historia 8)**

- **FR-241**: El sistema DEBE calcular los plazos de atención en días hábiles usando el horario por tramos y los días inhábiles de `ICalendarioInstitucional`. **Enmienda 9**: un día es hábil solo si es de lunes a viernes, no es feriado nacional (FR-275), no es día inhábil de la institución y la institución atiende ese día; ningún plazo en días hábiles DEBE vencer en sábado, domingo o feriado, aunque el horario tenga tramos en fin de semana.
- **FR-242**: Una presentación realizada fuera del horario de atención o en un día inhábil DEBE contar desde el siguiente momento hábil.
- **FR-243**: El sistema DEBE suspender el plazo durante la observación y reanudarlo, con los días hábiles restantes, al subsanar; DEBE registrar cada suspensión y reanudación en la hoja de ruta. Los días restantes se cuentan desde el día cero de la observación, el del siguiente momento hábil, igual que al reanudar, así que observar y subsanar sin tiempo hábil de por medio NO DEBE cambiar el vencimiento (enmienda 19).
- **FR-256**: El sistema DEBE marcar como «por vencer» y «vencido» los expedientes abiertos según su vencimiento y mostrar esas alertas al personal en su bandeja y al administrador de la institución en un resumen; el umbral de «por vencer» DEBE ser configurable (por defecto, el último día hábil).
- **FR-257**: Ante un cambio del horario o de los días inhábiles, el sistema DEBE recalcular los vencimientos de los expedientes abiertos que no hayan vencido y conservar el valor anterior en la hoja de ruta.

**Constancias y firma (historias 6 y 10)**

- **FR-244**: Las constancias de presentación, de pago y de notificación DEBEN llevar el número de expediente, la fecha y hora, la institución y un código de verificación no secuencial, y DEBEN depositarse en la casilla del administrado.
- **FR-245**: El sistema DEBE ofrecer una página pública de verificación por código, sin iniciar sesión, que confirme el tipo, el número de expediente, la fecha y hora y la institución, sin datos personales, con límite de solicitudes (historia 10, P2).
- **FR-246**: La firma DEBE ser electrónica simple: el sistema DEBE registrar quién aprobó o denegó, cuándo y el hash SHA-256 del documento de respuesta vigente en ese momento, y DEBE poder verificar después que el documento guardado coincide con ese hash.
- **FR-247**: La firma digital con certificado acreditado queda fuera del alcance de este módulo; el sistema NO DEBE presentarla como tal y DEBE documentarse como trabajo futuro.

**Notificación en casilla (historia 7)**

- **FR-248**: El sistema DEBE depositar la respuesta del expediente en la casilla del administrado y emitir su constancia de notificación; el estado del expediente pasa a «notificado».
- **FR-249**: Toda notificación DEBE generar alertas por correo y SMS (en desarrollo, al buzón `/dev/mensajes`), como exige la Ley 31736; el fallo de un aviso NO DEBE deshacer el depósito y DEBE reintentarse y registrarse.
- **FR-250**: El sistema DEBE emitir las notificaciones solo en días hábiles y dentro del horario de atención; si se emite fuera de ellos, el efecto DEBE comenzar a primera hora del siguiente día hábil y la constancia DEBE decirlo.
- **FR-251**: El sistema DEBE registrar el depósito y la primera lectura en la casilla, con fecha y hora, como acuse de recibo automático (sin botón de confirmación, PA-12), y DEBE contar los cinco días hábiles para confirmar la recepción, con recordatorios por correo y SMS.
- **FR-252**: El sistema DEBE registrar en la auditoría cada acción de este módulo: creación y cambio de trámites, presentación, pagos y webhooks (aceptados y rechazados), movimientos, firmas, notificaciones, descargas de documentos y restablecimientos de credenciales de pago, sin datos personales innecesarios.

**Reglas de la aprobación del 2026-12-01**

- **FR-258**: Un expediente en «pendiente de pago» DEBE archivarse automáticamente al cumplirse 5 días hábiles desde su presentación sin pago aprobado, con un movimiento a nombre del sistema; DEBE avisarse al administrado en su casilla, por correo y por SMS al cumplirse el tercer día hábil, indicando la fecha de archivo. Si un pago se aprueba después del archivo, el sistema DEBE registrarlo, NO DEBE reabrir el expediente y DEBE avisar y dejar el pago a la vista del administrador de la institución para su reembolso manual, según FR-265 y FR-267 (PA-04, PA-11).
- **FR-259**: Antes de pagar, la pantalla del administrado DEBE informar que, si el trámite se deniega, el pago no se devuelve automáticamente y que la devolución solo se evalúa de forma manual (PA-11).
- **FR-260**: El sistema NO DEBE permitir activar un trámite del TUPA (al crearlo activo ni al reactivarlo) si la institución no tiene horario de atención configurado; DEBE rechazarlo con un mensaje claro según RNF-16 que indique que los plazos se cuentan con ese horario y cómo configurarlo, y NO DEBE aceptar nuevas presentaciones de un trámite activo cuya institución quede sin horario (PA-07).
- **FR-261**: Una institución desactivada NO DEBE aceptar presentaciones nuevas ni crear pagos nuevos; los webhooks de pagos ya iniciados DEBEN seguir validándose, procesándose y registrándose; los reembolsos siguen siendo manuales; y los expedientes abiertos DEBEN conservarse sin cambios hasta que la institución se reactive (PA-08). Cuando un administrado intenta presentar o pagar en una institución desactivada, DEBE ver el aviso de «institución no disponible» del módulo 1 (pantalla 12 del lienzo).
- **FR-262**: El sistema DEBE ofrecer el simulador local de webhooks con firma válida de FR-224 solo en desarrollo y pruebas; NO DEBE existir en producción ningún camino que acepte un webhook sin validar la firma (PA-10).
- **FR-263**: El sistema DEBE permitir que un mismo expediente tenga varias observaciones a lo largo de su vida; cada una DEBE tener su propio plazo de subsanación y su propia suspensión del plazo de atención, y el plazo de atención total no DEBE contar los períodos suspendidos (PA-02).
- **FR-264** *(enmienda cruzada a FR-030 del módulo 1)*: El sistema NO DEBE permitir que el administrador de la institución deje a la institución sin horario de atención (guardar un horario sin ningún tramo) mientras tenga al menos un trámite del TUPA activo. La API DEBE responder `409` con el código `horario_con_tramites_activos` y un mensaje claro según RNF-16 que liste los trámites activos afectados y diga qué hacer (desactivarlos antes); una operación rechazada NO DEBE cambiar nada y DEBE quedar en la auditoría con resultado `fallo` y el código como motivo, con el mismo patrón que `ultimo_administrador` del módulo 1. La pantalla de horario (pantalla 26 del lienzo) DEBE mostrar ese mensaje.
- **FR-265**: Cuando se aprueba el pago de un expediente ya archivado (FR-258), el sistema DEBE: (a) avisar al administrado, en su casilla, por correo y por SMS, que recibió su pago pero el expediente ya estaba archivado y que la institución evaluará la devolución; (b) avisar al administrador de la institución (aviso en su panel y por correo) y agregar el pago a «Pagos por reembolsar» (FR-267); (c) mostrar al administrado el estado «pago recibido con expediente archivado» en el resultado del pago y en el seguimiento del expediente. Los avisos DEBEN enviarse una sola vez aunque el webhook se repita (FR-221) y cada paso DEBE quedar en la auditoría.
- **FR-266**: La verificación de requisitos por mesa de partes DEBE hacerse con una lista de verificación con una fila por cada requisito del trámite congelado (FR-253), con la opción «conforme» o «no conforme» y el documento adjunto a la vista. Si todos están conformes, el expediente se admite y se deriva (por defecto, al siguiente paso de la ruta sugerida). Si alguno no está conforme, el sistema NO DEBE permitir derivar y DEBE llevar a observar con esos requisitos preseleccionados. Si falta marcar alguno, DEBE indicar cuál. El resultado por requisito DEBE quedar en la hoja de ruta. Cuando el trámite es en representación de un estudiante, la lista DEBE incluir además la fila «Relación con el estudiante verificada con los registros de la institución»; si no está conforme, el expediente se observa como con cualquier otro requisito, con esa fila preseleccionada.
- **FR-267**: El administrador de la institución DEBE poder ver la lista «Pagos por reembolsar» de su institución y registrar el reembolso manual de cada pago con un motivo obligatorio y una confirmación explícita. El sistema DEBE solicitar el reembolso a Mercado Pago; el pago pasa a «reembolsado» solo cuando el proveedor lo confirma por webhook (FR-227); el reembolso DEBE ser idempotente (no se reembolsa dos veces) y DEBE quedar en la auditoría con quién, cuándo y el motivo (historia 13, P1). El reembolso se hace **solo a través de Mercado Pago**: el sistema NO DEBE ofrecer registrar ni marcar como devuelto un pago por una devolución hecha por otro medio, y un pago solo sale de «Pagos por reembolsar» cuando el proveedor confirma el reembolso.

**Solicitante y beneficiario (enmienda 3)**

- **FR-268**: Al presentar un trámite, el sistema DEBE preguntar «¿Para quién es el trámite?» con dos opciones: «para mí» (estudiante mayor de edad, que indica su grado, o exalumno, que indica su año de egreso) o «en representación de un estudiante». Es el segundo paso de la presentación, que sigue sin superar los cinco pasos (principio VII).
- **FR-269**: Si el trámite es en representación de un estudiante, el sistema DEBE registrar los datos del beneficiario (nombres y apellidos, DNI de 8 dígitos validado solo por formato como en FR-012 del módulo 1, y su situación: grado que cursa o, si es exalumno, año de egreso) y la relación del solicitante con él (padre, madre o apoderado). El DNI del beneficiario NO DEBE ser igual al del solicitante en una representación. Estos datos son personales de un tercero: DEBEN cifrarse (FR-034 del módulo 1), no DEBEN aparecer en registros ni en la verificación pública y solo los ve el solicitante y el personal con acceso al expediente.
- **FR-270**: Cada requisito del TUPA DEBE poder pedirse «siempre» o «solo si el representante no es padre ni madre». La carta poder simple DEBE ser un requisito condicional que solo se exige cuando la relación es «apoderado»; a un padre, una madre o quien presenta para sí mismo NO DEBE pedírseles. La relación con el estudiante la declara el solicitante (FR-208) y mesa de partes la verifica con los registros de la institución (FR-266); no se piden documentos de filiación.
- **FR-271**: El sistema NO DEBE pedir copia del DNI al administrado, ni del solicitante (cuya identidad ya está registrada desde la creación de su casilla, FR-012 del módulo 1) ni del beneficiario (cuyo número se escribe como dato), en cumplimiento del Decreto Legislativo 1246. Cuando un requisito mencione el DNI, el editor de trámites DEBE mostrar una advertencia clara según RNF-16 (según el Decreto Legislativo 1246 no se debe exigir copia del DNI) y DEBE permitir guardar el trámite de todos modos; la responsabilidad del requisito es de la institución. La interfaz no cita el número del artículo hasta confirmarlo. En el detalle público del trámite, el aviso de que no se necesita copia del DNI DEBE mostrarse solo cuando ningún requisito menciona el DNI, para no contradecir la lista; la advertencia legal es solo para el administrador (enmienda 6).
- **FR-272**: Los documentos de representación (la carta poder simple) DEBEN cumplir las mismas validaciones y el mismo cifrado que los demás adjuntos (FR-209, FR-214) y la lista de verificación de mesa de partes (FR-266) DEBE mostrar solo los requisitos que correspondan según la condición de cada uno.
- **FR-273**: El expediente DEBE guardar por separado al solicitante y al beneficiario; la constancia de presentación, el seguimiento, la notificación y los avisos DEBEN llegar a la casilla del solicitante; el personal DEBE ver ambos en la hoja de ruta con el DNI parcialmente oculto; y cuando el trámite es para sí mismo, el beneficiario es el propio solicitante.
- **FR-274**: El catálogo de trámites es único para todos los tipos de institución; el rótulo que ve la persona DEBE ser «TUPA» en las instituciones públicas y «Tarifario» en las privadas, según el tipo de la institución (módulo 1). El modelo y las reglas son los mismos; solo cambian los textos (research R-220).

**Recorrido manual del módulo 2 (enmienda 9)**

- **FR-275**: El sistema DEBE conocer los feriados nacionales del Perú sin que la institución los registre: los de fecha fija (1 de enero, 1 de mayo, 7 de junio, 29 de junio, 23 de julio, 28 y 29 de julio, 6 de agosto, 30 de agosto, 8 de octubre, 1 de noviembre, 8, 9 y 25 de diciembre) y el Jueves y el Viernes Santo de cada año. El catálogo DEBE cubrir al menos 2026 y 2027 con fechas comprobadas por prueba (research R-223). Los días no laborables que decrete el Gobierno siguen registrándose como días inhábiles de la institución (FR-031 del módulo 1).
- **FR-276**: Al desplegar una versión que cambie el cálculo de plazos o el catálogo de feriados, el sistema DEBE recalcular una vez, de forma idempotente, el vencimiento de los expedientes abiertos con plazo en curso, guardar el nuevo si cambia y auditarlo como `plazo.recalculado` con la fecha anterior y la nueva. Los plazos suspendidos se calculan con la regla vigente al reanudarse. Cada recálculo DEBE tener una clave, correr una sola vez por institución y dejar en `ejecuciones_unicas`, en la misma transacción, el registro de que corrió. Los arranques siguientes NO DEBEN volver a recalcular (enmienda 10, R-226).
- **FR-277**: Mientras el último intento de pago de un expediente esté pendiente y su orden siga vigente (24 horas), iniciar el pago DEBE devolver el mismo intento y la misma dirección de pago (`reutilizado`) sin crear otra orden. La base de datos DEBE impedir más de un intento pendiente con orden por expediente (índice único parcial). La solicitud simultánea que pierda la carrera DEBE recibir el intento existente con `200`, nunca un error (enmienda 10).
- **FR-278**: El seguimiento y la casilla DEBEN mostrar el intento de pago pendiente con el sello «Pago en curso», la advertencia de no pagar otra vez y el botón «Continuar el pago». Sin intento pendiente, un expediente pendiente de pago DEBE ofrecer «Pagar ahora» en la casilla y en el seguimiento.
- **FR-279**: La casilla DEBE ofrecer arriba el botón principal «Presentar un trámite» y la navegación del administrado DEBE tener las opciones Casilla, Trámites y Mi cuenta. El estado vacío de la casilla DEBE invitar a presentar el primer trámite.
- **FR-280**: La pestaña Documentos de la casilla DEBE listar todas las constancias del titular con su tipo, número de expediente, fecha y enlace (`listarMisConstancias`), con el mismo total que su contador.
- **FR-281**: La pantalla de retorno del pago DEBE dejar de esperar a los 60 segundos medidos con el reloj desde que se abre, sin depender de recargas ni de que la pestaña esté al frente, y mostrar entonces «Su pago aún no se confirma». «Actualizar estado» DEBE mostrar «Consultando…», luego la hora de la última consulta, y quedar deshabilitado 5 segundos entre clics.
- **FR-282**: El detalle del expediente del administrado DEBE incluir `costo` y `debePagar`, y la pantalla 41 DEBE mostrar siempre el monto junto al número de expediente y el trámite.
- **FR-283**: La constancia de pago y la pantalla 43 DEBEN mostrar el monto, la fecha y hora de aprobación, el medio de pago en lenguaje simple y el número de operación de Mercado Pago, sin datos personales, y la línea «Esta constancia no reemplaza la boleta o el recibo de la institución.». La interfaz DEBE decir «constancia de pago» y nunca «comprobante».
- **FR-284**: El seguimiento DEBE mostrar el historial de intentos de pago del expediente, del más reciente al más antiguo, con su resultado, fecha y hora, y el motivo de rechazo en lenguaje simple.
- **FR-285**: Pedir un borrador que la misma persona ya envió DEBE responder `409 borrador_ya_enviado` con el identificador y el número del expediente, y la interfaz DEBE decir que el trámite ya fue presentado con su número y el enlace al seguimiento.
- **FR-286**: El avance del seguimiento DEBE dibujarse como línea de tiempo, y el paso «Pago» DEBE estar «en curso» solo si hay un intento de pago pendiente.
- **FR-287**: Los textos para el administrado DEBEN mencionar el SMS solo si el envío por SMS está activo (`avisosPorSms`).
- **FR-288**: La impresión de una constancia DEBE llevar el logotipo de la institución y no DEBE mostrar los encabezados ni los pies que agrega el navegador.
- **FR-289**: El simulador de pago DEBE usar el estilo de la aplicación con una franja visible «Simulación. No se cobra dinero real.», y la página de pago DEBE abrirse en la misma pestaña.
- **FR-290**: En la pantalla 51, los campos de credenciales NO DEBEN ofrecer contraseñas guardadas del navegador, DEBEN volver a ocultarse después de guardar y sus botones DEBEN decir «Mostrar credencial» y «Ocultar credencial».
- **FR-291** (enmienda 11): El titular de una constancia DEBE poder descargarla como PDF generado por el servidor («Descargar constancia en PDF»), con el mismo contenido que la constancia en HTML (tipo, número de expediente, fecha y hora, institución con su logotipo, trámite o monto según el tipo y código de verificación), sin datos personales, como descarga (`Content-Disposition: attachment`) y sin guardarse en caché. Una constancia ajena o de otra institución DEBE responder `404` igual que una inexistente.
- **FR-292** (enmienda 19): Cada documento corregido de una subsanación DEBE responder a un requisito observado que pide documento. Al enviar la subsanación, el sistema DEBE guardar qué documentos la subsanaron. Para el personal, el documento vigente de un requisito DEBE ser el último presentado para él (el original o el de una subsanación enviada), y los anteriores DEBEN verse como reemplazados. Un documento subido y no enviado NO DEBE verlo el personal. En la hoja de ruta, el movimiento «Observado» DEBE mostrar los requisitos observados y «Subsanado» los documentos adjuntados.
- **FR-293** (enmienda 19): Un área la atiende una persona con perfil activo de responsable de área o de director con esa área. El sistema NO DEBE derivar a un área que nadie atiende y DEBE responder `409 area_sin_personal`. La pantalla de verificar y derivar DEBE marcar esas áreas y avisarlo antes de enviar. El administrador de la institución DEBE ver en «Áreas» una alerta por cada área activa sin quien la atienda.
- **FR-294** (enmienda 20): Al observar, el sistema DEBE depositar la observación en la casilla del solicitante como notificación, con su constancia de notificación y los avisos por correo y SMS sin el motivo (FR-249), en la misma transacción que la observación. La notificación DEBE surtir efecto en el instante del depósito si ocurre dentro del horario de atención de un día hábil y, si no, a primera hora del siguiente día hábil, y la constancia DEBE decir cuándo surte efecto (FR-250). El plazo de subsanación DEBE correr desde que la notificación surte efecto, sin contar ese día (Ley 31736). El administrado DEBE ver la notificación en la pestaña Avisos de su casilla, y abrirla DEBE registrar la primera lectura una sola vez (PA-12). El seguimiento del administrado y el expediente del personal DEBEN mostrar cuándo surte efecto la observación vigente.

- **FR-295** (enmienda 22): La bandeja de mesa de partes DEBE ofrecer la vista de solo lectura `en_tramite` con los expedientes de la institución en estado `derivado`, `en_atencion` o `para_aprobacion`, cada uno con el nombre del área que lo tiene (`areaActual`), sin acciones. Los demás roles DEBEN recibir `403 sin_permiso`. Toda consulta filtra por la institución activa.
- **FR-296** (enmienda 22): El administrador de la institución DEBE poder reenviar la invitación de un miembro del personal que sigue `invitado`: el sistema invalida la invitación anterior sin usar, envía una nueva con vigencia de 72 horas al mismo correo y registra el hecho en la auditoría. Si la persona está activa o de baja, o es quien hace la solicitud, DEBE responder `409` (`invitacion_no_pendiente`, `no_puede_actuar_sobre_si_mismo`) sin cambiar nada. Entre dos reenvíos a la misma persona DEBEN pasar al menos 60 segundos; antes DEBE responder `429 espera_requerida`.
- **FR-297** (enmienda 22): El administrador de la institución DEBE poder cancelar la invitación de un miembro del personal que sigue `invitado`: el sistema NO DEBE borrar la invitación sino marcarla `cancelada`, el enlace enviado deja de servir y responde invitación no válida, la persona deja de figurar como invitada y la acción queda en la auditoría. La cuenta de administrado que la persona ya tuviera no cambia. Las mismas condiciones de `409` de FR-296.
- **FR-298** (enmienda 22): En una presentación en representación, el borrador DEBE devolver al solicitante dueño los datos del estudiante (`nombres`, `situacion`, `grado` y `anioEgreso`) y NUNCA su DNI. Los datos se descifran solo para esa persona y no se registran (RNF-20, RNF-28).
- **FR-299** (enmienda 22): La respuesta del envío de la presentación DEBE incluir `presentadoEn` con la hora del servidor y un reintento con la misma clave de idempotencia DEBE devolver la misma hora.
- **FR-300** (enmienda 22): La consulta de una invitación DEBE incluir `areaNombre` del área de la persona invitada, o nulo si el rol no tiene área.
- **FR-301** (enmienda 22): La consulta de alertas (`GET /gestion/alertas`) DEBE devolver, además de los totales, la lista completa de los expedientes por vencer y vencidos con su `id` y su `numero`, con el mismo alcance que los totales y ordenados por vencimiento, de modo que ningún vencido quede fuera. La interfaz NO DEBE armar esa lista con la página visible de la bandeja.

### Requerimientos no funcionales

Heredados del módulo 1 y aplicables a toda la interfaz y la API de este módulo: RNF-14 (identidad visual del lienzo), RNF-15 (`CampoDeContrasena` en todo campo de contraseña), RNF-16 (mensajes claros y foco en errores) y RNF-17 (encabezado institucional).

- **RNF-18 (Aislamiento)**: toda tabla nueva DEBE llevar la institución y estar protegida por el filtro global de EF Core y por RLS de PostgreSQL; toda consulta DEBE filtrar por la institución activa; los webhooks DEBEN resolver la institución con el identificador propio de la URL de notificación y validar la firma con las credenciales de esa institución antes de tocar datos (principio II).
- **RNF-19 (Seguridad de pagos)**: ningún dato de tarjeta DEBE tocar el sistema; la firma del webhook DEBE compararse en tiempo constante; ningún secreto DEBE estar en el código; los secretos de pago DEBEN cifrarse en reposo y no aparecer en registros (principio III y IV).
- **RNF-20 (Protección de datos)**: los datos personales y los documentos adjuntos DEBEN cifrarse con AES-256-GCM; la verificación pública NO DEBE exponer datos personales; los registros NO DEBEN contener datos personales ni contenido de documentos (Ley 29733, FR-035 del módulo 1).
- **RNF-21 (Pruebas y cobertura)**: cada regla de negocio DEBE tener prueba unitaria en xUnit; cada endpoint, prueba de integración con Testcontainers; los flujos críticos (presentar un trámite, pagar, notificar en la casilla) DEBEN tener pruebas Playwright en verde antes de la entrega; las reglas de capas DEBEN verificarse con NetArchTest; la cobertura de líneas DEBE ser de al menos 90 % en cada una de las dos puertas (Domain y Application; Infrastructure y Api).
- **RNF-22 (Rendimiento)**: la bandeja de personal DEBE cargar en menos de 2 segundos con 5 000 expedientes de una institución, con paginación; la carga de un archivo de hasta el límite permitido no DEBE bloquear otras solicitudes.
- **RNF-23 (Accesibilidad y adaptabilidad)**: la interfaz DEBE cumplir WCAG 2.1 AA, ser adaptable de celular a escritorio, usar el estilo del lienzo y presentar los sellos de estado con texto además del color.
- **RNF-24 (Sin estado y arquitectura)**: el backend DEBE ser sin estado; la lógica de plazos, transiciones y firma DEBE estar en Domain y Application, y el acceso al proveedor de pagos, al almacenamiento de documentos y al envío de correo y SMS DEBE estar detrás de interfaces implementadas en Infrastructure; no se usan MediatR ni AutoMapper (principio VI).
- **RNF-25 (Auditabilidad y trazabilidad)**: los movimientos, los pagos y las firmas DEBEN ser de solo anexar (sin modificación ni borrado) y cada requerimiento DEBE vincularse a sus tareas, pruebas y commits (principio VIII).
- **RNF-26 (Fiabilidad de webhooks)**: el procesamiento de un webhook DEBE completarse o fallar de forma que el proveedor pueda reintentar sin riesgo de duplicar efectos, y los eventos recibidos DEBEN conservarse para conciliación.
- **RNF-27 (Convenciones de la interfaz, enmienda 6)**: en toda la interfaz del sistema, incluidas las pantallas del módulo 1, (a) los campos de una misma fila de un formulario DEBEN alinearse por abajo, de modo que una ayuda o un error bajo un campo no desalinee las cajas vecinas; y (b) **regla única al guardar** (enmienda 7): al crear o editar algo desde una pantalla propia, la interfaz DEBE volver a la lista correspondiente con el mensaje de éxito y, si la hay, la advertencia del guardado; lo que se crea o cambia dentro de una lista o en un diálogo sobre ella DEBE quedarse en la lista con el mensaje; las pantallas de configuración sin lista (Horario de atención, Mi cuenta) DEBEN quedarse en la pantalla con el mensaje; y si el guardado falla, la interfaz DEBE quedarse en el formulario con los datos escritos y el mensaje de error (RNF-16).
- **RNF-28 (Privacidad en los registros, enmienda 8)**: ningún registro ni traza DEBE contener DNI, contraseñas, códigos de verificación (correo, SMS o segundo factor) ni tokens (sesión, restablecimiento, invitación o de pago), en ningún nivel de registro. El nivel mínimo de las categorías `Microsoft.AspNetCore.Mvc*`, que registran los argumentos de las acciones, DEBE fijarse por código en `Information` o superior en todos los entornos, sin que la configuración pueda bajarlo; una prueba de integración con `Trace` activado en el resto DEBE recorrer el inicio de sesión, el registro y la presentación de un trámite y no encontrar esos valores (FR-255, RNF-20, FR-035 del módulo 1).
- **RNF-29 (Textos, fechas y archivos, enmienda 9)**: (a) ningún texto que ve una persona (interfaz, mensajes de la API, correos, SMS, constancias y simulador) DEBE usar dos puntos ni punto y coma dentro de una oración, salvo en horas, direcciones y rótulos de un dato aislado, y una prueba automática DEBE revisarlo en la web y en la API; (b) las fechas DEBEN mostrarse como `dd/mm/aaaa` y las horas sin cero inicial con «a. m.» o «p. m.», en la hora de Lima; (c) el error de un campo que devuelve la API DEBE mostrarse junto al campo con el foco en él; (d) los nombres de archivo largos DEBEN acortarse en el medio y conservar la extensión, con el nombre completo accesible.
- **RNF-30 (Escritorio del administrado, enmienda 9)**: desde 1024 px de ancho, las pantallas del administrado DEBEN usar el encabezado a todo lo ancho con la navegación en él, el contenido en columnas dentro de un ancho máximo de 72 rem, párrafos de no más de unos 70 caracteres por línea y el espacio de la barra de desplazamiento reservado (`scrollbar-gutter: stable`).
- **RNF-31 (Pantallas de escritorio, enmienda 21)**: desde 1024 px de ancho, las pantallas del lienzo versión 41 DEBEN seguir estas reglas, sin perjuicio de RNF-30. (1) Los botones miden lo que mide su texto y nunca ocupan todo el ancho. (2) Los formularios cortos van en una tarjeta angosta y centrada de 28 a 35 rem. (3) Los asistentes van en una columna centrada de unos 45 rem, con indicador numerado de pasos. (4) Cada pantalla tiene un solo ancho de contenido. (5) El catálogo va en una cuadrícula de 3 columnas. (6) Las constancias se muestran como hoja con proporción A4. (7) La navegación es una barra superior, con migas de pan donde hay jerarquía. (8) Cada pantalla tiene una sola acción principal; en «Trámite presentado» es «Pagar ahora» y las demás son enlaces. (9) El segundo factor lleva pasos numerados, el QR centrado y una sola caja con la clave, con «Copiar la clave» debajo. (10) Las tarjetas de resumen muestran la etiqueta arriba y el valor abajo. (11) El número de expediente y los sellos nunca se parten en dos líneas. (12) y (14) La pestaña «En trámite» de la bandeja de mesa de partes y las acciones «Reenviar invitación» y «Cancelar invitación» quedan diferidas (enmienda 21, fuera de alcance). (13) No hay columnas de acciones vacías: si una fila no tiene acciones dice «Sin acciones». Las pruebas de la web DEBEN comprobar el ancho de cada pantalla, que ningún botón de escritorio sea de ancho completo y que el número de expediente y los sellos no se partan.

### Entidades clave

- **Trámite TUPA**: procedimiento ofrecido por una institución. Atributos: nombre, descripción, costo, plazo en días hábiles, área responsable, estado (activo o inactivo) y ruta sugerida. Pertenece a una institución.
- **Requisito**: condición de un trámite, con texto, obligatoriedad y, si corresponde, nombre del documento a adjuntar.
- **Paso de ruta**: elemento ordenado de la ruta sugerida de un trámite: área y acción.
- **Beneficiario**: estudiante o exalumno a quien se refiere un trámite. Atributos: nombres y apellidos, DNI, grado o año de egreso y la relación del solicitante con él (padre, madre o apoderado); si el trámite es para sí mismo, es el propio solicitante. Sus datos se cifran.
- **Expediente**: solicitud de un administrado (el solicitante, dueño de la casilla), con su beneficiario. Atributos: número `AAAA-NNNNNN`, trámite congelado (nombre, requisitos, costo, plazo, ruta), estado, titular, área y persona actuales, fecha de presentación, vencimiento y suspensiones.
- **Documento adjunto**: archivo cifrado de un expediente, con tipo, tamaño y hash SHA-256; puede ser del administrado o el documento de respuesta.
- **Pago**: intento de pago de un expediente, con monto, moneda, estado, `external_reference`, identificador del proveedor y fechas.
- **Evento de pago**: webhook recibido, con su identificador, resultado de la validación de firma, resultado de la consulta y efecto aplicado (base de la idempotencia y la conciliación).
- **Credencial de pago**: token de acceso y secreto de webhook de una institución, cifrados.
- **Movimiento**: registro inmutable de un cambio del expediente (quién, cuándo, origen, destino, acción, comentario, desvío).
- **Observación**: motivo, plazo de subsanación y estado (pendiente, subsanada o vencida) de un expediente.
- **Firma**: registro de quién aprobó o denegó, cuándo, el resultado y el hash SHA-256 del documento de respuesta.
- **Constancia**: de presentación, de pago o de notificación, con código de verificación no secuencial.
- **Notificación en casilla**: depósito de un documento en la casilla, con fecha y hora de depósito, de efecto y de lectura, y el estado de los avisos por correo y SMS.
- **Contador de expedientes**: correlativo por institución y año.

## Criterios de éxito *(obligatorio)*

### Resultados medibles

- **SC-201**: Un administrado presenta un trámite gratuito, con sus documentos, en no más de 5 pasos y en menos de 5 minutos, y recibe su número de expediente y su constancia.
- **SC-202**: El 100 % de los intentos de pagar con un monto, moneda o trámite modificado por el cliente usa el monto del servidor, y el 100 % de los webhooks con firma inválida o referencia que no coincide se rechaza sin cambiar ningún estado.
- **SC-203**: Con el mismo webhook entregado 10 veces, incluso en paralelo, el resultado es un solo pago aprobado, un solo cambio de estado y una sola constancia de pago.
- **SC-204**: Ningún dato de tarjeta aparece en la base de datos, los registros ni el tráfico de la aplicación en todas las pruebas; la redirección del navegador nunca cambia el estado de un pago.
- **SC-205**: En un recorrido de demostración, un trámite con costo recorre presentación, pago, revisión, derivación, aprobación y firma, y notificación en la casilla, y su hoja de ruta lista todos los movimientos con persona, fecha y hora.
- **SC-206**: El 100 % de los cálculos de plazo de las pruebas con horario por tramos, días inhábiles, presentaciones fuera de horario y suspensiones coincide con el resultado esperado.
- **SC-207**: En las pruebas de aislamiento con dos o más instituciones, el 100 % de los intentos de leer o modificar trámites, expedientes, pagos, documentos y constancias de otra institución es rechazado o no devuelve datos.
- **SC-208**: El 100 % de las notificaciones emitidas genera su constancia, su aviso por correo y su aviso por SMS (en desarrollo, en `/dev/mensajes`), y registra el depósito y la lectura.
- **SC-209**: La página de verificación pública responde en menos de 1 segundo y en una revisión de sus respuestas no aparece ningún dato personal.
- **SC-210**: La cobertura de líneas es de al menos 90 % en cada una de las dos puertas, y los flujos críticos (presentar, pagar, notificar) pasan en Playwright antes del 9 de diciembre de 2026 (la entrega es el 11 de diciembre).
- **SC-211**: En una prueba de usabilidad con al menos 5 personas, el 90 % presenta un trámite con costo y comprende el estado de su expediente sin ayuda.

## Preguntas abiertas (resueltas)

Las doce preguntas se cerraron el 2026-12-01 con la decisión de la persona responsable del proyecto. Cada punto dice la decisión y dónde quedó recogida. La única verificación que sigue abierta es la de PA-01.

- **PA-01 (plazo y artículo de subsanación)** — **CERRADA, con una verificación pendiente**. Decisión: 2 días hábiles por defecto, configurable por institución, citando «el TUO de la Ley 27444» sin número de artículo. El número del artículo **no se pudo verificar** (las fuentes lo dan como 125, 126, 134 o 136 según la versión) y queda como **verificación pendiente en El Peruano antes de la entrega**; mientras no se verifique, la interfaz, la documentación y el código no citan número. Recogida en: FR-231, escenario 6 de la historia 4.
- **PA-02 (observaciones repetidas)** — **CERRADA**. Decisión: se permiten varias observaciones; cada una queda en la hoja de ruta y suspende el plazo mientras dure. Recogida en: FR-231, FR-263, escenario 7 de la historia 4.
- **PA-03 (inicio del plazo con pago)** — **CERRADA**. Decisión: el plazo de atención cuenta desde la aprobación del pago (desde la presentación si el trámite es gratuito). Recogida en: FR-241, escenario 5 de la historia 8.
- **PA-04 (pago pendiente sin completar)** — **CERRADA**. Decisión: archivo automático a los 5 días hábiles en «pendiente de pago», con aviso al administrado al tercer día hábil. Recogida en: FR-258.
- **PA-05 (tamaños)** — **CERRADA**. Decisión: 5 MB por archivo, 20 MB por expediente y 10 archivos como máximo. Recogida en: FR-209, escenario 16 de la historia 2.
- **PA-06 (duplicados)** — **CERRADA**. Decisión: se permite presentar el mismo trámite varias veces. Recogida en: escenario 15 de la historia 2 y casos límite.
- **PA-07 (institución sin horario)** — **CERRADA**. Decisión: no se puede activar un trámite del TUPA si la institución no tiene horario configurado, con mensaje claro según RNF-16. Recogida en: FR-260, escenario 9 de la historia 1, escenario 8 de la historia 8. Consecuencia anotada: la semilla de demostración crea un horario de demostración si falta (FR-206).
- **PA-08 (institución desactivada)** — **CERRADA**. Decisión: no acepta presentaciones ni pagos nuevos; los webhooks de pagos en curso se siguen procesando y registrando; los reembolsos son manuales. Recogida en: FR-261, escenario 14 de la historia 2, escenario 16 de la historia 3.
- **PA-09 (documento de respuesta)** — **CERRADA**. Decisión: el personal sube el documento de respuesta en PDF; la generación desde plantillas queda como trabajo futuro. Recogida en: FR-239, suposiciones.
- **PA-10 (webhook en desarrollo y demostración)** — **CERRADA**. Decisión: simulador local de webhooks con firma válida para las pruebas y la integración continua; túnel de Cloudflare (`cloudflared`) para la demostración en vivo; la dirección pública real en el despliegue. Recogida en: FR-224, FR-262, escenario 17 de la historia 3.
- **PA-11 (reembolso por denegación)** — **CERRADA**. Decisión: sin reembolso automático; reembolso manual del administrador de la institución, auditado; antes de pagar se informa al administrado que el pago no se devuelve automáticamente si el trámite se deniega. Recogida en: FR-227, FR-259, escenario 15 de la historia 3.
- **PA-12 (acuse de recibo por el administrado)** — **CERRADA**. Decisión: acuse automático; se registran el depósito y la primera apertura en la casilla, sin botón de confirmación. Recogida en: FR-251, escenario 3 de la historia 7.

## Suposiciones

- El módulo 1 está implementado y ofrece instituciones, áreas, personal, casilla, `ICalendarioInstitucional`, auditoría, cifrado y envío de correo y SMS.
- Los costos y los plazos de la semilla de demostración son de ejemplo y no corresponden a ninguna institución real.
- La moneda es soles peruanos (PEN); no hay otras monedas ni impuestos desglosados.
- Cada institución usa su propia cuenta de Mercado Pago, con sus credenciales; la plataforma no recibe el dinero en nombre de las instituciones.
- Mercado Pago opera en Perú con Checkout Pro y entrega webhooks firmados; el detalle de la firma y de la API se verifica en la fase de plan con la documentación oficial vigente.
- Los documentos de respuesta los sube el personal en PDF (PA-09); la plataforma no los redacta ni los genera; la generación desde plantillas por trámite queda como trabajo futuro.
- No se escanean los archivos con antivirus en esta entrega; la validación es por firma de bytes, tipo y tamaño. Queda como mejora futura.
- La verificación pública y las constancias usan códigos no secuenciales y no contienen datos personales.
- La firma electrónica simple es una constancia interna de la plataforma; no equivale a la firma digital con certificado acreditado (FR-247).
- Los plazos y las notificaciones se calculan en la zona horaria de la institución (Perú, UTC−5), sin horario de verano.
- El superadministrador no accede a expedientes, pagos ni documentos (FR-026 del módulo 1).
- Las vistas de bandeja y de hoja de ruta usan el estilo del lienzo de prototipos y requieren pantallas nuevas en una versión posterior del lienzo, que se anotará con el procedimiento del proyecto.
- El chatbot y los reportes pertenecen al módulo 4 y no se incluyen aquí.
- Los usuarios cuentan con acceso a internet, un correo propio y un celular peruano.
- La identidad del solicitante es la que registró al crear su casilla (el módulo 1 valida el formato del DNI y no lo consulta al RENIEC, FR-012); por eso no se le pide copia del DNI en ningún trámite.
- El vínculo con el estudiante lo declara el solicitante y lo verifica mesa de partes con los registros de la institución (matrícula y datos de los padres que ya tiene); el sistema no consulta registros externos de filiación. La carta poder simple es un documento simple y no exige legalización notarial.
- Los costos de la semilla son aproximados y sin valor oficial; cada institución fija los suyos en su TUPA.
