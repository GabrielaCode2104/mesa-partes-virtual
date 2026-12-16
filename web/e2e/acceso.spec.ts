/*
 * T300 (FR-330, FR-331, R-236): escenarios de acceso y de lectura pública, contra el stack de Aspire.
 *
 *   E2E-01  consulta pública del TUPA sin sesión (crítico)
 *   E2E-02  inicio de sesión del personal con segundo factor y bandeja (crítico)
 *   E2E-09  una contraseña incorrecta no inicia sesión
 *   E2E-10  una ruta protegida sin sesión lleva a ingresar
 *   E2E-11  accesibilidad de la portada, el catálogo y el ingreso
 *   E2E-13  la casilla del administrado abre sin infracciones de axe
 *
 * Los escenarios sin sesión solo necesitan MPV_E2E_URL_BASE. El resto lee las cuentas de las variables de entorno (ver apoyo.ts) y
 * sin ellas se omite con el motivo; una omisión no cuenta como aprobada en el criterio (FR-330). No hay ningún acceso especial.
 */
import { expect, test } from '@playwright/test'
import { cuentaDe, faltantes, iniciarSesion, sinInfraccionesDeAccesibilidad } from './apoyo'

test.describe('acceso y lectura pública (T300)', () => {
  test('E2E-01 la persona consulta el TUPA sin iniciar sesión: catálogo con costo y plazo, y detalle con requisitos', async ({ page }) => {
    const falta = faltantes()
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    await page.goto('/')
    await page.getByRole('link', { name: 'Ver trámites' }).click()
    await expect(page.getByRole('heading', { level: 1, name: /^Trámites/ })).toBeVisible()
    const tarjetas = page.getByRole('article')
    await expect(tarjetas.first(), 'La institución de la prueba debe tener al menos un trámite publicado.').toBeVisible()
    await expect(tarjetas.first().getByText(/Gratuito|S\//)).toBeVisible()
    await sinInfraccionesDeAccesibilidad(page)

    await page.getByRole('link', { name: /^Ver detalle y requisitos de / }).first().click()
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
    await expect(page.getByRole('list', { name: 'Requisitos' })).toBeVisible()
    await expect(page.getByRole('link', { name: 'Presentar este trámite' })).toBeVisible()
    await sinInfraccionesDeAccesibilidad(page)
  })

  test('E2E-02 el personal inicia sesión con su segundo factor y ve su bandeja', async ({ browser }) => {
    const falta = faltantes('MESA')
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    const mesa = await iniciarSesion(browser, cuentaDe('MESA')!)
    await mesa.goto('/institucion/bandeja')
    await expect(mesa.getByRole('heading', { level: 1, name: 'Bandeja de mesa de partes' })).toBeVisible()
    await sinInfraccionesDeAccesibilidad(mesa)
    await mesa.context().close()
  })

  test('E2E-09 una contraseña incorrecta no inicia sesión y no dice qué dato falló', async ({ page }) => {
    const falta = faltantes()
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    await page.goto('/ingresar')
    // Un DNI y una contraseña inventados en el momento: no pertenecen a nadie, así que no bloquean ninguna cuenta real.
    await page.getByLabel('DNI').fill('10000001')
    await page.getByLabel('Contraseña', { exact: true }).fill(`Clave-${Date.now()}-Falsa!`)
    await page.getByRole('button', { name: 'Ingresar' }).click()

    const aviso = page.getByRole('alert').first()
    await expect(aviso).toBeVisible()
    await expect(aviso).not.toContainText(/no existe|no está registrad/i)
    expect(new URL(page.url()).pathname).toBe('/ingresar')
  })

  test('E2E-10 sin sesión, la casilla lleva a ingresar y la bandeja no se muestra', async ({ page }) => {
    const falta = faltantes()
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    await page.goto('/casilla')
    await page.waitForURL((url) => url.pathname.startsWith('/ingresar'))

    await page.goto('/institucion/bandeja')
    await expect(page.getByRole('heading', { level: 1, name: 'Bandeja de mesa de partes' })).toHaveCount(0)
  })

  test('E2E-11 la portada, el catálogo y el ingreso no tienen infracciones de axe', async ({ page }) => {
    const falta = faltantes()
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    for (const ruta of ['/', '/tramites', '/ingresar']) {
      await page.goto(ruta)
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
      await sinInfraccionesDeAccesibilidad(page)
    }
  })

  test('E2E-13 la casilla del administrado abre con su resumen y sin infracciones de axe', async ({ browser }) => {
    const falta = faltantes('ADMINISTRADO')
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    const administrado = await iniciarSesion(browser, cuentaDe('ADMINISTRADO')!)
    await administrado.goto('/casilla')
    await expect(administrado.getByRole('heading', { level: 1, name: 'Su casilla electrónica' })).toBeVisible()
    await sinInfraccionesDeAccesibilidad(administrado)
    await administrado.context().close()
  })
})
