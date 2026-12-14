# Especificación de funcionalidad: Módulo 1 — Instituciones, autenticación y casilla electrónica

**Rama de la funcionalidad**: `001-instituciones-auth-casilla`

**Creada**: 2026-11-22

**Estado**: Borrador

**Entrada**: Módulo 1: Instituciones, autenticación y casilla electrónica. Plataforma multiinstitucional donde cada institución educativa opera en su propio subdominio (`institucion.mesadepartesvirtual.win`) con sus propios datos aislados.

**Requerimientos cubiertos**: RF-01, RF-02, RF-03, RF-06, RF-28, RF-29, RF-34, RF-35 (parcial), RF-37, RF-38, RNF-04, RNF-12, RNF-13, RNF-14, RNF-15.

**Fuera de este módulo**: catálogo TUPA o tarifario (módulo 2), expedientes, pagos, envío de notificaciones, derivación, asistente virtual y reportes.

## Clarificaciones

### Sesión 2026-11-22

- Q: ¿Puede una misma persona (mismo DNI) ser personal y administrado con casilla en la misma institución? → A: Sí, con una sola cuenta por DNI e institución que puede tener a la vez el perfil de personal y el perfil de administrado (con casilla).
- Q: ¿Puede un administrado cambiar su correo o su celular después de registrarse y cómo se comprueba el dato nuevo? → A: Sí, con la sesión iniciada, su contraseña actual y un código de un solo uso enviado al dato nuevo; el dato anterior recibe un aviso del cambio.
- Q: ¿Se puede cambiar el subdominio de una institución después de registrada? → A: No es editable de forma normal; solo el superadministrador lo corrige ante una solicitud formal, y el subdominio anterior queda reservado, no se reasigna y redirige automáticamente al nuevo; la redirección es permanente mientras el subdominio anterior siga reservado (sin vencimiento), y las sesiones abiertas en el subdominio anterior no se trasladan: el usuario debe iniciar sesión otra vez en el subdominio nuevo.
- Q: ¿Es obligatoria la verificación en dos pasos para el superadministrador? → A: Sí, obligatoria (aplicación autenticadora y códigos de recuperación), y además solo puede acceder desde un acceso de administración propio de la plataforma, no desde subdominios de instituciones.
- Q: ¿Qué datos ingresa el superadministrador para el primer administrador de una institución? → A: Solo nombres y correo; la persona completa su DNI y celular al activar su cuenta con la invitación, verificando correo y celular.
- Decisión: la plataforma debe tener al menos dos superadministradores activos, para que uno pueda restablecer el segundo factor del otro; el sistema no permite desactivar al último superadministrador activo (FR-044).
- Decisión: una persona con perfil de personal y de administrado no debe atender, derivar ni resolver expedientes en los que ella misma es la solicitante; como los expedientes pertenecen a módulos posteriores, se registra como suposición que esos módulos heredan.

### Sesión 2026-11-22 (enmienda)

- Decisión: cualquier usuario puede cambiar su contraseña desde su cuenta indicando la contraseña actual y, si tiene activa la verificación en dos pasos, un código de su aplicación autenticadora; al cambiarla se cierran todas sus demás sesiones abiertas y se envía un aviso a su correo (FR-045).
- Decisión: el usuario no puede editar por sí mismo su DNI ni sus nombres; ante un error lo solicita a la institución y el administrador de la institución lo corrige, con registro en la auditoría que protege el dato anterior e incluye el motivo (FR-046).
- Decisión: el administrador de la institución puede actualizar el logotipo y el color institucional de su propia institución con la misma validación de formato, tamaño y contraste WCAG AA de FR-006; el nombre, el tipo y el subdominio siguen siendo exclusivos del superadministrador; el cambio queda en la auditoría (FR-047).

### Sesión 2026-11-22 (enmienda 2)

- Decisión: cuando la persona invitada como personal ya tiene cuenta en la institución, el token de la invitación por sí solo no basta: debe estar autenticada con esa misma cuenta (contraseña y, si lo tiene activo, segundo factor) y el correo de la invitación debe coincidir con el correo verificado de la cuenta; si no, la activación se rechaza y queda en la auditoría (FR-048).

### Sesión 2026-11-22 (enmienda 3: alcance de la entrega)

- Decisión: por el plazo de entrega del proyecto completo (alrededor del 6 de diciembre de 2026), se recorta el alcance del módulo 1. Los requerimientos que se difieren a una fase posterior se conservan en esta especificación, sin borrarlos ni renumerarlos, y se marcan como DIFERIDO; los detalla la sección "Diferido a una fase posterior".
- Se difiere la recuperación por autoservicio del administrado con espera de 24 horas (parte de FR-023), el cambio de correo o celular (FR-041), la corrección de subdominio con redirección (FR-042), el restablecimiento del segundo factor entre superadministradores (parte de FR-044), la corrección de DNI y nombres por el administrador de la institución (FR-046) y la identidad visual editable por el administrador de la institución (FR-047).
- Se mantienen: la aplicación autenticadora y los códigos de recuperación, el restablecimiento por el administrador de la institución (y por el superadministrador para el administrador de la institución), el subdominio único, válido y no reservado, los dos superadministradores creados en la configuración inicial y el registro y edición de la identidad visual por el superadministrador.
- Se amplía el restablecimiento del segundo factor por el administrador de la institución para que también aplique a administrados, ante solicitud de la persona y con registro en la auditoría (FR-023), de modo que un administrado sin aplicación ni códigos de recuperación no quede sin salida.
- Los dos superadministradores iniciales se crean con un comando de configuración inicial de un solo uso, no con un endpoint (FR-044).
- Para restablecer el segundo factor de un administrado, el administrador de la institución lo localiza con una búsqueda por DNI exacto cuyo DNI viaja en el cuerpo de una solicitud POST (nunca en la ruta ni en la consulta), con límite de solicitudes, registro en la auditoría y solo para ese fin (FR-023).
- Se ajustan los escenarios de aceptación y los casos límite afectados para que no exijan lo diferido. Los criterios de éxito no requieren cambios: ninguno depende de lo diferido.

### Sesión 2026-11-30 (enmienda 4: correcciones del recorrido en Chrome)

- Decisión: el DNI y el correo ya usados se validan al presionar «Continuar» en el paso 1 del registro y no al final del paso 2; el mensaje explica qué ocurrió y ofrece iniciar sesión o recuperar la contraseña. Para limitar la enumeración de cuentas se mantiene el límite de solicitudes y se avisa por correo al titular del DNI, y el intento queda en la auditoría (FR-049; cambia FR-010 y los escenarios 4 y 7 de la historia 2).
- Decisión: ningún mensaje al usuario es genérico ni muestra códigos técnicos; todos dicen qué ocurrió y qué puede hacer la persona, y al aparecer un mensaje de error la pantalla se desplaza hasta él y le mueve el foco (RNF-16).
- Decisión: el encabezado institucional soporta nombres largos sin romper el botón de cerrar sesión (RNF-17).
- Decisión: con una sesión abierta, `/registro` no permite iniciar un registro nuevo (FR-050), y el campo DNI declara `autocomplete="username"` para los gestores de contraseñas (RNF-15).

### Sesión 2026-11-30 (enmienda 5: correcciones de la historia 4)

- Decisión: el restablecimiento del segundo factor del administrador de la institución desde la plataforma ya no restablece a todos los administradores que lo tienen activo, porque debilitaría la seguridad de quienes no lo pidieron. Si la institución tiene **un solo administrador activo**, la plataforma lo restablece. Si tiene **varios**, la plataforma no restablece a ninguno y responde `409` con el código `varios_administradores` y un mensaje que indica que debe hacerlo otro administrador de la institución desde su panel (FR-023, FR-040).
- Decisión: el administrado puede **desactivar** su segundo factor desde *Mi cuenta* (pantalla 11, nueva pantalla 32 del lienzo, versión 26): confirma con su contraseña actual y con un código de la aplicación (lo que ya exige la API), se borran la clave y los códigos de recuperación, queda en la auditoría y se le **avisa por correo**. Para el personal y los superadministradores el segundo factor es obligatorio y la opción no se muestra (FR-021, FR-022).

### Sesión 2026-12-13 (enmienda 30 del módulo 2: canal SMS configurable y celular de contacto opcional)

- Decisión: el SMS es un canal configurable (`Mensajeria:CanalSms`, `Apagado` por defecto). Todos los flujos de verificación piden solo el código del correo. El personal y los superadministradores no informan celular. El administrado puede dar un «Celular de contacto (opcional)», que no se verifica. El detalle, la verificación del celular para cuando el canal se encienda y la desviación del principio I están en `specs/002-tramites-pagos-derivacion/spec.md` (sesión de la enmienda 30, P164) y en su research.md (R-232). Cambian FR-001, FR-007, FR-008, FR-009, FR-013, FR-014 y FR-044, los escenarios 9 de la historia 1 y 1, 2 y 6 de la historia 2, y el contrato (`contracts/openapi.yaml`).

### Sesión 2026-12-01 (enmienda 11: enmienda cruzada desde el módulo 2)

- Decisión: el administrador de la institución NO puede dejar a su institución sin horario de atención (guardar un horario sin ningún tramo) mientras tenga al menos un trámite del TUPA activo; la API responde `409` con el código `horario_con_tramites_activos` y un mensaje que lista los trámites activos afectados, con el mismo patrón que `ultimo_administrador`. La regla se origina en el módulo 2 (FR-264 de `specs/002-tramites-pagos-derivacion/spec.md`, PA-07) y amplía FR-030; los trámites pertenecen al módulo 2, de modo que el contrato, las pruebas y la pantalla 26 del lienzo se detallan allí. Mientras no exista el módulo 2, no hay trámites y FR-030 se comporta como antes.

