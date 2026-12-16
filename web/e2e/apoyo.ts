/*
 * Apoyo de las pruebas de extremo a extremo (T285). Nunca hay claves en el código: cada cuenta llega por variables de entorno.
 *
 *   MPV_E2E_URL_BASE              dirección de la institución en el stack de Aspire (por ejemplo http://losandes.mpv.localhost:5173)
 *   MPV_E2E_TRAMITE               nombre del trámite gratuito cuya ruta va de mesa de partes a Secretaría (por defecto «Constancia de matrícula»)
 *   MPV_E2E_{CUENTA}_DNI          DNI de la cuenta
 *   MPV_E2E_{CUENTA}_CLAVE        contraseña de la cuenta
 *   MPV_E2E_{CUENTA}_TOTP         clave base32 del segundo factor (obligatoria para el personal, opcional para el administrado)
 *
 * con {CUENTA} = ADMINISTRADO, MESA, RESPONSABLE (de Secretaría), DIRECCION (que aprueba y firma, T300) y PROPIO (personal con
 * casilla propia, para FR-240). Son las cuentas del paso 5 de la preparación de quickstart.md. Las variables pueden venir de
 * `web/.env.e2e`, que git ignora y que carga playwright.config.ts (FR-331); sus valores nunca se imprimen.
 */
import { createHmac } from 'node:crypto'
import AxeBuilder from '@axe-core/playwright'
import { expect, request, type APIRequestContext, type Browser, type Page } from '@playwright/test'

export type NombreDeCuenta = 'ADMINISTRADO' | 'MESA' | 'RESPONSABLE' | 'DIRECCION' | 'PROPIO'

export interface Cuenta {
  dni: string
  clave: string
  totp: string | undefined
}

/** La cuenta de las variables de entorno, o undefined si falta su DNI o su contraseña. */
export function cuentaDe(nombre: NombreDeCuenta): Cuenta | undefined {
  const dni = process.env[`MPV_E2E_${nombre}_DNI`]
  const clave = process.env[`MPV_E2E_${nombre}_CLAVE`]
  if (dni === undefined || dni === '' || clave === undefined || clave === '') {
    return undefined
  }
  const totp = process.env[`MPV_E2E_${nombre}_TOTP`]
  return { dni, clave, totp: totp === '' ? undefined : totp }
}

/** Las variables que faltan para las cuentas indicadas; vacío si están todas. */
export function faltantes(...nombres: NombreDeCuenta[]): string[] {
  const sinBase = process.env['MPV_E2E_URL_BASE'] === undefined ? ['MPV_E2E_URL_BASE'] : []
  return [...sinBase, ...nombres.filter((nombre) => cuentaDe(nombre) === undefined).map((nombre) => `MPV_E2E_${nombre}_DNI y _CLAVE`)]
}

/** Decodifica base32 (RFC 4648), la forma en que la aplicación entrega la clave del segundo factor. */
function base32(texto: string): Buffer {
  const alfabeto = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'
  const limpio = texto.replace(/[\s=]/g, '').toUpperCase()
  let bits = ''
  for (const caracter of limpio) {
    const valor = alfabeto.indexOf(caracter)
    if (valor < 0) {
      throw new Error('La clave del segundo factor no está en base32.')
    }
    bits += valor.toString(2).padStart(5, '0')
  }
  const bytes: number[] = []
  for (let i = 0; i + 8 <= bits.length; i += 8) {
    bytes.push(Number.parseInt(bits.slice(i, i + 8), 2))
  }
  return Buffer.from(bytes)
}

/** Código TOTP de 6 dígitos con SHA-1 y periodo de 30 segundos (RFC 6238), como `ConstructorDeUriOtpauth`. */
export function codigoTotp(clave: string, ahora = Date.now()): string {
  const contador = Buffer.alloc(8)
  contador.writeBigUInt64BE(BigInt(Math.floor(ahora / 1000 / 30)))
  const hmac = createHmac('sha1', base32(clave)).update(contador).digest()
  const desplazamiento = hmac[hmac.length - 1]! & 0x0f
  const numero = (hmac.readUInt32BE(desplazamiento) & 0x7fffffff) % 1_000_000
  return numero.toString().padStart(6, '0')
}

const codigosUsados = new Map<string, string>()

/**
 * El servidor rechaza (401) un código del segundo factor ya usado en su ventana de 30 segundos. Si dos pruebas seguidas inician sesión
 * con la misma cuenta, la segunda espera a la ventana siguiente en vez de repetir el código.
 */
async function codigoSinRepetir(clave: string): Promise<string> {
  let codigo = codigoTotp(clave)
  while (codigosUsados.get(clave) === codigo) {
    await new Promise((resolver) => setTimeout(resolver, 1000))
    codigo = codigoTotp(clave)
  }
  codigosUsados.set(clave, codigo)
  return codigo
}

