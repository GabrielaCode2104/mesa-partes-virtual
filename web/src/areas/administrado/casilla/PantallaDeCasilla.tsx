/*
 * Casilla electrónica del administrado (pantalla 4 de T072, T098; FR-016, FR-017). En el módulo 1 la bandeja está vacía: sello con la
 * fecha de activación, contadores en cero y el aviso de que la casilla está lista. Los accesos a trámites y «Cómo funciona la
 * casilla» pertenecen a módulos posteriores y no se muestran. La casilla es siempre la de la sesión: la ruta no lleva identificadores.
 */
import { useQuery } from '@tanstack/react-query'
import { Mail } from 'lucide-react'
import { Navigate } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { Aviso, Boton, Filete } from '../../../componentes'
import { RUTAS } from '../../../rutas/areas'

const MESES_EN_ROMANO = ['I', 'II', 'III', 'IV', 'V', 'VI', 'VII', 'VIII', 'IX', 'X', 'XI', 'XII'] as const
const ZONA = 'America/Lima'

/** Partes de la fecha en la zona horaria de Perú (America/Lima, R-18). */
function partesDeLaFecha(iso: string): { dia: number; mes: number; anio: number } {
  const partes = new Intl.DateTimeFormat('es-PE', { timeZone: ZONA, day: 'numeric', month: 'numeric', year: 'numeric' }).formatToParts(new Date(iso))
  const valor = (tipo: string) => Number(partes.find((parte) => parte.type === tipo)?.value)
  return { dia: valor('day'), mes: valor('month'), anio: valor('year') }
}

function fechaLarga(iso: string): string {
  return new Intl.DateTimeFormat('es-PE', { timeZone: ZONA, day: 'numeric', month: 'long', year: 'numeric' }).format(new Date(iso))
}

function fechaDelSello(iso: string): string {
  const { dia, mes, anio } = partesDeLaFecha(iso)
  return `${dia}·${MESES_EN_ROMANO[mes - 1] ?? ''}·${String(anio).slice(-2)}`
}

export interface PropiedadesDeLaCasilla {
  cliente?: typeof clienteDeApi
}

export function PantallaDeCasilla({ cliente = clienteDeApi }: PropiedadesDeLaCasilla) {
  const casilla = useQuery({ queryKey: ['casilla'], queryFn: () => resolver(cliente.GET('/casilla')), retry: false })
  const sesion = useQuery({ queryKey: ['sesion'], queryFn: () => resolver(cliente.GET('/auth/sesion')), retry: false })

  if (casilla.error instanceof ErrorDeApi && casilla.error.codigo === 'no_autenticado') {
    return <Navigate to={RUTAS.administrado.ingresar} replace />
  }
  if (casilla.data === undefined && !casilla.isError) {
    return (
      <p role="status" aria-busy="true" className="py-8 text-center text-base">
        Abriendo su casilla…
      </p>
    )
  }
  if (casilla.isError || casilla.data === undefined) {
    return (
      <Aviso tono="error">
        <p>{casilla.error instanceof ErrorDeApi ? casilla.error.message : 'No pudimos abrir su casilla. Revise su conexión e inténtelo de nuevo.'}</p>
        {casilla.error instanceof ErrorDeApi && casilla.error.codigo === 'sin_casilla' ? null : (
          <Boton variante="secundario" className="mt-2" onClick={() => void casilla.refetch()}>
            Reintentar
          </Boton>
        )}
      </Aviso>
    )
  }

  const { activadaEn, contadores } = casilla.data
  const contadoresVisibles = [
    { rotulo: 'Notificaciones', cantidad: contadores.notificaciones },
    { rotulo: 'Solicitudes', cantidad: contadores.solicitudes },
    { rotulo: 'Documentos', cantidad: contadores.documentos },
  ]

  return (
    <div className="flex flex-col gap-4">
      {sesion.data?.nombres ? <p className="text-sm text-tinta-suave">{`Casilla de ${sesion.data.nombres}`}</p> : null}
      <div className="flex items-start justify-between gap-3">
        <div>
          <h1 className="font-titulo text-2xl leading-snug">Su casilla electrónica</h1>
          <p className="mt-1.5 text-base text-tinta-suave">Domicilio digital ante la institución</p>
        </div>
        <div
          role="img"
          aria-label={`Sello: casilla activa desde el ${fechaLarga(activadaEn)}`}
          className="flex size-19 shrink-0 -rotate-12 items-center justify-center rounded-full border-2 border-cuero-verde text-center text-[0.6875rem] leading-snug tracking-widest text-cuero-verde"
        >
          <span aria-hidden="true">
            CASILLA
            <br />
            ACTIVA
            <br />
            {fechaDelSello(activadaEn)}
          </span>
        </div>
      </div>
      <div className="grid grid-cols-3 gap-2">
        {contadoresVisibles.map(({ rotulo, cantidad }) => (
          <div key={rotulo} className="rounded-tarjeta bg-papel-viejo px-2 py-3 text-center">
            <p className="font-titulo text-2xl">{cantidad}</p>
            <p className="mt-1 text-sm">{rotulo}</p>
          </div>
        ))}
      </div>
      <Filete />
      <div className="flex flex-col items-center gap-2.5 px-2 py-2 text-center">
        <Mail aria-hidden="true" className="size-14 text-tinta-tenue" strokeWidth={1.2} />
        <h2 className="font-titulo text-lg">Su casilla está lista</h2>
        <p className="text-base leading-relaxed text-tinta-suave">
          Aquí recibirá las respuestas de la institución. Cada notificación llegará con su constancia, y le avisaremos por correo y SMS.
        </p>
      </div>
    </div>
  )
}
