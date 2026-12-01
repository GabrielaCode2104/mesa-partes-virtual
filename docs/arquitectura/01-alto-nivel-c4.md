# 1. Arquitectura de alto nivel (C4)

Fuentes: [plan.md](../../specs/001-instituciones-auth-casilla/plan.md), [research.md](../../specs/001-instituciones-auth-casilla/research.md) (R-01, R-03, R-05, R-08, R-09, R-10, R-13, R-17, R-23) y el código de `src/` y `web/`.

**Leyenda de estado**: los elementos sin marca están implementados en el código del repositorio. Los que llevan «(planificado)» están definidos en el plan, pero su implementación o su aprovisionamiento todavía no existe.

## 1.1 Diagrama de contexto (C4 nivel 1)

```mermaid
C4Context
    title Mesa de Partes Virtual - Contexto del sistema (módulo 1)

    Person(ciudadano, "Ciudadano (administrado)", "Se registra, activa su casilla electrónica e inicia sesión con segundo factor opcional")
    Person(personal, "Personal de la institución", "Mesa de partes, responsable de área, director y administrador de la institución. Segundo factor obligatorio")
    Person(superadmin, "Superadministrador", "Registra y gestiona instituciones. Segundo factor obligatorio")

    System(mpv, "Mesa de Partes Virtual", "Plataforma multiinstitucional: instituciones, autenticación y casilla electrónica")

    System_Ext(correo, "Servicio de correo (planificado)", "Resend. En desarrollo se usa el buzón de desarrollo")
    System_Ext(sms, "Servicio de SMS (planificado)", "Twilio en cuenta de prueba. En desarrollo se usa el buzón de desarrollo")
    System_Ext(keyvault, "Azure Key Vault (planificado)", "Clave maestra, semilla de plataforma y secretos. En desarrollo se usan User Secrets")
    System_Ext(r2, "Cloudflare R2 (planificado)", "Almacena los logotipos de las instituciones")
    System_Ext(cloudflare, "Cloudflare", "DNS comodín, certificado y Worker de borde")

    Rel(ciudadano, mpv, "Usa", "HTTPS, subdominio de su institución")
    Rel(personal, mpv, "Administra su institución", "HTTPS, subdominio de su institución")
    Rel(superadmin, mpv, "Gestiona la plataforma", "HTTPS, subdominio admin")
    Rel(mpv, correo, "Envía códigos y enlaces", "HTTPS")
    Rel(mpv, sms, "Envía códigos", "HTTPS")
    Rel(mpv, keyvault, "Envuelve y desenvuelve claves", "HTTPS, identidad administrada")
    Rel(mpv, r2, "Guarda y sirve logotipos", "API compatible con S3")
    Rel(cloudflare, mpv, "Entrega el tráfico", "HTTPS")
```

**Explicación.** El diagrama de contexto presenta a Mesa de Partes Virtual como un único sistema multiinstitucional y a las tres clases de personas que lo utilizan: el ciudadano o administrado, el personal de cada institución y el superadministrador de la plataforma. Cada persona accede por el subdominio de su institución (el superadministrador, por el subdominio reservado `admin`), de modo que la identidad de la institución queda determinada por la dirección y no por un dato que el cliente pueda elegir. El sistema depende de servicios externos que se consumen detrás de puertos: el correo y el SMS para entregar códigos y enlaces de un solo uso, Azure Key Vault para proteger las claves de cifrado, Cloudflare R2 para los logotipos y Cloudflare como capa de borde. Hoy el repositorio contiene los adaptadores falsos y el buzón de desarrollo para correo y SMS, y los adaptadores de Key Vault y de R2 están programados, pero los recursos reales de Azure, de Cloudflare y de los proveedores de mensajería aún no están aprovisionados (tareas T046, T088 y T099 a T102 de `tasks.md`).

## 1.2 Diagrama de contenedores (C4 nivel 2)

