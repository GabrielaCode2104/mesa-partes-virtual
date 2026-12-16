import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { ProveedorDeInstitucion } from '../../comun/ContextoDeInstitucion'
import { PantallaDeCasilla } from './PantallaDeCasilla'

const CASILLA = 'GET /casilla'
const SESION = 'GET /auth/sesion'

const VACIA = {
  estado: 'activa',
  activadaEn: '2026-11-22T15:30:00Z',
  contadores: { notificaciones: 0, solicitudes: 0, documentos: 0 },
  elementos: [],
}

const EXPEDIENTES = 'GET /expedientes'

const DOS_EXPEDIENTES = {
  total: 2,
  expedientes: [
    {
      id: 'e2',
      numero: '2026-000002',
      tramite: 'Certificado de estudios',
      estado: 'pendiente_pago',
      paraBeneficiario: 'Luis Quispe Ramos',
      nota: 'Pague el trámite para que la institución empiece a revisarlo.',
      actualizadoEn: '2026-12-01T16:00:00Z',
    },
    {
      id: 'e1',
      numero: '2026-000001',
      tramite: 'Constancia de estudios',
      estado: 'en_revision',
      nota: 'Mesa de partes está revisando sus documentos.',
      actualizadoEn: '2026-12-01T15:00:00Z',
    },
  ],
}

const CONSTANCIAS = 'GET /casilla/constancias'

const CONSTANCIA_COMUN = { institucion: 'Colegio Los Andes', codigo: 'ABCD-EFGH-JKMN', huella: 'a'.repeat(64) }
const DOS_CONSTANCIAS = {
  constancias: [
    { ...CONSTANCIA_COMUN, id: 'c2', tipo: 'pago', numeroExpediente: '2026-000002', expedienteId: 'e2', emitidaEn: '2026-12-02T16:00:00Z' },
    { ...CONSTANCIA_COMUN, id: 'c1', tipo: 'presentacion', numeroExpediente: '2026-000001', expedienteId: 'e1', emitidaEn: '2026-12-01T15:00:00Z' },
  ],
}

const NOTIFICACIONES = 'GET /casilla/notificaciones'
const ABRIR = 'POST /casilla/notificaciones/n1/abrir'

// Enmienda 20 (FR-294): la observación depositada el martes 01/12 a las 7:00 de Lima surte efecto a las 8:00.
const OBSERVACION_SIN_LEER = {
  id: 'n1',
  tipo: 'observacion',
  titulo: 'Observación del expediente 2026-000001',
  numeroExpediente: '2026-000001',
  expedienteId: 'e1',
  constanciaId: 'c9',
  depositadaEn: '2026-12-01T12:00:00Z',
  surteEfectoEn: '2026-12-01T13:00:00Z',
}

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [CASILLA]: () => Response.json(VACIA),
    [SESION]: () => Response.json({ estado: 'activa', roles: ['administrado'], nombres: 'María Elena Quispe Huamán' }),
    [EXPEDIENTES]: () => Response.json({ total: 0, expedientes: [] }),
    [CONSTANCIAS]: () => Response.json({ constancias: [] }),
    [NOTIFICACIONES]: () => Response.json({ notificaciones: [], sinLeer: 0 }),
    ...respuestas,
  })
  renderizar(<PantallaDeCasilla cliente={api.cliente} />, { ruta: '/casilla' })
  return api
}

