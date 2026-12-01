/*
 * Pantalla 9: portada de la institución (T085, FR-004). Presenta la institución con su logotipo y su color, y ofrece crear
 * la casilla, ingresar o ver los trámites (T234). El acceso a expedientes y el asistente virtual del prototipo pertenecen a
 * módulos posteriores y no se muestran.
 */
import { Link } from 'react-router'
import { Boton, Filete } from '../../../componentes'
import { enlaceDisponible, RUTAS } from '../../../rutas/areas'
import { resumenDeHorario } from '../../institucion/formatos'
import { useInstitucion } from '../ContextoDeInstitucion'

/** Letras iniciales de las dos primeras palabras con significado (se omiten siglas como «I.E.»). */
export function iniciales(nombre: string): string {
  return nombre
    .split(/\s+/)
    .map((palabra) => palabra.replace(/[^\p{L}]/gu, ''))
    .filter((palabra) => palabra.length >= 3)
    .slice(0, 2)
    .map((palabra) => palabra.charAt(0).toUpperCase())
    .join('')
}

export function PantallaDePortada() {
  const institucion = useInstitucion()
  if (institucion.estado !== 'lista') {
    return null
  }
  const { nombre, logotipoUrl, horario } = institucion.institucion
  // T174: el horario agrupado de la pantalla 9; sin horario configurado no se muestra la línea.
  const lineasDelHorario = horario === undefined ? [] : resumenDeHorario(horario)

  return (
    <div className="flex flex-col gap-4 pt-4">
      <div className="flex flex-col items-center gap-3 text-center">
        {logotipoUrl ? (
          <img src={logotipoUrl} alt={`Logotipo de ${nombre}`} className="size-22 object-contain" />
        ) : (
          <div
            aria-hidden="true"
            className="flex size-22 items-center justify-center rounded-full border-2 border-institucion font-titulo text-3xl text-institucion"
          >
            <span>{iniciales(nombre)}</span>
          </div>
        )}
        <h1 className="font-titulo text-2xl leading-snug">{nombre}</h1>
        <p className="text-xs tracking-[0.2em] text-tinta-tenue">MESA DE PARTES VIRTUAL</p>
        <p className="text-base leading-relaxed text-tinta-suave">
          Cree su casilla electrónica para recibir las respuestas de la institución, con su constancia y un aviso a su correo
          y a su celular.
        </p>
        {lineasDelHorario.length === 0 ? null : (
          <div className="flex flex-col gap-0.5 text-sm text-tinta-suave">
            <p className="text-xs font-semibold tracking-[0.15em] text-tinta-tenue">Horario de atención</p>
            {lineasDelHorario.map((linea) => (
              <p key={linea}>{linea}</p>
            ))}
          </div>
        )}
      </div>
      <Filete />
      {enlaceDisponible(RUTAS.administrado.registro) ? (
        <Boton asChild anchoCompleto>
          <Link to={RUTAS.administrado.registro}>Crear mi casilla</Link>
        </Boton>
      ) : null}
      <Boton asChild anchoCompleto variante={enlaceDisponible(RUTAS.administrado.registro) ? 'secundario' : 'principal'}>
        <Link to={RUTAS.administrado.ingresar}>Ingresar</Link>
      </Boton>
      {/* T234, FR-205: el catálogo de trámites es público; se puede ver sin crear la casilla. */}
      <Boton asChild anchoCompleto variante="secundario">
        <Link to={RUTAS.administrado.tramites}>Ver trámites</Link>
      </Boton>
    </div>
  )
}