```mermaid
C4Container
    title Mesa de Partes Virtual - Contenedores (módulo 1)

    Person(usuario, "Ciudadano, personal o superadministrador", "Navegador en celular o escritorio")

    System_Boundary(mpv, "Mesa de Partes Virtual") {
        Container(spa, "Aplicación web (SPA)", "React, TypeScript, Vite", "Interfaz con los tokens de diseño RNF-14. Los activos estáticos los sirve el Worker")
        Container(worker, "Worker de Cloudflare", "TypeScript", "Atiende *.mesadepartesvirtual.win. Sirve la SPA y reenvía /api/* al backend con X-Forwarded-Host, secreto de origen y CF-Connecting-IP. Agrega CSP y Referrer-Policy")
        Container(api, "API", "ASP.NET Core 10, controladores", "Resuelve la institución por subdominio, autentica con sesión de servidor, aplica casos de uso y filtros globales de EF Core")
        Container(hangfire, "Servidor Hangfire", "Hangfire, mismo proceso que la API", "Envía la bandeja de salida con reintentos, barre mensajes pendientes y limpia registros y logotipos")
        ContainerDb(pg, "PostgreSQL con RLS", "PostgreSQL 18", "Datos, Identity y Hangfire en esquema propio. Roles separados y políticas RLS por institución")
        ContainerDb(redis, "Redis", "Redis, nivel L2 de HybridCache", "Caché distribuida de sesión, institución y subdominio. Nunca guarda datos personales ni claves")
    }

    System_Ext(r2, "Cloudflare R2 (planificado)", "Logotipos servidos desde static.mesadepartesvirtual.win")
    System_Ext(keyvault, "Azure Key Vault (planificado)", "Clave maestra (KEK), semilla de plataforma, secreto del Worker y credenciales")
    System_Ext(correo, "Resend, correo (planificado)", "Correo transaccional")
    System_Ext(sms, "Twilio, SMS (planificado)", "SMS en cuenta de prueba")

    Rel(usuario, worker, "Solicita páginas y llama a /api", "HTTPS")
    Rel(worker, spa, "Sirve los activos estáticos", "Cloudflare Workers Assets")
    Rel(worker, api, "Reenvía /api/* sin el prefijo", "HTTPS con X-Origin-Secret")
    Rel(api, pg, "Lee y escribe, con set_config de institución por conexión", "Npgsql, conexión directa")
    Rel(api, redis, "Consulta y llena la caché", "StackExchange.Redis, TLS")
    Rel(api, r2, "Sube y borra logotipos", "API compatible con S3")
    Rel(api, keyvault, "Envuelve y desenvuelve claves", "Identidad administrada")
    Rel(hangfire, pg, "Lee la bandeja de salida y guarda sus trabajos", "Npgsql, esquema hangfire")
    Rel(hangfire, correo, "Envía correos", "HTTPS")
    Rel(hangfire, sms, "Envía SMS", "HTTPS")
    Rel(api, hangfire, "Publica trabajos de envío", "En proceso")
```

**Explicación.** El diagrama de contenedores muestra que todo el tráfico del navegador entra por el Worker de Cloudflare, que sirve la aplicación de una sola página y reenvía las rutas `/api/*` al backend, de manera que la API vive en el mismo origen de cada institución (opción B de R-01). El Worker fija los encabezados de confianza (`X-Forwarded-Host`, `X-Origin-Secret` y `CF-Connecting-IP`), descarta los que envíe el visitante y agrega las cabeceras de seguridad. La API, implementada con ASP.NET Core 10, ejecuta los casos de uso y accede a PostgreSQL, donde el aislamiento entre instituciones se refuerza con políticas de seguridad por filas (RLS); Redis actúa como nivel distribuido de HybridCache y no almacena datos personales. El servidor de Hangfire se ejecuta en el mismo proceso de la API y entrega los mensajes pendientes de la bandeja de salida a los proveedores de correo y SMS. Key Vault y R2 aparecen como planificados porque sus recursos todavía no se han creado, aunque el código de sus adaptadores ya existe.

---

# Módulo 2 (planificado): trámites, pagos y expedientes

Fuentes: [plan.md](../../specs/002-tramites-pagos-derivacion/plan.md), [research.md](../../specs/002-tramites-pagos-derivacion/research.md) (R-201 a R-220) y [spec.md](../../specs/002-tramites-pagos-derivacion/spec.md). **Todo lo que se agrega en esta sección está planificado y no existe en el código**: el módulo 2 solo tiene especificación, plan y contrato. Los elementos del módulo 1 que ya existen conservan el estado descrito arriba.

