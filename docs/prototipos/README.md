# Prototipos de interfaz — Módulo 1

Prototipos aprobados de la interfaz del módulo 1 (instituciones, autenticación y casilla electrónica). Sirven como referencia visual y de flujo para el plan y para las tareas; la fuente de verdad de los requerimientos sigue siendo `specs/001-instituciones-auth-casilla/spec.md`.

**Enlace**: <https://claude.ai/artifact/6cquTRuH3FTfAtpZ2z4EbC>

**Título del lienzo**: Prototipos módulo 1 · Mesa de Partes Virtual. Las pantallas 1 a 14 son las aprobadas. Las pantallas 15 a 31 son las de T072: ya fueron revisadas y llevan las decisiones de la sección siguiente, pero T072 sigue sin marcarse hasta que se confirme la versión final.

## Pantallas

Las pantallas 1 a 6 y 9 a 12 están pensadas para el celular (390 × 844) y son del administrado. Las pantallas 7, 8, 13 y 14 son de escritorio (1280 × 860) y son del personal y de la plataforma.

| N.º | Pantalla | Actor | Formato | Requerimientos principales |
|-----|----------|-------|---------|----------------------------|
| 1 | Registro: sus datos | Administrado | Celular | FR-007, FR-008 |
| 2 | Registro: aceptaciones y contraseña | Administrado | Celular | FR-012, FR-015, FR-039 |
| 3 | Registro: verificación de correo y celular | Administrado | Celular | FR-009, FR-013, FR-014 |
| 4 | Casilla electrónica vacía | Administrado | Celular | FR-016, FR-017 |
| 5 | Inicio de sesión | Administrado y personal | Celular | FR-018, FR-020 |
| 6 | Verificación en dos pasos | Administrado y personal | Celular | FR-021, FR-022, FR-023 |
| 7 | Panel del administrador de la institución | Administrador de la institución | Escritorio | FR-027 a FR-031 |
| 8 | Superadministrador: registrar institución | Superadministrador | Escritorio | FR-001, FR-002, FR-006 |
| 9 | Portada de la institución | Administrado | Celular | FR-004 |
| 10 | Olvidé mi contraseña | Administrado y personal | Celular | FR-019 |
| 11 | Mi cuenta | Administrado | Celular | FR-045, FR-021 (acciones DIFERIDAS: cambio de correo o celular, FR-041, y solicitud de corrección de DNI y nombres, FR-046) |
| 12 | Institución no encontrada | Cualquiera | Celular | FR-005 |
| 13 | Identidad visual de la institución | Administrador de la institución | Escritorio | **DIFERIDO** (FR-047, enmienda 3) |
| 14 | Superadministrador: lista de instituciones | Superadministrador | Escritorio | FR-003, FR-040 (acción DIFERIDA: corrección de subdominio con redirección, FR-042) |

## Pantallas nuevas de T072 (revisadas, con decisiones)

Se agregaron al mismo lienzo, en filas nuevas (celular, computadora y laptop del administrado), sin modificar las pantallas 1 a 14. Usan el mismo estilo (RNF-14), los nombres de campos, los códigos de error y las reglas del contrato `specs/001-instituciones-auth-casilla/contracts/openapi.yaml`. Cada pantalla trae un selector de estado en el panel de ajustes (*Tweaks*) para ver los estados vacío, cargando, error y éxito. Los campos tienen etiqueta, el foco es visible y los colores cumplen WCAG AA. Hasta que la persona responsable las apruebe en T072, no se implementan T073, T087, T115, T116 ni T126.

| N.º | Pantalla | Lista de T072 | Actor | Formato | Contrato | Habilita |
|-----|----------|---------------|-------|---------|----------|----------|
| 15 | Segundo factor: escanear y confirmar (código QR, clave manual y código de 6 dígitos) | (a) | Administrado y personal | Celular | `POST /cuenta/segundo-factor`, `POST /cuenta/segundo-factor/confirmar` (`codigo_invalido`) | T073 |
| 16 | Segundo factor: los 10 códigos de recuperación (base32 de 16 caracteres, en 4 grupos de 4 separados por guiones, por ejemplo `K7QM-2XPA-H5TD-3WVN`), con el aviso de que se muestran una sola vez | (a) | Administrado y personal | Celular | `POST /cuenta/segundo-factor/confirmar` | T073 |
| 17 | Activar invitación: datos de la invitación, DNI y celular (persona sin cuenta; estado de invitación no válida) | (b) | Personal | Celular | `POST /invitaciones/consultar`, `POST /invitaciones/codigos` (`invitacion_invalida`, `dni_ya_registrado`, `validacion`) | T087 |
| 18 | Activar invitación: códigos de correo y celular, y contraseña | (b) | Personal | Celular | `POST /invitaciones/activar` (`codigo_invalido`, `contrasena_insegura`) | T087 |
| 19 | Activar invitación: persona con cuenta existente (inicio de sesión, activación del perfil, invitación que no corresponde) | (b) | Personal | Celular | `POST /invitaciones/activar` (`no_autenticado`, `invitacion_no_corresponde`) | T087 |
| 20 | Crear la contraseña nueva con el enlace de recuperación (reglas y aviso de cierre de sesiones) | (c) | Administrado y personal | Celular | `POST /auth/contrasena/restablecer` (`token_invalido`, `contrasena_insegura`) | T115 |
| 21 | Cambiar la contraseña desde *Mi cuenta* (contraseña actual, código del segundo factor si está activo y aviso de cierre de las demás sesiones) | (d) | Todos los usuarios | Celular | `PUT /cuenta/contrasena` (`credenciales_invalidas`, `codigo_invalido`, `contrasena_insegura`) | T115 |
| 22 | Superadministrador: restablecer el segundo factor del administrador (referencia obligatoria, confirmación explícita y aviso de auditoría) | (e) | Superadministrador | Escritorio | `POST /plataforma/instituciones/{institucionId}/administrador/restablecer-segundo-factor` | T116 |
| 23 | Áreas: lista y formulario de nueva área | (f) | Administrador de la institución | Escritorio | `/admin/areas` | T126 |
| 24 | Invitar personal (incluye el rol *Administrador de la institución*, con confirmación adicional explícita y aviso de auditoría) | (f) | Administrador de la institución | Escritorio | `POST /admin/personal` | T126 |
| 25 | Personal: restablecer el segundo factor (diálogo con confirmación explícita y aviso de auditoría) | (f) | Administrador de la institución | Escritorio | `POST /admin/personal/{usuarioId}/restablecer-segundo-factor` (`accion_no_permitida`) | T126 |
| 26 | Horario de atención | (f) | Administrador de la institución | Escritorio | `PUT /admin/horario` (`horario_invalido`) | T126 |
| 27 | Días inhábiles | (f) | Administrador de la institución | Escritorio | `/admin/dias-inhabiles` (`fecha_pasada`, `dia_inhabil_duplicado`) | T126 |
| 28 | Auditoría (filtros por acción y fechas, paginación) | (f) | Administrador de la institución | Escritorio | `GET /admin/auditoria` | T126 |
| 29 | Administrador de la institución: buscar a un administrado por DNI y restablecerle el segundo factor (estados: sin resultados, error, límite de búsquedas, sin segundo factor activo; referencia obligatoria, confirmación explícita y aviso de auditoría) | FR-023 | Administrador de la institución | Escritorio | `POST /admin/administrados/buscar` (el DNI va en el cuerpo, nunca en la dirección; `404`, `429`), `POST /admin/personal/{usuarioId}/restablecer-segundo-factor` | T126 |
| 30 | Inicio de sesión en laptop (variante de la 5: columna centrada, ancho máximo de 480 px) | RNF-14 | Administrado y personal | Laptop | Igual que la pantalla 5 | Referencia visual de la pantalla 5 (T073) |
| 31 | Casilla en laptop (variante de la 4: columna centrada, ancho máximo de 640 px; sin los elementos de módulos posteriores) | RNF-14 | Administrado | Laptop | Igual que la pantalla 4 | Referencia visual de la pantalla 4 |
| 32 | Desactivar la verificación en dos pasos desde *Mi cuenta* (contraseña actual y código; solo administrados; versión 26) | FR-021 | Administrado | Celular | `DELETE /cuenta/segundo-factor` (`credenciales_invalidas`, `codigo_invalido`, `segundo_factor_obligatorio`) | T157 |