## Escenarios de usuario y pruebas *(obligatorio)*

### Historia de usuario 1 - El superadministrador registra una institución y esta se identifica por su subdominio (Prioridad: P1)

El superadministrador de la plataforma registra una institución educativa con su nombre, tipo (pública o privada), subdominio, logotipo y colores institucionales. Desde ese momento, quien accede al subdominio de la institución ve únicamente su información e identidad visual. El superadministrador puede desactivar una institución.

**Por qué esta prioridad**: sin instituciones no existe ningún otro flujo; es la base sobre la que se apoyan el aislamiento de datos, el registro de administrados y la casilla electrónica.

**Prueba independiente**: se registra una institución, se accede a su subdominio y se verifica que se muestran su nombre, logotipo y colores, y que otro subdominio muestra los suyos.

**Escenarios de aceptación**:

1. **Dado** que el superadministrador está autenticado, **cuando** registra una institución con nombre, tipo, subdominio válido y único, logotipo y colores, **entonces** la institución queda activa y accesible en su subdominio.
2. **Dado** una institución activa, **cuando** una persona accede a su subdominio, **entonces** ve únicamente el nombre, logotipo y colores de esa institución.
3. **Dado** que existe una institución con el subdominio `colegio-a`, **cuando** el superadministrador intenta registrar otra institución con el mismo subdominio, **entonces** el sistema lo rechaza e indica que el subdominio ya está en uso.
4. **Dado** un subdominio que no corresponde a ninguna institución, **cuando** una persona accede a él, **entonces** el sistema muestra un mensaje de institución no encontrada, sin revelar información de ninguna institución ni de la plataforma.
5. **Dado** una institución desactivada por el superadministrador, **cuando** una persona accede a su subdominio, **entonces** el sistema muestra un aviso de institución no disponible y no permite iniciar sesión, registrarse ni consultar datos.
6. **Dado** una institución desactivada, **cuando** el superadministrador la reactiva, **entonces** vuelve a estar accesible con sus datos intactos.
7. **Dado** que el superadministrador registra una institución, **cuando** elige como subdominio uno reservado (`www`, `api`, `admin`, `app`, `mail`, `static` o `status`), **entonces** el sistema lo rechaza e indica que el subdominio está reservado.
8. **DIFERIDO (enmienda 3).** **Dado** una institución con subdominio ya registrado, **cuando** el superadministrador corrige su subdominio ante una solicitud formal, **entonces** la institución pasa al subdominio nuevo, el anterior queda reservado, ninguna otra institución puede registrarlo y quien acceda al subdominio anterior es redirigido automáticamente al nuevo (de forma permanente, mientras el anterior siga reservado), las sesiones abiertas en el subdominio anterior no se trasladan y el usuario debe iniciar sesión otra vez en el nuevo, y la corrección queda en la auditoría.
9. **Dado** que el superadministrador registra una institución designando a su primer administrador con nombres y correo, **cuando** la persona abre la invitación de activación, completa su DNI y su celular, verifica ambos con sus códigos y configura su segundo factor, **entonces** queda como administrador de esa institución, y el superadministrador no tiene su DNI ni su celular. **Enmienda 30 del módulo 2 (P164)**: completa solo su DNI y verifica su correo con un código; no se le pide celular.

---

### Historia de usuario 2 - Un administrado se registra, verifica su correo y obtiene su casilla electrónica (Prioridad: P1)

Un padre de familia o ciudadano mayor de edad crea su cuenta en una institución con su DNI, nombres, correo electrónico y celular, y verifica su correo y su celular con códigos de un solo uso que ingresa en la misma pantalla. Al registrarse, acepta de forma expresa los términos de notificación electrónica y el tratamiento de sus datos personales, y declara bajo su responsabilidad (declaración jurada) que sus datos son verídicos y que es mayor de edad. La institución le asigna una única casilla electrónica gratuita. Los trámites sobre estudiantes menores los realiza su padre, madre o apoderado desde su propia casilla.

**Por qué esta prioridad**: es el flujo principal del ciudadano y habilita todos los trámites y notificaciones de los módulos posteriores.

**Prueba independiente**: una persona se registra en una institución, verifica su correo, acepta los términos y comprueba que ingresa a su casilla electrónica (vacía).

**Escenarios de aceptación**:

1. **Dado** una persona sin cuenta en la institución, **cuando** completa sus datos (DNI, nombres, correo y celular válidos) y acepta expresamente los términos de notificación electrónica, el tratamiento de datos personales y la declaración jurada de veracidad y mayoría de edad, **entonces** el sistema envía un código de un solo uso a su correo y otro por SMS a su celular, y los pide en una misma pantalla. **Enmienda 30 del módulo 2 (P164)**: el celular de contacto es opcional y el sistema envía solo el código del correo.
2. **Dado** un código de correo y un código de celular vigentes, **cuando** la persona ingresa ambos correctamente, **entonces** su cuenta queda activa y se le asigna una única casilla electrónica gratuita en esa institución. **Enmienda 30 del módulo 2 (P164)**: basta el código del correo.
3. **Dado** una persona que no marca alguna de las tres aceptaciones (términos de notificación electrónica, tratamiento de datos personales o declaración jurada), **cuando** intenta completar el registro, **entonces** el sistema no crea la cuenta ni la casilla e indica qué aceptación falta.
4. **Dado** un DNI ya registrado en la misma institución, **cuando** una persona intenta registrarse otra vez con ese DNI, **entonces** el sistema lo rechaza **al presionar «Continuar» del primer paso** (FR-049), no crea una segunda cuenta ni una segunda casilla, y explica que ya existe una casilla con ese DNI y orienta a iniciar sesión o recuperar la contraseña sin exponer datos personales del titular existente; además avisa por correo al titular y lo registra en la auditoría.
5. **Dado** una persona con DNI registrado en la institución A, **cuando** se registra con el mismo DNI en la institución B, **entonces** se crea una cuenta y una casilla independientes en B, sin compartir datos con A.
6. **Dado** un código de verificación (de correo o de celular) vencido o incorrecto, **cuando** la persona lo ingresa, **entonces** el sistema lo rechaza, permite solicitar un código nuevo del mismo canal e invalida el anterior, sin obligarla a repetir sus datos. **Enmienda 30 del módulo 2 (P164)**: solo hay código del correo.
7. **Dado** un correo electrónico ya asociado a una cuenta de la misma institución, **cuando** otra persona (con otro DNI) intenta registrarse con ese correo, **entonces** el sistema lo rechaza **al presionar «Continuar» del primer paso** (FR-049) e indica con un mensaje claro que el correo no está disponible y que use otro, sin revelar datos del titular.
8. **Dado** una cuenta verificada con casilla asignada, **cuando** la persona inicia sesión y abre su casilla, **entonces** ve la estructura de la bandeja (secciones de solicitudes, notificaciones y documentos) vacía, con un mensaje que indica que aún no hay contenido.

---

### Historia de usuario 3 - Aislamiento total entre instituciones (Prioridad: P1)

Ningún usuario de una institución puede ver ni modificar datos de otra, ni por la interfaz, ni manipulando solicitudes, ni consultando directamente los datos.

**Por qué esta prioridad**: es un requisito legal y de confianza (Ley 29733; principio II de la constitución). Una fuga entre instituciones invalida la plataforma.

**Prueba independiente**: con dos instituciones con datos de prueba, se intenta desde cada una acceder a los datos de la otra por todas las vías disponibles y se verifica que todo intento es rechazado o no devuelve datos.

**Escenarios de aceptación**:

1. **Dado** un usuario autenticado en la institución A, **cuando** intenta ver, buscar o modificar datos (cuentas, casillas, áreas, personal, configuración) de la institución B, **entonces** el sistema rechaza la operación y no revela si el dato existe.
2. **Dado** un usuario autenticado en la institución A, **cuando** accede al subdominio de la institución B con su sesión de A, **entonces** no queda autenticado en B ni ve datos de B.
3. **Dado** que el mismo DNI existe en A y en B, **cuando** el usuario consulta su información en A, **entonces** ve solo la correspondiente a A.
4. **Dado** la información de las instituciones A y B, **cuando** se consulta cualquier listado o búsqueda en A, **entonces** el resultado nunca incluye registros de B.

---

### Historia de usuario 4 - Acceso seguro: inicio de sesión, recuperación de contraseña y verificación en dos pasos (Prioridad: P2)

Los usuarios inician sesión con su cuenta de la institución; pueden recuperar su contraseña con un enlace o código enviado a su correo; el administrado puede activar opcionalmente la verificación en dos pasos y el personal interno debe tenerla obligatoriamente.

**Por qué esta prioridad**: protege las cuentas y las casillas, que tienen efectos legales; depende de que existan cuentas (historias 1 y 2).

**Prueba independiente**: se inicia sesión, se recupera una contraseña olvidada y se activa la verificación en dos pasos para un administrado y para un miembro del personal.

**Escenarios de aceptación**:

