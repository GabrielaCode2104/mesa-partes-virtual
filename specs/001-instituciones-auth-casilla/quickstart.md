# Guía de validación rápida: Módulo 1 — Instituciones, autenticación y casilla electrónica

**Fecha**: 2026-11-22 | **Plan**: [plan.md](./plan.md) | **Contrato**: [contracts/openapi.yaml](./contracts/openapi.yaml) | **Modelo**: [data-model.md](./data-model.md)

Esta guía describe cómo levantar el módulo 1 y comprobar de punta a punta que funciona. **Los comandos describen el estado final esperado**: los proyectos que mencionan aún no existen y se crean en las tareas de implementación (`tasks.md`). Cuando una tarea cambie un comando, se actualiza este documento.

## Requisitos previos

- Windows con Visual Studio 2026 (carga de trabajo de ASP.NET y desarrollo web) o el SDK de .NET 10 por línea de comandos.
- Aspire 13 (plantillas y herramientas de línea de comandos).
- Node.js (versión LTS vigente) y npm.
- Docker Desktop (para PostgreSQL, Redis y las pruebas con Testcontainers).
- Navegadores de Playwright instalados (`npx playwright install`).

No se necesitan cuentas de Azure, Cloudflare, correo ni SMS para desarrollo: los adaptadores falsos y los secretos locales las reemplazan.

## 1. Configurar secretos de desarrollo

Los secretos se guardan con User Secrets (nunca en el repositorio):

| Secreto | Uso |
|---------|-----|
| `Cifrado:ClaveMaestraLocal` | Clave de 256 bits (Base64) que reemplaza a Key Vault en desarrollo |
| `Worker:SecretoOrigen` | Secreto compartido que simula el del Worker de Cloudflare |
| `Plataforma:SuperadministradoresIniciales` | Correos de los dos primeros superadministradores de desarrollo |

El procedimiento exacto para generarlos se documenta en la tarea de configuración del proyecto.

### Configuración inicial de los superadministradores (R-19, T065)

Con la API configurada (secretos y cadenas de conexión), se crean una sola vez las invitaciones de los dos primeros superadministradores:

1. Guardar `Plataforma:SuperadministradoresIniciales` con exactamente dos correos distintos separados por coma (cada uno puede escribirse `Nombres Apellidos <correo>`) y `Plataforma:DominioBase`.
2. Ejecutar `dotnet run --project src/MesaPartes.Api -- --configuracion-inicial` (con el AppHost de desarrollo levantado, usar en su lugar `tools/dev/Configuracion-Inicial.ps1`, ver «Proxy de desarrollo»). El comando crea las invitaciones, envía los enlaces `https://admin.{dominio}/invitacion#token=...` y termina sin levantar la API. En desarrollo, los enlaces se leen en `GET /dev/mensajes`.
3. Falla sin crear nada si ya existe algún superadministrador o si la configuración no tiene dos correos válidos. Repetirlo antes de activar invalida las invitaciones anteriores.
4. Cada persona abre su enlace, informa su DNI, crea su contraseña y configura obligatoriamente la verificación en dos pasos (sin códigos en esta activación y sin celular desde la enmienda 30 del módulo 2).

## 2. Levantar el entorno

1. Abrir `MesaPartes.slnx` en Visual Studio 2026 y establecer `MesaPartes.AppHost` como proyecto de inicio, o ejecutar `dotnet run --project src/MesaPartes.AppHost`.
2. El panel de Aspire muestra PostgreSQL, Redis, la API y el frontend. Esperar a que la API aplique las migraciones. Los dos superadministradores no se crean con un endpoint: se crean una sola vez con el comando de configuración inicial de la API (tarea T065), que lee sus correos de `Plataforma:SuperadministradoresIniciales`, genera una invitación de activación para cada uno (visible en `GET /dev/mensajes`) y falla si ya existen. Cada superadministrador activa su cuenta y configura su segundo factor.
3. Los subdominios locales usan `*.mpv.localhost` en el puerto fijo 5173: `http://admin.mpv.localhost:5173` para la plataforma y, por ejemplo, `http://losandes.mpv.localhost:5173` y `http://wari.mpv.localhost:5173` para instituciones. Chrome resuelve `*.localhost` a la máquina local sin configurar nada.
4. Los mensajes de correo y SMS falsos se leen en `GET /dev/mensajes` (solo en `Development`) o en el panel de desarrollo del frontend.

### Proxy de desarrollo (T144)

En desarrollo la interfaz no llama a la API directamente: la API exige `X-Origin-Secret` y `X-Forwarded-Host`, que en producción agrega el Worker de Cloudflare. El AppHost levanta ese mismo Worker con `wrangler dev` (recurso `worker`, puerto 8787, configuración `web/worker/wrangler.dev.toml`) y el servidor de Vite le reenvía `/api`:

```
navegador → http://{subdominio}.mpv.localhost:5173 (Vite) → /api → Worker (127.0.0.1:8787) → API (sin el prefijo /api)
```

Configuración única (los valores nunca van a archivos versionados):

1. Secreto de origen compartido entre el Worker y la API, generado al azar sin mostrarlo (el AppHost lo entrega a ambos): `dotnet user-secrets set "Parameters:mpv-secreto-origen" "$(openssl rand -base64 32)" --project src/MesaPartes.AppHost`.
2. Puerto de los enlaces de invitación: `dotnet user-secrets set "Plataforma:Puerto" "5173" --project src/MesaPartes.Api` (con `Plataforma:Esquema` = `http` y `Plataforma:DominioBase` = `mpv.localhost`, que el AppHost también fija).
3. Levantar todo con `dotnet run --project src/MesaPartes.AppHost --launch-profile http` (o `aspire run`). El panel de Aspire muestra el estado de `web`, `worker` y `api`.
4. **Después de cambiar código de la API, reiniciar el AppHost completo** (detenerlo con Ctrl+C y volver a ejecutar el comando del paso 3). El botón «Reiniciar» del recurso `api` en el panel de Aspire ejecuta `dotnet run --no-build`: vuelve a lanzar el binario ya compilado y **no carga los cambios de código**. El AppHost, en cambio, compila la API al arrancar. Las compilaciones que se hacen por separado (por ejemplo `dotnet test --artifacts-path artifacts`, para no chocar con los archivos que usa el AppHost en ejecución) tampoco actualizan el binario del AppHost. Los cambios del frontend (Vite) y del Worker no lo necesitan: Vite recarga solo.
5. El almacén de logotipos de desarrollo es falso y vive en la memoria de la API (P060): al reiniciar el AppHost se pierden los logotipos subidos y hay que volver a subirlos con «Editar» en la lista de instituciones.

Notas de uso:

- Una solicitud directa a la API (puerto de `api` en el panel) sin pasar por el Worker responde `403 origen_no_autorizado`.
- Con el AppHost en ejecución no se pueden compilar la API ni sus pruebas (los archivos están en uso): detenerlo antes con `aspire stop`.
- Para empezar con datos vacíos: `aspire stop`, `docker volume rm mesapartes-postgres-datos` y volver a levantar.
- Con el AppHost levantado, la configuración inicial de los superadministradores se ejecuta con `powershell -ExecutionPolicy Bypass -File .\tools\dev\Configuracion-Inicial.ps1`. El script lee las variables del recurso `api` con `aspire describe --format json`, las fija solo dentro de su proceso y sin mostrarlas, usa la compilación de la API (o compila a una carpeta temporal si el código cambió, sin chocar con la API en ejecución) y muestra solo el resultado y la dirección `http://admin.mpv.localhost:5173/api/dev/mensajes`, donde se leen los enlaces. Repetirlo antes de activar invalida las invitaciones anteriores. Su prueba: `powershell -ExecutionPolicy Bypass -File .\tools\dev\Probar-Configuracion-Inicial.ps1`.

## 3. Escenarios de validación

Cada escenario enlaza el requerimiento que prueba. Los resultados esperados son los de `spec.md`.

> **Alcance de la entrega (enmienda 3)**: estos escenarios no incluyen lo diferido (autoservicio de recuperación del segundo factor, cambio de correo o celular, corrección de subdominio, corrección de DNI y nombres, identidad visual editable por el administrador de la institución y gestión de superadministradores). El escenario E6 completo queda diferido.

### E1. Registrar una institución (FR-001, FR-002, FR-006)

1. En `admin.mpv.localhost`, iniciar sesión como superadministrador y configurar su segundo factor (FR-043).
2. Registrar "I.E. Demo Los Andes", tipo pública, subdominio `losandes`, un color con contraste suficiente y como primer administrador solo nombres y correo.
3. **Esperado**: la institución queda activa; `losandes.mpv.localhost` muestra su nombre y su identidad visual; el primer administrador recibe una invitación en los mensajes falsos; el superadministrador no ve DNI ni celular de nadie.
4. Intentar registrar otra institución con `losandes`, o con `admin`, `www`, `api`, `app`, `mail`, `static`, `status` o `correo` (enmienda 27 del módulo 2). **Esperado**: rechazo por subdominio en uso o reservado.
5. Intentar un color con contraste insuficiente. **Esperado**: rechazo con `contraste_insuficiente`.