### Decisiones de la revisión

1. **Textos de error**: quedan aprobados como propuesta y pueden ajustarse al implementar. El contrato fija el código del error y no el mensaje.
2. **Pantalla 24**: el rol *Administrador de la institución* está entre las opciones de invitación. Al elegirlo aparece el aviso de que esa persona tendrá acceso a toda la administración, una casilla de confirmación adicional y el aviso de que la invitación queda en la auditoría; el botón se habilita solo con la casilla marcada.
3. **Pantalla 29**: cubre FR-023. El DNI viaja en el cuerpo de `POST /admin/administrados/buscar` y no en la dirección. La referencia de la solicitud es obligatoria para un administrado. Si la persona no tiene segundo factor activo no se ofrece el restablecimiento.
4. **Pantalla 16**: los códigos de recuperación siguen el diseño de seguridad (10 códigos base32 de 16 caracteres, alfabeto A-Z y 2-7). Se muestran en una columna, en 4 grupos de 4 separados por guiones, con 17 px y sin saltos de línea. Se midió en Chrome con el ancho de celular de 390 px: un código típico ocupa 231 px y el peor caso teórico (`WWWW-MMMM-WWWW-MMMM`) ocupa 302 px, dentro de los 308 px disponibles. La pantalla se desplaza dentro del marco y el botón *Continuar* queda fijo abajo.
5. **Pantallas 30 y 31**: variantes de laptop de las pantallas 5 y 4 del administrado. Ver la sección siguiente.

## Versión 21 del lienzo: botón de mostrar u ocultar la contraseña (RNF-15)

La versión 21 del lienzo (identificador `1795733851-bb55`) agrega, sin cambiar nada más, el botón de mostrar u ocultar lo escrito a **todos los campos de contraseña** de las pantallas: 2 (registro: aceptaciones y contraseña, 2 campos), 5 (inicio de sesión, 1 campo), 18 (activar invitación: códigos y contraseña, 2 campos), 20 (crear la contraseña nueva con el enlace, 2 campos), 21 (cambiar la contraseña desde *Mi cuenta*, 3 campos) y 30 (inicio de sesión en laptop, 1 campo). Son 11 campos en 6 pantallas; las demás pantallas no tienen campos de contraseña.

Decisiones:

1. **Un botón por campo**, independiente: mostrar la contraseña nueva no muestra su confirmación ni la contraseña actual.
2. **Posición y tamaño**: dentro del campo, al borde derecho, con un icono de ojo y un área táctil de 48 px de ancho y de la altura del campo (mínimo 44 px); el texto del campo deja 56 px libres a la derecha para que no quede debajo del botón.
3. **Accesibilidad**: es un `<button type="button">` con `aria-label` «Mostrar contraseña» (al implementarse cambia a «Ocultar contraseña»), `aria-pressed` y foco visible de 3 px; el icono es decorativo (`aria-hidden`). Los campos conservan su etiqueta visible.
4. **Estado inicial**: contraseña oculta. El lienzo muestra solo ese estado; la alternancia se implementa y se prueba en T145.
5. **Autocompletado**: los prototipos declaran `autocomplete` `current-password` (inicio de sesión y contraseña actual) y `new-password` (contraseñas nuevas y su repetición).

Habilita T145 (componente `CampoDeContrasena`). Requisito: RNF-15 de `spec.md`.

## Versión 22 del lienzo: texto del logotipo, cierre de sesión y reenvío de invitación

La versión 22 del lienzo (identificador `1795735987-acdb`) cambia solo tres cosas y no toca el resto:

1. **Pantalla 8**: el botón del logotipo dice «PNG, JPEG o WebP, máximo 1 MB» (antes decía «PNG o SVG»; los SVG no se aceptan, FR-006 y P024).
2. **Pantallas 8, 14 y 22**: el encabezado de la plataforma lleva el botón «Cerrar sesión» (FR-018, T146). En la pantalla 11 (*Mi cuenta*) el botón ya estaba en el pie.
3. **Pantalla 14**: la institución que aún no tiene administrador ofrece «Reenviar invitación» (T147, sobre el reenvío de T143). El lienzo lo muestra en una fila a modo de ejemplo; la lista de la API no informa si la institución tiene administrador, así que la interfaz ofrece la acción en las instituciones activas y la respuesta `409` (`institucion_con_administrador`) decide.

### Decisiones sobre diferencias entre el lienzo y lo implementado

- **Pantalla 9 (portada)**: no muestra la línea «Atención: lunes a viernes, de 7:30 a 13:30…» del prototipo porque el horario de atención todavía no existe en el módulo (se configura con T126, FR-030); se mostrará entonces. La frase de presentación propia («Cree su casilla electrónica para recibir las respuestas de la institución, con su constancia y un aviso a su correo y a su celular.») reemplaza a «Presente sus trámites, pague en línea…», que pertenece a un módulo posterior. Enmienda 30 del módulo 2 (P164): la frase termina en «… y un aviso a su correo.».
- **Pantalla 12**: además de las variantes «no registrada» y «no disponible» del lienzo, la implementación tiene una tercera para un fallo de conexión o del servidor, que no afirma que la institución no exista y ofrece «Reintentar» (FR-005, P055).
- **Pantalla 22**: se implementa como un diálogo sobre la pantalla 14 (con el mismo contenido, la referencia obligatoria, la confirmación explícita y el aviso de auditoría) y no como una página con ruta de navegación. Es la decisión de T086; el lienzo conserva la página como referencia de contenido.

## Versión 23 del lienzo: clave manual en cuadrícula, cuenta en la aplicación, cerrar sesión en la institución y reenvío sin administrador

La versión 23 del lienzo (identificador `1795740061-e079`) cambia cuatro cosas y no toca el resto:

1. **Pantalla 15 (segundo factor: escanear y confirmar)**: la clave manual se muestra con su longitud real (32 caracteres, 8 grupos de 4) en una **cuadrícula de 4 columnas**, debajo del código QR y a todo el ancho, con una fuente de ancho fijo para que todos los grupos midan lo mismo. Antes iba en un texto a un lado del QR, con 4 grupos, y se cortaba de forma irregular. Decisión (P061): la API entrega la clave ya agrupada con espacios; la interfaz quita los espacios y la reparte en grupos de 4, sin volver a agruparla tal cual (así salía «VNGO RML P C4 QX R…»).
2. **Pantalla 15, identificación de la cuenta (P063, FR-023)**: un texto aclara que en la aplicación autenticadora la cuenta aparece como «Mesa de Partes Virtual · *subdominio*» (para el superadministrador, «Mesa de Partes Virtual · Plataforma») y con el **correo** de la persona, nunca con el DNI. Así las cuentas de la plataforma y de cada institución no se confunden.
3. **Cerrar sesión en la institución (P062, FR-018, T146)**: el encabezado de la pantalla 7 y de las pantallas de administración 23 a 29 (áreas, invitar personal, personal y segundo factor, horario, días inhábiles, auditoría y búsqueda de administrados) lleva el botón «Cerrar sesión». La plataforma (pantallas 8, 14 y 22, versión 22) y *Mi cuenta* (pantalla 11) ya lo tenían. Las pantallas de acceso no lo llevan porque todavía no hay sesión.
4. **Pantalla 14 (P064, T149)**: la lista informa si cada institución tiene administrador y «Reenviar invitación» aparece **solo cuando no lo tiene**. La nota de la pantalla lo explica; el ejemplo (Instituto Demo Wari) es la única fila sin administrador.

