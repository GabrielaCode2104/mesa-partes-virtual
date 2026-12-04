/*
 * Pantalla 28: auditoría de la institución (T126, FR-036). Eventos de seguridad y de configuración con filtros por acción y por
 * fechas, y paginación. La API no entrega DNI, correos, celulares ni contraseñas, y la pantalla tampoco los pide: de cada entidad
 * muestra «Usted», el nombre de la persona o del área, o solo su tipo; nunca el identificador interno (T178). El motivo se
 * traduce a texto claro.
 */
import { useQuery } from '@tanstack/react-query'
import { useState, type SyntheticEvent } from 'react'
import { clienteDeApi, resolver } from '../../api/cliente'
import { Boton, CampoDeFormulario, Sello } from '../../componentes'
import {
  ACCIONES_DE_AUDITORIA,
  CAJA_DE_TABLA,
  CabeceraDeSeccion,
  CampoDeSeleccion,
  CELDA,
  CELDA_DE_ENCABEZADO,
  ErrorDeCarga,
  ROLES,
  SinSesion,
} from './comunes'
import { fechaYHoraDeLima } from '../../api/formatoDeFechas'

interface Filtros {
  accion: string
  desde: string
  hasta: string
}

const SIN_FILTROS: Filtros = { accion: '', desde: '', hasta: '' }

const ETIQUETAS_DE_ACCION: ReadonlyMap<string, string> = new Map(ACCIONES_DE_AUDITORIA.map((a) => [a.codigo, a.etiqueta]))

const ENTIDADES: Readonly<Record<string, string>> = {
  usuario: 'Usuario',
  invitacion: 'Invitación',
  area: 'Área',
  institucion: 'Institución',
  dia_inhabil: 'Día inhábil',
  horario: 'Horario',
}

function aInstante(valor: string): string | undefined {
  if (valor === '') {
    return undefined
  }
  const fecha = new Date(valor)
  return Number.isNaN(fecha.getTime()) ? undefined : fecha.toISOString()
}

/** Un código técnico (`segundo_factor`) se escribe en minúsculas, dígitos y guiones bajos; un texto con espacios o mayúsculas es libre. */
const CODIGO_TECNICO = /^[a-z][a-z0-9_]*$/

/** Motivos que la API deja en la auditoría, en texto claro (T178, RNF-16). */
const MOTIVOS: Readonly<Record<string, string>> = {
  segundo_factor: 'Verificado con segundo factor',
  recuperacion: 'Ingreso con un código de recuperación',
  credenciales_invalidas: 'Contraseña o DNI incorrectos',
  cuenta_bloqueada: 'Cuenta bloqueada temporalmente',
  intentos_agotados: 'Se agotaron los intentos del código',
  codigo_invalido: 'Código incorrecto',
  personal_de_baja: 'La persona está de baja',
  ultimo_administrador: 'La institución no puede quedarse sin administrador',
  no_puede_actuar_sobre_si_mismo: 'El administrador no puede actuar sobre su propia cuenta',
  invitacion_no_corresponde: 'La invitación no corresponde a esta cuenta',
  invitacion_invalida: 'La invitación no es válida',
  desactivado_por_la_persona: 'Desactivado por la propia persona',
  reenvio_invitacion_administrador: 'Reenvío de la invitación del administrador',
  logotipo: 'Cambio del logotipo',
}

/** Primera letra en mayúscula y guiones bajos como espacios: nunca se muestra un código tal cual. */
function humanizar(codigo: string): string {
  const texto = codigo.replaceAll('_', ' ')
  return `${texto.charAt(0).toUpperCase()}${texto.slice(1)}`
}

/**
 * Texto claro del motivo de un evento (T178, RNF-16). Un código conocido se traduce; uno desconocido se escribe con espacios en
 * lugar de guiones bajos; un texto libre (por ejemplo la referencia de una solicitud) se muestra tal cual. Sin motivo, «—».
 */
export function textoDelMotivo(motivo: string | null | undefined): string {
  if (motivo == null || motivo === '') {
    return '—'
  }
  return MOTIVOS[motivo] ?? (CODIGO_TECNICO.test(motivo) ? humanizar(motivo) : motivo)
}

/**
 * La entidad del evento sin su identificador interno (T178, RNF-16): «Usted» si es la cuenta que consulta, el tipo y el nombre de
 * la persona o del área si la API lo informa y, si no, solo el tipo. La API entrega `null` (no omite el campo) cuando el evento no
 * tiene entidad (P079, T162): `null` y `undefined` se tratan igual.
 */
export function textoDeLaEntidad(
  tipo: string | null | undefined, nombre: string | null | undefined, esUsted: boolean | undefined,
): string {
  if (esUsted === true) {
    return 'Usted'
  }
  if (tipo == null || tipo === '') {
    return '—'
  }
  const etiqueta = ENTIDADES[tipo] ?? humanizar(tipo)
  return nombre == null || nombre === '' ? etiqueta : `${etiqueta} · ${nombre}`
}

export interface PropiedadesDeLaAuditoria {
  cliente?: typeof clienteDeApi
}