**Verificación de la historia 1 (T089, 26 de noviembre de 2026)**: los pasos 2 a 5 y sus resultados esperados se comprueban con `RegistroDeInstitucionTests`, `PrimerAdministradorTests` y `ConformidadConContratoTests` (API con PostgreSQL real) y, en la interfaz, con las pruebas de `PantallaDeRegistroDeInstitucion` (vista previa, disponibilidad del subdominio, contraste del color, logotipo y errores `subdominio_en_uso`, `subdominio_reservado` y `contraste_insuficiente`). Recorrido completo (T144 y T089, 26 de noviembre de 2026) a través de Vite, el Worker y la API sin superadministradores ni instituciones previas: activación del primer superadministrador y su segundo factor, registro de `losandes` (`201`, activa), identidad en `losandes` (`200`), la invitación del primer administrador en los mensajes falsos, la lista de la plataforma sin DNI, celular ni correos, `losandes` repetido (`409 subdominio_en_uso`), `admin`, `www`, `api`, `app`, `mail`, `static` y `status` (`422 subdominio_reservado`) y `#FFFFFF` (`422 contraste_insuficiente`): todo como se esperaba. Además, Chrome sin ventana mostró en `http://losandes.mpv.localhost:5173` el nombre y el acento de la institución.

**Pasos para recorrerlo en el navegador** (con el AppHost levantado y la base vacía, ver «Proxy de desarrollo»):

1. Abrir `http://admin.mpv.localhost:5173/api/dev/mensajes` y copiar el enlace `.../invitacion#token=...` del primer superadministrador (si la lista está vacía, ejecutar `tools/dev/Configuracion-Inicial.ps1`). Si el enlace no lleva el puerto `5173` (porque `Plataforma:Puerto` no estaba definido al generarlo), corregirlo en la barra de direcciones y abrirlo.
2. Escribir un DNI de prueba (por ejemplo `70000001`) y una contraseña de 12 caracteres o más. La plataforma no pide códigos ni celular en esta activación (enmienda 30 del módulo 2).
3. En la configuración del segundo factor, escanear el código QR o escribir la clave en una aplicación autenticadora, confirmar con su código de 6 dígitos y guardar los 10 códigos de recuperación (pantallas 15 y 16).
4. En la lista de instituciones pulsar «Registrar institución»: nombre «I.E. Demo Los Andes», tipo pública, subdominio `losandes` (al salir del campo debe decir «Disponible.»), color `#1F4E79`, y como primer administrador solo nombres y correo. Pulsar «Registrar e invitar». **Esperado**: «Institución registrada. Enviamos la invitación al primer administrador.»
5. Volver a «Registrar institución» y probar: `losandes` (debe decir que está en uso), `admin` o `www` (reservado) y el color `#ffffff` (aviso de contraste insuficiente y el formulario no se envía).
6. Abrir `http://losandes.mpv.localhost:5173`: debe mostrar el nombre y el color de la institución. Abrir `http://noexiste.mpv.localhost:5173`: «No encontramos esta institución» (E5, paso 1).

### E2. Registro del administrado hasta ver su casilla (FR-007 a FR-017, FR-039)

1. En `losandes.mpv.localhost`, completar los tres pasos del registro: datos, aceptaciones y contraseña, y verificación.
2. Dejar sin marcar una de las tres aceptaciones. **Esperado**: no se crea la cuenta e indica cuál falta.
3. Aceptar las tres, tomar el código del correo falso e ingresarlo (enmienda 30 del módulo 2: el celular de contacto es opcional y no se verifica).
4. **Esperado**: cuenta activa, casilla única creada y bandeja vacía con contadores en cero; el registro tomó 3 pasos (máximo permitido: 5).
5. Repetir con un código vencido o incorrecto. **Esperado**: rechazo, posibilidad de pedir un código nuevo del mismo canal sin repetir los datos.

### E3. DNI repetido y mismo DNI en dos instituciones (FR-010, FR-011, FR-038)

1. Intentar registrarse otra vez con el mismo DNI en `losandes`. **Esperado**: rechazo sin crear una segunda cuenta ni casilla ni exponer datos del titular.
2. Intentar registrar el mismo correo con otro DNI en `losandes`. **Esperado**: rechazo (`correo_no_disponible`).
3. Registrar el mismo DNI en `wari.mpv.localhost`. **Esperado**: cuenta y casilla independientes en `wari`, sin datos compartidos con `losandes`.

### E4. Aislamiento entre instituciones (FR-033, principio II)

1. Con una sesión de `losandes`, pedir recursos de `wari` por la API y por la interfaz (identificadores ajenos, listados, búsquedas).
2. **Esperado**: todo intento es rechazado o no devuelve datos, sin revelar si el dato existe.
3. Abrir `wari.mpv.localhost` con la sesión de `losandes`. **Esperado**: no hay sesión en `wari`.
4. Ejecutar las pruebas de aislamiento de la base de datos (sección 4). **Esperado**: con la variable de institución ausente o de otra institución, las consultas devuelven cero filas, aun sin filtros de EF Core.

