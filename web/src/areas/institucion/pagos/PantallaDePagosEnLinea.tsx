/*
 * Pantalla 51, parte de credenciales (T274; FR-223, FR-224, RNF-15, RNF-16, RNF-27). El administrador de la institución pega el
 * token de acceso y el secreto del webhook de su cuenta de Mercado Pago; el servidor los comprueba con Mercado Pago y los guarda
 * cifrados. Los dos campos usan `CampoDeContrasena` (mostrar u ocultar por campo) y sus valores viven solo en el estado del
 * formulario: no se guardan en el almacenamiento del navegador ni en la dirección, y se limpian al guardar. La API nunca los
 * devuelve: solo informa el final del token. Pantalla de configuración sin lista: al guardar se queda con el mensaje (RNF-27).
 * La lista de pagos por reembolsar llega en el corte 7.
 */
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { CreditCard, LockKeyhole } from 'lucide-react'
import { useState, type SyntheticEvent } from 'react'
import { clienteDeApi } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { CLAVE_DE_CREDENCIALES_DE_PAGO, guardarCredencialesDePago, useCredencialesDePago } from '../../../api/pagos'
import { Aviso, Boton, CampoDeContrasena, Tarjeta } from '../../../componentes'
import { CabeceraDeSeccion, CasillaDeConfirmacion, ErrorDeCarga, mensajeDe, SinSesion } from '../comunes'

interface Propiedades {
  cliente?: typeof clienteDeApi
}

const ID_DEL_TOKEN = 'credencial-token'
const ID_DEL_SECRETO = 'credencial-secreto'

/*
 * FR-290 (T383): `new-password` y nombres propios, que el navegador no asocia a una cuenta, para que no ofrezca contraseñas
 * guardadas en estos campos ni pida guardar el token como si fuera una contraseña.
 */
const NOMBRE_DEL_TOKEN = 'mercado-pago-token-de-acceso'
const NOMBRE_DEL_SECRETO = 'mercado-pago-secreto-del-webhook'