export function PantallaDeAuditoria({ cliente = clienteDeApi }: PropiedadesDeLaAuditoria) {
  const [formulario, setFormulario] = useState<Filtros>(SIN_FILTROS)
  const [aplicados, setAplicados] = useState<Filtros>(SIN_FILTROS)
  const [pagina, setPagina] = useState(1)

  const auditoria = useQuery({
    queryKey: ['admin', 'auditoria', aplicados, pagina],
    queryFn: () => {
      const desde = aInstante(aplicados.desde)
      const hasta = aInstante(aplicados.hasta)
      return resolver(
        cliente.GET('/admin/auditoria', {
          params: {
            query: {
              pagina,
              ...(aplicados.accion === '' ? {} : { accion: aplicados.accion }),
              ...(desde === undefined ? {} : { desde }),
              ...(hasta === undefined ? {} : { hasta }),
            },
          },
        }),
      )
    },
  })

  function filtrar(evento: SyntheticEvent) {
    evento.preventDefault()
    setAplicados(formulario)
    setPagina(1)
  }

  const datos = auditoria.data

  return (
    <div className="flex flex-col gap-5">
      <CabeceraDeSeccion
        titulo="Auditoría"
        descripcion="Eventos de seguridad y de configuración de la institución. No muestra DNI, correos, celulares ni contraseñas."
      />
      <form
        noValidate
        aria-label="Filtros de la auditoría"
        onSubmit={filtrar}
        className="flex flex-wrap items-end gap-3.5 rounded-tarjeta bg-papel-viejo p-4"
      >
        <div className="min-w-0 flex-[1_1_14rem]">
          <CampoDeSeleccion etiqueta="Acción" value={formulario.accion} onChange={(evento) => setFormulario({ ...formulario, accion: evento.target.value })}>
            <option value="">Todas las acciones</option>
            {ACCIONES_DE_AUDITORIA.map((accion) => (
              <option key={accion.codigo} value={accion.codigo}>
                {accion.etiqueta}
              </option>
            ))}
          </CampoDeSeleccion>
        </div>
        <div className="min-w-0 flex-[1_1_12rem]">
          <CampoDeFormulario
            etiqueta="Desde"
            type="datetime-local"
            value={formulario.desde}
            onChange={(evento) => setFormulario({ ...formulario, desde: evento.target.value })}
          />
        </div>
        <div className="min-w-0 flex-[1_1_12rem]">
          <CampoDeFormulario
            etiqueta="Hasta"
            type="datetime-local"
            value={formulario.hasta}
            onChange={(evento) => setFormulario({ ...formulario, hasta: evento.target.value })}
          />
        </div>
        <Boton type="submit">Filtrar</Boton>
      </form>

      {auditoria.isError ? (
        <>
          <SinSesion error={auditoria.error} />
          <ErrorDeCarga error={auditoria.error} alReintentar={() => void auditoria.refetch()} />
        </>
      ) : datos === undefined ? (
        <div role="status" aria-busy="true" aria-label="Cargando eventos de auditoría" className="flex flex-col gap-2.5 py-2">
          <p className="text-base">Cargando eventos…</p>
          {[0, 1, 2, 3].map((fila) => (
            <div key={fila} aria-hidden="true" className="h-3.5 rounded bg-filete" />
          ))}
        </div>
      ) : datos.eventos.length === 0 ? (
        <div className="rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro px-4 py-8 text-center">
          <p className="font-titulo text-lg">No hay eventos con estos filtros</p>
          <p className="mt-2 text-base text-tinta-suave">Amplíe el rango de fechas o elija otra acción.</p>
        </div>
      ) : (
        <div className="flex flex-col gap-3">
          <div className={CAJA_DE_TABLA}>
            <table className="w-full min-w-[52rem] border-collapse">
              <thead>
                <tr>
                  <th scope="col" className={CELDA_DE_ENCABEZADO}>FECHA Y HORA</th>
                  <th scope="col" className={CELDA_DE_ENCABEZADO}>ACCIÓN</th>
                  <th scope="col" className={CELDA_DE_ENCABEZADO}>ROL DEL ACTOR</th>
                  <th scope="col" className={CELDA_DE_ENCABEZADO}>ENTIDAD</th>
                  <th scope="col" className={CELDA_DE_ENCABEZADO}>RESULTADO</th>
                  <th scope="col" className={CELDA_DE_ENCABEZADO}>MOTIVO</th>
                </tr>
              </thead>
              <tbody>
                {datos.eventos.map((evento) => (
                  <tr key={evento.id}>
                    <td className={CELDA}>{fechaYHoraDeLima(evento.ocurrioEn)}</td>
                    <td className={CELDA}>{ETIQUETAS_DE_ACCION.get(evento.accion) ?? evento.accion}</td>
                    <td className={CELDA}>
                      {evento.actorRol == null || evento.actorRol === ''
                        ? 'Sin sesión'
                        : (ROLES[evento.actorRol as keyof typeof ROLES] ?? evento.actorRol)}
                    </td>
                    <td className={CELDA}>{textoDeLaEntidad(evento.entidadTipo, evento.entidadNombre, evento.entidadEsUsted)}</td>
                    <td className={CELDA}>
                      <Sello tono={evento.resultado === 'correcto' ? 'positivo' : 'aviso'}>
                        {evento.resultado === 'correcto' ? 'CORRECTO' : 'RECHAZADO'}
                      </Sello>
                    </td>
                    <td className={CELDA}>{textoDelMotivo(evento.motivo)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className="flex flex-wrap items-center justify-end gap-3">
            <p className="mr-auto text-base text-tinta-suave">{`Página ${datos.pagina} de ${datos.totalPaginas}`}</p>
            <Boton variante="secundario" disabled={datos.pagina <= 1} onClick={() => setPagina(datos.pagina - 1)}>
              Anterior
            </Boton>
            <Boton variante="secundario" disabled={datos.pagina >= datos.totalPaginas} onClick={() => setPagina(datos.pagina + 1)}>
              Siguiente
            </Boton>
          </div>
        </div>
      )}
    </div>
  )
}