**Verificación de la historia 3 (T104 a T107)**: los pasos 1 a 4 se comprueban con pruebas automáticas (API y PostgreSQL reales; requieren Docker):

| Comando (desde la raíz del repositorio) | Qué comprueba | Resultado |
|-----------------------------------------|---------------|-----------|
| `dotnet test tests/MesaPartes.Api.IntegrationTests -- --filter-class "*MatrizEntreInstituciones*"` (T104) | Cada operación del contrato que la API expone, con tres actores de A (anónimo, administrado, administrador) e identificadores de B: respuesta igual a la de un identificador inexistente y sin datos de B; listados y búsquedas con datos de B sin resultados | 4 pruebas correctas |
| `dotnet test tests/MesaPartes.Api.IntegrationTests -- --filter-class "*SesionEntreSubdominios*" --filter-class "*RlsCompleto*"` (T105) | Sesión de A sin acceso en B ni en la plataforma, cookie `__Host-` sin `Domain`, superadministrador sin acceso desde una institución, y por cada tabla con `institucion_id`: SQL directo, variable ausente, contexto de plataforma, escritura cruzada, `IgnoreQueryFilters` y grupo de conexiones | 9 pruebas correctas |
| `dotnet test tests/MesaPartes.Architecture.Tests -- --filter-class "*ReglasDeAislamiento*"` (T106) | Toda entidad con `institucion_id` tiene filtro de consulta y su `HabilitarRls*` en una migración | 16 pruebas correctas |
| `dotnet test tests/MesaPartes.Api.IntegrationTests -- --filter-namespace "MesaPartes.Api.IntegrationTests.Aislamiento"` | Todas las pruebas de aislamiento (T029, T049, T080, T105, T104) | 60 pruebas correctas |

La matriz se genera desde `contracts/openapi.yaml`: al implementar un endpoint nuevo con un parámetro de ruta que la prueba no conoce (por ejemplo `areaId`), la prueba falla hasta que se siembre su identificador de la institución B en `MatrizEntreInstitucionesTests`.

**Pasos para recorrerlo en el navegador** (con `losandes` y `wari` creadas como en E1, y un administrado registrado en `losandes` como en E2):

1. Con la sesión abierta en `http://losandes.mpv.localhost:5173/casilla`, abrir `http://losandes.mpv.localhost:5173/api/casilla`: muestra el JSON de la casilla (`200`).
2. En otra pestaña, abrir `http://wari.mpv.localhost:5173/casilla` y `http://wari.mpv.localhost:5173/api/casilla`: no hay sesión (la cookie `__Host-mpv_sesion` es de cada subdominio); la pantalla pide ingresar y la API responde `401`.
3. En las herramientas de desarrollo (Aplicación → Cookies) comprobar que la cookie `__Host-mpv_sesion` de `losandes` no tiene la columna *Domain* con valor (es solo del subdominio) y que `wari` no la tiene.
4. Abrir `http://wari.mpv.localhost:5173/ingresar` con el DNI y la contraseña del administrado de `losandes`: mensaje genérico de credenciales incorrectas (el mismo que con un DNI que no existe).

### E5. Subdominio inexistente y institución desactivada (FR-005)

1. Abrir `noexiste.mpv.localhost`. **Esperado**: mensaje de institución no encontrada, sin datos.
2. Desactivar `wari` desde la plataforma. **Esperado**: `wari.mpv.localhost` muestra aviso de institución no disponible; no permite iniciar sesión ni registrarse; las sesiones abiertas dejan de ser válidas.
3. Reactivar `wari`. **Esperado**: vuelve a estar accesible con sus datos intactos.

**Verificación de la historia 1 (T089)**: los tres pasos se comprueban con `ResolucionPorSubdominioTests` y `RegistroDeInstitucionTests` (subdominio inexistente `404`, institución desactivada `403` sin iniciar sesión ni registrarse, revocación de sesiones y reactivación con datos intactos) y, en la interfaz, con las pruebas de `InstitucionNoDisponible` (pantalla 12 para `institucion_no_encontrada`, `institucion_no_disponible` y fallo de conexión) y de `PantallaDeListaDeInstituciones` (desactivar y reactivar con confirmación). Recorrido completo por Vite, el Worker y la API (T144, T089): `noexiste` responde `404 institucion_no_encontrada`; al desactivar `wari` desde la plataforma (`204`) responde `403 institucion_no_disponible`, no permite iniciar sesión ni registrarse y `losandes` no se ve afectada; al reactivarla (`204`) vuelve a responder `200` con sus datos. La pantalla 12 de `noexiste` se vio en Chrome sin ventana.

