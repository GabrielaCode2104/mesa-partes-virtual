import { useState } from 'react'
import { CampoDeFormulario, type PropiedadesDelCampo } from './CampoDeFormulario'
import { cn } from './cn'

export interface PropiedadesDelCampoDeContrasena extends Omit<PropiedadesDelCampo, 'type' | 'accion' | 'autoComplete'> {
  /**
   * Autocompletado obligatorio: `current-password` para la contraseña que la persona ya tiene (inicio de sesión,
   * contraseña actual) y `new-password` para una nueva y su repetición. `off` (P079, T165) se usa solo en la contraseña actual
   * de *Mi cuenta*, para que el navegador no la autocomplete al abrir el formulario.
   */
  autoComplete: 'current-password' | 'new-password' | 'off'
  /**
   * Nombre de lo que oculta el campo, en minúsculas, para el botón («Mostrar …» / «Ocultar …»). Por defecto «contraseña».
   * La pantalla 51 usa «credencial» para el token y el secreto de Mercado Pago (T383, FR-290).
   */
  queOculta?: string
}

/**
 * Campo de contraseña (RNF-15), el único lugar de la SPA que declara `type="password"`: lo exige la prueba
 * `pruebas/campoDeContrasenaObligatorio.test.ts`. Lleva un botón para mostrar u ocultar lo escrito, independiente por
 * campo, con nombre accesible («Mostrar contraseña» / «Ocultar contraseña»), `aria-pressed`, foco visible y operable con
 * teclado. Inicia oculto. Mostrar la contraseña solo cambia el tipo del `input`: el valor no se copia a ningún estado,
 * almacenamiento ni dirección, y el campo no se corrige ni se capitaliza. Compatible con `react-hook-form`
 * (`{...register('contrasena')}`), igual que `CampoDeFormulario`.
 */
export function CampoDeContrasena({ className, queOculta = 'contraseña', ...resto }: PropiedadesDelCampoDeContrasena) {
  const [visible, setVisible] = useState(false)
  const nombreDelBoton = `${visible ? 'Ocultar' : 'Mostrar'} ${queOculta}`

  return (
    <CampoDeFormulario
      {...resto}
      type={visible ? 'text' : 'password'}
      spellCheck={false}
      autoCapitalize="off"
      autoCorrect="off"
      className={cn('pr-14', className)}
      accion={
        <button
          type="button"
          aria-label={nombreDelBoton}
          aria-pressed={visible}
          onClick={() => setVisible((actual) => !actual)}
          className={cn(
            'absolute inset-y-0 right-0 flex min-h-11 w-12 items-center justify-center rounded-r-control text-tinta-sepia',
            'focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-tinta-sepia',
          )}
        >
          <svg aria-hidden="true" width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
            {visible ? (
              <>
                <path d="M3 3l18 18" />
                <path d="M10.6 5.1A10.4 10.4 0 0 1 12 5c6.4 0 10 7 10 7a17.6 17.6 0 0 1-3.2 4.2M6.6 6.6A17.6 17.6 0 0 0 2 12s3.6 7 10 7a9.7 9.7 0 0 0 4.2-.9" />
                <path d="M9.9 9.9a3 3 0 0 0 4.2 4.2" />
              </>
            ) : (
              <>
                <path d="M2 12s3.6-7 10-7s10 7 10 7s-3.6 7-10 7s-10-7-10-7z" />
                <circle cx="12" cy="12" r="3" />
              </>
            )}
          </svg>
        </button>
      }
    />
  )
}
