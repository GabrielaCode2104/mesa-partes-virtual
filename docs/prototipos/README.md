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

- **Pantalla 9 (portada)**: no muestra la línea «Atención: lunes a viernes, de 7:30 a 13:30…» del prototipo porque el horario de atención todavía no existe en el módulo (se configura con T126, FR-030); se mostrará entonces. La frase de presentación propia («Cree su casilla electrónica para recibir las respuestas de la institución, con su constancia y un aviso a su correo y a su celular.») reemplaza a «Presente sus trámites, pague en línea…», que pertenece a un módulo posterior.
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

## Identidad visual de los prototipos

Paleta base (RNF-14): pergamino `#F3EBDD`, papel viejo `#E6D7B8`, tinta sepia `#3B2A1A`, lacre `#7A2E22`, cuero verde `#2F4A3A` y dorado `#A8823F` (solo decorativo). Tipografías: Libre Baskerville para títulos y Source Serif 4 para textos y formularios. Los estados se muestran como sellos y los separadores como filetes. El color y el logotipo de cada institución se aplican como acento. Los tokens quedan definidos en `specs/001-instituciones-auth-casilla/plan.md`.
