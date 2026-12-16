/*
 * T300 (FR-330, R-236): presentar un trámite como ciudadano, por las pantallas y no por la API.
 *
 *   E2E-03  presentar con PDF hasta el número de expediente (crítico)
 *   E2E-12  un archivo que no es un PDF verdadero no se acepta
 *
 * Usa el trámite gratuito de MPV_E2E_TRAMITE para que el expediente pase directo a revisión, sin pago. El pago tiene su propia
 * prueba con el simulador (T267) y la representación (madre y apoderado) queda en T246. Las cuentas llegan por variables de entorno.
 */
import { expect, test, type Page } from '@playwright/test'
import { cuentaDe, faltantes, iniciarSesion, nombreDelTramite, PDF, sinInfraccionesDeAccesibilidad } from './apoyo'

function escapar(texto: string): string {
  return texto.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
}

/** Desde el catálogo hasta la pantalla de adjuntar: elige el trámite, «Para mí», exalumno y su año de egreso. */
async function llegarAAdjuntar(pagina: Page): Promise<void> {
  await pagina.goto('/tramites')
  await pagina.getByRole('link', { name: new RegExp(`^Ver detalle y requisitos de ${escapar(nombreDelTramite())}`) }).click()
  await pagina.getByRole('link', { name: 'Presentar este trámite' }).click()
  await expect(pagina.getByRole('heading', { level: 1, name: '¿Para quién es el trámite?' })).toBeVisible()
  // En pantallas anchas el radio es solo para lectores de pantalla y la etiqueta lo cubre: se hace clic en la etiqueta, como una persona.
  for (const opcion of ['Para mí', 'Exalumno']) {
    const radio = pagina.getByRole('radio', { name: opcion })
    await pagina.locator('label').filter({ has: radio }).click()
    await expect(radio).toBeChecked()
  }
  await pagina.getByLabel('Año de egreso').fill('2019')
  await sinInfraccionesDeAccesibilidad(pagina)
  await pagina.getByRole('button', { name: 'Continuar' }).click()
  await expect(pagina.getByRole('heading', { level: 1, name: 'Adjunte sus documentos' })).toBeVisible()
}

test.describe('presentar un trámite por las pantallas (T300)', () => {
  test('E2E-03 la persona presenta un trámite con su PDF y recibe el número de expediente', async ({ browser }) => {
    const falta = faltantes('ADMINISTRADO')
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    const pagina = await iniciarSesion(browser, cuentaDe('ADMINISTRADO')!)
    await llegarAAdjuntar(pagina)

    // Un PDF por cada requisito que pide documento; al subirse, su fila muestra «Quitar».
    const selectores = pagina.locator('input[type="file"]')
    const cantidad = await selectores.count()
    for (let i = 0; i < cantidad; i++) {
      await selectores.nth(i).setInputFiles({ name: 'solicitud.pdf', mimeType: 'application/pdf', buffer: PDF })
      await expect(pagina.getByRole('button', { name: 'Quitar solicitud.pdf' })).toHaveCount(i + 1)
    }
    await sinInfraccionesDeAccesibilidad(pagina)
    await pagina.getByRole('button', { name: 'Continuar' }).click()

    await expect(pagina.getByRole('heading', { level: 1, name: 'Revise y envíe su trámite' })).toBeVisible()
    await pagina.getByRole('checkbox').check()
    await sinInfraccionesDeAccesibilidad(pagina)
    await pagina.getByRole('button', { name: 'Enviar trámite' }).click()

    await expect(pagina.getByText(/\d{4}-\d{6}/).first(), 'Debe mostrarse el número del expediente.').toBeVisible()
    await expect(pagina.getByText('Depositada en su casilla')).toBeVisible()
    await expect(pagina.getByRole('link', { name: 'Ir a mi casilla' }), 'El trámite de la prueba debe ser gratuito.').toBeVisible()
    await pagina.context().close()
  })

  test('E2E-12 un archivo que no es un PDF verdadero no se acepta como documento', async ({ browser }) => {
    const falta = faltantes('ADMINISTRADO')
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    const pagina = await iniciarSesion(browser, cuentaDe('ADMINISTRADO')!)
    await llegarAAdjuntar(pagina)

    const selector = pagina.locator('input[type="file"]').first()
    test.skip((await pagina.locator('input[type="file"]').count()) === 0, 'El trámite de la prueba no pide documentos.')
    // Un ejecutable de Windows con nombre y tipo de PDF: la API reconoce el formato por sus primeros bytes (FR-209).
    await selector.setInputFiles({ name: 'solicitud.pdf', mimeType: 'application/pdf', buffer: Buffer.from('MZ\x90\x00\x03\x00\x00\x00 programa.exe') })

    await expect(pagina.getByRole('alert').first()).toBeVisible()
    await expect(pagina.getByRole('button', { name: 'Quitar solicitud.pdf' })).toHaveCount(0)
    await expect(pagina.getByRole('button', { name: 'Continuar' })).toBeDisabled()
    await pagina.context().close()
  })
})
