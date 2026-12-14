# Despliegue de la API en Render (enmienda 24)

Fuentes: `specs/002-tramites-pagos-derivacion/spec.md` (sesión 2026-12-13, enmienda 24), `plan.md` («Plataforma de destino» y «Desviación aprobada»), `research.md` (R-227) y las tareas T449 a T457 de `tasks.md`. Correo y SMS: enmienda 25 (spec.md, sesión 2026-12-13; research.md, R-228) y T099 a T102 del módulo 1.

La API .NET corre como contenedor Docker en Render (plan gratuito para la entrega). PostgreSQL está en Neon, Redis en Upstash, y el frontend, el Worker, el DNS, la CDN y R2 en Cloudflare con `mesadepartesvirtual.win`. La arquitectura no cambia: solo cambia dónde corre el contenedor y de dónde sale la clave maestra.

```
navegador → Worker (*.mesadepartesvirtual.win) → https://<servicio>.onrender.com → Neon (TLS, conexión directa) y Upstash (TLS)
                                                                                 → R2 (logotipos y documentos)
```

## 1. Variables de entorno del servicio de Render

Ningún valor va en el repositorio ni en la imagen. En Render, cada variable marcada como **secreta** se carga en *Environment*. Las que no son secretas pueden ir en el mismo lugar. El doble guion bajo (`__`) es el separador de secciones de .NET: `Cifrado__ClaveMaestra` es `Cifrado:ClaveMaestra`.