Habilita T146 (ampliada), T148 y T149, y la corrección de la clave manual de T073.

## Versión 24 del lienzo: cerrar sesión en la casilla

La versión 24 del lienzo (identificador `1795743248-5dad`) cambia una sola cosa: en las pantallas **4 (casilla) y 31 (casilla en laptop)**, el botón redondo «Menú de cuenta» del encabezado pasa a ser un botón de texto **«Cerrar sesión»** (P067, FR-018, T098). Motivo: todo diseño con sesión debe poder cerrarla, y el menú de cuenta depende de *Mi cuenta* (pantalla 11, T115), que todavía no existe; hasta entonces el administrado no tendría cómo salir. Cuando T115 exista, el botón puede volver a ser un menú que lleve a *Mi cuenta* y conserve «Cerrar sesión».

Decisiones de implementación de la historia 2 (T098), que se anotan aquí porque el lienzo las deja abiertas:

- **Registro en una sola ruta (`/registro`) con tres pasos** (pantallas 1, 2 y 3): los datos, las aceptaciones con la contraseña y los dos códigos en una misma pantalla (FR-009, FR-013). Al terminar el paso 2 se envían los datos y los códigos; el paso 3 los verifica y abre la casilla.
- **Textos legales**: «Leer términos» y «Leer política» abren un diálogo con el texto vigente que entrega `GET /textos-legales`. Mientras la persona responsable no apruebe los textos definitivos (T096), se muestran los provisionales, marcados como tales.
- **Navegación inferior**: se oculta hasta que existan *Casilla* y *Mi cuenta*; la pestaña «Trámites» y el enlace «Cómo funciona la casilla» siguen fuera del módulo 1.

## Versión 25 del lienzo: encabezado con nombres largos y registro con validación en el primer paso

La versión 25 del lienzo (identificador `1796051224-5330`) cambia el **encabezado institucional** de las pantallas **4 (casilla) y 31 (casilla en laptop)**; el mismo encabezado rige para el personal (pantalla 7 y las de administración 23 a 29), que lo comparte en la implementación (P071, RNF-17, T154):

1. **Logotipo de tamaño fijo** (44 px, `flex: none`): no se encoge ni se deforma.
2. **Nombre de la institución**: ocupa **como máximo dos líneas**; si no cabe, se recorta con puntos suspensivos y el nombre completo queda en el atributo `title` y en el texto accesible. La pantalla 4 muestra «I.E. José Abelardo Quiñones Gonzales» para enseñar el recorte; la 31, «I.E. Demo Los Andes».
3. **Botón de cerrar sesión que nunca se parte** (`white-space: nowrap`, `flex: none`): en celular es compacto, con **ícono de salida y el texto «Salir»** (pantalla 4); en escritorio dice **«Cerrar sesión»** con el mismo ícono (pantalla 31). Siempre con `aria-label` «Cerrar sesión».
4. **Alineación**: logotipo, nombre y botón centrados en vertical.

Registro (P070, FR-049, T150 y T151), decisión que el lienzo no dibuja porque reutiliza la pantalla 1:

- «Continuar» del **paso 1** comprueba el DNI y el correo (`POST /registro/validar-datos`). Si el DNI ya tiene cuenta, el aviso de error dice «Ya existe una casilla con este DNI en esta institución. Si es suya, inicie sesión o recupere su contraseña. Si usted no la creó, comuníquese con la institución.» y ofrece los enlaces «Iniciar sesión» y «¿Olvidó su contraseña?» (este último queda deshabilitado, con su texto, hasta que exista la pantalla 10 en T115). Si el correo ya está en uso, dice que ese correo no está disponible y pide otro.
- Todo mensaje de error se desplaza a la vista y recibe el foco (RNF-16).

## Versión 26 del lienzo: desactivar el segundo factor desde Mi cuenta

La versión 26 del lienzo (identificador `1796056542-b054`) agrega una pantalla y cambia otra (P074, FR-021, enmienda 5):

1. **Pantalla 11 (Mi cuenta)**: la fila «Verificación en dos pasos» tiene tres estados (selector `segundoFactor` en *Tweaks*): *desactivada* (acción «Activar», lleva a la pantalla 15), *activada opcional* (estado «Activada» y acción «Desactivar», que lleva a la pantalla 32) y *obligatoria para el personal* (solo el estado «Activada · obligatoria para el personal», **sin ninguna acción**).
2. **Pantalla 32 (nueva): Desactivar la verificación en dos pasos**, celular. Aviso de que la cuenta quedará protegida solo por la contraseña, se borran la clave y los códigos de recuperación y se avisa por correo. Dos campos: contraseña actual (con el botón de mostrar u ocultar, RNF-15) y código de la aplicación autenticadora. Estados: formulario, guardando, contraseña incorrecta (`credenciales_invalidas`), código incorrecto (`codigo_invalido`) y éxito (con el aviso al correo y el registro en la auditoría). Contrato: `DELETE /cuenta/segundo-factor` (`403 segundo_factor_obligatorio` para el personal, que nunca ve la opción).

Habilita T157. Además, T156 (P074) cambia la pantalla 22 y la 14 solo en el comportamiento (sin cambio visual): ver `tasks.md`.

## Versión 27 del lienzo: baja y cambio de rol o área del personal

La versión 27 del lienzo (identificador `1796071291-b18e`) cierra tres huecos de la historia 5 (P076, enmienda 6):

1. **Pantalla 7 (personal)**: la tabla gana la columna **«Segundo factor»** (sellos `ACTIVO`, `PENDIENTE DE CONFIGURAR` y `SIN CONFIGURAR`, T158) y una columna de acciones con «Restablecer segundo factor», **«Cambiar rol o área»** y **«Dar de baja»**, solo para el personal activo que no es administrador de la institución (T159).
2. **Pantalla 33 (nueva): Personal, cambiar rol o área y dar de baja**, escritorio. Dos diálogos con confirmación explícita (casilla que habilita el botón) y el selector `estado` en *Tweaks*: *cambiar*, *listo*, *guardando*, *sin área* (el responsable de área exige un área), *éxito del cambio*, *baja*, *listo*, *guardando*, *error* (la persona ya no existe) y *éxito de la baja*. El cambio de rol avisa que **cierra las sesiones** de la persona (con solo el área no); la baja avisa que cierra todas sus sesiones, que conserva su historial y su casilla y que no se puede deshacer desde el panel; ambas avisan que **quedan en la auditoría**. El rol de administrador de la institución no se ofrece en el selector.
3. **Pantalla 19**: el aviso de «sin sesión» anuncia que, al terminar de iniciar sesión, la persona **vuelve a la activación sin abrir el enlace otra vez** (T160). El token se guarda solo en `sessionStorage` durante 30 minutos como máximo.

## Versión 28 del lienzo: Usted, error inesperado y cambio de contraseña