1. **Dado** una cuenta activa, **cuando** el usuario inicia sesión con credenciales correctas, **entonces** accede a las funciones que le corresponden según su rol.
2. **Dado** un usuario que olvidó su contraseña, **cuando** solicita recuperarla con su correo registrado, **entonces** recibe un mecanismo de un solo uso con vigencia limitada para establecer una nueva contraseña; la contraseña anterior deja de funcionar.
3. **Dado** una solicitud de recuperación con un correo no registrado, **cuando** se envía, **entonces** el sistema responde igual que si existiera, sin revelar si la cuenta existe.
4. **Dado** un administrado con la verificación en dos pasos desactivada, **cuando** decide activarla vinculando una aplicación autenticadora, **entonces** el sistema le entrega códigos de recuperación de un solo uso y, a partir de entonces, cada inicio de sesión exige el código de la aplicación. **Y cuando** más adelante lo desactiva desde *Mi cuenta* confirmando con su contraseña y un código, **entonces** el sistema borra la clave y los códigos de recuperación, le avisa por correo y deja el cambio en la auditoría; el personal no puede desactivarlo.
5. **Dado** un miembro del personal interno sin segundo factor configurado, **cuando** inicia sesión por primera vez, **entonces** el sistema le exige vincular una aplicación autenticadora y guardar sus códigos de recuperación antes de acceder a cualquier función.
6. **Dado** varios intentos fallidos consecutivos de inicio de sesión, **cuando** se supera el límite permitido, **entonces** la cuenta se bloquea temporalmente y el usuario recibe orientación para recuperar el acceso.
7. **Dado** un usuario con segundo factor activo que perdió su aplicación autenticadora, **cuando** ingresa un código de recuperación válido, **entonces** accede, ese código queda invalidado y el sistema le pide configurar de nuevo su segundo factor.
8. **Dado** un miembro del personal, o un administrado que lo solicita personalmente, que perdió su segundo factor y sus códigos de recuperación, **cuando** el administrador de la institución restablece su segundo factor, **entonces** la persona debe volver a configurarlo (el personal, obligatoriamente en su siguiente inicio de sesión; el administrado, si desea mantenerlo) y el restablecimiento queda en la auditoría.
9. **Dado** un administrador de la institución que perdió su segundo factor y sus códigos de recuperación, **cuando** la institución presenta una solicitud formal y el superadministrador restablece su segundo factor, **entonces** el administrador debe volver a configurarlo en su siguiente inicio de sesión, el superadministrador no accede a ningún dato de la institución y la acción queda en la auditoría. **Y cuando** la institución tiene varios administradores activos, **entonces** el sistema rechaza el restablecimiento de la plataforma con `409` (`varios_administradores`), no cambia nada y el mensaje indica que debe hacerlo otro administrador de la institución desde su panel.
10. **DIFERIDO (enmienda 3).** **Dado** un administrado que perdió su aplicación autenticadora y sus códigos de recuperación, **cuando** inicia la recuperación y demuestra su contraseña actual, un código de un solo uso enviado a su correo verificado y otro enviado a su celular verificado, y no cancela durante las 24 horas de espera, **entonces** su segundo factor se desactiva, puede iniciar sesión con su contraseña y se le invita a configurarlo de nuevo; las alertas por correo y SMS se enviaron durante la espera y todo el procedimiento quedó en la auditoría.
11. **DIFERIDO (enmienda 3).** **Dado** un proceso de recuperación del segundo factor en período de espera, **cuando** el titular recibe la alerta por correo o SMS y cancela el proceso, **entonces** el segundo factor sigue activo, el proceso queda anulado, no se desactiva nada y la cancelación queda en la auditoría.
12. **DIFERIDO (enmienda 3).** **Dado** un administrado con sesión iniciada, **cuando** cambia su celular (o su correo) ingresando su contraseña actual y el código de un solo uso enviado al número nuevo (o al correo nuevo), **entonces** el dato se actualiza, el dato anterior recibe un aviso del cambio y el cambio queda en la auditoría.
13. **DIFERIDO (enmienda 3).** **Dado** un administrado con sesión iniciada, **cuando** intenta cambiar su celular o su correo con una contraseña incorrecta o un código vencido o incorrecto, **entonces** el sistema rechaza el cambio y conserva el dato anterior.
14. **Dado** un superadministrador, **cuando** intenta iniciar sesión desde el subdominio de una institución, **entonces** el sistema lo rechaza; **y cuando** inicia sesión desde el acceso de administración de la plataforma, **entonces** debe superar el segundo factor antes de acceder a cualquier función.
15. **DIFERIDO (enmienda 3).** **Dado** un superadministrador que perdió su segundo factor y sus códigos de recuperación, **cuando** otro superadministrador activo le restablece el segundo factor, **entonces** debe volver a configurarlo en su siguiente inicio de sesión y la acción queda en la auditoría.
16. **Dado** que la plataforma tiene dos superadministradores activos creados en la configuración inicial, **cuando** se intenta desactivar a uno de ellos (por cualquier vía, incluida la configuración de datos), **entonces** el sistema lo rechaza porque debe haber siempre al menos dos superadministradores activos. *(Versión ajustada por la enmienda 3: sin gestión de superadministradores en la interfaz.)*
17. **Dado** un usuario con sesión iniciada que tiene la verificación en dos pasos activa y otras sesiones abiertas, **cuando** cambia su contraseña indicando su contraseña actual correcta y un código válido de su aplicación autenticadora, **entonces** la contraseña se actualiza, todas sus demás sesiones abiertas se cierran, recibe un aviso del cambio en su correo y el cambio queda en la auditoría.
18. **Dado** un usuario con sesión iniciada, **cuando** intenta cambiar su contraseña indicando una contraseña actual incorrecta (o un código de la aplicación autenticadora incorrecto, si tiene el segundo factor activo), **entonces** el sistema rechaza el cambio, conserva la contraseña vigente, no cierra ninguna sesión y no envía el aviso de cambio.

---

### Sesión 2026-11-30 (enmienda 6: huecos de la historia 5)

- Decisión: la lista de personal (pantalla 7, versión 27 del lienzo) ofrece al administrador de la institución **cambiar el rol o el área** y **dar de baja** a cada persona activa que no sea administrador de la institución, con confirmación explícita (casilla), el aviso de que se cierran las sesiones de la persona (siempre en la baja; en el cambio, solo si cambia el rol) y el aviso de que la acción queda en la auditoría (pantalla 33). El rol de administrador de la institución no se asigna desde esta acción (FR-028, FR-029).
- Decisión: la lista de personal informa si cada persona tiene activo el segundo factor, sin ningún dato sensible, y la pantalla muestra la columna «Segundo factor» del lienzo (FR-023).
- Decisión: la persona con cuenta existente que abre una invitación sin sesión inicia sesión y **vuelve sola** a la activación, sin abrir el enlace otra vez; el token se guarda solo de forma temporal en `sessionStorage` (nunca en la dirección ni en `localStorage`) y se borra al usarlo, al invalidarse la invitación o a los 30 minutos (FR-048, RNF-12).

### Sesión 2026-11-30 (enmienda 7: protección del administrador en la API)

- Decisión: la API, y no solo la interfaz, impide que el administrador de la institución se deje sin acceso. `PUT /admin/personal/{usuarioId}` y `POST /admin/personal/{usuarioId}/baja` responden `409` con el código `no_puede_actuar_sobre_si_mismo` cuando la persona objetivo es quien hace la solicitud, y con `ultimo_administrador` cuando la operación dejaría a la institución sin al menos un administrador activo (baja de un administrador o cambio de su rol a otro, si no queda otro administrador activo). El mensaje es claro y dice qué hacer (RNF-16). Una operación rechazada no cambia nada, no cierra sesiones y queda en la auditoría con resultado `fallo` y el código como motivo (FR-028, FR-029).

### Sesión 2026-11-30 (enmienda 8: huecos hallados en el recorrido de la historia 5 en Chrome)

- Decisión: la auditoría puede traer eventos sin actor, sin rol del actor, sin entidad o sin motivo (por ejemplo los del sistema, los de la plataforma o los de un intento sin sesión). El contrato declara esos cuatro campos (`actorRol`, `entidadTipo`, `entidadId`, `motivo`) como **que admiten nulo**, y la pantalla de auditoría los muestra todos sin fallar: «Sin sesión» si no hay rol del actor, «—» si no hay entidad o motivo (RNF-16).
- Decisión: ninguna falla inesperada de una pantalla muestra la pantalla técnica del router (en inglés y con la pila). Cada acceso (administrado, institución y plataforma) tiene una pantalla de error propia (pantalla 34 del lienzo, versión 28) que dice en español qué ocurrió y qué hacer, con «Intentar de nuevo» y «Volver al inicio», sin la pila ni detalles técnicos; el detalle técnico solo se escribe en la consola en desarrollo (RNF-16).
- Decisión: la lista de personal incluye al administrador de la institución que la consulta, marcado «Usted» y **sin acciones sobre sí mismo** (coherente con la enmienda 7, FR-028, FR-029). `PersonalResumen` gana el campo `esUsted`. Los administradores activados antes de existir el perfil de personal (T123) se incorporan con una migración que crea el perfil que les falta a partir de su invitación usada, para que aparezcan en la lista y conserven su rol.
- Decisión: *Mi cuenta* (pantalla 11, versión 28 del lienzo) ya no muestra el formulario de contraseña al cargar: solo el botón «Cambiar la contraseña», que abre el formulario (pantalla 21) con los tres campos vacíos. Así el navegador no autocompleta la contraseña actual al abrir la página ni parece que el sistema la muestre (RNF-12, RNF-15).

### Sesión 2026-11-30 (enmienda 9: más huecos hallados en el recorrido de la historia 5 en Chrome)