| Variable | ¿Secreta? | Para qué sirve |
|----------|-----------|----------------|
| `ASPNETCORE_ENVIRONMENT` | No | Entorno de la aplicación. Valor `Production` (la imagen ya lo trae). |
| `ConnectionStrings__Aplicacion` | Sí | Cadena **directa** de Neon (sin `-pooler`) con el rol `mpv_app`, el de la API. Debe llevar `SSL Mode=VerifyFull` (T450). |
| `ConnectionStrings__Cifrado` | Sí | Cadena directa de Neon con el rol `mpv_cifrado`, el único que lee `claves_institucion`. Con `SSL Mode=VerifyFull`. |
| `ConnectionStrings__Hangfire` | Sí | Cadena directa de Neon con el rol `mpv_hangfire`, el de los trabajos en segundo plano. Con `SSL Mode=VerifyFull`. Sin ella no corren los trabajos. |
| `ConnectionStrings__Redis` | Sí | Redis de Upstash en el formato de StackExchange.Redis: `<host>:6379,password=<contraseña>,ssl=True,abortConnect=False`. Es el nivel distribuido de la caché. |
| `Cifrado__Proveedor` | No | Proveedor de la clave maestra. Valor `VariableDeEntorno` (T449). Sin este valor, la API exige Key Vault y no arranca. |
| `Cifrado__ClaveMaestra` | Sí | Clave maestra (KEK) de 256 bits en base64. Envuelve las claves de cada institución y deriva las claves de plataforma. **Si se pierde, se pierden todos los datos cifrados.** Ver la sección 2. |
| `Auditoria__ClaveHuella` | Sí | Clave HMAC de 256 bits en base64 con la que la auditoría guarda la huella del origen sin guardar la IP. Distinta de la clave maestra. |
| `Worker__SecretoOrigen` | Sí | Secreto compartido con el Worker. Sin él en `X-Origin-Secret`, la API responde `403`. Debe ser **igual** a `ORIGIN_SECRET` del Worker. |
| `Plataforma__DominioBase` | No | Dominio de la plataforma. Valor `mesadepartesvirtual.win`. La API rechaza los anfitriones que no son de este dominio. |
| `Logotipos__R2__Endpoint` | No | Punto de acceso S3 de R2: `https://<id-de-cuenta>.r2.cloudflarestorage.com`. |
| `Logotipos__R2__Bucket` | No | Bucket público de logotipos. Por defecto `mpv-logotipos`. |
| `Logotipos__R2__ClaveDeAcceso` | Sí | *Access Key ID* del token de R2 de logotipos. |
| `Logotipos__R2__ClaveSecreta` | Sí | *Secret Access Key* del token de R2 de logotipos. |
| `Documentos__R2__Endpoint` | No | El mismo punto de acceso S3 de R2. |
| `Documentos__R2__Bucket` | No | Bucket **privado** de documentos. Por defecto `mpv-documentos` (T253). |
| `Documentos__R2__ClaveDeAcceso` | Sí | *Access Key ID* del token de R2 de documentos. |
| `Documentos__R2__ClaveSecreta` | Sí | *Secret Access Key* del token de R2 de documentos. |
| `MercadoPago__Modo` | No | `Prueba` para la entrega, con credenciales de prueba de cada institución. `Produccion` para cobrar de verdad. `Simulado` no arranca fuera de Development y Testing. |
| `Mensajeria__Correo__Remitente` | No | Remitente de los correos, en el subdominio de envío verificado en Resend: `Mesa de Partes Virtual <no-responder@correo.mesadepartesvirtual.win>` (T101 del módulo 1, R-228, R-229). La API acepta el dominio de la plataforma o un subdominio suyo; otro dominio detiene el arranque. |
| `Mensajeria__Correo__Resend__ClaveDeApi` | Sí | Clave de API de Resend (`re_…`) con permiso solo de envío. |
| `Mensajeria__CanalSms` | No | Canal SMS (enmienda 30, R-232). `Apagado` (el valor por defecto, también si la variable no existe) o `Encendido`. Cualquier otro valor detiene el arranque, y el registro nombra la variable sin mostrar el valor. Lo que cambia con cada valor está en «Canal SMS», más abajo. |
| `Mensajeria__Sms__Twilio__CuentaSid` | Sí | Solo con `Mensajeria__CanalSms = Encendido`. *Account SID* de Twilio, empieza con `AC` (T100 del módulo 1, R-228). |
| `Mensajeria__Sms__Twilio__ClaveDeApiSid` | Sí | Solo con el canal encendido. SID de la clave de API de Twilio, empieza con `SK`. Es el usuario de la autenticación. |
| `Mensajeria__Sms__Twilio__SecretoDeApi` | Sí | Solo con el canal encendido. Secreto de esa clave de API. Twilio lo muestra una sola vez. |
| `Mensajeria__Sms__Twilio__ServicioDeMensajeriaSid` | No | Solo con el canal encendido. SID del *Messaging Service*, empieza con `MG`. Elige el remitente de los SMS. Solo con una cuenta de pago: **déjela sin cargar** si usa `Mensajeria__Sms__Twilio__NumeroRemitente`. |
| `Mensajeria__Sms__Twilio__NumeroRemitente` | No | Solo con el canal encendido. Número de Twilio que envía los SMS (parámetro `From`), en E.164: `+`, el código del país y el número, sin espacios (T460, R-229). Es la opción de la cuenta de prueba, que no permite crear *Messaging Services*. **Cargue exactamente una** de esta variable o `Mensajeria__Sms__Twilio__ServicioDeMensajeriaSid`. |

#### Canal SMS

- **`Apagado` (por defecto).** La API arranca sin ninguna variable `Mensajeria__Sms__Twilio__*` y no las lee. Si ya están cargadas en Render, puede borrarlas o dejarlas. El registro y la activación de invitaciones piden solo el código del correo, para todos. No se envía ningún SMS: los avisos de observación, de respuesta y de notificación van solo por correo, y `GET /institucion/actual` responde `avisosPorSms = false`, así que los textos para el administrado no mencionan el SMS (FR-287). Los límites de intentos, el vencimiento de 10 minutos y los reenvíos del código no cambian.
- **`Encendido`.** Las variables de Twilio vuelven a ser obligatorias, con las mismas reglas de antes (abajo). Los avisos salen por correo y por SMS, pero el SMS va solo a un celular **verificado**. Desde la enmienda 30 el celular de contacto del administrado no se verifica, así que, hasta que se implemente la verificación del celular descrita en R-232, encender el canal no envía SMS a las cuentas nuevas. El registro y la activación siguen pidiendo solo el código del correo.

`Mensajeria__AvisosPorSms` ya no existe: la reemplazó `Mensajeria__CanalSms`. Si el servicio la tiene, bórrela. La API no la lee.

No se cargan en Render:

- `PORT`: la fija Render (10000) y la API la lee sola (T451).
- `ConnectionStrings__Migrador`: solo se usa en el equipo de la persona responsable para `--migrar` (sección 3).
- `Plataforma__SuperadministradoresIniciales`: solo va en el archivo de credenciales de la configuración inicial, en el equipo de la persona responsable (sección 5).
- `Cifrado__ClaveMaestraLocal`: es la de desarrollo y fuera de desarrollo se rechaza.
- `Mensajeria__UsarAdaptadoresFalsos`: los adaptadores falsos solo existen en Development y Testing. Con `true` en Render la API no arranca (enmienda 25, R-228). Si el servicio ya la tiene, bórrela.

Si falta una variable de Resend, o de Twilio con el canal SMS encendido, o un SID no empieza con el prefijo que le corresponde, la API no arranca y el registro del despliegue nombra la variable, nunca su valor. Lo mismo pasa si el remitente de Twilio no está en exactamente una de sus dos variables (ninguna o las dos cargadas) o si el número no está en E.164 (enmienda 26, R-229).

Secretos del Worker de Cloudflare:

| Nombre | ¿Secreto? | Para qué sirve |
|--------|-----------|----------------|
| `ORIGIN_SECRET` | Sí, con `wrangler secret put ORIGIN_SECRET` | El mismo valor que `Worker__SecretoOrigen`. |
| `BACKEND_URL` | No | `https://<servicio>.onrender.com`. Se pasa al desplegar con `--var`, porque `wrangler.toml` lo deja vacío. |

## 2. Cómo generar la clave maestra en su equipo

Use PowerShell en su propio equipo. El valor va directo al portapapeles, sin mostrarse en la pantalla ni quedar en el historial:

```powershell
$b = New-Object byte[] 32
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
[Convert]::ToBase64String($b) | Set-Clipboard
[Array]::Clear($b, 0, $b.Length)
```

1. Pegue el valor en su gestor de contraseñas, en una entrada «Mesa de Partes – clave maestra de producción». Esa es la copia de respaldo: sin ella, los datos cifrados no se pueden recuperar.
2. Pegue el valor en Render, en la variable secreta `Cifrado__ClaveMaestra`.
3. Vacíe el portapapeles con `Set-Clipboard -Value ' '`.
4. Repita los mismos pasos, con un valor nuevo cada vez, para `Auditoria__ClaveHuella` y para el secreto del Worker (`Worker__SecretoOrigen` en Render y `ORIGIN_SECRET` en Cloudflare, con el mismo valor en los dos).

No reutilice ninguna clave de desarrollo, no la escriba en un archivo del repositorio y no la pegue en un chat. Active el segundo factor en su cuenta de Render, porque quien administra el servicio puede leer las variables.

## 3. Migraciones: primero migrar, después desplegar

La API no migra al arrancar. Antes de desplegar una versión con migraciones nuevas, aplíquelas desde su equipo con el rol `mpv_migrador`:

```powershell
$env:ConnectionStrings__Migrador = '<cadena directa de Neon con mpv_migrador y SSL Mode=VerifyFull>'
dotnet run --project src/MesaPartes.Api --no-launch-profile -- --migrar
Remove-Item Env:ConnectionStrings__Migrador
```

El comando responde «N migraciones aplicadas…» o «no hay migraciones pendientes» y termina con 0. Si falla, termina con 1 y no muestra la contraseña. Para no escribir la cadena en la terminal, puede tomarla de los secretos de las pruebas de la nube, donde la guardó T039:

```powershell
$linea = (dotnet user-secrets list --project tests/MesaPartes.Api.IntegrationTests | Select-String '^Neon:Directo:Migrador = ').Line
$env:ConnectionStrings__Migrador = (($linea -split ' = ', 2)[1] -replace 'Database=[^;]+', 'Database=mesapartes_entrega') -replace 'SSL Mode=[^;]+', 'SSL Mode=VerifyFull'
Remove-Variable linea
```

Así la cadena apunta a la base de la entrega (sección 4, Neon) y valida el certificado de Neon.

La versión con la enmienda 27 trae la migración `SubdominioCorreoReservado` (T463), que reserva el subdominio `correo`. Aplíquela con `--migrar` antes de que Render despliegue esa versión. La salida debe decir «1 migraciones aplicadas con mpv_migrador: 20261214003538_SubdominioCorreoReservado.».

