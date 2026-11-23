# Constitución de Mesa de Partes Virtual

Plataforma web multiinstitucional de trámites documentarios con casilla electrónica y pagos TUPA
para instituciones educativas del Perú.

> **Nota:** las palabras DEBE, NO DEBE, DEBERÍA y NO DEBERÍA (y sus formas en plural) se usan en
> este documento con el sentido normativo del RFC 2119.

## Principios fundamentales

### I. Cumplimiento normativo
El sistema DEBE cumplir la normativa peruana aplicable:
- TUO de la Ley 27444, Ley del Procedimiento Administrativo General (D.S. 006-2026-JUS).
- Ley 31736 sobre la casilla electrónica: toda notificación DEBE generar alertas por correo
  electrónico y SMS, y estas son requisito de validez de la notificación. Las notificaciones
  DEBEN emitirse solo en días hábiles y dentro del horario de atención. Una notificación
  depositada fuera del horario de atención surte efecto a primera hora del día hábil siguiente.
  Toda notificación DEBE generar constancia de notificación y acuse de recibo; el administrado
  dispone de cinco días hábiles para confirmar la recepción.
- Ley 29733 de Protección de Datos Personales.

Toda especificación DEBE identificar las normas que afectan a cada requerimiento. Un requerimiento
que contradiga la normativa DEBE rechazarse o replantearse antes de pasar a plan y tareas.

*Razón: los actos y notificaciones del sistema tienen efectos jurídicos; su validez depende de
cumplir estas normas.*

### II. Aislamiento multiinstitucional
Los datos de una institución NO DEBEN ser visibles para otra. El aislamiento DEBE garantizarse en dos
niveles independientes: filtros globales de consulta de EF Core y Row-Level Security (RLS) de
PostgreSQL. Toda consulta a la base de datos DEBE filtrar por la institución activa. El
aislamiento DEBE verificarse con pruebas automatizadas que demuestren que una institución no
puede leer ni modificar datos de otra, tanto por la aplicación como directamente en la base de
datos.

*Razón: una fuga entre instituciones es un incidente de datos personales y de confianza
irrecuperable; dos capas evitan que un solo fallo la produzca.*

### III. Seguridad primero
- Los datos personales y los documentos DEBEN cifrarse con AES-256-GCM; las claves de cifrado
  DEBEN residir en Azure Key Vault en producción y en User Secrets en el entorno de desarrollo
  local.
- Las contraseñas DEBEN almacenarse con el hash de ASP.NET Core Identity.
- Los secretos DEBEN residir solo en User Secrets, variables de entorno o Key Vault. NO DEBEN
  escribirse claves, cadenas de conexión con credenciales ni tokens en el código ni en el
  repositorio.

*Razón: el sistema custodia documentos y datos personales de menores y familias; la seguridad no
se pospone.*

### IV. Pagos seguros
- El monto de cada pago DEBE calcularlo el servidor a partir del TUPA vigente; NO DEBE
  aceptarse un monto enviado por el cliente.
- Un pago DEBE considerarse válido solo después de verificar la firma del webhook del proveedor y
  consultar el estado del pago directamente al proveedor.
- El procesamiento de pagos y webhooks DEBE ser idempotente: reintentos o duplicados NO DEBEN
  producir cobros, registros ni efectos repetidos.

*Razón: evita fraude por manipulación de montos o webhooks falsificados y garantiza consistencia
ante reintentos.*

### V. Pruebas obligatorias (NO NEGOCIABLE)
- Cada regla de negocio DEBE tener prueba unitaria (xUnit); todo cambio de lógica de negocio DEBE
  incluir su prueba.
- Cada endpoint DEBE tener prueba de integración con Testcontainers (PostgreSQL real).
- Los flujos críticos DEBEN cubrirse con pruebas end-to-end en Playwright.
- Las reglas de dependencia entre capas DEBEN verificarse con NetArchTest.
- La cobertura mínima DEBE ser del 90 % de líneas, medida por separado en dos grupos: (a) Domain y
  Application, y (b) Infrastructure y Api, con las pruebas unitarias y de integración, sin código
  generado, migraciones ni `Program.cs`. Un cambio que reduzca cualquiera de los dos grupos por
  debajo de ese umbral DEBE bloquearse.
- La cobertura de ramas DEBE medirse y reportarse, sin umbral bloqueante.

*Razón: es la evidencia objetiva de que se cumplen los demás principios; el umbral del 90 % es un
requisito del docente del curso.*