La versión 28 del lienzo (identificador `1796083008-cb05`) cambia tres pantallas y agrega una (P079, enmienda 8):

1. **Pantalla 7 (personal)**: la lista incluye al administrador que la consulta, con el sello **«USTED»** y sin acciones sobre sí mismo (T164).
2. **Pantalla 11 (Mi cuenta)**: la fila «Contraseña · Cambiada hace 2 días» se reemplaza por el botón **«Cambiar la contraseña»**, que lleva a la pantalla 21 (T165).
3. **Pantalla 21 (cambiar contraseña)**: el estado inicial (`vacio`, por omisión) muestra los tres campos vacíos; la contraseña actual no lleva autocompletado (T165).
4. **Pantalla 34 (nueva): error inesperado**, celular. «Algo salió mal», qué pasó y qué hacer, con «Intentar de nuevo» y «Volver al inicio»; sin pila ni detalles técnicos. La usan los tres accesos (administrado, institución y plataforma; en escritorio es la misma columna centrada) (T163).

## Versión 29 del lienzo: varios tramos, bienvenida del personal y aviso al invitar

La versión 29 del lienzo (identificador `1796085792-8b88`) cambia cuatro pantallas y agrega una (P080, enmienda 9):

1. **Pantalla 7 (panel)**: la tabla de personal ya no fuerza un ancho mínimo en escritorio (solo se desplaza dentro de su caja en anchos de celular) (T166); el resumen del horario dice «Lunes a viernes: 8:00 a 13:00 y 14:00 a 17:00» (T171); el selector `aviso` en *Tweaks* muestra el estado «invitación enviada» con el aviso de éxito y la persona nueva como INVITADA (T167).
2. **Pantalla 24 (invitar personal)**: ya no tiene el estado `exito` dentro del formulario; al enviar se vuelve a la pantalla 7 con el aviso, y la columna «Qué ocurre después» lo dice (T167).
3. **Pantalla 26 (horario)**: cada día admite varios tramos, con «Agregar tramo», «Quitar tramo» y «Copiar este horario a los demás días marcados»; el selector `estado` suma *errorCierre* (cierre anterior a la apertura), *errorCruce* (tramos que se cruzan), *copiado*, *guardando* y *exito* (T170).
4. **Pantalla 9 (portada)**: el renglón de atención usa el mismo formato agrupado. La portada de la interfaz todavía no muestra el horario (queda pendiente de decisión, ver la enmienda 9 de `spec.md`).
5. **Pantalla 35 (nueva): bienvenida del personal**, escritorio. Para mesa de partes, responsable de área y director: saludo «Hola, {nombre}» (sin género), rol y área, qué recibirá cada uno (la bandeja llega con el módulo 2), con Mi cuenta y, en el encabezado, Cerrar sesión, y sin el menú del administrador; el selector `rolDeLaPersona` en *Tweaks* alterna los tres roles (T169).

## Pantallas del administrado adaptables

Todas las pantallas del administrado (las del celular) son **adaptables**: se diseñaron a 390 px de ancho y, en una pantalla más ancha, el contenido se muestra en una **columna centrada con ancho máximo** (480 px en formularios y 640 px en la casilla) sobre un fondo de papel viejo, sin estirarse. Las pantallas 30 y 31 muestran cómo queda en una laptop; el resto sigue la misma regla. Las pantallas del personal y de la plataforma son de escritorio y se adaptan hasta el ancho del celular (los menús se apilan y las tablas se desplazan dentro de su caja).

Las pruebas E2E deben cubrir **los dos tamaños**: celular (390 × 844) y escritorio (1280 × 860 como mínimo), para cada flujo del administrado, y comprobar que no hay desplazamiento horizontal de la página, que el foco es visible y que los textos largos (por ejemplo los códigos de recuperación) no se cortan.

## Elementos de los prototipos que no pertenecen al módulo 1

Los prototipos muestran algunos elementos de módulos posteriores. En el módulo 1 NO se implementan; si se muestran, deben quedar ocultos o deshabilitados con un texto claro:

- En la pantalla 9: los accesos "Ver trámites" y "Consultar expediente" y el botón del asistente virtual.
- En la pantalla 4: la pestaña "Trámites" de la navegación inferior y el enlace "Cómo funciona la casilla" (su contenido se decide en las tareas).
- En la pantalla 4: los contadores de notificaciones, solicitudes y documentos aparecen en cero, porque su contenido llega en módulos posteriores.

## Diferido por la enmienda 3 (alcance de la entrega)

Por el plazo de entrega, no se implementan en esta entrega las siguientes partes de los prototipos; deben quedar ocultas y no se diseñan pantallas nuevas para ellas:

- **Pantalla 13 completa** (identidad visual editable por el administrador de la institución, FR-047). El superadministrador edita el logotipo y el color desde la pantalla 14.
- **Pantalla 11**: los botones "Cambiar" del correo y del celular (FR-041) y el enlace "Solicitar corrección a la institución" (FR-046). Los datos de identidad y de contacto se muestran solo de lectura.
- **Pantalla 14**: la acción de corregir el subdominio con redirección (FR-042) y la gestión de superadministradores desde la interfaz (FR-044 parcial). Se mantiene el conteo de superadministradores activos.
- **Pantalla 6**: el texto y el enlace "Perdí mi aplicación y mis códigos" apuntan, en esta entrega, a solicitar a la institución que restablezca el segundo factor (FR-023); la recuperación por autoservicio con espera de 24 horas está diferida.

## Versión 30 del lienzo: horario en la portada, navegación por rol y auditoría legible

La versión 30 del lienzo (identificador `1796091571-52e9`) cambia cuatro pantallas y agrega una (P081, enmienda 10):

1. **Pantalla 9 (portada)**: el renglón de atención muestra el horario agrupado, por ejemplo «Atención: Lunes a viernes: 8:00 a 13:00 y 14:00 a 17:00»; el selector `horario` en *Tweaks* alterna *conHorario* y *sinHorario*: sin horario, el renglón no aparece (T173, T174).
2. **Pantalla 7 (panel)**: el menú lateral suma «Mi cuenta» como sexta sección; el mismo menú se apila en el celular (T176).
3. **Pantalla 11 (Mi cuenta, celular)**: el administrado ve Casilla y Mi cuenta abajo; el selector `casilla` alterna *conCasilla* y *sinCasilla*, y sin casilla activa la pestaña Casilla no aparece y «Volver» lleva a la portada (T175, T176).
4. **Pantalla 36 (nueva): Mi cuenta del personal**, escritorio. Con el selector `rolDeLaPersona`: el administrador de la institución la ve dentro del panel, con el menú de seis secciones; mesa de partes, responsable de área y director la ven en el diseño de su bienvenida con «Volver a mi bienvenida» (pantalla 35, cuyo botón «Mi cuenta» ahora lleva a esta pantalla) (T176).
5. **Pantalla 28 (auditoría)**: el motivo se lee en texto claro («Verificado con segundo factor», «Contraseña o DNI incorrectos») y la entidad aparece como «Usted», el nombre o solo el tipo, nunca el identificador (T177, T178).

## Versión 31 del lienzo: cambiar la contraseña detrás del botón y «Mi cuenta» en todo el menú de administración

La versión 31 del lienzo (identificador `1796092065-36e3`) cambia una pantalla y el menú de otras ocho, para que el lienzo coincida con lo implementado (P084):

