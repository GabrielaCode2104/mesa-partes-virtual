/*
 * Pantalla 14: lista de instituciones (T086, FR-001, FR-002, FR-003, FR-040). El orden lo resuelve la API; la búsqueda
 * envía el término en el cuerpo, nunca en la dirección (RNF-12, FR-035). Acciones por institución: editar, desactivar o
 * reactivar y restablecer el segundo factor de su administrador. La corrección de subdominio con redirección está
 * diferida (FR-042) y no se ofrece.
 */
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { Link, Navigate, useLocation, useNavigate } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { Aviso, Boton, CampoDeFormulario, EstadoVacio, Sello } from '../../../componentes'
import { RUTAS } from '../../../rutas/areas'
import {
  DialogoDeConfirmacion,
  DialogoDeEdicion,
  DialogoDeReenvioDeInvitacion,
  type InstitucionDePlataforma,
} from './DialogosDeInstitucion'
import { DialogoDeRestablecimiento } from './RestablecerSegundoFactor'

const CLAVE_DE_LAS_INSTITUCIONES = ['plataforma', 'instituciones'] as const
const MINIMO_DE_LA_BUSQUEDA = 2

type TipoDeAccion = 'editar' | 'desactivar' | 'reactivar' | 'restablecer' | 'reenviar'

type Accion = { tipo: TipoDeAccion; institucion: InstitucionDePlataforma } | null

function plural(cantidad: number, singular: string, pluralDe: string): string {
  return `${cantidad} ${cantidad === 1 ? singular : pluralDe}`
}

export interface PropiedadesDeLaLista {
  cliente?: typeof clienteDeApi
}

/**
 * Estado con que la pantalla 8 vuelve a esta lista al registrar una institución (RNF-27, enmienda 6 del módulo 2): el éxito
 * y, si la subida del logotipo falló, su motivo. Viaja en el estado de la navegación y se limpia al mostrarse.
 */
export interface EstadoDeLaListaDeInstituciones {
  institucionRegistrada: true
  fallaDelLogotipo?: string
}

function leerEstado(estado: unknown): EstadoDeLaListaDeInstituciones | null {
  const posible = estado as Partial<EstadoDeLaListaDeInstituciones> | null
  return posible?.institucionRegistrada === true
    ? { institucionRegistrada: true, ...(typeof posible.fallaDelLogotipo === 'string' ? { fallaDelLogotipo: posible.fallaDelLogotipo } : {}) }
    : null
}