/** Abre un contexto propio para la cuenta e inicia sesión por la pantalla de ingreso (con el segundo factor si lo pide). */
export async function iniciarSesion(browser: Browser, cuenta: Cuenta): Promise<Page> {
  const contexto = await browser.newContext()
  const pagina = await contexto.newPage()
  await pagina.goto('/ingresar')
  await pagina.getByLabel('DNI').fill(cuenta.dni)
  // exact: el botón «Mostrar contraseña» también contiene la palabra y rompería el modo estricto.
  await pagina.getByLabel('Contraseña', { exact: true }).fill(cuenta.clave)
  await pagina.getByRole('button', { name: 'Ingresar' }).click()
  await pagina.waitForURL((url) => url.pathname !== '/ingresar')
  if (new URL(pagina.url()).pathname === '/ingresar/verificacion') {
    if (cuenta.totp === undefined) {
      throw new Error('La cuenta pide el segundo factor y falta su variable _TOTP.')
    }
    // El servidor solo acepta un código de un paso de tiempo posterior al último aceptado de la cuenta. Playwright reinicia su
    // proceso cuando una prueba falla y se pierde la memoria de códigos usados, así que si el código se rechaza se espera a la
    // ventana siguiente de 30 segundos y se reintenta con el código nuevo (sin tocar el servidor de autenticación).
    for (let intento = 1; ; intento++) {
      await pagina.getByLabel('Código de la aplicación').fill(await codigoSinRepetir(cuenta.totp))
      await pagina.getByRole('button', { name: 'Confirmar' }).click()
      try {
        await pagina.waitForURL((url) => !url.pathname.startsWith('/ingresar'), { timeout: 8000 })
        break
      } catch (error) {
        if (intento === 3) {
          throw error
        }
        await pagina.waitForTimeout(30_000 - (Date.now() % 30_000) + 1000)
      }
    }
  }
  return pagina
}

