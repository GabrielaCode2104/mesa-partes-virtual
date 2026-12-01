# Matriz de trazabilidad

Relaciona cada requerimiento con las tareas que lo cubren, las pruebas y los commits que lo implementan (principio VIII).

> **Módulo 1**: su sección se crea con la tarea T135 de `specs/001-instituciones-auth-casilla/tasks.md`, que sigue pendiente; esta página arranca con el módulo 2 (T205).

## Módulo 2: trámites, pagos y derivación de expedientes

Fuente: `specs/002-tramites-pagos-derivacion/spec.md` y `tasks.md` (campo «Cubre» de cada tarea). Las tareas [PRUEBA] van en «Pruebas» y el resto en «Tareas de implementación». La columna «Commits» se completa con el commit T### de cada tarea al implementarla.

| Requerimiento | Resumen | Pruebas | Tareas de implementación | Commits |
|---|---|---|---|---|
| FR-201 | El sistema DEBE permitir al administrador de la institución crear, editar, activar y desactivar los trámites d | T217, T219, T220 | T224, T227, T228, T229, T233 | |
| FR-202 | Cada requisito DEBE tener un texto, un indicador de si es obligatorio y un indicador de si se cumple adjuntand | T217, T219, T220 | T224, T227, T228, T233 | |
| FR-203 | El costo DEBE ser un monto en soles mayor o igual que cero con dos decimales; | T206, T217, T219, T220, T223 | T208, T224, T227, T228, T233 | |
| FR-204 | La ruta sugerida DEBE ser una lista ordenada de pasos, cada uno con un área y una acción (revisar requisitos,  | T217, T219, T220 | T224, T227, T228, T233 | |
| FR-205 | El sistema DEBE publicar el catálogo de trámites activos en la portada de la institución, accesible sin inicia | T219, T220, T223 | T227, T229, T232, T233 | |
| FR-206 | El sistema DEBE incluir una semilla de demostración, idempotente, con el TUPA de ejemplo de un colegio: | T219, T220 | T227, T230, T233 | |
| FR-207 | El sistema DEBE permitir al administrado con casilla activa elegir un trámite activo, adjuntar los documentos  | T238, T240, T245 | T248, T249, T252, T255 | |
| FR-208 | La declaración de veracidad DEBE ser expresa, quedar registrada (versión del texto, fecha, hora y cuenta) y se | T240, T245 | T249, T252, T255 | |
| FR-209 | El sistema DEBE aceptar solo archivos PDF, JPG y PNG, identificados por su firma de bytes (no por la extensión | T237, T240, T241, T245 | T247, T249, T252, T255 | |
| FR-210 | El sistema DEBE asignar a cada expediente un número correlativo por institución y año con el formato `AAAA-NNN | T238, T240, T242, T245 | T248, T249, T251, T252 | |
| FR-211 | El sistema DEBE emitir una constancia de presentación al crear el expediente, con el número, la fecha y hora,  | T239, T240, T245 | T248, T249, T252 | |
| FR-212 | El sistema DEBE crear un solo expediente por envío, aunque la solicitud se repita (idempotencia por clave de s | T240, T241, T242, T245 | T249, T251, T252, T254 | |
| FR-213 | Un expediente de un trámite con costo DEBE quedar en «pendiente de pago» y NO DEBE pasar a «en revisión» hasta | T238, T240, T245 | T249, T252 | |
| FR-214 | El sistema DEBE guardar los documentos adjuntos cifrados con AES-256-GCM, con su nombre original, tipo, tamaño | T237, T240, T241, T245 | T249, T250, T252 | |
| FR-215 | El sistema DEBE permitir al administrado ver sus expedientes con un resumen de estado en lenguaje simple y, si | T240, T244, T245, T282 | T249, T252, T256, T288, T293 | |
| FR-216 | El sistema DEBE procesar los pagos solo mediante Mercado Pago Checkout Pro: | T258, T259, T266 | T268, T269, T270, T273, T274 | |
| FR-217 | El monto de cada pago DEBE determinarlo el servidor a partir del costo congelado del expediente (FR-253); | T206, T258, T259, T260 | T208, T268, T269, T270, T273 | |
| FR-218 | La preferencia de pago DEBE llevar `external_reference` ligada de forma única al expediente de la institución, | T258, T259 | T268, T269, T270, T273 | |
| FR-219 | El sistema DEBE confirmar un pago únicamente por webhook: | T206, T258, T259, T261 | T268, T269, T270, T273 | |
| FR-220 | La redirección del navegador desde Mercado Pago NO DEBE confirmar, rechazar ni cambiar el estado de un pago ni | T258, T259, T261, T266 | T268, T269, T273, T274 | |
| FR-221 | El procesamiento de pagos y webhooks DEBE ser idempotente: | T258, T259, T262 | T268, T269, T272 | |
| FR-222 | El pago DEBE tener los estados pendiente, aprobado, rechazado y reembolsado, con las transiciones permitidas y | T258, T259 | T268, T269 | |
| FR-223 | El sistema DEBE guardar las credenciales de Mercado Pago (token de acceso y secreto del webhook) por instituci | T259, T263 | T269, T270, T272, T274, T275 | |
| FR-224 | En desarrollo y en la presentación, el sistema DEBE funcionar con credenciales y tarjetas de prueba de Mercado | T259 | T269, T271, T274, T275, T277 | |
| FR-225 | El sistema DEBE emitir un comprobante de pago al aprobarse, depositarlo en la casilla y registrarlo en la hoja | T259 | T269 | |
| FR-226 | El sistema DEBE ofrecer al administrador de la institución una conciliación auditable de los pagos de su insti | — | **Fuera del alcance de la entrega** (historia 11, P2: la conciliación completa con contrastación no tiene tareas en tasks.md) | |
| FR-227 | El sistema DEBE permitir al administrador de la institución ordenar el reembolso de un pago aprobado, que pasa | T319, T320 | T324, T325 | |
| FR-228 | El expediente DEBE tener estos estados: | T279 | T286 | |
| FR-229 | El sistema DEBE ofrecer los movimientos derivar (a un área o persona, con indicación), observar, aprobar o den | T279, T280, T284 | T286, T287, T290, T292 | |
| FR-230 | Cada movimiento DEBE registrar quién lo hizo (persona y rol), cuándo, de qué área o persona a cuál, la acción  | T214, T279, T280, T281, T284 | T251, T286, T287, T290, T292 | |
| FR-231 | Al observar, el sistema DEBE devolver el expediente al administrado para subsanar dentro de un plazo configura | T279, T280, T282, T284 | T286, T287, T288, T290, T292, T293 | |
| FR-232 | El sistema DEBE permitir solo las transiciones de estado definidas en una tabla de transiciones versionada con | T279, T280, T281, T284 | T286, T287, T290, T292 | |
| FR-233 | El personal con acceso DEBE ver la hoja de ruta completa del expediente; | T244, T279, T280, T282, T284 | T256, T286, T287, T288, T290, T292 | |
| FR-234 | El sistema DEBE permitir al personal autorizado devolver un expediente al área anterior con un comentario obli | T279, T280, T281, T284, T296 | T286, T287, T290, T292, T302 | |
| FR-235 | Cada trámite DEBE traer una ruta sugerida (por ejemplo: | T279, T280, T281, T284 | T286, T287, T290, T292 | |
| FR-236 | El personal autorizado DEBE poder desviar la ruta sugerida derivando a otra área o persona activa de su instit | T279, T280, T281, T284 | T286, T287, T290, T292 | |
| FR-237 | El sistema DEBE ofrecer bandejas por rol: | T212, T279, T280, T281, T284 | T213, T286, T287, T289, T290, T291, T292 | |
| FR-238 | El sistema DEBE controlar la concurrencia de los movimientos para que dos acciones simultáneas sobre un mismo  | T279, T280, T281, T284 | T286, T287, T290, T292 | |
| FR-239 | El sistema DEBE permitir adjuntar el documento de respuesta (PDF) al responsable del expediente antes de pasar | T279, T280, T281, T284 | T286, T287, T290, T292 | |
| FR-240 | El sistema NO DEBE permitir que una persona con perfil de personal y de administrado atienda, derive, apruebe, | T279, T281, T284 | T286, T290, T292 | |
| FR-241 | El sistema DEBE calcular los plazos de atención en días hábiles usando el horario por tramos y los días inhábi | T207, T307 | T209, T312 | |
| FR-242 | Una presentación realizada fuera del horario de atención o en un día inhábil DEBE contar desde el siguiente mo | T207 | T209, T312 | |
| FR-243 | El sistema DEBE suspender el plazo durante la observación y reanudarlo, con los días hábiles restantes, al sub | T207 | T209, T312 | |
| FR-244 | Las constancias de presentación, de pago y de notificación DEBEN llevar el número de expediente, la fecha y ho | T239, T244, T245, T297 | T249, T256, T257, T304, T305 | |
| FR-245 | El sistema DEBE ofrecer una página pública de verificación por código, sin iniciar sesión, que confirme el tip | T297, T331 | T304, T332, T333, T334 | |
| FR-246 | La firma DEBE ser electrónica simple: | T295, T296, T297, T299 | T301, T302, T303, T304, T305 | |
| FR-247 | La firma digital con certificado acreditado queda fuera del alcance de este módulo; | T295, T296, T297, T299 | T302, T304, T305 | |
| FR-248 | El sistema DEBE depositar la respuesta del expediente en la casilla del administrado y emitir su constancia de | T295, T296, T297, T299 | T301, T302, T304, T305 | |
| FR-249 | Toda notificación DEBE generar alertas por correo y SMS (en desarrollo, al buzón `/dev/mensajes`), como exige  | T296, T297, T299 | T301, T302, T303, T304, T305 | |
| FR-250 | El sistema DEBE emitir las notificaciones solo en días hábiles y dentro del horario de atención; | T295, T296, T297, T299 | T301, T302, T304, T305 | |
| FR-251 | El sistema DEBE registrar el depósito y la primera lectura en la casilla, con fecha y hora, como acuse de reci | T295, T296, T297, T299, T307 | T301, T302, T304, T305 | |
| FR-252 | El sistema DEBE registrar en la auditoría cada acción de este módulo: | T210, T296, T297 | T211, T302, T304, T305 | |
| FR-253 | Al presentarse un expediente, el sistema DEBE guardar una copia congelada de los datos del trámite (nombre, re | T217, T238 | T224, T248 | |
| FR-254 | El sistema DEBE responder al webhook de manera que el proveedor reintente ante fallos transitorios, y NO DEBE  | T261 | T269, T273 | |
| FR-255 | El sistema NO DEBE incluir en registros, trazas ni mensajes de error los tokens de acceso, los secretos de web | T265 | T269 | |
| FR-256 | El sistema DEBE marcar como «por vencer» y «vencido» los expedientes abiertos según su vencimiento y mostrar e | T207, T307, T309, T310 | T209, T312, T315, T316 | |
| FR-257 | Ante un cambio del horario o de los días inhábiles, el sistema DEBE recalcular los vencimientos de los expedie | T307 | T312, T314 | |
| FR-258 | Un expediente en «pendiente de pago» DEBE archivarse automáticamente al cumplirse 5 días hábiles desde su pres | T262, T307, T308, T310 | T312, T313, T316 | |
| FR-259 | Antes de pagar, la pantalla del administrado DEBE informar que, si el trámite se deniega, el pago no se devuel | T266 | T274 | |
| FR-260 | El sistema NO DEBE permitir activar un trámite del TUPA (al crearlo activo ni al reactivarlo) si la institució | T217, T219, T222, T240 | T227, T233 | |
| FR-261 | Una institución desactivada NO DEBE aceptar presentaciones nuevas ni crear pagos nuevos; | T240, T262 | T255 | |
| FR-262 | El sistema DEBE ofrecer el simulador local de webhooks con firma válida de FR-224 solo en desarrollo y pruebas | T264 | T271, T273 | |
| FR-263 | El sistema DEBE permitir que un mismo expediente tenga varias observaciones a lo largo de su vida; | T279, T280, T282 | T286 | |
| FR-264 | El sistema NO DEBE permitir que el administrador de la institución deje a la institución sin horario de atenci | T222, T223 | T226, T228, T229, T234 | |
| FR-265 | Cuando se aprueba el pago de un expediente ya archivado (FR-258), el sistema DEBE: | T319, T320, T322 | T325, T328 | |
| FR-266 | La verificación de requisitos por mesa de partes DEBE hacerse con una lista de verificación con una fila por c | T279, T280, T284 | T286, T287, T292 | |
| FR-267 | El administrador de la institución DEBE poder ver la lista «Pagos por reembolsar» de su institución y registra | T319, T320, T321, T322 | T324, T325, T326, T327, T328, T329 | |
| FR-268 | Al presentar un trámite, el sistema DEBE preguntar «¿Para quién es el trámite?» con dos opciones: | T238, T240 | T248, T255 | |
| FR-269 | Si el trámite es en representación de un estudiante, el sistema DEBE registrar los datos del beneficiario (nom | T238, T240 | T248, T255 | |
| FR-270 | Cada requisito del TUPA DEBE poder pedirse «siempre» o «solo si el representante no es padre ni madre». | T238, T240, T279 | T230, T248, T255 | |
| FR-271 | El sistema NO DEBE pedir copia del DNI al administrado, ni del solicitante (cuya identidad ya está registrada  | T218, T219, T223, T240 | T225, T227, T230, T233, T248, T339 | |
| FR-272 | Los documentos de representación (la carta poder simple) DEBEN cumplir las mismas validaciones y el mismo cifr | T240 | T248 | |
| FR-273 | El expediente DEBE guardar por separado al solicitante y al beneficiario; | T238, T240 | T248 | |
| FR-274 | El catálogo de trámites es único para todos los tipos de institución; | T219, T223 | T227, T235 | |
| RNF-18 | Aislamiento | T204, T214, T216, T221, T243, T263, T283, T298, T321 | T215, T228, T251, T272, T289, T303, T326 | |
| RNF-19 | Seguridad de pagos | T263, T265 | T338 | |
| RNF-20 | Protección de datos | — | T338 | |
| RNF-21 | Pruebas y cobertura | — | T336 | |
| RNF-22 | Rendimiento | T309, T311 | T289, T291, T315, T318 | |
| RNF-23 | Accesibilidad y adaptabilidad | T245 | T337 | |
| RNF-24 | Sin estado y arquitectura | T204 | — | |
| RNF-25 | Auditabilidad y trazabilidad | T214 | T215 | |
| RNF-26 | Fiabilidad de webhooks | T308 | — | |