La versión con la enmienda 30 trae la migración `CelularOpcional` (T471), que solo quita el `NOT NULL` de `usuarios.celular` para que el celular de contacto sea opcional. No borra ni cambia datos. Aplíquela con `--migrar` antes de que Render despliegue esa versión, porque la API nueva guarda cuentas sin celular. La salida debe nombrar `20261214050233_CelularOpcional`.

La versión con la enmienda 31 trae la migración `TextosLegalesSinCelular` (T479), que corrige en su lugar los tres textos legales provisionales de la versión 1 para que no mencionen el celular como medio de verificación o de aviso. Solo cambia el contenido y la huella de esos tres textos, y las aceptaciones ya registradas siguen válidas. La API no puede escribir esa tabla, así que aplíquela con `--migrar` (usa el rol migrador). La salida debe nombrar `20261214115659_TextosLegalesSinCelular`.

## 4. Pasos en los paneles

### Neon

1. Abra el proyecto de T039 (`mesa-partes-pruebas`, AWS US East 1). En *Databases*, cree la base `mesapartes_entrega` con el propietario de siempre. Los roles `mpv_*` ya existen en la rama, así que no se crean de nuevo ni se cambian sus contraseñas.
2. Aplique `roles.sql` sobre la base nueva con el propietario, desde la raíz del repositorio y sin usar el editor SQL de Neon (P032). Los permisos y privilegios por defecto son de cada base:
   `docker run -it --rm -v "${PWD}/src/MesaPartes.Infrastructure/Persistencia/Scripts:/scripts:ro" postgres:18 psql "host=<host-directo> dbname=mesapartes_entrega user=<propietario> sslmode=verify-full sslrootcert=system"` y dentro `\i /scripts/roles.sql` y `\q`.
3. Arme las cuatro cadenas **directas** (sin `-pooler`) con `Database=mesapartes_entrega` y `SSL Mode=VerifyFull`: `mpv_app`, `mpv_cifrado` y `mpv_hangfire` para Render, y `mpv_migrador` solo para su equipo.
4. Migre con `--migrar` (sección 3).
5. Opcional: vuelva a correr las pruebas de la categoría `Cloud` contra Neon para comprobar RLS con las tablas del módulo 2 (`tasks.md` del módulo 1, T040).

### Upstash

1. Use la base `mesa-partes-cache` de T057 (AWS US East 1, TLS activado).
2. Arme `ConnectionStrings__Redis` en el formato de la sección 1. El script `tools/upstash/Configurar-RedisDeUpstash.ps1` ya la dejó en ese formato en los secretos de las pruebas.

### Cloudflare (R2)

1. En R2, cree el bucket público `mpv-logotipos` con el dominio `static.mesadepartesvirtual.win` (T088) y el bucket **privado** `mpv-documentos`, sin dominio público (T253).
2. Cree un token de API de R2 para cada bucket, con lectura y escritura solo sobre ese bucket, y anote el *Access Key ID*, el *Secret Access Key* y el punto de acceso S3.

### Resend (correo)

La API envía los correos con la API de Resend, desde el remitente de `Mensajeria__Correo__Remitente`. Un fallo de Resend deja el aviso como fallido y la bandeja de salida lo reintenta (R-08).

1. Cree la cuenta en resend.com (plan gratuito) y, en *Domains* → *Add Domain*, agregue el subdominio de envío `correo.mesadepartesvirtual.win` (enmienda 26, R-229). Es el dominio verificado; el dominio base no se agrega.
2. En Cloudflare, *DNS* de `mesadepartesvirtual.win`, cree los registros que indica Resend para `correo.mesadepartesvirtual.win` (el TXT de DKIM, y el MX y el TXT de SPF), **sin proxy** (nube gris). Vuelva a Resend y espere a que el dominio quede *Verified*. Hasta entonces Resend rechaza los envíos con `403`.
3. Fije `Mensajeria__Correo__Remitente = Mesa de Partes Virtual <no-responder@correo.mesadepartesvirtual.win>`. Un remitente del dominio base (`no-responder@mesadepartesvirtual.win`) pasa la validación de la API, pero Resend lo rechaza con `403` porque ese dominio no está verificado.
4. *API Keys* → *Create API Key*, con permiso *Sending access* y limitada al dominio `correo.mesadepartesvirtual.win`. Pegue la clave directo en `Mensajeria__Correo__Resend__ClaveDeApi`, como secreta. Se muestra una sola vez: no la copie a otro lugar.
5. Revise los topes diario y mensual del plan gratuito. Un envío por encima del tope recibe `429` y se reintenta.

