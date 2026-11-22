# Prototipos de interfaz — Módulo 1

Prototipos aprobados de la interfaz del módulo 1 (instituciones, autenticación y casilla electrónica). Sirven como referencia visual y de flujo para el plan y para las tareas; la fuente de verdad de los requerimientos sigue siendo `specs/001-instituciones-auth-casilla/spec.md`.

**Enlace**: <https://claude.ai/artifact/6cquTRuH3FTfAtpZ2z4EbC>

**Título del lienzo**: Prototipos módulo 1 · Mesa de Partes Virtual (14 pantallas).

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

## Identidad visual de los prototipos

Paleta base (RNF-14): pergamino `#F3EBDD`, papel viejo `#E6D7B8`, tinta sepia `#3B2A1A`, lacre `#7A2E22`, cuero verde `#2F4A3A` y dorado `#A8823F` (solo decorativo). Tipografías: Libre Baskerville para títulos y Source Serif 4 para textos y formularios. Los estados se muestran como sellos y los separadores como filetes. El color y el logotipo de cada institución se aplican como acento. Los tokens quedan definidos en `specs/001-instituciones-auth-casilla/plan.md`.