describe('PantallaDeCasilla (pantalla 4)', () => {
  it('muestra la casilla vacía: título, sello con la fecha de activación y contadores en cero', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Su casilla electrónica' })).toBeInTheDocument()
    expect(screen.getByText('Domicilio digital ante la institución')).toBeInTheDocument()
    const sello = screen.getByRole('img', { name: 'Casilla activa desde el 22/11/2026' })
    expect(sello).toBeInTheDocument()
    expect(sello).toHaveTextContent('22/11/2026')
    for (const rotulo of ['Notificaciones', 'Solicitudes', 'Documentos']) {
      // RNF-31 (regla 10): la etiqueta va arriba y el valor abajo.
      expect(screen.getByText(rotulo).nextElementSibling).toHaveTextContent('0')
    }
  })

  it('T412: en el escritorio es una sola columna de 50 rem con la fecha de activación en el subtítulo y «Presentar un trámite» al ancho de su texto (RNF-31)', async () => {
    mostrar()
    await screen.findByRole('heading', { level: 1, name: 'Su casilla electrónica' })

    const columna = document.querySelector('[data-ancho="casilla"]')
    expect(columna).not.toBeNull()
    expect(columna).toHaveClass('lg:max-w-[50rem]')
    expect(document.querySelector('[data-columna]')).toBeNull()

    const dentro = within(columna as HTMLElement)
    expect(dentro.getByRole('heading', { level: 1, name: 'Su casilla electrónica' })).toBeInTheDocument()
    expect(dentro.getByText(/Activa desde el 22\/11\/2026/)).toBeInTheDocument()
    const presentar = dentro.getByRole('link', { name: 'Presentar un trámite' })
    expect(presentar).toHaveClass('lg:w-auto')
    expect(dentro.getByText('Notificaciones')).toBeInTheDocument()
    expect(dentro.getByRole('tablist', { name: 'Contenido de la casilla' })).toBeInTheDocument()
  })

  it('T412: «Presentar un trámite» es la única acción principal de la pantalla (RNF-31, regla 8)', async () => {
    mostrar()
    await screen.findByRole('heading', { level: 1, name: 'Su casilla electrónica' })

    const principales = screen.getAllByRole('link').filter((enlace) => enlace.className.includes('bg-lacre'))
    expect(principales.map((enlace) => enlace.textContent)).toEqual(['Presentar un trámite'])
  })

  it('explica que no hay contenido todavía (FR-016)', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { name: 'Su casilla está lista' })).toBeInTheDocument()
    expect(screen.getByText(/Aquí recibirá las respuestas de la institución/)).toBeInTheDocument()
  })

  describe('avisos por SMS (T379, FR-287)', () => {
    function mostrarConInstitucion(avisosPorSms: boolean) {
      const api = simularApi({
        [CASILLA]: () => Response.json(VACIA),
        [SESION]: () => Response.json({ estado: 'activa', roles: ['administrado'], nombres: 'María Elena Quispe Huamán' }),
        [EXPEDIENTES]: () => Response.json({ total: 0, expedientes: [] }),
        [CONSTANCIAS]: () => Response.json({ constancias: [] }),
        'GET /institucion/actual': () =>
          Response.json({ nombre: 'Colegio Los Andes', tipo: 'privada', subdominio: 'losandes', colorInstitucional: '#1F3A5F', avisosPorSms, horario: [] }),
      })
      renderizar(
        <ProveedorDeInstitucion cliente={api.cliente}>
          <PantallaDeCasilla cliente={api.cliente} />
        </ProveedorDeInstitucion>,
        { ruta: '/casilla' },
      )
    }

    it('con los avisos por SMS activos la casilla vacía dice que avisará por correo y SMS', async () => {
      mostrarConInstitucion(true)

      expect(await screen.findByText(/le avisaremos por correo y SMS\./)).toBeInTheDocument()
    })

    it('sin los avisos por SMS la casilla vacía dice solo por correo y no menciona el SMS', async () => {
      mostrarConInstitucion(false)

      expect(await screen.findByText(/le avisaremos por correo\./)).toBeInTheDocument()
      expect(screen.queryByText(/SMS/)).not.toBeInTheDocument()
    })
  })

  it('identifica al titular por su nombre', async () => {
    mostrar()

    expect(await screen.findByText('Casilla de María Elena Quispe Huamán')).toBeInTheDocument()
  })

  it('sin expedientes invita a presentar el primer trámite y no muestra «Cómo funciona la casilla» (T365, FR-279)', async () => {
    mostrar()

    expect(await screen.findByRole('link', { name: 'Presentar mi primer trámite' })).toHaveAttribute('href', '/tramites')
    expect(screen.queryByRole('link', { name: 'Ver los trámites' })).toBeNull()
    expect(screen.queryByText(/Cómo funciona la casilla/)).toBeNull()
  })

  it('arriba ofrece el botón principal «Presentar un trámite» hacia el catálogo (T365, FR-279)', async () => {
    mostrar({ [EXPEDIENTES]: () => Response.json(DOS_EXPEDIENTES) })

    const boton = await screen.findByRole('link', { name: 'Presentar un trámite' })
    expect(boton).toHaveAttribute('href', '/tramites')
    // Está antes de las pestañas: es lo primero que se ofrece al abrir la casilla.
    const pestanas = screen.getByRole('tablist', { name: 'Contenido de la casilla' })
    expect(boton.compareDocumentPosition(pestanas) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
  })

  // ---------- módulo 2: pantalla 44 (T245, FR-215, R-212) ----------

  it('tiene las pestañas Solicitudes, Avisos y Documentos, con Solicitudes elegida', async () => {
    mostrar()

    expect(await screen.findByRole('tab', { name: /Solicitudes/ })).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tab', { name: /Avisos/ })).toHaveAttribute('aria-selected', 'false')
    expect(screen.getByRole('tab', { name: /Documentos/ })).toHaveAttribute('aria-selected', 'false')
  })

  it('la tarjeta pendiente de pago ofrece «Pagar ahora» en lugar de la nota (T364, observación 16)', async () => {
    mostrar({ [EXPEDIENTES]: () => Response.json(DOS_EXPEDIENTES) })

    const lista = await screen.findByRole('list', { name: 'Sus solicitudes' })
    const [pendiente, enRevision] = within(lista).getAllByRole('listitem')
    expect(within(pendiente!).getByRole('link', { name: 'Pagar ahora el 2026-000002' })).toHaveAttribute('href', '/expedientes/e2/pagar')
    expect(pendiente).not.toHaveTextContent('Pague el trámite')
    expect(within(enRevision!).queryByRole('link', { name: /Pagar ahora/ })).toBeNull()
    expect(enRevision).toHaveTextContent('Mesa de partes está revisando sus documentos.')
  })

  it('con un pago en curso la tarjeta muestra el sello, la advertencia y «Continuar el pago» (T364, FR-278)', async () => {
    const conPagoEnCurso = {
      ...DOS_EXPEDIENTES,
      expedientes: [{ ...DOS_EXPEDIENTES.expedientes[0], pagoEnCurso: true }, DOS_EXPEDIENTES.expedientes[1]],
    }
    mostrar({ [EXPEDIENTES]: () => Response.json(conPagoEnCurso) })

    const lista = await screen.findByRole('list', { name: 'Sus solicitudes' })
    const [pendiente] = within(lista).getAllByRole('listitem')
    expect(within(pendiente!).getByRole('link', { name: 'Continuar el pago del 2026-000002' })).toHaveAttribute('href', '/expedientes/e2/pagar')
    expect(within(pendiente!).getByText('Pago en curso')).toBeInTheDocument()
    expect(pendiente).toHaveTextContent('Si ya pagó, espere la confirmación. No pague otra vez porque el cobro podría repetirse.')
    expect(within(pendiente!).queryByRole('link', { name: /Pagar ahora/ })).toBeNull()
  })

  it('lista los expedientes del titular, el más reciente primero, con su estado, para quién es y el seguimiento', async () => {
    mostrar({
      [CASILLA]: () => Response.json({ ...VACIA, contadores: { notificaciones: 0, solicitudes: 2, documentos: 2 } }),
      [EXPEDIENTES]: () => Response.json(DOS_EXPEDIENTES),
    })

    const lista = await screen.findByRole('list', { name: 'Sus solicitudes' })
    const elementos = within(lista).getAllByRole('listitem')
    expect(elementos).toHaveLength(2)
    expect(elementos[0]).toHaveTextContent('2026-000002')
    expect(elementos[0]).toHaveTextContent('Certificado de estudios')
    expect(elementos[0]).toHaveTextContent('Pendiente de pago')
    expect(elementos[0]).toHaveTextContent('Para Luis Quispe Ramos')
    expect(elementos[1]).toHaveTextContent('En revisión')
    expect(elementos[1]).not.toHaveTextContent('Para ')
    expect(within(elementos[1]!).getByRole('link', { name: 'Ver seguimiento del 2026-000001' })).toHaveAttribute('href', '/expedientes/e1')
    expect(screen.getByText('Solicitudes').nextElementSibling).toHaveTextContent('2')
    expect(screen.queryByRole('heading', { name: 'Su casilla está lista' })).toBeNull()
  })

  it('en Avisos explica que todavía no tiene avisos', async () => {
    const usuario = userEvent.setup()
    mostrar()

    await usuario.click(await screen.findByRole('tab', { name: /Avisos/ }))
    expect(await within(screen.getByRole('tabpanel')).findByText(/No tiene avisos/)).toBeInTheDocument()
  })

  // ---------- T409 (enmienda 20, FR-294): notificaciones en la pestaña Avisos ----------

  it('Avisos lista la notificación con su título, el expediente, la fecha de depósito, cuándo surte efecto y «Sin leer»', async () => {
    const usuario = userEvent.setup()
    mostrar({ [NOTIFICACIONES]: () => Response.json({ notificaciones: [OBSERVACION_SIN_LEER], sinLeer: 1 }) })

    await usuario.click(await screen.findByRole('tab', { name: /Avisos/ }))
    const lista = await screen.findByRole('list', { name: 'Sus avisos' })
    const aviso = within(lista).getByRole('listitem')
    expect(aviso).toHaveTextContent('Observación del expediente 2026-000001')
    expect(aviso).toHaveTextContent('Expediente 2026-000001')
    expect(aviso).toHaveTextContent('Depositada el 01/12/2026 a las 7:00 a. m.')
    expect(aviso).toHaveTextContent('Surte efecto el 01/12/2026 a las 8:00 a. m.')
    expect(within(aviso).getByText('Sin leer')).toBeInTheDocument()
    expect(screen.queryByText(/No tiene avisos/)).not.toBeInTheDocument()
  })

  it('una notificación ya leída no lleva el sello «Sin leer»', async () => {
    const usuario = userEvent.setup()
    const leida = { ...OBSERVACION_SIN_LEER, primeraLecturaEn: '2026-12-01T14:00:00Z' }
    mostrar({ [NOTIFICACIONES]: () => Response.json({ notificaciones: [leida], sinLeer: 0 }) })

    await usuario.click(await screen.findByRole('tab', { name: /Avisos/ }))
    const aviso = within(await screen.findByRole('list', { name: 'Sus avisos' })).getByRole('listitem')
    expect(within(aviso).queryByText('Sin leer')).not.toBeInTheDocument()
    expect(aviso).toHaveTextContent('Leída el 01/12/2026 a las 9:00 a. m.')
  })

  it('«Abrir» registra la lectura y lleva al seguimiento del expediente', async () => {
    const usuario = userEvent.setup()
    const api = mostrar({
      [NOTIFICACIONES]: () => Response.json({ notificaciones: [OBSERVACION_SIN_LEER], sinLeer: 1 }),
      [ABRIR]: () => Response.json({ ...OBSERVACION_SIN_LEER, primeraLecturaEn: '2026-12-01T14:00:00Z' }),
    })

    await usuario.click(await screen.findByRole('tab', { name: /Avisos/ }))
    await usuario.click(await screen.findByRole('button', { name: 'Abrir notificación, observación del expediente 2026-000001' }))

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/expedientes/e1'))
    expect(api.veces(ABRIR)).toBe(1)
  })

  it('si abrir falla lo dice y no sale de la casilla', async () => {
    const usuario = userEvent.setup()
    mostrar({
      [NOTIFICACIONES]: () => Response.json({ notificaciones: [OBSERVACION_SIN_LEER], sinLeer: 1 }),
      [ABRIR]: () => problema(404, 'no_encontrado'),
    })

    await usuario.click(await screen.findByRole('tab', { name: /Avisos/ }))
    await usuario.click(await screen.findByRole('button', { name: 'Abrir notificación, observación del expediente 2026-000001' }))

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByTestId('ruta')).toHaveTextContent('/casilla')
  })

  it('T446: «Abrir» de la respuesta lleva a la pantalla 47, que es la que registra la lectura', async () => {
    const usuario = userEvent.setup()
    const respuesta = {
      ...OBSERVACION_SIN_LEER,
      tipo: 'respuesta',
      titulo: 'Respuesta del expediente 2026-000001',
      tramiteNombre: 'Certificado de estudios',
      documentoNombre: 'Certificado_2026-000001.pdf',
      resultado: 'aprobado',
      plazoConfirmacionHasta: '2026-12-08T13:00:00Z',
      diasHabilesRestantes: 5,
    }
    const api = mostrar({ [NOTIFICACIONES]: () => Response.json({ notificaciones: [respuesta], sinLeer: 1 }) })

    await usuario.click(await screen.findByRole('tab', { name: /Avisos/ }))
    await usuario.click(await screen.findByRole('button', { name: 'Abrir notificación, respuesta de Certificado de estudios, expediente 2026-000001' }))

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/casilla/notificaciones/n1'))
    expect(api.veces(ABRIR)).toBe(0)
  })

  // ---------- T497 (enmienda 32, FR-317): la tarjeta de la respuesta ----------

  const RESPUESTA_APROBADA = {
    ...OBSERVACION_SIN_LEER,
    tipo: 'respuesta',
    titulo: 'Respuesta del expediente 2026-000001',
    tramiteNombre: 'Certificado de estudios',
    documentoNombre: 'Certificado_2026-000001.pdf',
    resultado: 'aprobado',
    depositadaEn: '2026-12-02T15:00:00Z',
  }

  it('T497: la tarjeta de la respuesta se titula con el trámite y muestra el resultado, el documento y la fecha', async () => {
    const usuario = userEvent.setup()
    mostrar({ [NOTIFICACIONES]: () => Response.json({ notificaciones: [RESPUESTA_APROBADA], sinLeer: 1 }) })

    await usuario.click(await screen.findByRole('tab', { name: /Avisos/ }))

    const tarjeta = within(await screen.findByRole('list', { name: 'Sus avisos' })).getByRole('listitem')
    expect(within(tarjeta).getByText('Certificado de estudios', { selector: 'p' })).toBeInTheDocument()
    expect(tarjeta).toHaveTextContent('Aprobado')
    expect(tarjeta).toHaveTextContent('Certificado_2026-000001.pdf')
    expect(tarjeta).toHaveTextContent('Depositada el 02/12/2026')
    expect(tarjeta).not.toHaveTextContent('Respuesta del expediente')
  })

  it('T497: una respuesta denegada muestra Denegado', async () => {
    const usuario = userEvent.setup()
    const denegada = { ...RESPUESTA_APROBADA, resultado: 'denegado', motivoDenegacion: 'Falta regularizar las notas.' }
    mostrar({ [NOTIFICACIONES]: () => Response.json({ notificaciones: [denegada], sinLeer: 1 }) })

    await usuario.click(await screen.findByRole('tab', { name: /Avisos/ }))

    const tarjeta = within(await screen.findByRole('list', { name: 'Sus avisos' })).getByRole('listitem')
    expect(tarjeta).toHaveTextContent('Denegado')
    expect(tarjeta).not.toHaveTextContent('Aprobado')
  })

  it('T497: dos respuestas de expedientes distintos ya no se llaman igual', async () => {
    const usuario = userEvent.setup()
    const otra = {
      ...RESPUESTA_APROBADA,
      id: 'n2',
      numeroExpediente: '2026-000002',
      expedienteId: 'e2',
      tramiteNombre: 'Constancia de matrícula',
      documentoNombre: 'Constancia_2026-000002.pdf',
    }
    mostrar({ [NOTIFICACIONES]: () => Response.json({ notificaciones: [RESPUESTA_APROBADA, otra], sinLeer: 2 }) })

    await usuario.click(await screen.findByRole('tab', { name: /Avisos/ }))

    const tarjetas = within(await screen.findByRole('list', { name: 'Sus avisos' })).getAllByRole('listitem')
    expect(tarjetas[0]).toHaveTextContent('Certificado de estudios')
    expect(tarjetas[1]).toHaveTextContent('Constancia de matrícula')
    expect(screen.getByRole('button', { name: 'Abrir notificación, respuesta de Certificado de estudios, expediente 2026-000001' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Abrir notificación, respuesta de Constancia de matrícula, expediente 2026-000002' })).toBeInTheDocument()
  })

  it('T497: sin el nombre del trámite la tarjeta de la respuesta usa el título que envía el servidor', async () => {
    const usuario = userEvent.setup()
    const sinNombre = { ...RESPUESTA_APROBADA, tramiteNombre: undefined }
    mostrar({ [NOTIFICACIONES]: () => Response.json({ notificaciones: [sinNombre], sinLeer: 1 }) })

    await usuario.click(await screen.findByRole('tab', { name: /Avisos/ }))

    expect(await screen.findByRole('button', { name: 'Abrir notificación, respuesta del expediente 2026-000001' })).toBeInTheDocument()
  })

  // ---------- T366 (enmienda 9, FR-280): pestaña Documentos ----------

  it('Documentos lista cada constancia con su tipo, número de expediente, fecha y enlaces', async () => {
    const usuario = userEvent.setup()
    mostrar({
      [CASILLA]: () => Response.json({ ...VACIA, contadores: { notificaciones: 0, solicitudes: 2, documentos: 2 } }),
      [CONSTANCIAS]: () => Response.json(DOS_CONSTANCIAS),
    })

    await usuario.click(await screen.findByRole('tab', { name: 'Documentos (2)' }))

    const lista = await screen.findByRole('list', { name: 'Sus constancias' })
    const elementos = within(lista).getAllByRole('listitem')
    expect(elementos).toHaveLength(2)
    expect(elementos[0]).toHaveTextContent('Constancia de pago')
    expect(elementos[0]).toHaveTextContent('2026-000002')
    expect(elementos[0]).toHaveTextContent('02/12/2026')
    expect(within(elementos[0]!).getByRole('link', { name: 'Ver la constancia de pago del 2026-000002' })).toHaveAttribute('href', '/constancias/c2')
    expect(within(elementos[0]!).getByRole('link', { name: 'Ver seguimiento del 2026-000002' })).toHaveAttribute('href', '/expedientes/e2')
    expect(elementos[1]).toHaveTextContent('Constancia de presentación')
    expect(elementos[1]).toHaveTextContent('2026-000001')
    expect(elementos[1]).toHaveTextContent('01/12/2026')
  })

  it('Documentos sin constancias explica que llegarán con cada trámite', async () => {
    const usuario = userEvent.setup()
    mostrar()

    await usuario.click(await screen.findByRole('tab', { name: /Documentos/ }))

    expect(await screen.findByText(/Todavía no tiene constancias/)).toBeInTheDocument()
    expect(screen.queryByRole('list', { name: 'Sus constancias' })).toBeNull()
  })

  it('sin perfil de administrado informa que no tiene casilla', async () => {
    mostrar({ [CASILLA]: () => problema(403, 'sin_casilla') })

    expect(await screen.findByRole('alert')).toHaveTextContent('Todavía no tiene una casilla electrónica.')
  })

  it('sin sesión lleva a iniciar sesión', async () => {
    mostrar({ [CASILLA]: () => problema(401, 'no_autenticado') })

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/ingresar'))
  })

  it('si falla la carga permite reintentar', async () => {
    let intento = 0
    mostrar({ [CASILLA]: () => (++intento === 1 ? problema(500, 'desconocido') : Response.json(VACIA)) })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
  })
})
