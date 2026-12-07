/*
 * Bandejas del personal (pantallas 52 a 54, T291, FR-237, FR-256): mesa de partes con «En revisión» y «Observados», el responsable
 * de área con «Derivados» y «En atención», y dirección con «Para aprobación y firma» (si tiene área, también «Derivados» y «En
 * atención» de su área, enmienda 19) o sin área con esa sola lista. El rol sale de la cuenta de la
 * sesión y la API entrega solo lo que corresponde a la institución activa y al rol. La mesa de partes puede archivar como no
 * presentado un expediente cuya subsanación venció (FR-231), con su motivo.
 */
import { useEffect, useState } from 'react'
import { Link, useLocation, useNavigate } from 'react-router'
import {
  useArchivarExpediente,
  useBandeja,
  type ElementoDeBandeja,
  type PaginaDeBandeja,
  type VistaDeBandeja,
} from '../../../api/gestion'
import { fechaDeLima, fechaYHoraDeLima } from '../../../api/formatoDeFechas'
import { clienteDeApi } from '../../../api/cliente'
import { Aviso, Boton, EstadoVacio, Sello } from '../../../componentes'
import { rutaDelExpedienteDeGestion } from '../../../rutas/areas'
import { ErrorDeCarga, mensajeDe, SinSesion } from '../../institucion/comunes'
import { useCuentaDelPersonal } from '../../institucion/GuardiaDelPanel'
import { leerAvisoDeGestion } from '../avisoDeGestion'
import { DialogoDeMotivo } from '../DialogoDeMotivo'

type ClienteDeLaApi = typeof clienteDeApi
type ConteoDelResumen = 'enRevision' | 'observados'
type ResumenDeLaBandeja = NonNullable<PaginaDeBandeja['resumen']>

interface PestanaDeBandeja {
  vista: VistaDeBandeja
  etiqueta: string
  /** Campo del resumen que da el conteo de la pestaña; el contrato solo cuenta las de mesa de partes. */
  conteo?: ConteoDelResumen
  vacio: string
}

interface ConfiguracionDeLaBandeja {
  titulo: string
  pestanas: readonly PestanaDeBandeja[]
  /** Solo mesa de partes archiva expedientes como no presentados. */
  puedeArchivar: boolean
}

const BANDEJAS: Record<'mesa_partes' | 'responsable_area' | 'director', ConfiguracionDeLaBandeja> = {
  mesa_partes: {
    titulo: 'Bandeja de mesa de partes',
    puedeArchivar: true,
    pestanas: [
      { vista: 'en_revision', etiqueta: 'En revisión', conteo: 'enRevision', vacio: 'No hay expedientes en revisión.' },
      { vista: 'observados', etiqueta: 'Observados', conteo: 'observados', vacio: 'No hay expedientes observados.' },
    ],
  },
  responsable_area: {
    titulo: 'Bandeja de su área',
    puedeArchivar: false,
    pestanas: [
      { vista: 'derivados', etiqueta: 'Derivados', vacio: 'No hay expedientes derivados.' },
      { vista: 'en_atencion', etiqueta: 'En atención', vacio: 'No hay expedientes en atención.' },
    ],
  },
  director: {
    titulo: 'Para aprobación y firma',
    puedeArchivar: false,
    pestanas: [{ vista: 'para_aprobacion', etiqueta: 'Para aprobación y firma', vacio: 'No hay expedientes para aprobación.' }],
  },
}

/** El director con área atiende además lo derivado a su área y lo que está en atención (enmienda 19, FR-237). */
const DIRECTOR_CON_AREA: ConfiguracionDeLaBandeja = {
  titulo: 'Bandeja de dirección',
  puedeArchivar: false,
  pestanas: [...BANDEJAS.director.pestanas, ...BANDEJAS.responsable_area.pestanas],
}

/** La bandeja que corresponde a los roles de la cuenta; si la persona tiene varios, gana el de mesa de partes. */
function bandejaDeLosRoles(roles: readonly string[], areaNombre: string | null | undefined): ConfiguracionDeLaBandeja | undefined {
  const rol = (['mesa_partes', 'responsable_area', 'director'] as const).find((candidato) => roles.includes(candidato))
  if (rol === 'director' && areaNombre != null && areaNombre !== '') {
    return DIRECTOR_CON_AREA
  }
  return rol === undefined ? undefined : BANDEJAS[rol]
}