- Decisión: en el escritorio (1280 px) la tabla de personal se ve completa, con el nombre en una sola línea y las acciones con holgura; el desplazamiento horizontal dentro de la caja de la tabla solo aparece en anchos de celular (pantalla 7, versión 29) (RNF-14).
- Decisión: al enviar una invitación con éxito, la interfaz vuelve a la lista de personal y la muestra con el aviso de éxito y la persona nueva como INVITADA, en lugar de dejar al administrador en el formulario vacío (pantallas 24 y 7, versión 29) (FR-028).
- Decisión: la interfaz dirige a cada persona según su rol y muestra solo las secciones que puede usar. Quien tiene el rol de administrador de la institución entra al panel de administración (`/institucion`) con sus cinco secciones. Los roles que todavía no tienen pantalla propia (mesa de partes, responsable de área y director, cuya bandeja es del módulo 2) entran a una **pantalla de bienvenida** (pantalla 35, versión 29) con su nombre, su rol y su área, que explica que ahí recibirán los trámites, con acceso a *Mi cuenta* y *Cerrar sesión*; esa pantalla no muestra el menú del administrador, y las rutas del panel redirigen a la bienvenida a quien no es administrador (la API ya las niega con `403`). Para mostrar el área, `Cuenta` gana el campo opcional `areaNombre` (nombre del área del perfil de personal activo en la institución; ausente si no tiene área) (FR-024, FR-028; escenario 6).
- Decisión: el modelo y la API **ya admiten varios tramos por día** (`horarios_tramos` guarda una fila por tramo y `PUT /admin/horario` recibe la lista completa; no cambian el contrato ni el modelo de datos). Lo que cambia es la pantalla de horario (pantalla 26, versión 29): cada día admite varios tramos (por ejemplo, el refrigerio de 13:00 a 14:00 deja un tramo de mañana y uno de tarde) con «Agregar tramo» y «Quitar tramo», valida que los tramos de un día no se crucen y que cada cierre sea posterior a su apertura, y ofrece «Copiar este horario a los demás días marcados». El resumen del panel (pantalla 7) y el de la portada del lienzo (pantalla 9) agrupan los días seguidos con el mismo horario y unen los tramos con «y» (por ejemplo, «Lunes a viernes: 8:00 a 13:00 y 14:00 a 17:00»). La portada de la interfaz todavía no muestra el horario (T085 dejó fuera ese renglón porque `InstitucionPublica` no lo entrega): mostrarlo exigiría publicar el horario en `GET /institucion/actual` y queda pendiente de decisión de la persona responsable; el formato agrupado queda en una sola función reutilizable. La consulta de si una fecha y hora cae dentro del horario (`ICalendarioInstitucional`, que usará el cómputo de plazos del módulo 2) se prueba con varios tramos por día: la hora del refrigerio y el cierre de cada tramo quedan fuera, y la apertura queda dentro (FR-030, FR-032).

### Sesión 2026-11-30 (enmienda 10: navegación por rol, horario en la portada y auditoría legible)

- Decisión: el horario de atención es información pública de la institución, sin datos personales. `GET /institucion/actual` lo entrega en el campo opcional `horario` de `InstitucionPublica` (los mismos tramos de `GET /admin/horario`: día de la semana de 1 a 7 y horas `HH:mm`; se lee del calendario en caché que ya se invalida al cambiar el horario). La portada (pantalla 9, versión 30) muestra el renglón de atención con el resumen agrupado «Lunes a viernes: 8:00 a 13:00 y 14:00 a 17:00» (la misma función `resumenDeHorario` del panel); si la institución no tiene horario configurado, la portada **no muestra la línea** (FR-004, FR-030).
- Decisión: la navegación muestra solo lo que cada rol puede usar y *Mi cuenta* usa el mismo diseño que el inicio de ese rol, sin cambiar de formato de golpe (RNF-14; pantallas 7, 11, 21 y 35, versión 30). El administrador de la institución ve *Mi cuenta* como sexta sección del menú lateral del panel (y del menú compacto del celular) y la cuenta se abre dentro del panel de escritorio. Mesa de partes, responsable de área y director abren *Mi cuenta* en el diseño de escritorio de su bienvenida, con el enlace «Volver a mi bienvenida». El administrado la abre en la columna de celular, con las pestañas Casilla y Mi cuenta. La pestaña *Casilla* solo existe si la cuenta tiene una casilla de administrado activa: `Cuenta` gana el campo `tieneCasilla` (verdadero si la persona tiene una casilla en estado activa en la institución; la consulta va filtrada por la institución activa) y, sin él, la navegación inferior no se muestra, porque con una sola pestaña no sirve (FR-014, FR-024, FR-028).
- Decisión: la auditoría se lee sin códigos técnicos (RNF-16). El motivo se traduce a un texto claro en la interfaz («segundo_factor» → «Verificado con segundo factor»; un código que la interfaz no conoce se muestra con guiones bajos convertidos en espacios, nunca el código tal cual). La columna de entidad ya no muestra el identificador interno: `EventoAuditoria` gana `entidadNombre` (nombre de la persona o del área, solo cuando la entidad es una persona con perfil de personal en la institución (invitada, activa o dada de baja) o un área de la institución; nulo si no se puede resolver) y `entidadEsUsted` (verdadero si la entidad es la cuenta que consulta). La pantalla muestra «Usted» si es la cuenta actual, el nombre si lo hay y, si no, solo el tipo de entidad («Usuario»); nunca el identificador. Los nombres vienen de la institución del contexto (filtro global y RLS), no se agregan DNI, correos ni celulares y quien consulta ya ve esos nombres en la lista de personal (FR-036, FR-035).

### Historia de usuario 5 - El administrador de la institución configura áreas, personal, horario y días inhábiles (Prioridad: P2)

El administrador de la institución define las áreas de la institución, da de alta al personal (mesa de partes, responsable de área, director y otros administradores de la institución) con su rol, y configura el horario de atención y los días inhábiles.

**Por qué esta prioridad**: es la configuración que los módulos de trámites y notificaciones usarán para derivar y calcular plazos; no bloquea el registro de administrados, por eso va después.

**Prueba independiente**: un administrador de la institución crea un área, da de alta a un responsable de área con segundo factor, define un horario y marca un día inhábil, y verifica que cada dato queda registrado y es consultable.

**Escenarios de aceptación**:

1. **Dado** un administrador de la institución autenticado, **cuando** crea un área con nombre y descripción, **entonces** el área queda disponible para asignar personal; los nombres de área son únicos dentro de la institución.
2. **Dado** un administrador de la institución, **cuando** da de alta a un miembro del personal con nombre, correo, rol y área, **entonces** la persona recibe una invitación para activar su cuenta y debe configurar su segundo factor.
3. **Dado** un administrador de la institución, **cuando** define el horario de atención por día de la semana, **entonces** queda guardado y es consultable por los demás módulos.
4. **Dado** un administrador de la institución, **cuando** registra un día inhábil con fecha y motivo, **entonces** queda registrado como no hábil para esa institución y no afecta a otras.
5. **Dado** un miembro del personal dado de baja, **cuando** intenta iniciar sesión, **entonces** el sistema lo rechaza; su historial se conserva.
6. **Dado** un usuario con rol de administrado, mesa de partes, responsable de área o director, **cuando** intenta acceder a la configuración de la institución, **entonces** el sistema lo rechaza por falta de permisos.
7. **Dado** un administrador de la institución, **cuando** intenta crear, editar o eliminar un día inhábil con fecha pasada, **entonces** el sistema lo rechaza e indica que solo se gestionan días inhábiles de hoy en adelante.
8. **DIFERIDO (enmienda 3).** **Dado** un usuario que detecta un error en su DNI o en sus nombres, **cuando** lo solicita a su institución y el administrador de la institución lo corrige indicando el motivo, **entonces** el dato queda corregido, el usuario no pudo editarlo por sí mismo, y la auditoría registra la corrección con el dato anterior protegido y el motivo.
9. **DIFERIDO (enmienda 3).** **Dado** un administrador de la institución autenticado, **cuando** actualiza el logotipo y el color institucional de su propia institución con un formato, un tamaño y un contraste válidos, **entonces** la identidad visual se actualiza solo en esa institución y el cambio queda en la auditoría; **y cuando** intenta cambiar el nombre, el tipo o el subdominio, **entonces** el sistema lo rechaza por falta de permisos.
10. **Dado** una persona que ya tiene cuenta como administrado en la institución y que recibe una invitación de personal enviada al mismo correo verificado de su cuenta, **cuando** inicia sesión con esa cuenta (contraseña y, si lo tiene activo, segundo factor) y activa la invitación, **entonces** se agrega el perfil de personal a su cuenta sin duplicarla ni afectar su casilla, debe configurar el segundo factor si aún no lo tiene (FR-022), y la activación queda en la auditoría.
11. **Dado** una invitación de personal dirigida a una persona que ya tiene cuenta en la institución, **cuando** alguien intenta activarla sin haber iniciado sesión, con una sesión de otra cuenta, o con un correo de invitación que no coincide con el correo verificado de la cuenta, **entonces** el sistema rechaza la activación, no agrega ningún perfil y el intento queda en la auditoría; el token de la invitación por sí solo no basta.
12. **Dado** un administrador de la institución que ve la lista de personal, **cuando** da de baja a una persona activa que no es administrador de la institución, o le cambia el rol o el área, y confirma explícitamente en el diálogo que le avisa del cierre de sus sesiones y de la auditoría, **entonces** el cambio se aplica con los endpoints de personal, la lista se actualiza, la baja cierra todas las sesiones de la persona y el cambio de rol también (el cambio solo de área no), y cada acción queda en la auditoría; sin confirmar no se envía nada.
13. **Dado** un administrador de la institución que ve la lista de personal, **cuando** la lista se carga, **entonces** cada persona informa si tiene activo el segundo factor (sin ningún dato sensible) y la columna «Segundo factor» lo muestra: activo, pendiente de configurar (persona activa sin segundo factor) o sin configurar (invitada o de baja).
14. **Dado** una persona con cuenta existente que abre sin sesión el enlace de una invitación de personal, **cuando** inicia sesión con esa cuenta (con su segundo factor si lo tiene) desde ese aviso, **entonces** vuelve sola a la activación sin abrir el enlace otra vez; el token solo estuvo guardado de forma temporal en la sesión del navegador y se borra al usarlo, al invalidarse la invitación o al pasar 30 minutos.
16. **Dado** una persona con rol de mesa de partes, responsable de área o director que termina de activar su cuenta o inicia sesión, **cuando** la interfaz decide a dónde llevarla, **entonces** llega a una pantalla de bienvenida con su nombre, su rol y su área (sin el menú del administrador, sin ofrecerle secciones que la API le niega) con acceso a Mi cuenta y Cerrar sesión; si abre a mano una ruta del panel de administración, vuelve a esa bienvenida. El administrador de la institución llega al panel de administración (enmienda 9).
17. **Dado** un administrador de la institución que define el horario, **cuando** agrega un segundo tramo a un día (por ejemplo, de 8:00 a 13:00 y de 14:00 a 17:00), copia ese horario a los demás días marcados y lo guarda, **entonces** el horario queda con varios tramos por día, el resumen del panel muestra «Lunes a viernes: 8:00 a 13:00 y 14:00 a 17:00», y `ICalendarioInstitucional` responde que la hora del refrigerio (13:00 a 14:00) está fuera del horario; si dos tramos de un día se cruzan o un cierre no es posterior a su apertura, la pantalla lo indica y no guarda nada (enmienda 9).
18. **Dado** un administrador de la institución que envía una invitación con éxito, **cuando** el envío termina, **entonces** la interfaz vuelve a la lista de personal con el aviso de éxito y la persona nueva como INVITADA (enmienda 9).
19. **Dado** una institución con horario configurado, **cuando** cualquier persona abre su portada sin iniciar sesión, **entonces** ve el renglón de atención con el horario agrupado (por ejemplo, «Lunes a viernes: 8:00 a 13:00 y 14:00 a 17:00»); si la institución no tiene horario, la portada no muestra ese renglón (enmienda 10).
20. **Dado** una persona con sesión, **cuando** abre *Mi cuenta*, **entonces** la ve en el mismo diseño que su inicio: el administrador de la institución dentro del panel de escritorio, con *Mi cuenta* en el menú lateral; mesa de partes, responsable de área y director en el escritorio con el enlace para volver a su bienvenida; el administrado en la columna de celular. La pestaña *Casilla* solo aparece si la cuenta tiene una casilla activa (enmienda 10).
21. **Dado** un administrador de la institución que consulta la auditoría, **cuando** un evento trae un motivo técnico o una entidad, **entonces** ve el motivo en texto claro y la entidad como «Usted», como el nombre de la persona o del área, o solo como su tipo, sin el identificador interno (enmienda 10).
15. **Dado** un administrador de la institución que llama directamente a la API (sin la interfaz), **cuando** intenta darse de baja o cambiarse el rol o el área a sí mismo, o dar de baja o quitar el rol de administrador a la última persona con ese rol activo, **entonces** la API responde `409` con un mensaje claro (`no_puede_actuar_sobre_si_mismo` o `ultimo_administrador`), no cambia nada ni cierra sesiones, y el intento rechazado queda en la auditoría con resultado `fallo`.