export function PantallaDeListaDeInstituciones({ cliente = clienteDeApi }: PropiedadesDeLaLista) {
  const consultas = useQueryClient()
  const ubicacion = useLocation()
  const navegar = useNavigate()
  const [registro] = useState(() => leerEstado(ubicacion.state))
  const [termino, setTermino] = useState<string | null>(null)
  const [texto, setTexto] = useState('')
  const [errorDeBusqueda, setErrorDeBusqueda] = useState<string | undefined>()
  const [accion, setAccion] = useState<Accion>(null)
  const [aviso, setAviso] = useState<string | null>(
    registro === null ? null : 'Institución registrada. Enviamos la invitación al primer administrador.',
  )
  const [fallaDelLogotipo, setFallaDelLogotipo] = useState<string | undefined>(registro?.fallaDelLogotipo)
  // El aviso del registro viaja en el estado de la navegación; se limpia del historial para que no reaparezca al recargar.
  useEffect(() => {
    if (leerEstado(ubicacion.state) !== null) {
      void navegar(ubicacion.pathname, { replace: true, state: null })
    }
  }, [navegar, ubicacion.pathname, ubicacion.state])

  const lista = useQuery({
    queryKey: [...CLAVE_DE_LAS_INSTITUCIONES, termino],
    queryFn: () =>
      termino === null
        ? resolver(cliente.GET('/plataforma/instituciones'))
        : resolver(cliente.POST('/plataforma/instituciones/buscar', { body: { termino, pagina: 1 } })),
  })

  async function terminarAccion(mensaje: string) {
    await consultas.invalidateQueries({ queryKey: CLAVE_DE_LAS_INSTITUCIONES })
    setAccion(null)
    setFallaDelLogotipo(undefined)
    setAviso(mensaje)
  }

  function buscar(evento: React.SyntheticEvent) {
    evento.preventDefault()
    const buscado = texto.trim()
    if (buscado.length < MINIMO_DE_LA_BUSQUEDA) {
      setErrorDeBusqueda(`Escriba al menos ${MINIMO_DE_LA_BUSQUEDA} caracteres para buscar.`)
      return
    }
    setErrorDeBusqueda(undefined)
    setTermino(buscado)
  }

  function mostrarTodas() {
    setTexto('')
    setErrorDeBusqueda(undefined)
    setTermino(null)
  }

  if (lista.error instanceof ErrorDeApi && lista.error.codigo === 'no_autenticado') {
    return <Navigate to={RUTAS.administrado.ingresar} replace />
  }

  return (
    <div className="flex flex-col gap-5">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="font-titulo text-2xl">Instituciones</h1>
          {lista.data !== undefined ? (
            <p className="mt-1 text-base text-tinta-suave">
              {plural(lista.data.instituciones.length, 'institución registrada', 'instituciones registradas')} ·{' '}
              {plural(lista.data.superadministradoresActivos, 'superadministrador activo', 'superadministradores activos')}
            </p>
          ) : null}
        </div>
        <Boton asChild>
          <Link to={RUTAS.plataforma.nuevaInstitucion}>Registrar institución</Link>
        </Boton>
      </div>

      <form noValidate onSubmit={buscar} className="flex flex-wrap items-start gap-3" role="search">
        <div className="min-w-0 flex-[1_1_16rem] sm:max-w-sm">
          <CampoDeFormulario
            etiqueta="Buscar institución"
            type="search"
            placeholder="Nombre o subdominio"
            maxLength={100}
            value={texto}
            onChange={(evento) => setTexto(evento.target.value)}
            error={errorDeBusqueda}
          />
        </div>
        <Boton type="submit" variante="secundario" className="mt-7">
          Buscar
        </Boton>
        {termino !== null ? (
          <Boton variante="secundario" className="mt-7" onClick={mostrarTodas}>
            Mostrar todas
          </Boton>
        ) : null}
      </form>

      {aviso !== null ? <Aviso tono="exito">{aviso}</Aviso> : null}
      {fallaDelLogotipo !== undefined ? (
        <Aviso tono="error">
          La institución quedó registrada, pero no se pudo subir el logotipo. {fallaDelLogotipo} Puede subirlo después con «Editar» en
          esta lista.
        </Aviso>
      ) : null}

      {lista.isPending ? (
        <p role="status" aria-busy="true" className="py-6 text-center text-base">
          Cargando instituciones…
        </p>
      ) : null}
      {lista.isError ? (
        <Aviso tono="error">
          <p>{lista.error instanceof ErrorDeApi ? lista.error.message : 'No pudimos cargar las instituciones. Revise su conexión y pulse «Reintentar».'}</p>
          <Boton variante="secundario" className="mt-2" onClick={() => void lista.refetch()}>
            Reintentar
          </Boton>
        </Aviso>
      ) : null}
      {lista.data !== undefined && lista.data.instituciones.length === 0 ? (
        termino === null ? (
          <EstadoVacio titulo="Aún no hay instituciones" descripcion="Registre la primera institución con el botón «Registrar institución»." />
        ) : (
          <EstadoVacio titulo="No hay instituciones que coincidan con la búsqueda." descripcion="Revise el término o muestre todas las instituciones." />
        )
      ) : null}
      {lista.data !== undefined && lista.data.instituciones.length > 0 ? (
        <div className="overflow-x-auto rounded-tarjeta border border-filete bg-papel-claro">
          <table className="w-full min-w-[46rem] border-collapse text-left">
            <caption className="sr-only">Instituciones registradas</caption>
            <thead>
              <tr className="border-b border-dorado text-sm tracking-wider text-tinta-tenue">
                <th scope="col" className="p-3 font-semibold">INSTITUCIÓN</th>
                <th scope="col" className="p-3 font-semibold">TIPO</th>
                <th scope="col" className="p-3 font-semibold">SUBDOMINIO</th>
                <th scope="col" className="p-3 font-semibold">ESTADO</th>
                <th scope="col" className="p-3 font-semibold">ACCIONES</th>
              </tr>
            </thead>
            <tbody>
              {lista.data.instituciones.map((institucion) => (
                <FilaDeInstitucion key={institucion.id} institucion={institucion} alElegir={(tipo) => setAccion({ tipo, institucion })} />
              ))}
            </tbody>
          </table>
        </div>
      ) : null}

      {accion?.tipo === 'desactivar' ? (
        <DialogoDeConfirmacion
          titulo={`Desactivar ${accion.institucion.nombre}`}
          descripcion="Se cerrarán las sesiones de la institución. Sus datos se conservan."
          etiquetaDeConfirmar="Desactivar"
          alConfirmar={() =>
            resolver(cliente.POST('/plataforma/instituciones/{institucionId}/desactivar', { params: { path: { institucionId: accion.institucion.id } } }))
          }
          alTerminar={() => void terminarAccion('Institución desactivada.')}
          alCerrar={() => setAccion(null)}
        />
      ) : null}
      {accion?.tipo === 'reactivar' ? (
        <DialogoDeConfirmacion
          titulo={`Reactivar ${accion.institucion.nombre}`}
          descripcion="La institución volverá a estar disponible para su administrador, su personal y los administrados."
          etiquetaDeConfirmar="Reactivar"
          alConfirmar={() =>
            resolver(cliente.POST('/plataforma/instituciones/{institucionId}/reactivar', { params: { path: { institucionId: accion.institucion.id } } }))
          }
          alTerminar={() => void terminarAccion('Institución reactivada.')}
          alCerrar={() => setAccion(null)}
        />
      ) : null}
      {accion?.tipo === 'restablecer' ? (
        <DialogoDeRestablecimiento institucion={accion.institucion} cliente={cliente} alTerminar={terminarAccion} alCerrar={() => setAccion(null)} />
      ) : null}
      {accion?.tipo === 'reenviar' ? (
        <DialogoDeReenvioDeInvitacion institucion={accion.institucion} cliente={cliente} alTerminar={terminarAccion} alCerrar={() => setAccion(null)} />
      ) : null}
      {accion?.tipo === 'editar' ? (
        <DialogoDeEdicion institucion={accion.institucion} cliente={cliente} alTerminar={terminarAccion} alCerrar={() => setAccion(null)} />
      ) : null}
    </div>
  )
}

