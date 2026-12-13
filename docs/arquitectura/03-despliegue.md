# 3. Despliegue

> **Enmienda 24 (P156, 2026-12-13)**: la cuenta de Azure está bloqueada por facturación. Para la entrega, la API corre en **Render** y la clave maestra y los demás secretos van en variables de entorno secretas de Render (sección 3.3 y [despliegue-render.md](../despliegue-render.md)). Las secciones 3.1 y 3.2 describen el plan original con Azure, que se conserva porque la API puede volver allí.

Fuentes: [plan.md](../../specs/001-instituciones-auth-casilla/plan.md) («Plataforma de destino»), [research.md](../../specs/001-instituciones-auth-casilla/research.md) (R-01, R-14, R-17 y R-23) y las tareas T040, T046, T058, T088, T137 y T138 de `tasks.md`.

**Estado de cada elemento**

| Elemento | Estado |
|----------|--------|
| Neon (PostgreSQL 18, AWS US East 1) | Aprovisionado y probado (T040) |
| Upstash (Redis, AWS US East 1) | Aprovisionado y probado (T058) |
| Worker de Cloudflare (código) | Implementado (T084); sin desplegar |
| Cloudflare: dominio, DNS, certificado comodín y bucket de R2 | Planificado (T088, manual) |
| Azure Container Apps (API con Hangfire) | Planificado (T137 y T138) |
| Azure Key Vault y su identidad administrada | Planificado (T046, manual; adaptador ya programado) |
| Resend (correo) y Twilio (SMS) | Planificado (T099 a T102, fase de despliegue) |
| Flujo de despliegue en GitHub Actions | Planificado (T137); hoy solo existen `ci.yml` y `codeql.yml` |

```mermaid
flowchart LR
    NAV["Navegador<br/>institucion.mesadepartesvirtual.win"]

    subgraph CF["Cloudflare"]
        direction TB
        DNS["DNS y certificado comodín<br/>*.mesadepartesvirtual.win (planificado)"]
        WK["Worker + activos estáticos de la SPA<br/>ruta comodín *.mesadepartesvirtual.win<br/>(codigo implementado, despliegue planificado)"]
        R2[("R2<br/>logotipos, static.mesadepartesvirtual.win<br/>(planificado)")]
    end

    subgraph AZ["Azure - East US 2"]
        direction TB
        ACA["Container Apps<br/>API + servidor Hangfire<br/>réplicas mínimas = 0, sin estado<br/>ingreso restringido al Worker<br/>(planificado)"]
        KV["Key Vault<br/>KEK, semilla de plataforma,<br/>secreto del Worker, credenciales<br/>(planificado)"]
        MI["Identidad administrada<br/>(planificado)"]
    end

    subgraph NEON["Neon - AWS US East 1"]
        PG[("PostgreSQL 18 con RLS<br/>roles mpv_migrador, mpv_app,<br/>mpv_hangfire y mpv_cifrado<br/>conexión directa, sin pooler")]
    end

    subgraph UPS["Upstash - AWS US East 1"]
        RD[("Redis, plan Free<br/>TLS, nivel L2 de HybridCache")]
    end

    subgraph PROV["Proveedores de mensajería (planificado)"]
        direction TB
        RS["Resend<br/>correo"]
        TW["Twilio<br/>SMS, cuenta de prueba"]
    end

    GH["GitHub Actions<br/>CI hoy, despliegue planificado"]

    NAV -->|HTTPS| DNS
    DNS --> WK
    WK -->|"/api/* con X-Origin-Secret"| ACA
    NAV -->|"logotipos"| R2
    ACA --> MI
    MI --> KV
    ACA -->|"TLS, conexión directa"| PG
    ACA -->|"TLS"| RD
    ACA -->|"API compatible con S3"| R2
    ACA --> RS
    ACA --> TW
    GH -.->|"imagen del contenedor"| ACA
    GH -.->|"despliegue del Worker"| WK

    classDef implementado fill:#e6f2e6,stroke:#2f4a3a,color:#1b1b1b
    classDef planificado fill:#fff4d6,stroke:#a8823f,stroke-dasharray: 5 3,color:#1b1b1b
    class PG,RD implementado
    class DNS,WK,R2,ACA,KV,MI,RS,TW,GH planificado
```

**Explicación.** El diagrama describe la topología de producción y del entorno de pruebas. El tráfico llega a Cloudflare, donde el DNS comodín y el Worker atienden todos los subdominios de la plataforma; el Worker sirve la aplicación y reenvía `/api/*` al backend alojado en Azure Container Apps, cuyo ingreso se restringe al Worker mediante el rango de Cloudflare y un secreto de origen rotable. El backend es una aplicación sin estado, con réplicas mínimas en cero para reducir el consumo de la base de datos, y ejecuta en el mismo proceso el servidor de Hangfire. Obtiene sus secretos y las claves de cifrado de Azure Key Vault mediante una identidad administrada, se conecta a PostgreSQL en Neon por la conexión directa (el pooler en modo de transacción no conserva las variables de sesión de RLS) y usa Redis en Upstash como nivel distribuido de la caché. Los logotipos se guardan en R2 y se sirven desde `static.mesadepartesvirtual.win`. El borde de color verde indica lo ya aprovisionado y probado (Neon y Upstash); el resto, con borde punteado, está planificado y se completará con las tareas manuales y de despliegue de `tasks.md`. En desarrollo local, Aspire 13 reemplaza esta topología con contenedores de PostgreSQL y Redis y adaptadores falsos de mensajería.