**Pasos en el navegador** (continúan los de E1): (1) abrir `http://noexiste.mpv.localhost:5173` y comprobar la pantalla «No encontramos esta institución»; (2) en `http://admin.mpv.localhost:5173/plataforma`, registrar `wari` (tipo privada), pulsar «Desactivar» en su fila y confirmar («Institución desactivada.»); abrir `http://wari.mpv.localhost:5173`: «Esta institución no está disponible por ahora» y `http://wari.mpv.localhost:5173/ingresar` tampoco debe dejar ingresar; (3) pulsar «Reactivar» en su fila y confirmar: `wari` vuelve a mostrar su portada.

### E6. Corrección de subdominio (FR-042) — DIFERIDO

Diferido por la enmienda 3. En esta entrega el subdominio queda fijo tras el registro; se comprueba solo que no se puede registrar otro igual ni uno reservado (E1).

### E7. Inicio de sesión, bloqueo y segundo factor (FR-018 a FR-023)

1. Iniciar sesión con credenciales incorrectas hasta superar el límite. **Esperado**: bloqueo temporal con mensaje genérico.
2. Como administrado, activar el segundo factor con una aplicación autenticadora y guardar los códigos de recuperación. Cerrar sesión e ingresar con el código; repetir con un código de recuperación (queda invalidado).
3. Como personal invitado, activar la cuenta. **Esperado**: no se accede a ninguna función hasta configurar el segundo factor.
4. Como personal, o como administrado con segundo factor, que perdió su aplicación y sus códigos, pedir al administrador de la institución que le restablezca el segundo factor (al administrado lo localiza por su DNI con la búsqueda de administrados, y lo restablece ante su solicitud y con su referencia). **Esperado**: la persona configura el segundo factor de nuevo (el personal, en su siguiente inicio de sesión) y la acción queda en la auditoría. (La recuperación por autoservicio del administrado con espera de 24 horas está diferida.)

### E8. Recuperar y cambiar la contraseña (FR-019, FR-045)

1. Solicitar el enlace con un correo registrado y con uno inexistente. **Esperado**: la misma respuesta en ambos casos.
2. Crear una contraseña nueva con el enlace. **Esperado**: la anterior deja de funcionar y se cierran las sesiones abiertas.
3. Desde Mi cuenta, cambiar la contraseña con la actual correcta (y el código si el segundo factor está activo). **Esperado**: se cierran las demás sesiones y llega un aviso por correo; con una contraseña actual incorrecta no cambia nada.

### E9. Configuración de la institución (FR-027 a FR-031, FR-048)

1. Como administrador de la institución, crear un área, invitar a un responsable de área, definir el horario y registrar un día inhábil. **Esperado**: todo se guarda y es consultable; un horario con tramos superpuestos o un día inhábil con fecha pasada se rechaza.
2. Invitar como personal a una persona que ya tiene cuenta de administrado (mismo correo verificado). **Esperado**: solo puede activar la invitación autenticándose con esa cuenta (y su segundo factor si lo tiene); sin sesión, con la sesión de otra cuenta o con un correo distinto, la activación se rechaza (FR-048).
3. Una persona que ya es personal activa su casilla desde su cuenta. **Esperado**: se agrega el perfil de administrado a la misma cuenta, sin duplicarla.
4. (Diferido: identidad visual editable por el administrador, corrección de DNI y nombres y cambio de correo o celular. El superadministrador registra y edita el logotipo y el color desde la plataforma.)

**Verificación de la historia 5 (T118 a T127, 30 de noviembre de 2026)**: comandos desde la raíz del repositorio (con `--artifacts-path artifacts` para no chocar con el AppHost en ejecución):

| Comando | Qué comprueba | Resultado |
|---------|---------------|-----------|
| `dotnet test tests/MesaPartes.Domain.Tests --filter "FullyQualifiedName~Domain.Tests.Configuracion" --artifacts-path artifacts` (T118) | Tramos de horario sin solapamiento y con cierre posterior a la apertura, días inhábiles pasados con el reloj de `America/Lima`, reglas de rol y área | 53 pruebas correctas |
| `dotnet test tests/MesaPartes.Api.IntegrationTests --filter "FullyQualifiedName~IntegrationTests.Administracion" --artifacts-path artifacts` (T119, T120; requiere Docker) | Áreas, personal, baja con revocación de sesiones, permisos, activación de invitaciones para cuentas existentes, búsqueda de administrados por DNI en el cuerpo con límite, activar la casilla del personal, horario, días inhábiles y auditoría | 66 pruebas correctas, 1 min 32 s |
| `npm --prefix web test -- src/areas/institucion src/areas/comun src/api src/rutas` (T126, T158 a T160) | Panel de administración (pantallas 7, 23 a 29 y 33), pantalla 19 con el regreso automático, destino tras la sesión, token temporal y rutas | 29 archivos y 432 pruebas correctas |
| `dotnet test tests/MesaPartes.Api.IntegrationTests --filter "FullyQualifiedName~AreasYPersonalTests"` (T158; requiere Docker) | La lista de personal informa `segundoFactorActivo` sin datos sensibles, además de las pruebas de áreas y personal | 36 pruebas correctas |
| `npm --prefix web run typecheck` | Tipos de la interfaz | Sin errores |