---

### Casos límite

- Registro de institución con subdominio de formato inválido (espacios, mayúsculas, caracteres no permitidos, longitud fuera de rango) o reservado por la plataforma (por ejemplo, de administración).
- Logotipo en formato no permitido o de tamaño excesivo; colores institucionales con contraste insuficiente para texto legible (WCAG 2.1 AA).
- DNI con formato inválido (debe tener 8 dígitos), correo o celular con formato inválido.
- Mismo correo usado por dos DNI distintos dentro de la misma institución: se rechaza (FR-038).
- Persona que declara ser menor de edad o no acepta la declaración jurada: no puede registrarse (FR-039).
- Envío doble simultáneo del formulario de registro (no debe generar dos cuentas ni dos casillas).
- Código de verificación reutilizado, vencido o con demasiados intentos erróneos.
- Institución desactivada mientras hay sesiones activas: las sesiones dejan de ser válidas y no se muestran datos.
- Superadministrador intentando acceder a datos personales de administrados: no permitido.
- Personal con más de un rol o más de un área: [ver suposiciones].
- Día inhábil con fecha pasada (no se puede crear, editar ni eliminar) o duplicado en la misma institución.
- Horario de atención con hora de cierre anterior a la de apertura, o con tramos superpuestos.
- Pérdida del segundo factor: el usuario usa un código de recuperación; si el personal o un administrado también perdió los códigos, el administrador de la institución restablece su segundo factor (el del administrado, ante solicitud de la persona); si es un administrador de la institución, lo hace el superadministrador (FR-023, FR-040). **DIFERIDO (enmienda 3)**: la recuperación del administrado por autoservicio con espera de 24 horas.
- **DIFERIDO (enmienda 3).** Cambio de correo a uno ya asociado a otra cuenta de la misma institución: se rechaza (FR-038; el cambio de correo es FR-041).
- **DIFERIDO (enmienda 3).** Un tercero inicia la recuperación del segundo factor de un administrado: el titular recibe alertas por correo y SMS durante las 24 horas de espera y puede cancelar el proceso.
- Código de SMS que no llega o celular sin cobertura: el usuario puede solicitar un código nuevo sin repetir sus datos.

## Requerimientos *(obligatorio)*

### Requerimientos funcionales

**Instituciones y subdominios (RF-34, RF-37)**

- **FR-001**: El sistema DEBE permitir al superadministrador registrar una institución con nombre, tipo (pública o privada), subdominio, logotipo y colores institucionales, y designar a su primer administrador de la institución con solo sus nombres y su correo. El sistema DEBE enviar a ese correo una invitación de activación; la persona DEBE completar su DNI y su celular al activar su cuenta, verificando correo y celular (FR-009, FR-013), configurar su segundo factor (FR-022) y aplicar FR-010. El superadministrador NO DEBE conocer ni almacenar el DNI ni el celular del administrador. **Enmienda 30 del módulo 2 (P164)**: la persona completa solo su DNI, sin celular, y verifica solo su correo con un código.
- **FR-002**: El sistema DEBE garantizar que cada subdominio sea único, tenga un formato válido y no sea uno de los nombres reservados: `www`, `api`, `admin`, `app`, `mail`, `static`, `status` y `correo` (`correo` lo agrega la enmienda 27 del módulo 2, P161, porque es el subdominio de envío de Resend). En esta entrega el subdominio queda fijo tras el registro (la corrección con redirección, FR-042, está diferida).
- **FR-003**: El sistema DEBE permitir al superadministrador editar (nombre, tipo, logotipo y colores; el subdominio no se edita en esta entrega, FR-042 diferido), desactivar y reactivar una institución sin perder sus datos. En esta entrega el logotipo y el color institucional solo los edita el superadministrador (que el administrador de la institución los actualice, FR-047, está diferido). La lista de instituciones DEBE informar, para cada una, si ya tiene administrador (si la invitación de su primer administrador ya fue activada), sin revelar ningún dato de esa persona (FR-026); el superadministrador DEBE poder reenviar la invitación del primer administrador solo mientras la institución no lo tenga, y la interfaz NO DEBE ofrecer esa acción cuando ya lo tiene.
- **FR-042**: **DIFERIDO (enmienda 3).** El subdominio de una institución NO DEBE ser editable de forma normal. Solo el superadministrador PUEDE corregirlo ante una solicitud formal de la institución; el subdominio anterior DEBE quedar reservado, NO DEBE reasignarse a otra institución y DEBE redirigir automáticamente al subdominio nuevo de la misma institución. La redirección DEBE ser permanente mientras el subdominio anterior siga reservado (sin vencimiento). Las sesiones abiertas en el subdominio anterior NO DEBEN trasladarse al nuevo: tras la corrección, el usuario DEBE iniciar sesión otra vez en el subdominio nuevo. La corrección DEBE quedar registrada en la auditoría.
- **FR-047**: **DIFERIDO (enmienda 3).** El administrador de la institución PUEDE actualizar el logotipo y el color institucional de su propia institución, con la misma validación de formato, tamaño y contraste WCAG 2.1 AA de FR-006, y el sistema NO DEBE permitirle modificar el logotipo ni el color de otra institución. El nombre, el tipo y el subdominio son exclusivos del superadministrador. Todo cambio de identidad visual DEBE quedar registrado en la auditoría.
- **FR-004**: El sistema DEBE identificar la institución a partir del subdominio de acceso y mostrar únicamente su información e identidad visual.
- **FR-005**: El sistema DEBE responder con un mensaje de "institución no encontrada" ante un subdominio inexistente y con un aviso de "institución no disponible" ante una institución desactivada, sin permitir iniciar sesión, registrarse ni consultar datos en ninguno de los dos casos. Si la institución no se puede consultar por un fallo de conexión o del servidor (no hay respuesta de la API, o responde con un error que no es ninguno de los dos anteriores), el sistema NO DEBE afirmar que la institución no existe ni que está desactivada: DEBE informar que no pudo abrirla, sin datos de ninguna institución, y ofrecer reintentar la consulta.
- **FR-006**: El sistema DEBE validar que los colores institucionales cumplan un contraste mínimo legible según WCAG 2.1 AA, y que el logotipo tenga un formato y un tamaño permitidos. Los formatos permitidos son solo PNG, JPEG y WebP, de hasta 1 MB; el sistema DEBE identificar el formato por la firma de bytes del archivo (no por la extensión ni por el `Content-Type` que declare quien lo sube) y leer las dimensiones del encabezado de la imagen. El sistema NO DEBE aceptar SVG (enmienda P024): un SVG puede contener scripts y su saneamiento es una fuente común de XSS. **Enmienda 28 del módulo 2 (P162)**: el navegador ajusta el logotipo antes de subirlo (lienzo cuadrado de 512 × 512 px, centrado, con fondo pergamino, sin recortar ni deformar, reexportado como PNG o, si pasa de 1 MB, como WebP, lo que elimina los metadatos) y muestra una vista previa del resultado; el servidor mantiene sin cambios esta validación como segunda barrera (máximo 1024 × 1024 px y proporción hasta 5:4) y responde con un código por causa: `logotipo_formato_invalido`, `logotipo_dimensiones_invalidas`, `logotipo_proporcion_invalida` y `logotipo_demasiado_grande`.

