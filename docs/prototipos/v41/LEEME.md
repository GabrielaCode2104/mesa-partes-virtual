# Prototipos de escritorio, versión 41

Pantallas aprobadas del lienzo «Prototipos módulos 1 y 2». Son la fuente de verdad visual del bloque 2.
Cada archivo es una pantalla en HTML con etiquetas de plantilla `{{ }}` y `sc-if` o `sc-for` que solo sirven en el lienzo, así que no se copian tal cual. Se leen para tomar medidas, colores, textos y estructura.

## Reglas de diseño de escritorio (obligatorias)
1. Los botones miden lo que mide su texto en escritorio. Nunca ocupan todo el ancho.
2. Los formularios cortos van en una tarjeta angosta y centrada de unos 28 a 32 rem.
3. Los asistentes van en una columna centrada de unos 40 rem, con indicador numerado de pasos.
4. Cada pantalla tiene un solo ancho de contenido.
5. El catálogo se muestra en cuadrícula de 2 a 3 columnas.
6. Las constancias se muestran como hoja con proporción A4.
7. La navegación es una barra superior con migas de pan donde hay jerarquía.
8. Cada pantalla tiene una sola acción principal. En «Trámite presentado» es «Pagar ahora» y las demás son enlaces.
9. La pantalla del segundo factor lleva pasos numerados, QR centrado y una sola caja con la clave y el botón de copiar debajo.
10. Las tarjetas de resumen muestran la etiqueta arriba y el valor abajo.
11. El número de expediente y los sellos nunca se parten en dos líneas.
12. La bandeja de mesa de partes tiene la pestaña «En trámite», de solo lectura, con los expedientes derivados.
13. No hay columnas de acciones vacías. Si una fila no tiene acciones se escribe «Sin acciones».
14. Los invitados tienen «Reenviar invitación» y «Cancelar invitación».

## Reglas de texto
Tuteo solo en el chat. En la aplicación se usa «usted».
Sin dos puntos en medio de los textos.
Fechas dd/mm/aaaa. Horas con «a. m.» y «p. m.».
Título del ingreso, «Ingresar a Mesa de Partes Virtual».

## Pantallas
- LoginEscritorio, ingreso.
- CasillaEscritorio, casilla del administrado.
- CatalogoPublicoEscritorio, catálogo de trámites.
- TramiteDetalleEscritorio, detalle del trámite.
- PresentarParaEscritorio, PresentarAdjuntosEscritorio y PresentarEnviarEscritorio, pasos 2, 3 y 4.
- TramitePresentadoEscritorio, trámite presentado con «Pagar ahora».
- PagoResultadoEscritorio, pago aprobado.
- ConstanciaEscritorio, constancia en hoja A4.
- SegundoFactorConfigurarEscritorio, configurar el segundo factor.
- InvitacionDatosEscritorio, activar la invitación del personal.
- PersonalListaEscritorio, lista de personal con invitaciones.
- BandejaMesa, bandeja de mesa de partes con la pestaña «En trámite».

Las pantallas de celular, los estados de error o vacío y las demás pantallas del personal siguen en el lienzo y en `docs/prototipos/README.md`.
