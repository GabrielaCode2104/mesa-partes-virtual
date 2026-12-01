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