**Registro de administrados y verificación (RF-01)**

- **FR-007**: El sistema DEBE permitir a una persona crear su cuenta en una institución con DNI, nombres, correo electrónico y celular. **Enmienda 30 del módulo 2 (P164)**: el celular es un «Celular de contacto (opcional)», que la institución podrá usar para comunicarse sobre el trámite.
- **FR-008**: El sistema DEBE validar el formato del DNI (8 dígitos), del correo y del celular. **Enmienda 30 del módulo 2 (P164)**: el celular se valida solo si se escribe; vacío es válido.
- **FR-009**: El sistema DEBE verificar el correo electrónico mediante un código de un solo uso con vigencia limitada y número limitado de intentos, y no DEBE activar la cuenta hasta verificar tanto el correo como el celular (FR-013). **Enmienda 30 del módulo 2 (P164)**: la cuenta se activa al verificar solo el correo, sea cual sea el estado del canal SMS.
- **FR-010**: El sistema DEBE impedir que un mismo DNI tenga más de una cuenta dentro de una misma institución, sea cual sea su perfil. Una misma cuenta PUEDE tener a la vez el perfil de personal y el perfil de administrado (con su casilla). Si una persona que ya tiene cuenta como personal quiere su casilla, el sistema DEBE permitirle activar el perfil de administrado desde su cuenta ya autenticada (aceptando los términos y la declaración jurada de FR-015), y NO DEBE permitir que alguien se registre de nuevo con el DNI de una cuenta existente; si ya tiene perfil de administrado, el intento se rechaza. **Enmienda 4**: el rechazo ocurre al presionar «Continuar» del primer paso y sigue las reglas de FR-049.
- **FR-011**: El sistema DEBE permitir que un mismo DNI tenga una cuenta independiente en cada institución, sin compartir datos entre ellas.
- **FR-012**: El sistema NO DEBE validar el DNI ni los nombres contra el RENIEC ni contra otro servicio oficial (queda para una fase posterior). El sistema DEBE validar solo el formato del DNI y DEBE exigir que el administrado declare bajo su responsabilidad (declaración jurada) que sus datos son verídicos; esta aceptación DEBE registrarse igual que los términos (FR-015).
- **FR-013**: El sistema DEBE verificar el celular mediante un código de un solo uso enviado por SMS durante el registro, con vigencia y número de intentos limitados, porque la Ley 31736 exige alertas por SMS como requisito de validez de la notificación. Los códigos de correo y de celular DEBEN ingresarse en la misma pantalla para no superar los cinco pasos del registro. **Enmienda 30 del módulo 2 (P164)**: en esta entrega el celular no se verifica. El SMS es un canal configurable (`Mensajeria:CanalSms`, apagado por defecto) y la verificación del celular de contacto para cuando se encienda está definida en la spec del módulo 2 (sesión de la enmienda 30), sin implementar. La desviación del principio I está aprobada en el plan del módulo 2 (R-232).

**Casilla electrónica (RF-02, RF-03, RF-38)**

- **FR-014**: El sistema DEBE asignar una única casilla electrónica gratuita por persona y por institución, al completarse la verificación del correo y del celular (FR-009, FR-013). **Enmienda 30 del módulo 2 (P164)**: al completarse la verificación del correo.
- **FR-015**: El sistema DEBE exigir, antes de crear la cuenta y la casilla, la aceptación expresa y por separado de los términos de notificación electrónica, del tratamiento de datos personales y de la declaración jurada de veracidad de los datos y mayoría de edad, y DEBE conservar constancia de cada aceptación (fecha, hora, versión del texto y cuenta).
- **FR-016**: El sistema DEBE ofrecer en la casilla una bandeja con la estructura para solicitudes, notificaciones y documentos, vacía en este módulo y con un mensaje que lo indique.
- **FR-017**: El sistema DEBE garantizar que solo el titular de la casilla pueda acceder a ella.

**Acceso seguro (RF-06)**

- **FR-018**: El sistema DEBE permitir iniciar y cerrar sesión con credenciales de la institución a la que se accede, y limitar la sesión a esa institución. La excepción es el superadministrador, que accede según FR-043.
- **FR-019**: El sistema DEBE permitir recuperar la contraseña mediante un mecanismo de un solo uso con vigencia limitada, invalidando la contraseña anterior y sin revelar si el correo está registrado.
- **FR-020**: El sistema DEBE bloquear temporalmente la cuenta tras un número configurable de intentos fallidos consecutivos de inicio de sesión.
- **FR-021**: El sistema DEBE permitir al administrado activar y desactivar la verificación en dos pasos de forma opcional. Para desactivarla DEBE confirmar con su contraseña actual y con un código de la aplicación autenticadora; el sistema DEBE avisarle por correo, registrar el cambio en la auditoría y borrar la clave y los códigos de recuperación. La interfaz NO DEBE ofrecer desactivarla al personal ni a los superadministradores (FR-022).
- **FR-022**: El sistema DEBE exigir la verificación en dos pasos a todo el personal interno antes de darle acceso a cualquier función. Si la cuenta tiene perfil de personal, el segundo factor es obligatorio para toda la cuenta, también al usar su perfil de administrado.
- **FR-023**: El segundo factor DEBE ser una aplicación autenticadora (códigos temporales, TOTP). Al configurarlo, el sistema DEBE entregar códigos de recuperación de un solo uso. El sistema NO DEBE usar el correo ni el SMS como segundo factor. La cuenta que se registra en la aplicación autenticadora DEBE poder distinguirse de las demás: el emisor del código es «Mesa de Partes Virtual · <subdominio de la institución>» (para el superadministrador, «Mesa de Partes Virtual · Plataforma») y el nombre de la cuenta es el correo de la persona; el DNI NUNCA forma parte de lo que se registra en la aplicación. Si el personal o un administrado pierde su segundo factor y sus códigos de recuperación, el administrador de la institución DEBE poder restablecérselo, en el caso del administrado ante solicitud de la propia persona, y el restablecimiento DEBE quedar registrado en la auditoría. Para localizar al administrado, el administrador de la institución DEBE poder buscarlo por su DNI exacto mediante una solicitud cuyo cuerpo lleve el DNI (nunca la ruta ni la consulta), con límite de solicitudes y registro en la auditoría; esa búsqueda solo está disponible para el administrador de la institución y solo para restablecer el segundo factor. El administrador de la institución no puede restablecer el suyo: lo hace el superadministrador (FR-040). **DIFERIDO (enmienda 3)**: el administrado que perdió su aplicación autenticadora y sus códigos de recuperación DEBE poder recuperar el acceso por autoservicio si demuestra su contraseña actual, un código de un solo uso enviado a su correo verificado y otro enviado a su celular verificado; el segundo factor DEBE desactivarse solo después de un período de espera de 24 horas, durante el cual el sistema DEBE enviar alertas por correo y SMS que permitan al titular cancelar el proceso, y todo el procedimiento DEBE quedar registrado en la auditoría.
- **FR-040**: El superadministrador DEBE poder restablecer el segundo factor de un administrador de la institución que lo perdió junto con sus códigos de recuperación, con estas condiciones: (a) solo restablece el segundo factor, sin acceder a datos de la institución; (b) actúa únicamente ante una solicitud formal de la institución; (c) la acción DEBE quedar registrada en la auditoría; (d) solo restablece el segundo factor de un administrador cuando la institución tiene un único administrador activo: si tiene varios, el sistema DEBE rechazar la acción con `409` y un mensaje claro que indique que debe hacerlo otro administrador de la institución desde su panel (FR-023), sin cambiar nada.

**Roles y permisos (RF-28)**