export interface PropiedadesDeLaBandeja {
  cliente?: ClienteDeLaApi
}

export function PantallaDeBandeja({ cliente = clienteDeApi }: PropiedadesDeLaBandeja) {
  const cuenta = useCuentaDelPersonal(cliente)

  if (cuenta.isError) {
    return (
      <>
        <SinSesion error={cuenta.error} />
        <ErrorDeCarga error={cuenta.error} alReintentar={() => void cuenta.refetch()} />
      </>
    )
  }
  if (cuenta.isPending) {
    return <Cargando texto="Cargando…" />
  }
  const configuracion = bandejaDeLosRoles(cuenta.data.roles, cuenta.data.areaNombre)
  if (configuracion === undefined) {
    return <EstadoVacio titulo="No tiene una bandeja de expedientes" descripcion="Su perfil no atiende expedientes." />
  }
  return <BandejaDelRol configuracion={configuracion} cliente={cliente} />
}

function Cargando({ texto }: { texto: string }) {
  return (
    <p role="status" aria-busy="true" className="py-6 text-base">
      {texto}
    </p>
  )
}

function BandejaDelRol({ configuracion, cliente }: { configuracion: ConfiguracionDeLaBandeja; cliente: ClienteDeLaApi }) {
  const { titulo, pestanas, puedeArchivar } = configuracion
  const [elegida, setElegida] = useState<VistaDeBandeja | null>(null)
  const pestana = pestanas.find((candidata) => candidata.vista === elegida) ?? pestanas[0]!
  const bandeja = useBandeja(pestana.vista, cliente)
  const archivar = useArchivarExpediente(cliente)
  const [porArchivar, setPorArchivar] = useState<ElementoDeBandeja | null>(null)
  // El aviso de derivar u observar (T292) viaja en el estado de la navegación; se limpia del historial para que no reaparezca al recargar.
  const ubicacion = useLocation()
  const navegar = useNavigate()
  const [aviso, setAviso] = useState<string | null>(() => leerAvisoDeGestion(ubicacion.state))
  useEffect(() => {
    if (leerAvisoDeGestion(ubicacion.state) !== null) {
      void navegar(ubicacion.pathname, { replace: true, state: null })
    }
  }, [navegar, ubicacion.pathname, ubicacion.state])

  // El resumen llega con cada página: se recuerda el último para que las pestañas no pierdan sus conteos al cambiar de vista.
  const [resumen, setResumen] = useState<ResumenDeLaBandeja>({})
  const nuevo = bandeja.data?.pages[0]?.resumen
  if (nuevo !== undefined && nuevo !== resumen) {
    setResumen(nuevo)
  }

  const elementos = bandeja.data?.pages.flatMap((pagina) => pagina.elementos) ?? []
  const total = bandeja.data?.pages[0]?.total ?? 0

  function confirmarArchivo(motivo: string) {
    // Solo se ofrece archivar un expediente con su versión conocida, así que aquí siempre la tiene.
    if (porArchivar?.version === undefined) {
      return
    }
    const expediente = porArchivar
    archivar.mutate(
      { expedienteId: expediente.id, versionEsperada: porArchivar.version, motivo },
      {
        onSuccess: () => {
          setPorArchivar(null)
          setAviso(`El expediente ${expediente.numero} se archivó como no presentado.`)
        },
      },
    )
  }

  return (
    <div className="flex flex-col gap-5">
      <h1 className="font-titulo text-2xl leading-snug">{titulo}</h1>

      {bandeja.data === undefined ? null : <AlertasDePlazo elementos={elementos} />}
      {aviso === null ? null : <Aviso tono="exito">{aviso}</Aviso>}
      {pestanas.some((candidata) => candidata.conteo !== undefined) ? <TarjetasDeResumen resumen={resumen} /> : null}

      {pestanas.length > 1 ? (
        <div role="tablist" aria-label="Vistas de la bandeja" className="flex flex-wrap gap-2">
          {pestanas.map((candidata) => {
            const seleccionada = candidata.vista === pestana.vista
            const cantidad = candidata.conteo === undefined ? undefined : resumen[candidata.conteo]
            return (
              <button
                key={candidata.vista}
                type="button"
                role="tab"
                aria-selected={seleccionada}
                onClick={() => {
                  setElegida(candidata.vista)
                  setAviso(null)
                }}
                className={`min-h-11 rounded-control border-2 px-4 py-2 text-base focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia ${
                  seleccionada ? 'border-tinta-sepia bg-papel-viejo font-semibold' : 'border-transparent hover:bg-papel-viejo'
                }`}
              >
                {cantidad === undefined ? candidata.etiqueta : `${candidata.etiqueta} (${cantidad})`}
              </button>
            )
          })}
        </div>
      ) : null}

      <div role={pestanas.length > 1 ? 'tabpanel' : undefined} className="flex flex-col gap-4">
        {bandeja.isError ? (
          <>
            <SinSesion error={bandeja.error} />
            <ErrorDeCarga error={bandeja.error} alReintentar={() => void bandeja.refetch()} />
          </>
        ) : bandeja.isPending ? (
          <Cargando texto="Cargando expedientes…" />
        ) : elementos.length === 0 ? (
          <EstadoVacio titulo={pestana.vacio} />
        ) : (
          <>
            <TablaDeExpedientes elementos={elementos} alArchivar={puedeArchivar ? (elemento) => {
              archivar.reset()
              setPorArchivar(elemento)
            } : undefined} />
            <p className="text-sm text-tinta-suave">{`Mostrando ${elementos.length} de ${total} expedientes`}</p>
            {bandeja.hasNextPage ? (
              <div>
                <Boton variante="secundario" cargando={bandeja.isFetchingNextPage} onClick={() => void bandeja.fetchNextPage()}>
                  Ver más expedientes
                </Boton>
              </div>
            ) : null}
          </>
        )}
      </div>

      {porArchivar === null ? null : (
        <DialogoDeMotivo
          titulo="Archivar como no presentado"
          accion="Archivar"
          enviando={archivar.isPending}
          error={archivar.isError ? mensajeDe(archivar.error) : null}
          alConfirmar={confirmarArchivo}
          alCerrar={() => setPorArchivar(null)}
        />
      )}
    </div>
  )
}