**Pasos para recorrerlo en el navegador** (AppHost reiniciado por completo; `losandes` creada y con su administrador activo y con segundo factor; los correos se leen en `http://losandes.mpv.localhost:5173/api/dev/mensajes`; probar también a 390 px de ancho):

1. **Panel (E9.1)**: ingresar como administrador en `http://losandes.mpv.localhost:5173/ingresar`; se abre `/institucion` (Personal). En «Áreas» crear «Secretaría» (con 1 carácter el error aparece junto al campo). En «Personal» → «Invitar personal» invitar a un responsable de área con un correo nuevo; queda como INVITADO. En «Horario de atención» marcar de lunes a viernes de 07:30 a 13:30 y guardar; con un cierre anterior a la apertura se rechaza. En «Días inhábiles» registrar una fecha futura; una fecha pasada o repetida se rechaza.
2. **Invitación con cuenta existente (E9.2, pantalla 19)**: invitar con el correo verificado de un administrado ya registrado. Abrir el enlace sin sesión: pide iniciar sesión. Pulsar «Iniciar sesión» (el aviso anuncia que volverá a la activación) e ingresar con esa cuenta, con su segundo factor si lo tiene: **vuelve sola a `/invitacion` sin abrir el enlace otra vez** (T160) y «Activar perfil de personal» pide solo el token y lleva a configurar el segundo factor. En las herramientas del navegador (Aplicación → Almacenamiento) la clave `mpv.invitacion.pendiente` existe solo en *sessionStorage* mientras se espera, desaparece al activar el perfil y no hay nada en *localStorage* ni en la dirección. Con la sesión de otra cuenta: «Esta invitación no corresponde a la cuenta…» con «Cerrar sesión».
3. **Restablecer el segundo factor (E7.4, pantallas 25 y 29)**: en «Personal», «Restablecer segundo factor» de un miembro activo (referencia opcional y confirmación). Para un administrado, «Restablecer el segundo factor de un administrado»: buscar por su DNI, escribir la referencia, confirmar. En «Auditoría» aparecen ambas acciones.
4. **Auditoría (FR-036)**: filtrar por acción y fechas; la tabla no muestra DNI, correos ni celulares.
5. **Segundo factor en la lista (E9.5, T158)**: en «Personal» la columna «SEGUNDO FACTOR» muestra `ACTIVO` para quien lo tiene, `PENDIENTE DE CONFIGURAR` para una persona activa que aún no lo configuró y `SIN CONFIGURAR` para una invitada o de baja. Tras restablecer el segundo factor de una persona, su fila pasa a `PENDIENTE DE CONFIGURAR`. La respuesta de `GET /admin/personal` solo trae `segundoFactorActivo` (un booleano), nunca claves ni códigos.
6. **Cambiar rol o área (E9.6, T159, pantalla 33)**: en una persona activa que no es administrador, «Cambiar rol o área»: el botón «Guardar cambios» sigue deshabilitado sin marcar la confirmación y sin ningún cambio; con «Responsable de área» y «Sin área» el aviso pide elegir un área y no se envía nada; el selector de rol no ofrece administrador de la institución. Cambiar el rol: el mensaje dice que sus sesiones se cerraron (con otra ventana abierta con esa persona, su siguiente solicitud pide iniciar sesión); cambiar solo el área: sus sesiones siguen abiertas. En «Auditoría» aparecen `personal.modificado` y, si cambió el rol, `personal.rol_cambiado`.
7. **Dar de baja (E9.7, T159, pantalla 33)**: «Dar de baja» abre el diálogo con los avisos de cierre de sesiones, de historial conservado y de auditoría; sin marcar la confirmación el botón está deshabilitado. Tras confirmar la persona queda `DE BAJA`, ya no tiene acciones en la fila, no puede iniciar sesión como personal (si tenía casilla, entra como administrado) y en «Auditoría» aparece `personal.baja`.

### E10. Superadministradores (FR-040, FR-043, FR-044)