1. **Pantalla 21 (cambiar la contraseña)**: el estado inicial (`cerrado`, por omisión) muestra solo el botón «Cambiar la contraseña»; el formulario se abre al pulsarlo, con los tres campos vacíos, y trae «Cancelar». Con la verificación en dos pasos activa pide el «Código de la aplicación autenticadora» (6 dígitos); sin ella no aparece el campo (`sinSegundoFactor`). Los textos son los de la interfaz: el aviso «Al cambiarla se cerrarán sus demás sesiones abiertas…», la ayuda de la contraseña nueva y el error «La contraseña actual no es correcta. Revísela e inténtelo de nuevo.». Al terminar (`exito`) el formulario se cierra y queda el aviso de contraseña cambiada sobre el botón. El encabezado dice «Mi cuenta», porque la implementación lo muestra como una sección de esa pantalla.
2. **Pantallas 23 a 29 y 33**: el menú lateral de administración suma «Mi cuenta» como sexta sección, igual que la pantalla 7 y la 36.

## Versión 32 del lienzo: pantallas del módulo 2 (pendiente de aprobación)

La versión 32 del lienzo (identificador `1796130053-938f`, 2026-12-01) agrega 23 pantallas nuevas (37 a 59) para las historias P1 del módulo 2, sin modificar las pantallas 1 a 36. El título del lienzo pasa a «Prototipos módulos 1 y 2 · Mesa de Partes Virtual». Las pantallas siguen `specs/002-tramites-pagos-derivacion/spec.md` (aprobado en P087) y NO son definitivas: la persona responsable las revisa y las aprueba antes del plan. Hasta entonces no se escribe el plan ni las tareas del módulo 2.

Usan el mismo estilo (RNF-14, RNF-17), están pensadas primero para el celular las del administrado (390 × 844) y para la computadora las del personal (1280 de ancho, fluidas hasta el celular). Cada pantalla trae en *Tweaks* un selector de estado (`estado`, `situacion` o similar) con los estados normal, vacío, cargando, error y éxito que le corresponden, y enlaces entre pantallas para recorrer el flujo en *Play*. Los campos tienen etiqueta, el foco es visible, los mensajes dicen qué ocurrió y qué hacer (RNF-16) y los colores cumplen WCAG AA.

**Administrado, celular (37 a 48)**

| N.º | Pantalla | Estados del selector | Requerimientos |
|-----|----------|----------------------|----------------|
| 37 | Catálogo de trámites, vista pública sin sesión | normal, cargando, vacío, error | FR-205 |
| 38 | Detalle del trámite (requisitos, costo, plazo); con o sin sesión | normal, cargando, no disponible; sesión con o sin | FR-205, FR-259 |
| 39 | Presentar, paso 2 de 3: adjuntar documentos (PDF, JPG o PNG, 5 MB, 10 archivos, 20 MB) | vacío, subiendo, con error, completo | FR-207, FR-209, FR-214 |
| 40 | Presentar, paso 3 de 3: declaración de veracidad, envío y constancia con número `AAAA-NNNNNN` | normal, sin declaración, enviando, error de red, éxito; con costo o gratuito | FR-207, FR-208, FR-210 a FR-213 |
| 41 | Pago, antes de pagar: monto fijado por el servidor, aviso de que el pago no se devuelve automáticamente | normal, preparando, sin pagos en línea, error del servicio; entorno de prueba o real | FR-216, FR-217, FR-224, FR-259, FR-261 |
| 42 | Pago, durante: redirección a Mercado Pago y confirmación (volver del proveedor no confirma) | redirigiendo, confirmando, tardando | FR-216, FR-219, FR-220 |
| 43 | Pago, resultado | aprobado (comprobante), rechazado, en proceso, cargando | FR-221, FR-222, FR-225, FR-258 |
| 44 | Casilla con los expedientes del administrado | normal, cargando, vacío, error | FR-215, FR-251 |
| 45 | Seguimiento del expediente: resumen de estado sin datos internos | pendiente de pago, en revisión, en trámite, observado, notificado; carga normal, cargando, error | FR-215, FR-233 |
| 46 | Subsanar la observación | sin archivo, con archivo, error de archivo, enviando, éxito, plazo vencido | FR-215, FR-231, FR-263 |
| 47 | Notificación recibida con constancia y acuse automático | aprobado, denegado, fuera de horario, cargando, error | FR-248 a FR-251 |
| 48 | Constancia con código de verificación | de presentación, de pago o de notificación; normal, cargando, error | FR-211, FR-225, FR-244 |

**Personal y administrador de la institución, computadora (49 a 59)**

| N.º | Pantalla | Actor | Estados del selector | Requerimientos |
|-----|----------|-------|----------------------|----------------|
| 49 | Administración del TUPA: lista de trámites | Administrador de la institución | normal, sin horario (no se puede activar), desactivado, cargando, vacío, error | FR-201, FR-205, FR-206, FR-260 |
| 50 | Trámite del TUPA: crear o editar (requisitos, costo, plazo, área y ruta sugerida) | Administrador de la institución | normal, errores, sin horario, guardando, guardado | FR-201 a FR-204, FR-253, FR-260 |
| 51 | Pagos en línea: credenciales de Mercado Pago cifradas y dirección de notificación | Administrador de la institución | sin configurar, configurado, guardando, guardado, credenciales inválidas, cargando | FR-216, FR-219, FR-223 |
| 52 | Bandeja de mesa de partes con alertas por vencer y vencido | Mesa de partes | normal, cargando, vacío, error | FR-237, FR-256 |
| 53 | Bandeja del responsable de área | Responsable de área | normal, cargando, vacío, error | FR-237 |
| 54 | Bandeja de dirección: para aprobación y firma | Director | normal, cargando, vacío, error | FR-237 |
| 55 | Expediente y hoja de ruta completa, con acciones según rol y estado, ruta sugerida y plazo suspendido | Personal | en revisión, derivado, en atención, para aprobación, resuelto, propio expediente (bloqueado), cargando, error; con o sin observación | FR-228 a FR-230, FR-233, FR-235, FR-240, FR-243 |
| 56 | Observar el expediente (varias observaciones, plazo de 2 días hábiles, plazo suspendido) | Mesa de partes | normal, sin texto, enviando, conflicto, éxito | FR-231, FR-232, FR-238, FR-263 |
| 57 | Derivar el expediente (siguiente paso sugerido, con indicación) | Mesa de partes | normal, sin verificar, enviando, conflicto, éxito | FR-229, FR-235, FR-238 |
| 58 | Aprobar o denegar y firmar: firma electrónica simple con huella SHA-256 | Director | normal, denegando, sin motivo, sin documento, firmando, éxito, documento alterado | FR-229, FR-246, FR-247 |
| 59 | Notificar la respuesta: constancia, horario de notificación y avisos por correo y SMS | Responsable de área (Secretaría) | normal, fuera de horario, enviando, éxito, aviso no entregado, error | FR-248 a FR-250 |

**Decisiones de diseño que la persona responsable debe confirmar al aprobar el lienzo**

1. La pestaña «Trámites» de la navegación inferior del administrado, que el módulo 1 mantenía oculta, pasa a llevar al catálogo (pantalla 37). «Consultar expediente» y el asistente virtual de la portada siguen fuera del alcance: no hay especificación para el primero y el segundo es del módulo 4.
2. El menú del administrador de la institución suma «Trámites (TUPA)» y «Pagos en línea». Mesa de partes, responsable de área y director reemplazan su pantalla de bienvenida por su bandeja.
3. La semilla de demostración crea un horario de demostración si la institución no tiene uno, porque sin horario no se puede activar ningún trámite (FR-206, FR-260). El lienzo muestra el aviso de «sin horario» en las pantallas 49 y 50.
4. Los datos de ejemplo (costos, plazos, nombres y fechas) son de demostración y no corresponden a ninguna institución.
5. Quedan sin pantalla, a propósito, por ser P2 en el spec: la verificación pública de constancias (historia 10) y la conciliación completa con contrastación (historia 11). El desvío de la ruta (historia 12) y el reembolso manual (historia 13) pasaron a P1 en la enmienda 1 del spec y tienen pantalla desde la versión 33.