export function PantallaDePagosEnLinea({ cliente = clienteDeApi }: Propiedades) {
  const consultas = useQueryClient()
  const credenciales = useCredencialesDePago(cliente)
  const [token, setToken] = useState('')
  const [secreto, setSecreto] = useState('')
  const [deProduccion, setDeProduccion] = useState<boolean>()
  const [errores, setErrores] = useState<{ token?: string; secreto?: string }>({})
  const [guardadas, setGuardadas] = useState(false)
  const [fallo, setFallo] = useState<{ error: unknown; vez: number }>()
  // Cambia en cada guardado: los campos se vuelven a montar y quedan ocultos con el ícono del ojo abierto (FR-290).
  const [guardados, setGuardados] = useState(0)

  const guardar = useMutation({
    mutationFn: (modo: 'prueba' | 'produccion') => guardarCredencialesDePago({ accessToken: token, webhookSecret: secreto, modo }, cliente),
    onMutate: () => {
      setFallo(undefined)
      setGuardadas(false)
    },
    onSuccess: (estado) => {
      consultas.setQueryData(CLAVE_DE_CREDENCIALES_DE_PAGO, estado)
      setToken('')
      setSecreto('')
      setGuardadas(true)
      setGuardados((vez) => vez + 1)
    },
    // Si falla, lo escrito se conserva (RNF-27).
    onError: (error) => setFallo({ error, vez: Date.now() }),
  })

  if (credenciales.isPending) {
    return (
      <p role="status" aria-busy="true" className="py-6 text-base">
        Cargando, un momento…
      </p>
    )
  }
  if (credenciales.isError) {
    return (
      <>
        <SinSesion error={credenciales.error} />
        <ErrorDeCarga error={credenciales.error} alReintentar={() => void credenciales.refetch()} />
      </>
    )
  }

  const estado = credenciales.data
  const enPrueba = deProduccion === undefined ? estado.modo !== 'produccion' : !deProduccion

  function alGuardar(evento: SyntheticEvent) {
    evento.preventDefault()
    const nuevos = {
      ...(token.trim() === '' ? { token: 'Pegue el token de acceso.' } : {}),
      ...(secreto.trim() === '' ? { secreto: 'Pegue el secreto del webhook.' } : {}),
    }
    setErrores(nuevos)
    if (nuevos.token !== undefined || nuevos.secreto !== undefined) {
      document.getElementById(nuevos.token !== undefined ? ID_DEL_TOKEN : ID_DEL_SECRETO)?.focus()
      return
    }
    guardar.mutate(enPrueba ? 'prueba' : 'produccion')
  }

  return (
    <div className="flex flex-col gap-5">
      <CabeceraDeSeccion
        titulo="Pagos en línea"
        descripcion="Conecte la cuenta de Mercado Pago de su institución. El dinero de los trámites llega a esa cuenta."
      />
      {guardadas ? (
        <Aviso tono="exito">Las credenciales se guardaron cifradas y la conexión con Mercado Pago funciona. Ya puede cobrar trámites con costo.</Aviso>
      ) : null}
      {fallo === undefined ? null : <ErrorAlGuardar key={fallo.vez} error={fallo.error} />}
      {estado.configuradas ? (
        <Aviso tono="exito">
          <p className="font-semibold">Pago en línea habilitado</p>
          <p>
            {estado.tokenFin === undefined
              ? 'Credenciales configuradas. Por seguridad no se muestran.'
              : `Credenciales configuradas. El token termina en ····${estado.tokenFin}. Por seguridad no se muestra completo.`}
          </p>
        </Aviso>
      ) : (
        <Aviso>
          Mientras no configure las credenciales, los administrados verán que la institución aún no habilitó el pago en línea y no podrán
          pagar trámites con costo.
        </Aviso>
      )}
      <div className="grid items-start gap-4.5 [grid-template-columns:repeat(auto-fit,minmax(320px,1fr))]">
        <Tarjeta>
          <h2 className="font-titulo text-lg">Credenciales</h2>
          <form noValidate onSubmit={alGuardar} className="mt-3 flex flex-col gap-4">
            <CampoDeContrasena
              key={`token-${guardados}`}
              id={ID_DEL_TOKEN}
              name={NOMBRE_DEL_TOKEN}
              etiqueta="Token de acceso"
              autoComplete="new-password"
              queOculta="credencial"
              placeholder="Pegue aquí el token de acceso"
              ayuda="Se guarda cifrado. Nadie puede verlo después de guardarlo."
              value={token}
              onChange={(evento) => setToken(evento.target.value)}
              error={errores.token}
            />
            <CampoDeContrasena
              key={`secreto-${guardados}`}
              id={ID_DEL_SECRETO}
              name={NOMBRE_DEL_SECRETO}
              etiqueta="Secreto del webhook"
              autoComplete="new-password"
              queOculta="credencial"
              placeholder="Pegue aquí el secreto del webhook"
              ayuda="Sirve para comprobar que los avisos de pago vienen de Mercado Pago."
              value={secreto}
              onChange={(evento) => setSecreto(evento.target.value)}
              error={errores.secreto}
            />
            <CasillaDeConfirmacion marcada={enPrueba} alCambiar={(marcada) => setDeProduccion(!marcada)}>
              Son credenciales de prueba (no se cobra dinero real)
            </CasillaDeConfirmacion>
            <Boton type="submit" className="self-start" cargando={guardar.isPending}>
              {guardar.isPending ? 'Comprobando con Mercado Pago…' : 'Guardar y comprobar'}
            </Boton>
          </form>
        </Tarjeta>
        <Tarjeta>
          <h2 className="font-titulo text-lg">Dirección de notificación</h2>
          <p className="mt-1.5 text-sm text-tinta-suave">
            Copie esta dirección en el panel de Mercado Pago, en Webhooks. Mercado Pago avisará aquí cada pago.
          </p>
          <p className="mt-2.5 rounded-control bg-papel-viejo p-3 text-sm [overflow-wrap:anywhere]">{estado.urlDeNotificacion ?? '—'}</p>
          <div className="mt-3.5 flex items-start gap-2.5">
            <LockKeyhole aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-cuero-verde" />
            <p className="text-sm">
              El sistema solo confirma un pago cuando el aviso trae la firma correcta y Mercado Pago confirma el pago al consultarlo.
              Volver desde su página no confirma nada.
            </p>
          </div>
          <div className="mt-2.5 flex items-start gap-2.5">
            <CreditCard aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-cuero-verde" />
            <p className="text-sm">Esta plataforma nunca recibe ni guarda datos de tarjeta.</p>
          </div>
        </Tarjeta>
      </div>
    </div>
  )
}

/** Error al guardar con lo que ocurrió y cómo seguir (RNF-16); el aviso toma el foco. */
function ErrorAlGuardar({ error }: { error: unknown }) {
  if (error instanceof ErrorDeApi && error.codigo === 'credenciales_pago_invalidas') {
    return (
      <Aviso tono="error">
        <p className="font-semibold">No se pudo conectar con Mercado Pago</p>
        <p>
          Mercado Pago no reconoció esas credenciales. Cópielas otra vez desde su cuenta de Mercado Pago y compruebe que no tengan espacios.
          No se guardó nada.
        </p>
      </Aviso>
    )
  }
  return <Aviso tono="error">{mensajeDe(error)}</Aviso>
}
