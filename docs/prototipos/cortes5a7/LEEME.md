# Prototipos de los cortes 5 a 7 (resolver, aprobar y firmar, notificar)

Pantallas del lienzo «Prototipos módulos 1 y 2», versión 33, exportadas para que Claude Code las lea.
Son la referencia funcional de los cortes 5 a 7. Muestran qué datos, estados, acciones y mensajes lleva cada pantalla.

Estas pantallas son anteriores al rediseño de escritorio. Por eso, al implementarlas, mandan siempre estas reglas por encima del dibujo.
1. Las reglas de escritorio de RNF-31 y de docs/prototipos/v41/LEEME.md (botones al ancho de su texto, un solo ancho por pantalla, una sola acción principal, tarjetas con etiqueta arriba y valor abajo, sellos y números de expediente sin partirse, migas donde hay jerarquía, sin columnas de acciones vacías).
2. Las reglas de texto. Se trata de usted. Sin dos puntos en medio de los textos, aunque el dibujo los tenga (por ejemplo «Resultado: aprobado» o «solicitante: María Elena Quispe»). Fechas dd/mm/aaaa y horas con a. m. y p. m., aunque el dibujo diga «4 dic 2026, 10:12».
3. La spec, el contrato y tasks.md. Si el dibujo contradice un requisito, manda el requisito y se avisa.

Las etiquetas {{ }}, sc-if y sc-for son solo del lienzo. Cada pantalla tiene estados que se eligen con data-props (por ejemplo estado o vista). Revísalos todos, porque cada uno es un caso que debe tener prueba.

## Pantallas
- BandejaArea, bandeja del responsable de área (derivados, en atención, por vencer, vencidos).
- HojaDeRuta, expediente y hoja de ruta completa del personal, con las acciones según rol y estado.
- BandejaDireccion, bandeja de dirección con lo que espera aprobación y firma.
- AprobarFirmar, aprobar o denegar y firmar con firma electrónica simple y huella SHA-256, incluido el caso de posible alteración del documento.
- Notificar, notificar la respuesta en la casilla con su constancia, horario y avisos por correo y SMS, incluido el aviso no entregado.
- NotificacionRecibida, la notificación de la respuesta vista por el administrado en su casilla (versión de celular).