## Versión 33 del lienzo: correcciones de coherencia con la enmienda 1 del módulo 2 (pendiente de aprobación)

La versión 33 del lienzo (identificador `1796131042-dc0d`, 2026-12-01) corrige las desviaciones halladas al comparar la versión 32 con el spec (enmienda 1, P089). No cambia la numeración (pantallas 37 a 59) y completa lo siguiente. Sigue pendiente de aprobación antes del plan.

| Pantalla | Cambio |
|----------|--------|
| 9 (portada, módulo 1) | El enlace «Ver trámites» lleva a la pantalla 37 |
| 26 (horario, módulo 1) | Estado nuevo `errorTramitesActivos`: mensaje que lista los trámites activos y pide desactivarlos antes de vaciar el horario (FR-264, enmienda cruzada a FR-030); el menú suma Trámites (TUPA) y Pagos en línea |
| 39 | Estados de límite: archivo de más de 5 MB y máximo de 10 archivos o 20 MB; contador de archivos y megabytes (FR-209) |
| 40 | Estados `sinHorario` (la institución no puede recibir trámites), `tramiteRetirado` e `institucionDesactivada` (enlaza a la pantalla 12, FR-261) |
| 43 | Estado `archivadoTardio`: «pago recibido con expediente archivado» (FR-265) |
| 44 | Pestañas Solicitudes, Avisos y Documentos; estado ARCHIVADO; avisos del tercer día hábil y del pago tardío (FR-258, FR-265) |
| 45 | Situaciones `archivado` y `archivadoPagoTardio` |
| 46, 47, 48 | Datos de ejemplo coherentes: el 2026-000118 está observado el 1 dic hasta el 3 dic, 11:20; el 2026-000102 se notificó el 1 dic; la 47 muestra los días hábiles que le quedan al administrado |
| 50 | Estado `sinRequisitos` con el mensaje visible «Agregue al menos un requisito» (FR-203) |
| 51 | Sección «Pagos por reembolsar» con aviso al administrador, confirmación con motivo obligatorio y estados lista, confirmando, sin motivo, procesando, error, éxito y vacío (FR-265, FR-267, historia 13) |
| 52 | Pestañas En revisión y Observados; «Archivar como no presentado» en las subsanaciones vencidas; el 2026-000118 sale de la lista de revisión |
| 55 | «Verificar los requisitos» reemplaza a derivar y observar; «Devolver al área anterior» con motivo en derivado, para aprobación y resuelto; situaciones `observadoVencido` (archivar como no presentado) y `archivadoSinPago`; variante `desvio` en la hoja de ruta |
| 56 | Los requisitos «no conformes» llegan preseleccionados desde la verificación (FR-266) |
| 57 | Ahora es «Verificar los requisitos y derivar»: lista de verificación con una fila por requisito (conforme o no conforme), observar con los no conformes preseleccionados, y cambio de área destino con motivo obligatorio registrado como desvío (FR-236, FR-266) |

**Notas**

- El foco y el desplazamiento al mensaje de error (RNF-16) no se pueden mostrar en un lienzo estático: los verifican las pruebas de la interfaz, no el lienzo. Los mensajes de error usan `role="alert"` para los lectores de pantalla.
- El menú ampliado (Trámites y Pagos en línea) estaba solo en las pantallas 26 y 49 a 51; la versión 34 lo extiende a todas las de administración (ver la sección siguiente).
- Siguen sin pantalla, por ser P2, la verificación pública de constancias y la conciliación completa.

## Versión 34 del lienzo: menú de administración unificado

La versión 34 del lienzo (identificador `1796132040-ee1b`, 2026-12-01) unifica el menú lateral de todas las pantallas del administrador de la institución. Ahora todas muestran las mismas ocho secciones, en este orden, con su enlace y la sección activa marcada: Áreas, Personal, Horario de atención, Días inhábiles, Trámites (TUPA), Pagos en línea, Auditoría y Mi cuenta.

Pantallas actualizadas: 7 (Personal), 23 (Áreas), 24 (invitar personal), 25 (personal, segundo factor), 26 (horario), 27 (días inhábiles), 28 (auditoría), 29 (restablecer segundo factor de un administrado), 33 (cambiar rol o área y dar de baja), 36 (Mi cuenta del administrador) y 49, 50 y 51 (TUPA y pagos). No cambia ninguna otra pantalla ni la numeración. Los estados de las pantallas 49 a 51 y 55 a 57 quedan como en la versión 33.

El reembolso se hace solo a través de Mercado Pago (spec, enmienda 2): la pantalla 51 no ofrece ninguna acción para marcar un pago como devuelto por otro medio.

## Versión 35 del lienzo: solicitante y beneficiario, sin copia de DNI (pendiente de aprobación)

La versión 35 del lienzo (identificador `1796142461-b66f`, 2026-12-01) recoge la enmienda 3 del spec del módulo 2. Agrega una pantalla y cambia otras (ver la sección de la versión 34 para el menú).

| Pantalla | Cambio |
|----------|--------|
| 60 (nueva) | Presentar trámite, paso 2 de 4: «¿Para quién es el trámite?». «Para mí» (estudiante mayor de edad con grado, o exalumno con año de egreso) o «para un estudiante que represento» (nombres, DNI, grado o año de egreso, y relación: padre, madre o apoderado); estados con error de validación y DNI igual al del solicitante (FR-268, FR-269) |
| 38 | Requisitos: carta poder simple (solo si no es padre ni madre) y declaración de no tener deuda; aviso de que no se pide copia del DNI |
| 39 | Paso 3 de 4: solo pide la carta poder si la relación es «apoderado»; con padre o madre no hay nada que adjuntar (selector `relacion`) |
| 40 | Paso 4 de 4: el resumen muestra solicitante, estudiante, relación y documentos; la declaración cubre los datos del estudiante |
| 44, 45, 47 | Muestran «para Luis Quispe Ramos» (el beneficiario) |
| 46 | La observación de ejemplo es sobre la carta poder simple |
| 50 | Requisitos con la columna «Se pide» (siempre o solo si el representante no es padre ni madre); estado `pideDni`: advertencia de que no se debe exigir copia del DNI, sin bloquear el guardado (FR-270, FR-271; ajustado en la versión 36) |
| 55, 56, 57, 58, 59 | Solicitante y beneficiario por separado; la lista de verificación usa los requisitos reales (carta poder y declaración); la notificación indica el estudiante |
| 37 a 59 | Costos aproximados de la semilla: constancia de estudios S/ 15.00, certificado de estudios S/ 30.00, traslado S/ 20.00, duplicado de libreta S/ 20.00 y constancia de matrícula gratuita |

El Decreto Legislativo 1246 prohíbe exigir copia del DNI a los administrados (artículo 5, literal a, según resoluciones del Indecopi; la redacción exacta del literal queda por confirmar en El Peruano, y la interfaz no cita el número).

## Versión 36 del lienzo: advertencia sobre el DNI y verificación de la relación (pendiente de aprobación)

La versión 36 del lienzo (identificador `1796142749-67a1`, 2026-12-01) aplica la enmienda 4 del spec del módulo 2 sobre la versión 35:

| Pantalla | Cambio |
|----------|--------|
| 50 | El estado `pideDni` muestra una advertencia (según el Decreto Legislativo 1246 no se debe exigir copia del DNI) y deja guardar el trámite; ya no lo bloquea (FR-271) |
| 57 | La lista de verificación suma la fila «Relación con el estudiante verificada con los registros de la institución» cuando el trámite es en representación (selector `tramite`: `representacion` o `paraMi`; en `paraMi` esa fila no aparece). Estado nuevo `relacionNoConforme`: se observa con esa fila preseleccionada (FR-266, FR-270) |
| 56 | Selector `origen`: las observaciones llegan con la carta poder o con la relación con el estudiante preseleccionada |

## Versión 37 del lienzo: pago con tarjeta o Yape (aprobada junto con el plan)

La versión 37 del lienzo (identificador `1796144558-3df2`, 2026-12-01) cambia una sola pantalla, a raíz de la aprobación del plan del módulo 2 (enmienda 5 del spec):

| Pantalla | Cambio |
|----------|--------|
| 41 (pago, antes de pagar) | El párrafo de seguridad empieza con «**Puede pagar con tarjeta o Yape.**» antes de explicar que el pago ocurre en la página segura de Mercado Pago y que la plataforma no recibe ni guarda datos de tarjeta (FR-216, research R-221) |

Checkout Pro de Mercado Pago Perú ofrece tarjeta de crédito o débito, cuenta de Mercado Pago y Yape sin integración adicional; el sistema no distingue el medio de pago. El lienzo no cambia por el rótulo del catálogo: sigue diciendo «TUPA», y en la implementación el rótulo es «TUPA» en las instituciones públicas y «Tarifario» en las privadas (FR-274). Las pantallas 1 a 60 restantes no cambian.

## Versión 38 del lienzo: menú «Trámites» y rótulo TUPA o Tarifario (según lo implementado)

La versión 38 del lienzo (identificador `1796151126-55ef`, 2026-12-01) alinea los prototipos con el corte 1 ya implementado (T232 a T235):

| Pantalla | Cambio |
|----------|--------|
| 7, 22 a 29, 33, 36, 49, 50 y 51 (menú de administración) | La sección se llama «Trámites» a secas, no «Trámites (TUPA)». El rótulo lo lleva el título de cada pantalla |
| 37 | Nuevo selector `tipo` (`publica` o `privada`). El título dice «Trámites · TUPA» o «Trámites · Tarifario» |
| 38 | El rótulo en mayúsculas (TUPA o TARIFARIO) sobre el nombre del trámite, y el aviso de «no disponible» lo nombra |
| 49 | Título «Trámites (TUPA)» o «Trámites (Tarifario)» y el botón del estado vacío «Cargar TUPA de ejemplo» o «Cargar Tarifario de ejemplo» |
| 50 | «Editar trámite del TUPA» o «del Tarifario» |

El tipo viene de la institución (`GET /institucion/actual`): el catálogo es uno solo y solo cambian los textos (FR-274, research R-220). Esto sustituye lo dicho en la versión 37, donde el lienzo seguía mostrando solo «TUPA». El menú no lleva el rótulo para que el panel no dependa del tipo de institución al dibujarse; los títulos de las pantallas sí.

Solo en este lienzo, la pantalla 41 y las demás pantallas del módulo 2 que dicen «TUPA» (por ejemplo «monto del TUPA») no cambian: ven el rótulo de una institución pública. Si hace falta, se agregan con el mismo selector.

## Versión 39 del lienzo: observaciones del recorrido del corte 1

La versión 39 del lienzo (identificador `1796167995-002d`, 2026-12-01) recoge la enmienda 6 del spec del módulo 2, que sale del recorrido del corte 1 (T236):

| Pantalla | Cambio |
|----------|--------|
| 50 | Cada requisito es un bloque con la leyenda «Requisito N» y las etiquetas «Descripción», «Cómo se cumple», «Cuándo se pide», «Documento esperado» y «Es obligatorio»; el número ya no se repite en cada etiqueta. El plazo lleva la ayuda «Se cuentan desde la presentación, o desde el pago si tiene costo» y la fila de costo y plazo se alinea por abajo. El marco crece a 1300 de alto |
| 49 | Estados nuevos `creado` y `creadoConAdvertencia`: al crear un trámite se vuelve a la lista con el mensaje de éxito y, si un requisito menciona el DNI, la advertencia |
| 38 | Selector nuevo `requisitos` (`sinDni` o `conDni`): el aviso «No necesita adjuntar copia de su DNI» solo aparece si ningún requisito menciona el DNI. Los requisitos no obligatorios llevan el sello «OPCIONAL» |
| 37 | El enlace de cada trámite dice «Ver detalle y requisitos» |
| 14 | Estados nuevos `registrada` y `registradaSinLogotipo`: al registrar una institución (pantalla 8) se vuelve a la lista con el mensaje y, si falló el logotipo, el aviso |

Reglas generales de la interfaz (RNF-27): los campos de una misma fila se alinean por abajo, y al crear algo desde una pantalla propia se vuelve a la lista con el mensaje de éxito y la advertencia si la hay. La pantalla 26 no cambia: ya mostraba «Agregar tramo» deshabilitado en los días sin marcar; la implementación se corrige para seguirla.

## Versión 40 del lienzo: regla única al guardar

La versión 40 del lienzo (identificador `1796173717-bc04`, 2026-12-01) recoge la enmienda 7 del spec del módulo 2:

| Pantalla | Cambio |
|----------|--------|
| 49 | Estados nuevos `actualizado` y `actualizadoConAdvertencia`: al editar un trámite también se vuelve a la lista, con «Trámite «…» actualizado» y, si un requisito menciona el DNI, la advertencia |

Regla única al guardar (RNF-27 b): crear o editar en una pantalla propia vuelve a la lista con el mensaje y la advertencia; lo que se hace dentro de una lista o en un diálogo sobre ella se queda en la lista; las pantallas de configuración sin lista (26, Horario de atención; 11 y 36, Mi cuenta) se quedan con el mensaje; un error deja a la persona en el formulario con lo que escribió. Los requisitos se muestran en el orden que definió la institución; el lienzo ya los muestra así y no cambia por eso.

## Versión 41 del lienzo: recorrido manual del módulo 2

La versión 41 del lienzo (identificador `1796331930-0e7f`, 2026-12-03) recoge la enmienda 9 del spec del módulo 2, que sale del recorrido manual del 03/12/2026 (P123):