1. Intentar iniciar sesión como superadministrador desde `losandes.mpv.localhost`. **Esperado**: rechazo.
2. Con los dos superadministradores iniciales activos, intentar dejar la plataforma con menos de dos activos (por la configuración de datos). **Esperado**: la restricción lo rechaza. (La gestión de superadministradores por la interfaz y el restablecimiento entre ellos están diferidos.)
3. Restablecer el segundo factor del administrador de una institución con la referencia de solicitud. **Esperado**: solo se restablece el factor, el superadministrador no accede a datos de la institución y queda en la auditoría.

**Verificación de la historia 4 (T108 a T117, 30 de noviembre de 2026)**: los escenarios E7, E8 y E10 se comprueban con pruebas automáticas (API y PostgreSQL reales; requieren Docker). Comandos desde la raíz del repositorio:

| Comando | Qué comprueba | Resultado |
|---------|---------------|-----------|
| `dotnet test tests/MesaPartes.Application.Tests --filter "FullyQualifiedName~Application.Tests.Autenticacion\|FullyQualifiedName~Application.Tests.Cuenta\|FullyQualifiedName~Application.Tests.Mensajeria"` (T108, T111 a T114) | Bloqueo de 5 intentos durante 15 minutos (y su mensaje), vigencia de 30 minutos y forma del enlace de recuperación, uso único de los códigos de recuperación, obligatoriedad del segundo factor, reglas del restablecimiento (referencia, roles) y correos de la contraseña | 132 pruebas correctas |
| `dotnet test tests/MesaPartes.Api.IntegrationTests --filter "FullyQualifiedName~IntegrationTests.Autenticacion"` (T109, T110, T062, T063) | Escenarios 1 a 9, 14, 17 y 18 de la historia 4 por la API real: inicio de sesión y bloqueo, recuperación con respuesta idéntica exista o no el correo, enlace de un solo uso y de 30 minutos, cambio de contraseña con cierre de las demás sesiones, aviso y auditoría, `GET /cuenta` enmascarado, segundo factor (activar, desactivar, códigos de recuperación), restablecimientos por el administrador de la institución y por la plataforma (función `SECURITY DEFINER`, sin acceso a datos de la institución) y superadministrador solo desde `admin` | 84 pruebas correctas |
| `npm --prefix web test -- src/areas/comun/recuperacion src/areas/administrado/cuenta src/areas/plataforma/instituciones/RestablecerSegundoFactor.test.tsx` (T115, T116) | Pantallas 10, 20, 11 y 21 y el diálogo de la pantalla 22 | 4 archivos y 43 pruebas correctas |

El escenario 16 de la historia (mínimo de dos superadministradores) se comprueba solo en `MinimoDeSuperadministradoresTests` (T064). El paso 3 de E7 y el paso 4 (restablecimiento por el administrador de la institución, con su búsqueda de administrados) se recorren por la interfaz con las pantallas de personal y de administrados de T126 (ver la verificación de la historia 5); su comportamiento también queda comprobado por la API (`RestablecimientosTests`).

**Pasos para recorrerlo en el navegador** (con `losandes` creada y su primer administrador activado como en E1, un administrado registrado como en E2 y el AppHost levantado; los correos se leen en `http://losandes.mpv.localhost:5173/api/dev/mensajes`):

1. **Bloqueo (E7.1)**: en `http://losandes.mpv.localhost:5173/ingresar` escribir el DNI del administrado con una contraseña incorrecta 5 veces y una sexta con la correcta. **Esperado**: «Su cuenta está bloqueada por unos minutos…» con la orientación de esperar o recuperar la contraseña; el mismo mensaje de credenciales incorrectas se ve con un DNI que no existe.
2. **Recuperar la contraseña (E8.1 y E8.2)**: pulsar «¿Olvidó su contraseña?», escribir el correo del administrado y enviar; repetir con un correo que no existe. **Esperado**: la misma confirmación en ambos casos («Si el correo está registrado…»). Abrir en los mensajes el enlace `…/restablecer-contrasena#token=…` del correo del administrado: la pantalla «Cree su contraseña nueva» quita el token de la barra de direcciones; probar una contraseña corta (error) y luego una frase de 12 caracteres o más. **Esperado**: «Contraseña actualizada»; con la contraseña anterior no se ingresa (y el bloqueo del paso 1 desaparece), con la nueva sí. Abrir el mismo enlace otra vez: «El enlace ya no sirve» con la salida «Solicitar un enlace nuevo».
3. **Segundo factor (E7.2)**: con la sesión abierta, entrar a «Mi cuenta» (pestaña inferior): muestra los datos enmascarados y «No activada». Pulsar «Activar la verificación en dos pasos», escanear la clave, confirmar y guardar los 10 códigos. Cerrar sesión (Salir) e ingresar: pide el código; usar uno de recuperación (queda invalidado y se pide configurar de nuevo).
4. **Cambiar la contraseña (E8.3)**: en «Mi cuenta», sección «Cambiar la contraseña», con una contraseña actual incorrecta (error junto al campo), con el código incorrecto (error junto al código) y con todo correcto («Contraseña cambiada…»). Con otra ventana de la misma cuenta abierta, esa sesión queda cerrada y en los mensajes llega el aviso «Se cambió su contraseña».
5. **Restablecer el segundo factor del administrador (E10.3)**: en `http://admin.mpv.localhost:5173/plataforma` pulsar «Restablecer el segundo factor» en la fila de `losandes`, escribir una referencia (por ejemplo «Oficio 042-2026»), marcar la confirmación y confirmar. **Esperado**: el aviso de éxito; el administrador de `losandes` ya no tiene segundo factor y debe configurarlo en su siguiente inicio de sesión. Repetirlo de inmediato: mensaje de que no tiene el segundo factor activo. En una institución sin administrador (la que se registró sin activar su invitación): «No encontramos la institución o todavía no tiene administrador…».