### Twilio (SMS)

**Solo para encender el canal SMS en el futuro.** Con `Mensajeria__CanalSms = Apagado`, el valor de la entrega, salte esta sección. La cuenta de prueba de Twilio rechaza los SMS con texto propio (código de error 572006), así que el canal necesita una cuenta de pago. Para encenderlo:

1. Cumpla los pasos de abajo con una cuenta de pago y cargue las variables `Mensajeria__Sms__Twilio__*`.
2. Implemente antes la verificación del celular descrita en R-232: sin ella ninguna cuenta nueva tiene un celular verificado y no se envía ningún SMS.
3. Fije `Mensajeria__CanalSms = Encendido` y vuelva a desplegar. El registro del arranque nombra cualquier variable de Twilio que falte.

La API envía cada SMS a `+51` seguido de los 9 dígitos del celular, desde el número de Twilio (`From`) o por medio de un *Messaging Service*, según cuál de las dos variables esté cargada (enmienda 26, R-229). Un fallo de Twilio deja el aviso como fallido y la bandeja de salida lo reintenta (R-08).

1. Cree la cuenta en twilio.com y verifique su correo y su celular. En la consola, anote el *Account SID* (`AC…`) en `Mensajeria__Sms__Twilio__CuentaSid` de Render.
2. **Revise las restricciones de la cuenta de prueba antes de la demostración.** La guía de Twilio dice que una cuenta de prueba solo envía a números verificados (hasta 5), solo al país del registro, y que puede no permitir textos libres. Si el panel lo confirma, los avisos por SMS no llegan: use *Upgrade* para pasar a una cuenta de pago (R-228). Con la cuenta de prueba, verifique en *Phone Numbers* → *Verified Caller IDs* los celulares de la demostración.
3. *Messaging* → *Settings* → *Geo permissions*: habilite Perú.
4. Consiga un remitente para Perú: un número de Twilio que envíe SMS a Perú o, si la guía de Perú lo permite para su cuenta, un remitente alfanumérico. Revise la tarifa por SMS a Perú.
5. Cargue el remitente en **una sola** de estas variables:
   - **Cuenta de prueba.** Rechaza los SMS con texto propio (error 572006), así que no sirve para encender el canal. La cuenta de prueba no permite crear *Messaging Services* (pide *Upgrade*). Copie el número de Twilio de *Phone Numbers* → *Manage* → *Active numbers* en `Mensajeria__Sms__Twilio__NumeroRemitente`, en E.164 y sin espacios (por ejemplo `+1` y los 10 dígitos de un número de Estados Unidos). Ya se comprobó que un SMS de prueba desde ese número llega a un celular de Perú. No cargue `Mensajeria__Sms__Twilio__ServicioDeMensajeriaSid`.
   - **Cuenta de pago.** *Messaging* → *Services* → *Create Messaging Service* (por ejemplo «Mesa de Partes Virtual»), agregue el remitente del paso 4 a su *Sender Pool* y anote el SID (`MG…`) en `Mensajeria__Sms__Twilio__ServicioDeMensajeriaSid`. Después borre `Mensajeria__Sms__Twilio__NumeroRemitente`: con las dos cargadas la API no arranca.
6. *Account* → *API keys & tokens* → *Create API key*, de tipo *Standard*. Pegue el SID (`SK…`) en `Mensajeria__Sms__Twilio__ClaveDeApiSid` y el *Secret* directo en `Mensajeria__Sms__Twilio__SecretoDeApi`, las dos como secretas. El secreto se muestra una sola vez: no lo copie a otro lugar. La API no usa el *Auth Token* de la cuenta.
7. Fije `Mensajeria__CanalSms = Encendido` (reemplaza a `Mensajeria__AvisosPorSms`, que ya no existe).

### Render