---

## 3.2 Despliegue con el módulo 2 (planificado)

Fuentes: [plan.md](../../specs/002-tramites-pagos-derivacion/plan.md) y [research.md](../../specs/002-tramites-pagos-derivacion/research.md) del módulo 2 (R-201 a R-205, R-209, R-210 y R-216). **Nada de lo que agrega esta sección existe todavía.**

**Estado de lo que el módulo 2 agrega o cambia**

| Elemento | Estado |
|----------|--------|
| Bucket privado de R2 para documentos (distinto del de logotipos, sin dominio público) | Planificado (acción manual de Cloudflare, junto con T088) |
| Cuenta de Mercado Pago de Perú por institución, con credenciales de prueba para el desarrollo y la demostración | Planificado; las crea la persona responsable y se guardan cifradas desde la pantalla «Pagos en línea», no en el repositorio |
| Webhook de Mercado Pago: dirección `https://{subdominio}.mesadepartesvirtual.win/api/pagos/notificaciones/mercadopago` atendida por el Worker | Planificado; requiere el Worker desplegado (T088) |
| Túnel de Cloudflare (`cloudflared`) para la demostración en vivo | Planificado; herramienta de la máquina de la demostración, no una dependencia del proyecto |
| Réplicas mínimas del backend: 0 en pruebas; 1 en producción para que el barrido de expedientes corra a su hora | Decisión del despliegue (T137, T138) |
| Nuevas migraciones (19 tablas con RLS) sobre el PostgreSQL de Neon con la conexión directa | Planificado |
| Paquetes o servicios nuevos | Ninguno |

```mermaid
flowchart LR
    NAV["Navegador<br/>institucion.mesadepartesvirtual.win"]
    MPAGO["Mercado Pago<br/>página de pago, API y webhooks<br/>(planificado)"]

    subgraph CF["Cloudflare"]
        direction TB
        WK["Worker + activos de la SPA<br/>también recibe el webhook<br/>(código implementado, despliegue planificado)"]
        R2L[("R2 logotipos<br/>público (planificado)")]
        R2D[("R2 documentos<br/>bucket privado, contenido cifrado<br/>(planificado)")]
        TUN["Túnel cloudflared<br/>solo para la demostración<br/>(planificado)"]
    end

    subgraph AZ["Azure - East US 2"]
        direction TB
        ACA["Container Apps<br/>API + Hangfire con el barrido de expedientes<br/>réplicas mínimas 0 en pruebas y 1 en producción<br/>(planificado)"]
        KV["Key Vault<br/>clave maestra de los sobres<br/>(planificado)"]
    end

    subgraph NEON["Neon - AWS US East 1"]
        PG[("PostgreSQL 18 con RLS<br/>módulo 1 más 19 tablas del módulo 2")]
    end

    subgraph UPS["Upstash - AWS US East 1"]
        RD[("Redis, nivel L2 de HybridCache")]
    end

    LOCAL["API local de la demostración<br/>modo Simulado o Prueba"]

    NAV -->|HTTPS| WK
    NAV -->|"paga"| MPAGO
    MPAGO -->|"webhook firmado a la dirección de la institución"| WK
    WK -->|"/api/* con X-Origin-Secret"| ACA
    WK -.->|"solo en la demostración: origen del Worker"| TUN
    TUN -.-> LOCAL
    ACA -->|"preferencias, consulta de pagos, reembolsos<br/>token de la institución"| MPAGO
    ACA -->|"documentos cifrados por la aplicación"| R2D
    ACA -->|"logotipos"| R2L
    ACA --> KV
    ACA -->|"TLS, conexión directa"| PG
    ACA -->|"TLS"| RD

    classDef implementado fill:#e6f2e6,stroke:#2f4a3a,color:#1b1b1b
    classDef planificado fill:#fff4d6,stroke:#a8823f,stroke-dasharray: 5 3,color:#1b1b1b
    class PG,RD implementado
    class MPAGO,WK,R2L,R2D,TUN,ACA,KV,LOCAL planificado
```