function FilaDeInstitucion({
  institucion,
  alElegir,
}: {
  institucion: InstitucionDePlataforma
  alElegir: (tipo: TipoDeAccion) => void
}) {
  const activa = institucion.estado === 'activa'
  const clase = 'min-h-11 px-3 py-1.5 text-base'

  return (
    <tr className="border-b border-filete last:border-b-0">
      <th scope="row" className="p-3 font-normal">{institucion.nombre}</th>
      <td className="p-3">{institucion.tipo === 'publica' ? 'Pública' : 'Privada'}</td>
      <td className="p-3">{institucion.subdominio}</td>
      <td className="p-3">
        <Sello tono={activa ? 'positivo' : 'aviso'}>{activa ? 'ACTIVA' : 'DESACTIVADA'}</Sello>
      </td>
      <td className="p-3">
        <div className="flex flex-wrap gap-2">
          <Boton variante="secundario" className={clase} aria-label={`Editar ${institucion.nombre}`} onClick={() => alElegir('editar')}>
            Editar
          </Boton>
          {activa ? (
            <Boton variante="secundario" className={clase} aria-label={`Desactivar ${institucion.nombre}`} onClick={() => alElegir('desactivar')}>
              Desactivar
            </Boton>
          ) : (
            <Boton variante="secundario" className={clase} aria-label={`Reactivar ${institucion.nombre}`} onClick={() => alElegir('reactivar')}>
              Reactivar
            </Boton>
          )}
          <Boton
            variante="secundario"
            className={clase}
            aria-label={`Restablecer el segundo factor del administrador de ${institucion.nombre}`}
            onClick={() => alElegir('restablecer')}
          >
            Restablecer el segundo factor
          </Boton>
          {/* T149: solo si está activa y todavía no tiene administrador; con él, reenviar respondería 409 (institucion_con_administrador). */}
          {activa && !institucion.tieneAdministrador ? (
            <>
              <p className="w-full text-sm text-tinta-suave">Sin administrador aún</p>
              <Boton
                variante="secundario"
                className={clase}
                aria-label={`Reenviar la invitación del primer administrador de ${institucion.nombre}`}
                onClick={() => alElegir('reenviar')}
              >
                Reenviar invitación
              </Boton>
            </>
          ) : null}
        </div>
      </td>
    </tr>
  )
}