### VI. Arquitectura
- Monolito modular en capas con puertos y adaptadores: Domain no depende de ninguna capa;
  Application depende solo de Domain; Infrastructure implementa las interfaces (puertos) de
  Application; Api solo expone endpoints.
- Stack: ASP.NET Core 10 Web API con controladores, EF Core 10, PostgreSQL, frontend React +
  TypeScript + Vite, orquestación con Aspire 13 y observabilidad con OpenTelemetry. NO DEBEN usarse
  MediatR ni AutoMapper.
- El backend DEBE ser sin estado: ninguna instancia guarda estado de sesión o de negocio en
  memoria local.
- La solución DEBE abrir y compilar en Visual Studio 2026.

*Razón: mantiene el sistema simple, escalable horizontalmente y verificable por reglas
automatizadas.*

### VII. Accesibilidad y simplicidad
La interfaz DEBE cumplir WCAG 2.1 nivel AA y ser usable por padres de familia sin experiencia
técnica. El registro de un trámite DEBE completarse en no más de cinco pasos. Toda complejidad
añadida DEBE justificarse por un requerimiento explícito.

*Razón: los usuarios principales son ciudadanos sin formación técnica; si no pueden usar la
plataforma, no cumple su propósito.*

### VIII. Trazabilidad
Cada requerimiento (RF/RNF) DEBE vincularse a su especificación, sus tareas, sus pruebas y sus
commits. Cada commit DEBE citar su identificador de tres dígitos y llevar un mensaje en español: con
el prefijo T y el identificador de su tarea (por ejemplo, T012) en los commits de implementación, o
con el prefijo P (por ejemplo, P009) en los commits del proceso SDD (especificación, plan, tareas y
enmiendas).

*Razón: permite auditar qué se construyó, por qué y cómo se verificó.*

### IX. SDD estricto
- NO DEBE escribirse código sin una tarea aprobada de `tasks.md`; si la tarea falta, se DEBE
  detener el trabajo y actualizar la especificación.
- Todo cambio DEBE comenzar por la especificación.
- Cada fase (especificación, plan, tareas) DEBE contar con aprobación humana explícita antes de
  continuar con la siguiente.
- El agente de IA actúa únicamente como implementador de tareas aprobadas; NO DEBE tomar
  decisiones de alcance, diseño o arquitectura no especificadas, y sus commits DEBEN declararlo
  como coautor.

*Razón: asegura que el código responda a decisiones revisadas por personas y no a suposiciones.*

## Restricciones técnicas y de seguridad

- Se DEBE consultar con el responsable antes de instalar paquetes, borrar archivos o cambiar la
  arquitectura.
- Las respuestas, la documentación y los comentarios de código DEBEN estar en español.
- Los registros (logs) y trazas NO DEBEN contener datos personales, secretos ni contenido de
  documentos.
- Los datos personales DEBEN tratarse conforme a la Ley 29733: finalidad, consentimiento,
  minimización y derechos del titular.

## Flujo de desarrollo y puertas de calidad

1. Especificación → plan → tareas → implementación, con aprobación humana en cada fase.
2. Cada tarea se implementa en commits que citan su identificador.
3. Antes de integrar un cambio DEBE cumplirse: compilación sin errores, pruebas unitarias, de
   integración y de arquitectura en verde, cobertura de líneas ≥ 90 % en cada uno de los dos
   grupos del principio V y revisión de que no hay secretos en el código.
4. Los flujos críticos (registro de trámite, pago, notificación en casilla electrónica) DEBEN
   tener pruebas Playwright en verde antes de cada entrega.

## Gobierno

Esta constitución prevalece sobre cualquier otra práctica del proyecto. Las enmiendas DEBEN
documentarse, ser aprobadas por el responsable del proyecto y, si afectan a especificaciones,
planes o tareas existentes, incluir un plan de migración. La versión sigue versionado semántico:
MAYOR por eliminar o redefinir principios de forma incompatible; MENOR por añadir principios o
ampliar materialmente la guía; PARCHE por aclaraciones y correcciones de redacción. Toda revisión
de código y de fase DEBE verificar el cumplimiento de estos principios; las desviaciones DEBEN
justificarse por escrito y aprobarse antes de aplicarse. La guía operativa para el agente se
encuentra en `CLAUDE.md`.

**Versión**: 1.1.0 | **Ratificada**: 2026-11-22 | **Última enmienda**: 2026-11-23
