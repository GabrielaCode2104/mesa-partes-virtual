# Arquitectura de Mesa de Partes Virtual (módulos 1 y 2)

Diagramas en Mermaid que reflejan lo implementado en el repositorio y lo planificado en el plan del [módulo 1](../../specs/001-instituciones-auth-casilla/plan.md) y del [módulo 2](../../specs/002-tramites-pagos-derivacion/plan.md). Cada diagrama lleva un párrafo que lo explica. Lo que aún no existe se marca como **planificado**. Cada archivo agrega el módulo 2 en una sección propia, al final, que empieza con «Módulo 2». Desde P138, los archivos 04 y 05 marcan como **implementado** lo de los cortes 1 a 4 y las enmiendas 10, 19 y 20: verificación, observación y su notificación en la casilla, subsanación por requisito y ejecuciones únicas. La firma y la notificación de la respuesta (corte 5) y los reembolsos (corte 7) siguen **planificados**.

| Documento | Contenido |
|-----------|-----------|
| [01-alto-nivel-c4.md](./01-alto-nivel-c4.md) | Contexto y contenedores (C4 niveles 1 y 2); módulo 2: Mercado Pago, documentos en R2 y barrido de expedientes |
| [02-componentes-api.md](./02-componentes-api.md) | Componentes de la API por capas y sus dependencias; módulo 2: pasarela de pagos, almacén de documentos y puerto de trámites activos |
| [03-despliegue.md](./03-despliegue.md) | Cloudflare, Azure Container Apps, Neon, Upstash, R2 y Key Vault; módulo 2: Mercado Pago, bucket privado y túnel de la demostración; enmienda 24: la API en Render (sección 3.3 y [despliegue-render.md](../despliegue-render.md)) |
| [04-secuencias.md](./04-secuencias.md) | Registro, inicio de sesión con segundo factor, resolución de institución por subdominio y aislamiento con RLS; módulo 2: presentación, pago con webhook, hoja de ruta con firma y notificación, barrido, horario con trámites activos, verificación y observación con su notificación en la casilla, subsanación por requisito y recálculo único de plazos |
| [05-modelo-entidad-relacion.md](./05-modelo-entidad-relacion.md) | Modelo entidad-relación derivado de `data-model.md`; módulo 2: tablas de trámites, expedientes, verificaciones, observaciones, pagos, notificaciones de la casilla y ejecuciones únicas (17 implementadas, firmas y reembolsos planificadas) |

**Resumen de lo planificado** (según `tasks.md` al 2026-11-30): recursos de Azure y Key Vault (T046), Cloudflare con DNS, R2 y despliegue del Worker (T088), adaptadores reales de correo y SMS con Resend y Twilio (T099 a T102), y el flujo de despliegue y el entorno de pruebas (T137 y T138). Neon y Upstash ya están aprovisionados y probados (T040 y T058). **Actualización del 2026-12-13 (enmienda 24, P156)**: con la cuenta de Azure bloqueada, T046, T137 y T138 se reemplazan para la entrega por el despliegue en Render (T449 a T457).

**Cómo verlos**: GitHub, Visual Studio Code (con una extensión de Mermaid) y la mayoría de los visores de Markdown renderizan los bloques ```` ```mermaid ```` directamente. Si cambia el plan, la implementación o `data-model.md`, estos documentos deben actualizarse.