/** Sin infracciones de axe de WCAG 2.1 A y AA en la pantalla visible (principio V). */
export async function sinInfraccionesDeAccesibilidad(pagina: Page): Promise<void> {
  const resultado = await new AxeBuilder({ page: pagina }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
  expect(resultado.violations.map((infraccion) => `${infraccion.id}: ${infraccion.help}`)).toEqual([])
}

/** Un PDF mínimo: la API reconoce el formato por sus primeros bytes. */
export const PDF = Buffer.from('%PDF-1.7\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n')

/**
 * Un PDF de una página bien formado (con su tabla de referencias cruzadas). El documento resultado se abre al firmar para estampar
 * el sello (FR-327) y el lector de PDF no acepta el mínimo de arriba, que solo sirve para el formato de los adjuntos.
 */
export function pdfValido(texto = 'Documento de prueba de extremo a extremo'): Buffer {
  const flujo = `BT /F1 14 Tf 72 760 Td (${texto.replace(/[()\\]/g, '')}) Tj ET`
  const objetos = [
    '<< /Type /Catalog /Pages 2 0 R >>',
    '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>',
    `<< /Length ${flujo.length} >>\nstream\n${flujo}\nendstream`,
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
  ]
  let cuerpo = '%PDF-1.4\n'
  const posiciones: number[] = []
  objetos.forEach((objeto, indice) => {
    posiciones.push(cuerpo.length)
    cuerpo += `${indice + 1} 0 obj\n${objeto}\nendobj\n`
  })
  const inicioDeLaTabla = cuerpo.length
  cuerpo += `xref\n0 ${objetos.length + 1}\n0000000000 65535 f \n`
  for (const posicion of posiciones) {
    cuerpo += `${posicion.toString().padStart(10, '0')} 00000 n \n`
  }
  cuerpo += `trailer\n<< /Size ${objetos.length + 1} /Root 1 0 R >>\nstartxref\n${inicioDeLaTabla}\n%%EOF\n`
  return Buffer.from(cuerpo, 'latin1')
}

/** El nombre del trámite gratuito de las pruebas (MPV_E2E_TRAMITE). */
export function nombreDelTramite(): string {
  return process.env['MPV_E2E_TRAMITE'] ?? 'Constancia de matrícula'
}

const CABECERAS = { 'X-Requested-With': 'mpv' }

/** Lo único que las pruebas leen de una respuesta de la API. */
interface RespuestaDeApi {
  status: () => number
  ok: () => boolean
  json: () => Promise<unknown>
}

type OpcionesDePeticion = Pick<NonNullable<Parameters<APIRequestContext['fetch']>[1]>, 'headers' | 'data' | 'multipart'>

/**
 * Peticiones a la API con la sesión de la página. `pagina.request` resuelve el nombre del servidor con Node, y en Windows Node no
 * resuelve `*.localhost` (Chromium sí). Por eso se conecta a 127.0.0.1 con el encabezado Host de la institución y las cookies de la
 * sesión, que es lo mismo que haría el navegador.
 */
export function apiDe(pagina: Page): {
  get: (ruta: string) => Promise<RespuestaDeApi>
  post: (ruta: string, opciones?: OpcionesDePeticion) => Promise<RespuestaDeApi>
} {
  const base = new URL(process.env['MPV_E2E_URL_BASE'] ?? 'http://localhost:5173')
  const llamar = async (metodo: 'GET' | 'POST', ruta: string, opciones: OpcionesDePeticion = {}): Promise<RespuestaDeApi> => {
    const cookies = (await pagina.context().cookies(base.origin)).map((cookie) => `${cookie.name}=${cookie.value}`).join('; ')
    const contexto: APIRequestContext = await request.newContext({
      baseURL: `http://127.0.0.1:${base.port || '80'}`,
      extraHTTPHeaders: { Host: base.host, Cookie: cookies },
    })
    try {
      const respuesta = await contexto.fetch(ruta, { method: metodo, ...opciones })
      // El cuerpo se lee antes de liberar el contexto: después, la respuesta de Playwright ya no se puede leer.
      const estado = respuesta.status()
      const cuerpo = (await respuesta.body()).toString('utf8')
      return { status: () => estado, ok: () => estado >= 200 && estado < 300, json: () => Promise.resolve(JSON.parse(cuerpo) as unknown) }
    } finally {
      await contexto.dispose({ reason: 'fin de la petición' })
    }
  }
  return { get: (ruta) => llamar('GET', ruta), post: (ruta, opciones) => llamar('POST', ruta, opciones) }
}

export interface ExpedientePresentado {
  id: string
  numero: string
}

/**
 * Presenta por la API, con la sesión de la página, el trámite gratuito de MPV_E2E_TRAMITE para sí misma: crea el borrador, adjunta
 * un PDF por cada requisito que pide documento y lo envía con la declaración. La pantalla de presentar tiene su propia prueba; aquí
 * solo se prepara el expediente que recorre la hoja de ruta.
 */
export async function presentarPorLaApi(pagina: Page): Promise<ExpedientePresentado> {
  const nombre = nombreDelTramite()
  const catalogo = await apiDe(pagina).get('/api/tramites')
  expect(catalogo.ok()).toBe(true)
  const tramites = ((await catalogo.json()) as { tramites: { id: string; nombre: string }[] }).tramites
  const tramite = tramites.find((candidato) => candidato.nombre.startsWith(nombre))
  expect(tramite, `No hay un trámite activo que empiece por «${nombre}».`).toBeDefined()

  const borrador = await apiDe(pagina).post('/api/presentaciones/borradores', {
    headers: CABECERAS,
    data: { tramiteId: tramite!.id, paraQuien: 'propio', condicionPropia: { situacion: 'exalumno', anioEgreso: 2019 } },
  })
  expect(borrador.status()).toBe(201)
  const datos = (await borrador.json()) as { id: string; requisitos: { id: string; modalidad: string }[] }
  for (const requisito of datos.requisitos.filter((candidato) => candidato.modalidad === 'adjuntar')) {
    const subida = await apiDe(pagina).post(`/api/presentaciones/borradores/${datos.id}/adjuntos`, {
      headers: CABECERAS,
      multipart: { archivo: { name: 'solicitud.pdf', mimeType: 'application/pdf', buffer: PDF }, requisitoId: requisito.id },
    })
    expect(subida.status()).toBe(201)
  }

  const enviado = await apiDe(pagina).post(`/api/presentaciones/borradores/${datos.id}/enviar`, {
    headers: { ...CABECERAS, 'Idempotency-Key': crypto.randomUUID() },
    data: { declaracionDeVeracidad: true },
  })
  expect(enviado.status()).toBe(201)
  const expediente = (await enviado.json()) as { id: string; numero: string; estado: string }
  expect(expediente.estado, 'El trámite de la prueba debe ser gratuito para pasar directo a revisión.').toBe('en_revision')
  return { id: expediente.id, numero: expediente.numero }
}

/** Mesa de partes abre la pantalla 57 del expediente desde su bandeja y marca todos los requisitos como conformes. */
export async function abrirLaVerificacion(mesa: Page, expediente: ExpedientePresentado): Promise<void> {
  // Se abre por su identificador: en una institución con muchos expedientes pendientes (por ejemplo, tras la prueba de carga) el
  // nuevo no aparece en la primera página de la bandeja, que se pagina con «Ver más expedientes».
  await mesa.goto(`/institucion/expedientes/${expediente.id}`)
  await mesa.getByRole('link', { name: 'Verificar los requisitos' }).click()
  await expect(mesa.getByRole('heading', { level: 1, name: 'Verificar los requisitos y derivar' })).toBeVisible()
  for (const conforme of await mesa.getByRole('radio', { name: 'Conforme', exact: true }).all()) {
    await conforme.check()
  }
}