1. *New* → *Web Service* → conecte el repositorio de GitHub y elija la rama que se va a desplegar.
2. *Language*: Docker. *Dockerfile Path*: `./src/MesaPartes.Api/Dockerfile`. *Docker Build Context Directory*: `.` (la raíz).
3. *Region*: Virginia (US East), cerca de Neon y Upstash. *Instance Type*: Free para la entrega.
4. *Health Check Path*: `/alive`.
5. *Environment*: cargue las variables de la sección 1, con las secretas marcadas como tales.
6. Cree el servicio y espere a que el despliegue termine con la comprobación de salud en verde. Anote la dirección `https://<servicio>.onrender.com`.
7. Compruebe que `https://<servicio>.onrender.com/alive` responde `Healthy` y que cualquier otra ruta responde `403` sin el secreto.

### Cloudflare (Worker y DNS)

1. Compruebe que el DNS de `mesadepartesvirtual.win` tiene el comodín `*` y el certificado comodín activo (T088).
2. Desde `web/`, construya la aplicación (`npm run build`). Desde `web/worker/`, registre el secreto con `npx wrangler secret put ORIGIN_SECRET` (pegue el mismo valor de `Worker__SecretoOrigen`) y despliegue con `npx wrangler deploy --var BACKEND_URL:https://<servicio>.onrender.com`.
3. `wrangler.toml` no declara rutas. En el panel, *Workers & Pages* → `mesa-partes-virtual` → *Settings* → *Domains & Routes*, agregue la ruta `*.mesadepartesvirtual.win/*` de la zona `mesadepartesvirtual.win`.
4. **Convivencia con el laboratorio de la raíz (P160).** El dominio raíz y `www.mesadepartesvirtual.win` alojan un laboratorio anterior en Somee que debe seguir funcionando. La ruta comodín no coincide con el dominio raíz, pero sí con `www` y `static`. En *Websites* → `mesadepartesvirtual.win` → *Workers Routes*, agregue `www.mesadepartesvirtual.win/*` y `static.mesadepartesvirtual.win/*` con *Worker: None*. Cloudflare aplica la ruta más específica, así que el laboratorio y los logotipos de R2 no pasan por el Worker.
5. En el dominio personalizado `static.mesadepartesvirtual.win` del bucket `mpv-logotipos` (R2 → *Settings* → *Custom Domains*), fije *Minimum TLS* en 1.2.
6. `wrangler.toml` fija `workers_dev = false` y `preview_urls = false` (T462): el Worker solo responde por el dominio propio. Al desplegar con esa configuración, la dirección `mesa-partes-virtual.<cuenta>.workers.dev` y las de vista previa dejan de responder. Si el Worker se desplegó antes de este cambio, vuelva a desplegarlo con el comando del paso 2 y compruebe en *Settings* → *Domains & Routes* que `workers.dev` y *Preview URLs* figuran desactivados.
7. Compruebe `https://<subdominio-de-una-institucion>.mesadepartesvirtual.win/api/institucion/actual`: debe responder la institución, o `404 institucion_no_encontrada` si todavía no hay ninguna.

## 5. Configuración inicial de los superadministradores (enmienda 27)

Los dos primeros superadministradores no se crean con un endpoint ni con una semilla: el comando de un solo uso `--configuracion-inicial` (T065, R-19) crea sus invitaciones. Render gratuito no tiene consola, así que el comando se ejecuta una sola vez desde su equipo con `tools/produccion/Configuracion-Inicial-Produccion.ps1` (T464, research.md R-227). El script arranca la API en `Production` con las mismas variables del servicio de Render, crea las invitaciones en la base de Neon y encola los correos. Los envía el servidor de trabajos del servicio de Render.

### Formato de `Plataforma__SuperadministradoresIniciales`

```
Plataforma__SuperadministradoresIniciales=Nombres Apellidos <persona1@dominio.pe>,Nombres Apellidos <persona2@dominio.pe>
```

- Exactamente **dos** entradas separadas por **una coma**, con correos distintos. Con una, tres o dos correos iguales, el comando no crea nada (`configuracion_invalida`).
- Cada entrada es `Nombres Apellidos <correo>` o solo el correo. Sin nombre, la invitación dice «Superadministrador».
- El nombre no puede tener comas ni los signos `<` y `>`. Puede tener tildes y eñes: guarde el archivo en UTF-8.
- Sin comillas alrededor del valor.

