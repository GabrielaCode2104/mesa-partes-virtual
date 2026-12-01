# Arquitectura de Mesa de Partes Virtual (módulo 1)

Diagramas en Mermaid que reflejan lo implementado en el repositorio y lo planificado en [plan.md](../../specs/001-instituciones-auth-casilla/plan.md). Cada diagrama lleva un párrafo que lo explica. Lo que aún no existe se marca como **planificado**.

| Documento | Contenido |
|-----------|-----------|
| [01-alto-nivel-c4.md](./01-alto-nivel-c4.md) | Contexto y contenedores (C4 niveles 1 y 2) |
| [02-componentes-api.md](./02-componentes-api.md) | Componentes de la API por capas y sus dependencias |
| [03-despliegue.md](./03-despliegue.md) | Cloudflare, Azure Container Apps, Neon, Upstash, R2 y Key Vault |
| [04-secuencias.md](./04-secuencias.md) | Registro, inicio de sesión con segundo factor, resolución de institución por subdominio y aislamiento con RLS |
| [05-modelo-entidad-relacion.md](./05-modelo-entidad-relacion.md) | Modelo entidad-relación derivado de `data-model.md` |

**Resumen de lo planificado** (según `tasks.md` al 2026-11-30): recursos de Azure y Key Vault (T046), Cloudflare con DNS, R2 y despliegue del Worker (T088), adaptadores reales de correo y SMS con Resend y Twilio (T099 a T102), y el flujo de despliegue y el entorno de pruebas (T137 y T138). Neon y Upstash ya están aprovisionados y probados (T040 y T058).

**Cómo verlos**: GitHub, Visual Studio Code (con una extensión de Mermaid) y la mayoría de los visores de Markdown renderizan los bloques ```` ```mermaid ```` directamente. Si cambia el plan, la implementación o `data-model.md`, estos documentos deben actualizarse.