/**
 * Tarjetas de resumen de mesa de partes (T422, RNF-31 regla 10): la etiqueta arriba y el valor abajo. Salen del resumen que la API
 * entrega con cada página; si falta alguno de los cuatro conteos no se muestran, para no inventar un cero.
 */
function TarjetasDeResumen({ resumen }: { resumen: ResumenDeLaBandeja }) {
  const { enRevision, porVencer, vencidos, observados } = resumen
  if (enRevision === undefined || porVencer === undefined || vencidos === undefined || observados === undefined) {
    return null
  }
  const tarjetas: [string, number][] = [
    ['En revisión', enRevision],
    ['Por vencer', porVencer],
    ['Vencidos', vencidos],
    ['Observados', observados],
  ]
  return (
    <section aria-label="Resumen de la bandeja">
      <dl className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        {tarjetas.map(([etiqueta, valor]) => (
          <div key={etiqueta} className="flex flex-col gap-1 rounded-control bg-papel-viejo px-3.5 py-3.5">
            <dt className="text-sm">{etiqueta}</dt>
            <dd className="font-titulo text-2xl">{valor}</dd>
          </div>
        ))}
      </dl>
    </section>
  )
}

/**
 * Alertas de plazo (T425): solo lista, con su número enlazado, los expedientes por vencer y vencidos de la lista que se ve. No
 * repite los conteos, que ya están en las tarjetas de resumen. Un expediente vencido no se repite como por vencer.
 */