## 1.3 Diagrama de contexto con el módulo 2 (C4 nivel 1)

```mermaid
C4Context
    title Mesa de Partes Virtual - Contexto del sistema (módulos 1 y 2, el módulo 2 está planificado)

    Person(admin, "Administrado (solicitante)", "Presenta trámites para sí mismo o en representación de un estudiante, paga, sigue su expediente y recibe la respuesta en su casilla")
    Person(personal, "Personal de la institución", "Mesa de partes, responsable de área, director y administrador de la institución")
    Person(superadmin, "Superadministrador", "Gestiona instituciones")

    System(mpv, "Mesa de Partes Virtual", "Catálogo TUPA, presentación de trámites, pago, hoja de ruta, firma electrónica simple, constancias y notificación en casilla (módulo 2 planificado)")

    System_Ext(mp, "Mercado Pago (planificado)", "Checkout Pro: página de pago, API de pagos y webhooks. Una cuenta por institución. En desarrollo: simulador")
    System_Ext(correo, "Servicio de correo (planificado)", "Resend. Avisos de notificación, observación y pago")
    System_Ext(sms, "Servicio de SMS (planificado)", "Twilio. Alertas requeridas por la Ley 31736")
    System_Ext(r2, "Cloudflare R2 (planificado)", "Logotipos (público) y documentos del expediente (bucket privado, cifrados)")
    System_Ext(keyvault, "Azure Key Vault (planificado)", "Clave maestra que protege las claves por institución")
    System_Ext(cloudflare, "Cloudflare", "DNS comodín, Worker de borde y túnel de la demostración")

    Rel(admin, mpv, "Presenta y sigue trámites", "HTTPS")
    Rel(admin, mp, "Paga en la página de Mercado Pago", "HTTPS, sin pasar datos de tarjeta por el sistema")
    Rel(personal, mpv, "Atiende expedientes, firma y notifica", "HTTPS")
    Rel(superadmin, mpv, "Gestiona la plataforma", "HTTPS, subdominio admin")
    Rel(mpv, mp, "Crea preferencias, consulta pagos y pide reembolsos", "HTTPS con el token de cada institución")
    Rel(mp, mpv, "Notifica pagos (webhook firmado)", "HTTPS, vía el Worker")
    Rel(mpv, correo, "Envía avisos", "HTTPS")
    Rel(mpv, sms, "Envía alertas", "HTTPS")
    Rel(mpv, r2, "Guarda y descarga documentos cifrados", "API compatible con S3")
    Rel(mpv, keyvault, "Envuelve y desenvuelve claves", "Identidad administrada")
    Rel(cloudflare, mpv, "Entrega el tráfico", "HTTPS")
```

**Explicación.** El módulo 2 agrega a Mercado Pago como sistema externo y lo relaciona en los dos sentidos: la plataforma le pide crear la preferencia de pago, consultar el pago y ordenar reembolsos usando el token de la institución, y Mercado Pago le notifica los pagos mediante un webhook firmado que entra por el mismo Worker de cada institución. El administrado paga directamente en la página de Mercado Pago, por lo que ningún dato de tarjeta pasa por el sistema. Los documentos del expediente se guardan cifrados en un bucket privado de R2, distinto del de logotipos. El correo y el SMS, que en el módulo 1 solo servían para verificar cuentas, pasan a entregar los avisos de las notificaciones, requisito de validez de la Ley 31736. Todo esto está planificado: el módulo 2 aún no tiene código.

## 1.4 Diagrama de contenedores con el módulo 2 (C4 nivel 2)