## 4. Pruebas automatizadas

| Comando previsto | Qué verifica |
|------------------|--------------|
| `dotnet test --filter Category=Unit` | Reglas de Domain y Application |
| `dotnet test --filter Category=Integration` | Cada endpoint con PostgreSQL real (Testcontainers), cifrado, aislamiento con y sin filtros de EF Core, RLS |
| `dotnet test --filter Category=Architecture` | Reglas de capas con NetArchTest |
| `dotnet test --collect:"XPlat Code Coverage"` | Cobertura mínima de 90 % de líneas en cada grupo (Domain y Application; Infrastructure y Api) |
| `npx playwright test` (carpeta `e2e/`) | Flujos críticos de extremo a extremo y accesibilidad con axe |
| `k6 run load/humo.js` | Prueba de humo de rendimiento (inicio de sesión y registro); obligatoria en esta entrega (P019) |

### Comandos verificados de la historia 1 (T089)

Ejecutados desde la raíz del repositorio; todos en verde el 26 de noviembre de 2026:

| Comando | Resultado |
|---------|-----------|
| `dotnet test tests/MesaPartes.Domain.Tests --filter "FullyQualifiedName~Instituciones"` (T074) | 109 pruebas correctas |
| `dotnet test tests/MesaPartes.Api.IntegrationTests --filter "FullyQualifiedName~Instituciones\|FullyQualifiedName~ConformidadConContrato"` (T075, T076 y contrato; requiere Docker) | 101 pruebas correctas, unos 2 minutos |
| `npm --prefix web test` (pantallas de acceso, portada, institución no disponible, plataforma e invitación) | 19 archivos y 255 pruebas correctas |
| `npm --prefix web run typecheck` y `npm --prefix web run build` | Sin errores |
| `npm --prefix web run api:generar` | Regenera `web/src/api/esquema.d.ts` desde el contrato; ejecutarlo cada vez que cambie `openapi.yaml` |
| `npm --prefix web/worker test` y `npm --prefix web/worker run typecheck` (T084) | 15 pruebas correctas y sin errores |
| `npm --prefix web/worker exec -- wrangler dev --var BACKEND_URL:<dirección de la API> --var ORIGIN_SECRET:<Worker:SecretoOrigen>` | Sirve `web/dist` en el puerto 8787 con los encabezados de seguridad (verificado) y devuelve 502 si no hay backend (verificado); antes hay que compilar con `npm --prefix web run build`. El enrutamiento de `/api` hacia la API con subdominios `*.mpv.localhost` se verificó de extremo a extremo con el AppHost (T144) |
| `dotnet run --project src/MesaPartes.AppHost --launch-profile http` (T144) | Levanta PostgreSQL, Redis, la API, el Worker (8787) y Vite (5173); `http://{subdominio}.mpv.localhost:5173` llega a la API solo a través del Worker |

Antes de entregar el módulo: compilación sin errores, todas las pruebas en verde, cobertura de líneas ≥ 90 % en cada grupo, y los flujos críticos de Playwright en verde (flujo de calidad de la constitución).

## 5. Comprobaciones transversales

- **Sin datos personales en registros** (SC-007): revisar los registros y las trazas generados durante los escenarios; no debe aparecer ningún DNI, nombre, correo ni celular de prueba.
- **Cifrado** (FR-034): comprobar en la base de datos que las columnas de datos personales no contienen valores legibles.
- **Accesibilidad** (RNF-14): ejecutar axe sobre las 31 pantallas de [docs/prototipos/README.md](../../docs/prototipos/README.md) y verificar contraste WCAG 2.1 AA.
- **Cookies**: la cookie `__Host-mpv_sesion` es `HttpOnly`, `Secure`, `SameSite=Strict` y no tiene atributo `Domain`.