### Archivo de credenciales

Una variable por línea, `NOMBRE=valor`, con el nombre como en Render (con `__`). Se ignoran las líneas vacías y las que empiezan con `#`. El valor es todo lo que sigue al primer `=`, sin comillas. El script se niega a correr si:

- el archivo está **dentro del repositorio** (para que nunca entre en un commit);
- una línea no tiene `=`, tiene un nombre inválido, repite un nombre o no tiene valor (una variable vacía cuenta como configurada, así que quite la línea en lugar de dejarla vacía);
- falta `Plataforma__SuperadministradoresIniciales`.

Los mensajes nombran el número de línea, nunca el valor.

### Pasos

1. Compruebe que la base ya está migrada (sección 3) y que Render despliega la misma versión que tiene en su equipo.
2. Cree una carpeta fuera del repositorio y el archivo, por ejemplo:
   `New-Item -ItemType Directory -Force "$env:USERPROFILE\mpv-produccion"` y `notepad "$env:USERPROFILE\mpv-produccion\credenciales.env"`.
3. En el panel de Render, *Environment* del servicio, copie cada variable cargada (sección 1) como una línea `NOMBRE=valor`. Copie solo las que tienen valor en Render. `ASPNETCORE_ENVIRONMENT` puede faltar: el script fija `Production`.
4. Agregue la línea `Plataforma__SuperadministradoresIniciales=…` con el formato de arriba y guarde el archivo en UTF-8.
5. Despierte el servicio de Render: abra `https://<servicio>.onrender.com/alive` hasta que responda `Healthy`. Si el servicio está apagado, los correos se envían cuando vuelva a arrancar.
6. Desde la raíz del repositorio, ejecute:
   `powershell -ExecutionPolicy Bypass -File .\tools\produccion\Configuracion-Inicial-Produccion.ps1 -ArchivoDeCredenciales "$env:USERPROFILE\mpv-produccion\credenciales.env"`
   Debe mostrar «Invitaciones de los superadministradores iniciales creadas y enviadas a sus correos.» y terminar con 0. Otros resultados:
   - `No se creó nada: superadministradores_existentes…`: ya existe un superadministrador. No hay que repetir el comando.
   - `No se creó nada: configuracion_invalida…`: revise el formato de `Plataforma__SuperadministradoresIniciales`.
   - `Unhandled exception. System.InvalidOperationException: Falta la configuración …`: falta esa variable en el archivo (el mensaje nombra la configuración, nunca su valor).
7. Borre el archivo: `Remove-Item "$env:USERPROFILE\mpv-produccion\credenciales.env"`. Tiene la clave maestra y las cadenas de la base.
8. Cada persona recibe un correo de `no-responder@correo.mesadepartesvirtual.win` con el enlace `https://admin.mesadepartesvirtual.win/invitacion#token=…`. Lo abre, completa su DNI y su contraseña (sin celular, enmienda 30), y configura el segundo factor, que es obligatorio. Si un correo no llega, revise los registros de Resend y de Render.
9. Si repite el comando antes de que alguien active su invitación, las invitaciones anteriores dejan de valer.

Con un superadministrador activo, la primera institución se registra desde `https://admin.mesadepartesvirtual.win`, en «Registrar institución» (FR-001 y FR-002). El subdominio no puede ser `www`, `api`, `admin`, `app`, `mail`, `static`, `status` ni `correo`. No hace falta tocar el DNS: el comodín y la ruta del Worker ya cubren `https://<subdominio>.mesadepartesvirtual.win`.

## 6. Límites conocidos

- El plan gratuito apaga el servicio tras 15 minutos sin solicitudes. La primera solicitud siguiente tarda mientras arranca. Los trabajos programados (barrido de expedientes, reintentos de envíos) corren al volver el tráfico. La instancia de pago no se apaga.
- Render gratuito no limita el ingreso por IP. La única barrera de `onrender.com` es el secreto de origen.
- El estado de un aviso dice que el proveedor aceptó el mensaje, no que llegó al teléfono o al buzón: los avisos de entrega de Twilio y los rebotes de Resend no se procesan (R-228).
- Volver a Azure exige reenvolver las claves de las instituciones con la KEK de Key Vault (research.md, R-227).