- **FR-024**: El sistema DEBE soportar los roles administrado, mesa de partes, responsable de área, director, administrador de la institución y superadministrador de la plataforma.
- **FR-025**: El sistema DEBE restringir cada función al rol autorizado y rechazar cualquier acceso no autorizado.
- **FR-026**: El sistema DEBE limitar el superadministrador a la gestión de instituciones, sin acceso a datos personales de administrados ni al contenido de sus casillas.
- **FR-043**: La verificación en dos pasos DEBE ser obligatoria para el superadministrador, con aplicación autenticadora y códigos de recuperación (FR-023). El superadministrador SOLO DEBE poder iniciar sesión desde un acceso de administración propio de la plataforma y NO DEBE poder iniciar sesión desde los subdominios de las instituciones.
- **FR-044**: La plataforma DEBE tener al menos dos superadministradores activos, creados con un comando de configuración inicial de un solo uso (no con un endpoint de la API). El comando solo crea las dos invitaciones si no existe ningún superadministrador. El sistema NO DEBE permitir dejar menos de dos superadministradores activos (restricción a nivel de datos): la regla impide desactivar, dar de baja o degradar a un superadministrador cuando eso reduciría de dos o más a menos de dos activos (enmienda P026). La invitación de un superadministrador se activa con su DNI, su celular, una contraseña y, de forma obligatoria, la configuración de la verificación en dos pasos; su correo queda verificado por la posesión del token enviado a él y su celular se registra sin código por SMS, porque el segundo factor es la garantía de su acceso. **Enmienda 30 del módulo 2 (P164)**: el superadministrador ya no informa su celular. **DIFERIDO (enmienda 3)**: que un superadministrador pueda restablecer el segundo factor del otro (con los códigos de recuperación como primera vía, FR-023) y la gestión de superadministradores desde la interfaz (alta, baja); en esta entrega esos cambios se hacen por la configuración inicial.
- **FR-045**: El sistema DEBE permitir a cualquier usuario cambiar su contraseña desde su cuenta indicando su contraseña actual y, si tiene activa la verificación en dos pasos, un código de su aplicación autenticadora. Al cambiarla, el sistema DEBE cerrar todas sus demás sesiones abiertas y enviar un aviso a su correo. Si la contraseña actual o el código son incorrectos, el sistema NO DEBE cambiarla, cerrar sesiones ni enviar el aviso de cambio. El cambio DEBE quedar registrado en la auditoría.

**Configuración institucional (RF-29, RF-35 parcial)**

- **FR-027**: El sistema DEBE permitir al administrador de la institución crear, editar y desactivar áreas, con nombre único dentro de la institución.
- **FR-028**: El sistema DEBE permitir al administrador de la institución dar de alta, modificar y dar de baja al personal, asignándole rol y área, y enviarle una invitación de activación. Si la persona ya tiene cuenta en la institución como administrado, el alta DEBE agregar el perfil de personal a esa cuenta, sin duplicarla ni afectar su casilla; la baja como personal DEBE conservar su perfil de administrado y su casilla. La activación de la invitación para una cuenta existente se rige por FR-048.
- **FR-029**: El sistema DEBE conservar el historial de un miembro del personal dado de baja y no permitirle iniciar sesión.
- **FR-030**: El sistema DEBE permitir al administrador de la institución configurar el horario de atención por día de la semana, validando que no haya tramos superpuestos ni cierres anteriores a la apertura. **Enmienda 11 (cruzada, módulo 2)**: NO DEBE permitirle dejar la institución sin horario mientras tenga trámites del TUPA activos; responde `409` con `horario_con_tramites_activos` y la lista de los trámites afectados (FR-264 del módulo 2).
- **FR-031**: El sistema DEBE permitir al administrador de la institución registrar, editar y eliminar días inhábiles (fecha y motivo), propios de su institución. El sistema NO DEBE permitir crear, editar ni eliminar días inhábiles con fecha pasada.
- **FR-032**: El sistema DEBE poner el horario de atención y los días inhábiles a disposición de los demás módulos para el cálculo de plazos y de horarios de notificación.

**Aislamiento y protección de datos (RNF-04, RNF-12, RNF-13)**

- **FR-033**: El sistema DEBE impedir que los datos de una institución sean visibles o modificables desde otra, en toda consulta, listado, búsqueda y operación, incluso si se manipulan identificadores o solicitudes.
- **FR-034**: El sistema DEBE almacenar los datos personales (DNI, nombres, correo, celular) cifrados.
- **FR-035**: El sistema NO DEBE incluir datos personales (DNI, nombres, correo, celular, contraseñas, códigos) en registros, trazas ni mensajes de error.
- **FR-036**: El sistema DEBE registrar un historial de auditoría de eventos de seguridad y de configuración (inicios de sesión, bloqueos, cambios de rol, alta y baja de personal, aceptaciones de términos, cambios de institución, cambios de contraseña, restablecimientos del segundo factor), sin datos personales innecesarios. (Las correcciones de DNI y nombres y los cambios de identidad visual por el administrador de la institución están diferidos, FR-046 y FR-047.)
- **FR-037**: El sistema DEBE presentar una interfaz accesible (WCAG 2.1 AA) que permita completar el registro de un administrado en no más de cinco pasos.

**Reglas adicionales de cuentas**

- **FR-038**: El sistema NO DEBE permitir que un mismo correo electrónico esté asociado a más de una cuenta dentro de la misma institución.
- **FR-039**: El administrado DEBE ser mayor de edad, y el sistema DEBE exigir esta condición mediante la declaración jurada del registro (FR-015). Los trámites sobre estudiantes menores de edad los realiza su padre, madre o apoderado desde su propia casilla (la vinculación con el estudiante se especifica en módulos posteriores).

- **FR-041**: **DIFERIDO (enmienda 3).** El sistema DEBE permitir al administrado cambiar su correo o su celular con la sesión iniciada, exigiendo su contraseña actual y un código de un solo uso enviado al dato nuevo; el dato anterior DEBE recibir un aviso del cambio, el cambio DEBE quedar en la auditoría y el correo nuevo DEBE cumplir FR-038. El DNI y los nombres no son modificables por el administrado (FR-046).
- **FR-046**: **DIFERIDO (enmienda 3).** El usuario NO DEBE poder editar su DNI ni sus nombres por sí mismo. Ante un error, DEBE solicitarlo a su institución y el administrador de la institución DEBE poder corregirlo; la corrección NO DEBE crear un DNI duplicado dentro de la institución (FR-010) y DEBE quedar registrada en la auditoría con el dato anterior protegido y el motivo.
- **FR-048**: Cuando la persona invitada como personal ya tiene una cuenta en la institución, el sistema NO DEBE agregar el perfil de personal solo con el token de la invitación. La persona DEBE estar autenticada con esa misma cuenta (contraseña y, si lo tiene activo, segundo factor) y el correo de la invitación DEBE coincidir con el correo verificado de la cuenta. Si no hay sesión, la sesión es de otra cuenta o el correo no coincide, el sistema DEBE rechazar la activación sin agregar ningún perfil, y tanto la activación como el rechazo DEBEN quedar registrados en la auditoría.

- **FR-049**: Al presionar «Continuar» en el primer paso del registro, el sistema DEBE comprobar el DNI y el correo ingresados contra las cuentas de la institución, antes de pedir aceptaciones y contraseña. Si el DNI ya tiene cuenta, DEBE decirlo con el mensaje «Ya existe una casilla con este DNI en esta institución. Si es suya, inicie sesión o recupere su contraseña. Si usted no la creó, comuníquese con la institución.» y ofrecer los enlaces «Iniciar sesión» y «¿Olvidó su contraseña?». Si el correo ya lo usa otra cuenta, DEBE decir que ese correo no está disponible y pedir otro, sin revelar datos del titular. Como esto permite saber que un DNI está registrado, DEBE mantener el límite de solicitudes (R-11), DEBE enviar al correo del titular registrado un aviso de que alguien intentó crear una casilla con su DNI (con qué hacer si fue o no fue la persona), como máximo uno por hora por titular, y DEBE registrar el intento en la auditoría sin incluir el DNI ni el correo. La comprobación se repite al enviar el registro (FR-010) para cubrir el caso de dos registros a la vez.
- **FR-050**: Con una sesión abierta, la ruta `/registro` NO DEBE permitir iniciar un registro nuevo: DEBE llevar a la persona a su casilla o avisar que ya tiene una sesión abierta y ofrecer cerrarla para registrarse con otro DNI.

### Requerimientos no funcionales

- **RNF-14 (Identidad visual)**: toda la interfaz de este módulo DEBE cumplir lo siguiente:
  - **Estilo**: archivo y libros antiguos (vintage), en tono claro de papel envejecido.
  - **Paleta base**: pergamino `#F3EBDD` (fondo), papel viejo `#E6D7B8` (tarjetas), tinta sepia `#3B2A1A` (texto), lacre `#7A2E22` (acciones principales), cuero verde `#2F4A3A` (estados positivos) y dorado `#A8823F` (detalles).
  - **Tipografía**: Libre Baskerville para títulos y Source Serif 4 para textos y formularios.
  - **Estados y separadores**: los estados se representan como sellos y los separadores como filetes; no se usan texturas de imagen pesadas.
  - **Diseño y accesibilidad**: diseño pensado primero para celular, con contraste WCAG 2.1 AA verificado para toda combinación de texto y fondo y para los elementos de interfaz esenciales. El dorado es solo decorativo: NO DEBE usarse para texto ni para información esencial, porque sobre el pergamino su contraste (aprox. 3:1) no alcanza el mínimo de 4,5:1 para texto.
  - **Identidad de cada institución**: el logotipo y el color de cada institución se integran como acentos sin reemplazar la paleta base (relacionado con FR-006).
- **RNF-15 (Campos de contraseña)**: todo campo de contraseña de la interfaz de este módulo (inicio de sesión, activación de una invitación, registro, restablecimiento y cambio de contraseña) DEBE tener un botón para mostrar u ocultar lo escrito, con estas condiciones:
  - **Independiente por campo**: cada campo tiene su propio botón; mostrar la contraseña nueva no muestra su confirmación ni la contraseña actual.
  - **Accesible**: el botón se opera con teclado, muestra un foco visible, tiene un nombre accesible que cambia entre «Mostrar contraseña» y «Ocultar contraseña», e indica su estado a los lectores de pantalla.
  - **Oculto por defecto**: el campo inicia siempre con la contraseña oculta, incluso después de un error de validación o de volver a la pantalla.
  - **Sin fugas**: mostrar la contraseña es solo un cambio de presentación en la pantalla de la persona; el valor no se guarda, no se escribe en la dirección ni en el almacenamiento del navegador, y el campo conserva el atributo de autocompletado adecuado (contraseña nueva o contraseña actual).
  - **Obligatorio en las pantallas futuras**: ninguna pantalla puede declarar un campo de contraseña por su cuenta; todas usan el mismo componente compartido (T145).
  - **Gestores de contraseñas**: el campo DNI de los formularios de acceso y de registro declara `autocomplete="username"`, para que los gestores de contraseñas emparejen el DNI con la contraseña.