**Explicación.** La topología de producción no cambia: el Worker sigue atendiendo todos los subdominios y reenviando `/api/*` a Azure. Lo nuevo es que Mercado Pago pasa a ser un participante externo en los dos sentidos: el administrado paga en su página y Mercado Pago llama después al webhook de la institución, que atiende el mismo Worker, así que el backend sigue resolviendo la institución por el `Host` y no por un dato del emisor. Los documentos de los expedientes van a un bucket de R2 propio y privado, sin dominio público y con el contenido ya cifrado por la aplicación; el bucket de logotipos conserva su dominio de lectura pública. Para la demostración en vivo el origen del Worker puede apuntar a un túnel de `cloudflared` que expone la API de la máquina local, de modo que la llamada real de Mercado Pago recorre la misma ruta que en producción (los túneles rápidos cambian de dirección en cada ejecución). En el desarrollo local no hace falta nada de esto: Aspire levanta PostgreSQL y Redis, y el modo simulado reemplaza a Mercado Pago con una página de pago local y webhooks firmados que se envían al propio endpoint. Todo lo nuevo está planificado y, salvo el bucket y la cuenta de Mercado Pago, no requiere recursos adicionales.

---

## 3.3 Despliegue en Render (enmienda 24)

Fuentes: [research.md](../../specs/002-tramites-pagos-derivacion/research.md) del módulo 2 (R-227), las tareas T449 a T457 y la guía [despliegue-render.md](../despliegue-render.md).

**Estado de cada elemento**

| Elemento | Estado |
|----------|--------|
| Imagen Docker de la API (`src/MesaPartes.Api/Dockerfile`) | Implementada (T455); Render la construye desde el repositorio |
| Puerto de `PORT` y `/alive` en todos los entornos | Implementados (T451) |
| TLS obligatorio hacia Neon y modo `--migrar` con `mpv_migrador` | Implementados (T450 y T452) |
| IP del visitante en `X-Visitor-IP` y `Host` de Render en el Worker | Implementados (T453 y T454) |
| Clave maestra en la variable `Cifrado__ClaveMaestra` (proveedor `VariableDeEntorno`) | Implementada (T449); desviación aprobada del principio III |
| Servicio de Render, base `mesapartes_entrega` en Neon, buckets de R2 y Worker desplegado | Planificado (T457, manual) |
| Réplica mínima de producción (T317) | En Render, la instancia de pago, que no se apaga; en el plan gratuito el servicio se apaga tras 15 minutos sin solicitudes |

```mermaid
flowchart LR
    NAV["Navegador<br/>institucion.mesadepartesvirtual.win"]

    subgraph CF["Cloudflare"]
        direction TB
        WK["Worker + activos de la SPA<br/>X-Forwarded-Host, X-Origin-Secret, X-Visitor-IP<br/>Host de BACKEND_URL"]
        R2L[("R2 logotipos<br/>público")]
        R2D[("R2 documentos<br/>privado, contenido cifrado")]
    end

    subgraph RENDER["Render - Virginia (US East)"]
        API["Contenedor Docker<br/>API + servidor Hangfire<br/>escucha en PORT, salud en /alive<br/>secretos en variables de entorno"]
    end

    subgraph NEON["Neon - AWS US East 1"]
        PG[("PostgreSQL 18 con RLS<br/>base mesapartes_entrega<br/>conexión directa, SSL Mode=VerifyFull")]
    end

    subgraph UPS["Upstash - AWS US East 1"]
        RD[("Redis, TLS<br/>nivel L2 de HybridCache")]
    end

    EQ["Equipo de la persona responsable<br/>--migrar con mpv_migrador"]

    NAV -->|HTTPS| WK
    WK -->|"/api/* por HTTPS a onrender.com"| API
    NAV -->|"logotipos"| R2L
    API -->|"TLS, roles mpv_app, mpv_cifrado y mpv_hangfire"| PG
    API -->|"TLS"| RD
    API -->|"API compatible con S3"| R2L
    API -->|"documentos cifrados"| R2D
    EQ -.->|"antes de desplegar"| PG

    classDef implementado fill:#e6f2e6,stroke:#2f4a3a,color:#1b1b1b
    classDef planificado fill:#fff4d6,stroke:#a8823f,stroke-dasharray: 5 3,color:#1b1b1b
    class PG,RD implementado
    class WK,R2L,R2D,API,EQ planificado
```

**Explicación.** La topología es la de las secciones anteriores con el contenedor en Render en lugar de Azure Container Apps. El Worker sigue siendo la única entrada: fija el subdominio en `X-Forwarded-Host`, el secreto de origen y la IP del visitante en `X-Visitor-IP` (Cloudflare sobrescribe `CF-Connecting-IP` en las subsolicitudes hacia otra zona), y deja el `Host` de `onrender.com`, porque Render enruta por él. No hace falta CORS, porque el navegador solo habla con su subdominio. Render gratuito no permite limitar el ingreso por IP, así que la dirección `onrender.com` queda protegida solo por el secreto de origen. Las conexiones a Neon y Upstash van con TLS, y la API se niega a arrancar si una cadena remota de PostgreSQL no lo exige. La API no migra al arrancar: las migraciones las aplica la persona responsable desde su equipo con `--migrar`. Hangfire vive en el mismo proceso. Cuando Render apaga el servicio, los trabajos quedan en PostgreSQL y los recurrentes corren al volver el tráfico. La clave maestra pasa de Key Vault a una variable secreta de Render, como desviación aprobada del principio III. Volver a Azure exige reenvolver las claves de las instituciones (R-227).