| Pantalla | Cambio |
|----------|--------|
| 44 (casilla) | «Presentar un trámite» arriba como botón principal, ya no al final de la lista. La tarjeta pendiente de pago lleva el botón «Pagar ahora» y la nota «Falta pagar el trámite para que empiece la atención.». Tarjeta nueva con el sello «PAGO EN CURSO», la advertencia de no pagar otra vez y «Continuar el pago». Cada tarjeta es un bloque con su enlace («Ver seguimiento», «Subsanar»…) en lugar de un enlace que envuelve todo. El estado vacío dice «Su casilla está lista» con «Presentar mi primer trámite». La pestaña Documentos dice «Constancia de pago» y cada constancia tiene su enlace. Fechas en `dd/mm/aaaa` y horas con «a. m.» o «p. m.» |
| 45 (seguimiento) | Selector `situacion` con dos valores nuevos, `pagoEnCurso` (sello «PAGO EN CURSO», advertencia y «Continuar el pago») y `pagoRechazado`. Sección «Pagos» con el historial de intentos («Pago rechazado por el banco el 03/12/2026 a las 3:39 p. m. Fondos insuficientes.»). El avance es una línea de tiempo con el estado de cada paso entre paréntesis, y el paso se llama «Pago»: «en curso» solo con un intento pendiente, si no «pendiente». «Pagar ahora» sin monto en el botón. Vencimiento de ejemplo el 14/12/2026 a las 5:00 p. m. |
| 43 (resultado del pago) | Aprobado con monto, fecha y hora, medio de pago («Tarjeta»), número de operación de Mercado Pago, código de la constancia y la línea «Esta constancia no reemplaza la boleta o el recibo de la institución.». «Ver la constancia de pago» en lugar de «comprobante». El estado pendiente es «Su pago aún no se confirma» con «Consultando…» y «Última consulta a las 3:27 p. m.». Sin mención del SMS |
| 40 (trámite presentado) | Con costo, «Pagar ahora» es el único botón principal. Gratis, el principal es «Ir a mi casilla». Textos sin dos puntos y fechas en `dd/mm/aaaa` |
| Constancia | Con `tipo = pago` el título es «CONSTANCIA DE PAGO» y lleva monto, medio de pago, número de operación y la línea de que no reemplaza la boleta o el recibo |

Las pantallas 41 y 51 no cambian. La 41 ya mostraba el monto en grande y la 51 ya decía «Mostrar credencial». La implementación se corrige para seguirlas (T368 y T383). Las variantes de escritorio de las pantallas del administrado no se dibujan en esta versión. Las rige RNF-30 (encabezado a todo lo ancho con la navegación, columnas dentro de 72 rem y la barra de desplazamiento reservada), con la casilla en laptop (pantalla 31) como referencia del encabezado. Los textos y fechas de las demás pantallas del lienzo se corrigen en la implementación (T372 y T373) sin otra versión del lienzo.

## Versión 41 del lienzo: pantallas de escritorio del bloque 2

La versión 41 del lienzo incluye las variantes de escritorio de las pantallas del administrado y de la invitación del personal. El lienzo completo está en https://claude.ai/artifact/6cquTRuH3FTfAtpZ2z4EbC. Como no se puede abrir desde el repositorio, la fuente de verdad visual es la carpeta `docs/prototipos/v41`, que guarda cada pantalla como HTML (`*.dc.html`) y su `LEEME.md`. Las etiquetas `{{ }}`, `sc-if` y `sc-for` solo sirven en el lienzo y no se copian; los archivos se leen para tomar medidas, colores, tipografía, textos y estructura.

Pantallas nuevas de escritorio (14 archivos):

| Archivo | Pantalla |
|---------|----------|
| `LoginEscritorio` | Ingreso, «Ingresar a Mesa de Partes Virtual» |
| `CasillaEscritorio` | Casilla del administrado |
| `CatalogoPublicoEscritorio` | Catálogo de trámites en cuadrícula |
| `TramiteDetalleEscritorio` | Detalle del trámite |
| `PresentarParaEscritorio`, `PresentarAdjuntosEscritorio`, `PresentarEnviarEscritorio` | Asistente de presentar, pasos 2, 3 y 4 |
| `TramitePresentadoEscritorio` | Trámite presentado, con «Pagar ahora» como única acción principal |
| `PagoResultadoEscritorio` | Pago aprobado |
| `ConstanciaEscritorio` | Constancia en hoja con proporción A4 |
| `SegundoFactorConfigurarEscritorio` | Configurar el segundo factor, con pasos numerados y QR |
| `InvitacionDatosEscritorio` | Activar la invitación del personal |
| `PersonalListaEscritorio` | Lista de personal con «Reenviar invitación» y «Cancelar invitación» |
| `BandejaMesa` | Bandeja de mesa de partes con la pestaña «En trámite» |

Reglas de diseño de escritorio (obligatorias):

1. Los botones miden lo que mide su texto en escritorio. Nunca ocupan todo el ancho.
2. Los formularios cortos van en una tarjeta angosta y centrada de unos 28 a 32 rem.
3. Los asistentes van en una columna centrada de unos 40 rem, con indicador numerado de pasos.
4. Cada pantalla tiene un solo ancho de contenido.
5. El catálogo se muestra en cuadrícula de 2 a 3 columnas.
6. Las constancias se muestran como hoja con proporción A4.
7. La navegación es una barra superior con migas de pan donde hay jerarquía.
8. Cada pantalla tiene una sola acción principal. En «Trámite presentado» es «Pagar ahora» y las demás son enlaces.
9. La pantalla del segundo factor lleva pasos numerados, QR centrado y una sola caja con la clave y el botón de copiar debajo.
10. Las tarjetas de resumen muestran la etiqueta arriba y el valor abajo.
11. El número de expediente y los sellos nunca se parten en dos líneas.
12. La bandeja de mesa de partes tiene la pestaña «En trámite», de solo lectura, con los expedientes derivados.
13. No hay columnas de acciones vacías. Si una fila no tiene acciones se escribe «Sin acciones».
14. Los invitados tienen «Reenviar invitación» y «Cancelar invitación».

Reglas de texto: en la aplicación se trata de usted (el tuteo es solo del chat), sin dos puntos en medio de los textos, con fechas `dd/mm/aaaa` y horas con «a. m.» y «p. m.».

## Enmienda 30 del módulo 2 (P164): canal SMS apagado y celular de contacto opcional

El SMS es un canal configurable, apagado por defecto (`Mensajeria:CanalSms`). Todos los flujos piden solo el código del correo, el personal y los superadministradores no informan celular y el del administrado es un «Celular de contacto (opcional)» sin verificar. Lo implementado manda sobre el lienzo en estas pantallas:

- **Pantalla 1 (registro, sus datos)**: el campo es «Celular de contacto (opcional)», con la línea «La institución podrá usarlo para comunicarse sobre su trámite.».
- **Pantalla 3 (registro, verificación)**: un solo campo «Código del correo», sin el código del celular ni «Reenviar código al celular».
- **Pantalla 9 (portada)**: la frase de presentación dice «… con su constancia y un aviso a su correo.».
- **Pantalla 11 (*Mi cuenta*)**: el celular se muestra como «Celular de contacto» solo si existe; sin él dice «No registrado».
- **Pantallas 17 y 18 (activar invitación)**: el paso 1 pide solo el DNI, con «Enviaremos un código a su correo. Su DNI solo lo conoce la institución.» y el botón «Enviar código de verificación»; el paso 2 pide solo el «Código del correo» y la contraseña. La copia de escritorio de `v41/InvitacionDatosEscritorio.dc.html` ya está corregida.
- **Pantalla 59 (notificar)** y las copias de `cortes5a7/` y `v41/CasillaEscritorio.dc.html`: con el canal apagado los avisos salen solo por correo. Las copias ya no dicen «SMS» («Correo ✓», «se envió el aviso por correo», «en su casilla y por correo»), y el botón «Reintentar el SMS ahora», que nunca se implementó, desaparece.
- Con el canal encendido, los textos para el administrado vuelven a mencionar el SMS (FR-287).

## Identidad visual de los prototipos

Paleta base (RNF-14): pergamino `#F3EBDD`, papel viejo `#E6D7B8`, tinta sepia `#3B2A1A`, lacre `#7A2E22`, cuero verde `#2F4A3A` y dorado `#A8823F` (solo decorativo). Tipografías: Libre Baskerville para títulos y Source Serif 4 para textos y formularios. Los estados se muestran como sellos y los separadores como filetes. El color y el logotipo de cada institución se aplican como acento. Los tokens quedan definidos en `specs/001-instituciones-auth-casilla/plan.md`.