```mermaid
C4Container
    title Mesa de Partes Virtual - Contenedores (módulos 1 y 2, lo nuevo está planificado)

    Person(usuario, "Administrado, personal o superadministrador", "Navegador en celular o escritorio")

    System_Boundary(mpv, "Mesa de Partes Virtual") {
        Container(spa, "Aplicación web (SPA)", "React, TypeScript, Vite", "Pantallas 1 a 36 (módulo 1) y 37 a 60 del módulo 2 (planificadas): catálogo, presentación, pago, bandejas, hoja de ruta, firma y notificación")
        Container(worker, "Worker de Cloudflare", "TypeScript", "Sirve la SPA y reenvía /api/* al backend con X-Forwarded-Host y secreto de origen. También recibe el webhook de Mercado Pago de cada institución")
        Container(api, "API", "ASP.NET Core 10, controladores", "Módulo 1 y módulo 2 (planificado): casos de uso de trámites, presentación, pagos, expedientes y gestión. Filtro global de EF Core por institución")
        Container(hangfire, "Servidor Hangfire", "Hangfire, mismo proceso que la API", "Bandeja de salida. Barrido de expedientes (aviso del tercer día y archivo por falta de pago), recálculo de vencimientos, pagos pendientes y limpieza de borradores (planificado)")
        ContainerDb(pg, "PostgreSQL con RLS", "PostgreSQL 18", "Módulo 1 más 19 tablas del módulo 2 (planificado), todas con RLS por institución. Movimientos, firmas, constancias y eventos de pago de solo inserción")
        ContainerDb(redis, "Redis", "Redis, nivel L2 de HybridCache", "Sesión, institución, calendario y conteo de alertas. Nunca datos personales")
    }

    System_Ext(mp, "Mercado Pago (planificado)", "Preferencias, pagos, reembolsos y webhooks. Simulador local en Development")
    System_Ext(r2logo, "R2: logotipos (planificado)", "Público, static.mesadepartesvirtual.win")
    System_Ext(r2doc, "R2: documentos (planificado)", "Bucket privado; contenido cifrado con AES-256-GCM por la aplicación")
    System_Ext(keyvault, "Azure Key Vault (planificado)", "Clave maestra de los sobres")
    System_Ext(correo, "Resend y Twilio (planificado)", "Correo y SMS de avisos")

    Rel(usuario, worker, "Páginas y /api", "HTTPS")
    Rel(usuario, mp, "Paga en la página de Mercado Pago", "HTTPS")
    Rel(mp, worker, "Webhook firmado a la dirección de la institución", "HTTPS")
    Rel(worker, spa, "Sirve los activos estáticos", "Cloudflare Workers Assets")
    Rel(worker, api, "Reenvía /api/* incluido el webhook", "HTTPS con X-Origin-Secret")
    Rel(api, pg, "Lee y escribe con set_config de institución", "Npgsql, conexión directa")
    Rel(api, redis, "Caché", "StackExchange.Redis, TLS")
    Rel(api, mp, "Crea preferencias, consulta pagos, pide reembolsos", "HTTPS, token de la institución")
    Rel(api, r2doc, "Sube y descarga documentos cifrados", "API compatible con S3")
    Rel(api, r2logo, "Sube logotipos", "API compatible con S3")
    Rel(api, keyvault, "Envuelve y desenvuelve claves", "Identidad administrada")
    Rel(hangfire, pg, "Barridos y bandeja de salida", "Npgsql, esquema hangfire")
    Rel(hangfire, correo, "Avisos", "HTTPS")
```

**Explicación.** No aparece ningún contenedor nuevo: el módulo 2 crece dentro de los mismos contenedores del módulo 1 (SPA, Worker, API con Hangfire, PostgreSQL y Redis), lo que mantiene el monolito modular y evita nueva infraestructura. Lo que cambia es lo que hay dentro de ellos y lo que los rodea. La API suma los casos de uso de trámites, presentación, pagos y gestión de expedientes y habla con Mercado Pago por un cliente HTTP propio con el token de la institución, sin SDK. El webhook de Mercado Pago entra por el Worker igual que cualquier otra llamada, de modo que la institución se identifica por el `Host` y no por un dato que envíe el emisor, y el backend valida la firma con las credenciales de esa institución. Los documentos viajan cifrados a un bucket privado de R2 y solo se descargan a través de la API. Hangfire pasa de entregar mensajes a ejecutar además el barrido de expedientes, que se organiza por filas pendientes y no por un trabajo por expediente, porque con réplicas en cero los trabajos retrasados solo corren cuando vuelve el tráfico. Todo lo nuevo está planificado.
