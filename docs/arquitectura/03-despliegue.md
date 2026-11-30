# 3. Despliegue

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