function AlertasDePlazo({ elementos }: { elementos: readonly ElementoDeBandeja[] }) {
  const vencidos = elementos.filter((elemento) => elemento.vencido)
  const porVencer = elementos.filter((elemento) => !elemento.vencido && elemento.porVencer)
  const grupos: [string, readonly ElementoDeBandeja[], string][] = [
    ['Por vencer', porVencer, ''],
    ['Vencidos', vencidos, 'text-lacre'],
  ]
  return (
    <section aria-label="Alertas de plazo" className="flex flex-wrap gap-x-8 gap-y-2 rounded-tarjeta border border-filete bg-papel-viejo px-4 py-3 text-base">
      {porVencer.length === 0 && vencidos.length === 0 ? <p>No hay expedientes por vencer ni vencidos.</p> : null}
      {grupos.map(([titulo, lista, tono]) =>
        lista.length === 0 ? null : (
          <div key={titulo} className="flex flex-wrap items-center gap-x-3 gap-y-1">
            <p className={`font-semibold ${tono}`}>{titulo}</p>
            <ul className="flex flex-wrap gap-x-3">
              {lista.map((elemento) => (
                <li key={elemento.id}>
                  <Link to={rutaDelExpedienteDeGestion(elemento.id)} className="inline-flex min-h-11 items-center whitespace-nowrap underline">
                    {elemento.numero}
                  </Link>
                </li>
              ))}
            </ul>
          </div>
        ),
      )}
    </section>
  )
}

function TablaDeExpedientes({ elementos, alArchivar }: { elementos: readonly ElementoDeBandeja[]; alArchivar: ((elemento: ElementoDeBandeja) => void) | undefined }) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full border-collapse text-left text-base">
        <thead>
          <tr className="border-b-2 border-tinta-sepia">
            {['Número', 'Trámite', 'Estudiante', 'Presentado', 'Vence', 'Plazo', 'Acciones'].map((columna) => (
              <th key={columna} scope="col" className="px-2 py-2 font-semibold">
                {columna}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {elementos.map((elemento) => (
            <tr key={elemento.id} className="border-b border-filete align-top">
              <td className="px-2 py-2">
                <Link to={rutaDelExpedienteDeGestion(elemento.id)} className="whitespace-nowrap underline">
                  {elemento.numero}
                </Link>
              </td>
              <td className="px-2 py-2">
                {elemento.tramite}
                {elemento.indicacion === undefined ? null : <p className="mt-1 text-sm text-tinta-suave">{elemento.indicacion}</p>}
              </td>
              <td className="px-2 py-2">{elemento.beneficiario ?? '—'}</td>
              <td className="px-2 py-2">{elemento.presentadoEn === undefined ? '—' : fechaDeLima(elemento.presentadoEn)}</td>
              <td className="px-2 py-2">{vencimientoDe(elemento)}</td>
              <td className="px-2 py-2">
                <EstadoDelPlazo elemento={elemento} />
              </td>
              <td className="px-2 py-2">
                {/* T425: cada fila lleva «Abrir» como en el prototipo, solo o junto a «Archivar como no presentado». */}
                <div className="flex flex-wrap items-center gap-x-4 gap-y-1">
                  <Link
                    to={rutaDelExpedienteDeGestion(elemento.id)}
                    aria-label={`Abrir el expediente ${elemento.numero}`}
                    className="inline-flex min-h-11 items-center text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
                  >
                    Abrir
                  </Link>
                  {alArchivar !== undefined && elemento.subsanacionVencida === true && elemento.version !== undefined ? (
                    <Boton
                      variante="secundario"
                      aria-label={`Archivar como no presentado el expediente ${elemento.numero}`}
                      onClick={() => alArchivar(elemento)}
                    >
                      Archivar como no presentado
                    </Boton>
                  ) : null}
                </div>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

/** Hasta cuándo se atiende el expediente o, si está observado, hasta cuándo puede subsanar el administrado. */
function vencimientoDe(elemento: ElementoDeBandeja): string {
  if (elemento.subsanarHasta !== undefined) {
    const cuando = fechaYHoraDeLima(elemento.subsanarHasta)
    return elemento.subsanacionVencida === true ? `Subsanación vencida el ${cuando}` : `Subsanar hasta el ${cuando}`
  }
  return elemento.venceEn === undefined ? '—' : fechaDeLima(elemento.venceEn)
}

/** El estado del plazo siempre lleva texto, el color solo acompaña (RNF-23). */
function EstadoDelPlazo({ elemento }: { elemento: ElementoDeBandeja }) {
  if (elemento.vencido) {
    return <Sello tono="aviso">Vencido</Sello>
  }
  if (elemento.porVencer) {
    return <Sello tono="aviso">Por vencer</Sello>
  }
  return <Sello>A tiempo</Sello>
}