- **RNF-16 (Mensajes al usuario)**: ningún mensaje que vea la persona es genérico ni muestra códigos técnicos. Cada mensaje dice, en lenguaje simple, qué ocurrió y qué puede hacer a continuación. Cuando aparece un mensaje de error, la pantalla se desplaza hasta él y le mueve el foco, para que lo perciban también quienes usan lectores de pantalla o un teclado. Los mensajes de seguridad (inicio de sesión, recuperación) siguen sin revelar si un DNI o un correo existen, salvo lo que FR-049 permite en el registro.
- **RNF-17 (Encabezado institucional)**: el encabezado se mantiene ordenado con cualquier nombre de institución: el logotipo tiene tamaño fijo; el nombre ocupa como máximo dos líneas y, si no cabe, se recorta con puntos suspensivos conservando el nombre completo (atributo `title` y texto accesible); el botón de cerrar sesión nunca se parte (en celular es compacto, con ícono de salida y el texto «Salir»; en escritorio dice «Cerrar sesión»; siempre con nombre accesible «Cerrar sesión»); y logotipo, nombre y botón se alinean al centro vertical.

### Entidades clave

- **Institución**: entidad educativa que opera en su propio subdominio. Atributos: nombre, tipo (pública o privada), subdominio, logotipo, colores institucionales, estado (activa o desactivada).
- **Área**: unidad organizativa de una institución. Atributos: nombre, descripción, estado. Pertenece a una institución.
- **Usuario**: cuenta de acceso dentro de una institución. Atributos: DNI, nombres, correo, celular, estado de verificación, configuración de verificación en dos pasos, estado (activo o de baja) y bloqueo temporal por intentos fallidos (`bloqueado_hasta`, sin cambiar el estado). Un mismo DNI tiene una única cuenta por institución y una cuenta independiente en cada institución. Una cuenta puede tener el perfil de administrado, el de personal o ambos.
- **Personal** (perfil): perfil de una cuenta con rol interno (mesa de partes, responsable de área, director o administrador de la institución), asociado a un área cuando corresponde.
- **Casilla electrónica**: buzón único y gratuito de un administrado en una institución. Contiene la bandeja (solicitudes, notificaciones, documentos), vacía en este módulo.
- **Aceptación de términos**: constancia de que un usuario aceptó los términos de notificación electrónica, el tratamiento de datos personales y la declaración jurada de veracidad y mayoría de edad (versión del texto, fecha y hora).
- **Horario de atención**: tramos de atención por día de la semana de una institución.
- **Día inhábil**: fecha, con su motivo, en que una institución no atiende.
- **Evento de auditoría**: registro de un hecho de seguridad o de configuración, sin datos personales innecesarios.

## Criterios de éxito *(obligatorio)*

### Resultados medibles

- **SC-001**: Un administrado completa su registro, verifica su correo y llega a su casilla en menos de 5 minutos y en no más de 5 pasos.
- **SC-002**: El 90 % de los administrados completa el registro y la verificación en el primer intento sin ayuda, medido en una prueba de usabilidad con al menos 5 personas.
- **SC-003**: En las pruebas de aislamiento con dos o más instituciones, el 100 % de los intentos de acceder a datos de otra institución es rechazado o no devuelve datos.
- **SC-004**: El 100 % de los intentos de registrar un DNI ya existente en la misma institución es rechazado, y el 100 % de los registros del mismo DNI en instituciones distintas genera una casilla independiente en cada una.
- **SC-005**: El 100 % de las cuentas de personal interno exige verificación en dos pasos antes de dar acceso a cualquier función.
- **SC-006**: Una nueva institución queda operativa (registrada, con identidad visual y accesible en su subdominio) en menos de 10 minutos desde que el superadministrador comienza a registrarla.
- **SC-007**: En una revisión de registros y trazas generados durante todas las pruebas del módulo, no aparece ningún dato personal.
- **SC-008**: El 100 % de los accesos a un subdominio inexistente o a una institución desactivada muestra el mensaje correspondiente y ningún dato.
- **SC-009**: Un administrado que olvidó su contraseña la recupera en menos de 3 minutos.

## Diferido a una fase posterior

Por el plazo de entrega (enmienda 3: alcance de la entrega), los siguientes requerimientos se conservan en esta especificación, con su texto y su identificador, pero **no se implementan en esta entrega**. Quedan marcados como DIFERIDO en su lugar y pasan a una fase posterior. Los identificadores no se renumeran.

| Requerimiento | Qué se difiere | Qué se mantiene en esta entrega |
|---------------|----------------|---------------------------------|
| FR-023 (parcial) | Recuperación por autoservicio del administrado con espera de 24 horas (códigos al correo y al celular, alertas y cancelación). Escenarios 10 y 11 de la historia 4 | Aplicación autenticadora, códigos de recuperación y restablecimiento por el administrador de la institución (personal y, ante solicitud de la persona, administrados) y por el superadministrador (administrador de la institución, FR-040) |
| FR-041 | Cambio de correo o de celular del administrado. Escenarios 12 y 13 de la historia 4 | Los datos de contacto verificados en el registro |
| FR-042 | Corrección del subdominio con redirección, reserva del subdominio anterior y no traslado de sesiones. Escenario 8 de la historia 1 | FR-002: el subdominio es único, de formato válido y no reservado; queda fijo tras el registro |
| FR-044 (parcial) | Restablecimiento del segundo factor entre superadministradores y gestión de superadministradores desde la interfaz. Escenario 15 de la historia 4 | Existen al menos dos superadministradores activos, creados en la configuración inicial de la plataforma, y la restricción que impide dejar menos de dos (escenario 16, ajustado) |
| FR-046 | Corrección de DNI y nombres por el administrador de la institución. Escenario 8 de la historia 5 | El usuario no edita su DNI ni sus nombres |
| FR-047 | Identidad visual (logotipo y color) editable por el administrador de la institución. Escenario 9 de la historia 5 | El superadministrador registra y edita el logotipo y el color (FR-001, FR-003, FR-006) |

**Limitaciones conocidas de esta entrega**

- Un administrado que pierde su aplicación autenticadora y sus códigos de recuperación no puede recuperar el acceso por autoservicio; debe solicitar a la institución que el administrador de la institución le restablezca el segundo factor (FR-023). Ese restablecimiento queda en la auditoría.
- Las correcciones de correo, celular, DNI, nombres y subdominio no se hacen desde la plataforma.

**Criterios de éxito**: ninguno de SC-001 a SC-009 depende de lo diferido; no se modifican.

## Suposiciones

- Cada usuario pertenece a una sola institución: una persona con el mismo DNI en varias instituciones tiene cuentas, credenciales y casillas independientes en cada una, sin cuenta única global.
- El registro de administrados es de autoservicio; el personal interno lo da de alta el administrador de la institución mediante invitación; el primer administrador de cada institución lo designa el superadministrador al registrarla, con solo sus nombres y correo (FR-001).
- La casilla se crea automáticamente al verificar el correo y el celular y aceptar los términos; no existe solicitud posterior.
- El superadministrador no accede a datos personales de administrados ni al contenido de las casillas.
- Un miembro del personal tiene un único rol de personal y a lo sumo un área en este módulo; además puede tener el perfil de administrado con su casilla en la misma cuenta.
- Los días inhábiles los carga cada institución manualmente; no se precargan feriados nacionales.
- Los términos de notificación electrónica y de tratamiento de datos personales los define la plataforma y están versionados; el contenido legal exacto lo provee el equipo del proyecto.
- El envío de correos de verificación y recuperación y de SMS de verificación del celular forma parte de este módulo; el envío de notificaciones de trámites (correo y SMS) pertenece a módulos posteriores.
- Los números de celular son peruanos; la validación de otros formatos queda fuera de alcance.
- No se valida el DNI contra el RENIEC; esa integración queda para una fase posterior. La veracidad de los datos recae en el administrado mediante declaración jurada.
- El administrador de una institución que pierda su segundo factor y sus códigos de recuperación lo recupera por medio del superadministrador, bajo las condiciones de FR-040.
- DIFERIDO (enmienda 3): un superadministrador que pierda su segundo factor y sus códigos de recuperación lo recuperaría por medio de otro superadministrador activo (FR-044). En esta entrega, ese caso se resuelve por la configuración inicial de la plataforma.
- En esta entrega, los datos de contacto (correo y celular), el DNI y los nombres de una cuenta no se modifican desde la plataforma una vez verificados; las correcciones se difieren (FR-041 y FR-046).
- Los dos superadministradores iniciales se crean en la configuración inicial de la plataforma, fuera de la interfaz.
- Regla heredada por los módulos posteriores (expedientes): una persona que tiene a la vez perfil de personal y de administrado NO DEBE atender, derivar ni resolver expedientes en los que ella misma es la solicitante. Este módulo solo la registra; su cumplimiento se especifica y prueba en los módulos que gestionan expedientes.
- Los usuarios cuentan con acceso a internet y a un correo electrónico propio.
- Los administrados no tienen en este módulo ninguna acción sobre trámites; la casilla se muestra vacía.
- Los datos personales se tratan conforme a la Ley 29733 y la casilla electrónica conforme a la Ley 31736, tal como establece la constitución del proyecto.
