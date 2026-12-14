/*
 * Router por áreas (T070). Cada acceso tiene su propia tabla de rutas: en el de una institución conviven el administrado
 * (celular) y el personal (escritorio, bajo /institucion); en el de la plataforma solo los superadministradores. Las
 * pantallas de cada ruta llegan con las tareas de las historias (T073, T087, T115...): por ahora cada ruta muestra un
 * marcador para que el router, los diseños y el contexto de institución ya funcionen de punta a punta.
 */
import type { ReactNode } from 'react'
import { createBrowserRouter, createMemoryRouter, Navigate, type RouteObject } from 'react-router'
import type { crearClienteDeApi } from '../api/cliente'
import { PantallaDeCasilla } from '../areas/administrado/casilla/PantallaDeCasilla'
import { PantallaDeDesactivarSegundoFactor } from '../areas/administrado/cuenta/PantallaDeDesactivarSegundoFactor'
import { PantallaDeMiCuenta } from '../areas/administrado/cuenta/PantallaDeMiCuenta'
import { PantallaDeRegistro } from '../areas/administrado/registro/PantallaDeRegistro'
import { PantallaDeConfiguracionDelSegundoFactor } from '../areas/comun/acceso/PantallaDeConfiguracionDelSegundoFactor'
import { PantallaDeInicioDeSesion } from '../areas/comun/acceso/PantallaDeInicioDeSesion'
import { PantallaDeVerificacion } from '../areas/comun/acceso/PantallaDeVerificacion'
import { ProveedorDeInstitucion } from '../areas/comun/ContextoDeInstitucion'
import { PantallaDeActivacionDeInvitacion } from '../areas/comun/invitacion/PantallaDeActivacionDeInvitacion'
import { PantallaDePortada } from '../areas/comun/portada/PantallaDePortada'
import { PantallaDeContrasenaNueva } from '../areas/comun/recuperacion/PantallaDeContrasenaNueva'
import { PantallaDeOlvideContrasena } from '../areas/comun/recuperacion/PantallaDeOlvideContrasena'
import { DisenoDeAdministracion } from '../areas/institucion/DisenoDeAdministracion'
import { PantallaDeAreas } from '../areas/institucion/PantallaDeAreas'
import { PantallaDeAuditoria } from '../areas/institucion/PantallaDeAuditoria'
import { GuardiaDelPanel } from '../areas/institucion/GuardiaDelPanel'
import { PantallaDeBuscarAdministrado } from '../areas/institucion/PantallaDeBuscarAdministrado'
import { PantallaDeDiasInhabiles } from '../areas/institucion/PantallaDeDiasInhabiles'
import { PantallaDeHorario } from '../areas/institucion/PantallaDeHorario'
import { PantallaDeInvitarPersonal } from '../areas/institucion/PantallaDeInvitarPersonal'
import { PantallaDePersonal } from '../areas/institucion/PantallaDePersonal'
import { PantallaDePagosEnLinea } from '../areas/institucion/pagos/PantallaDePagosEnLinea'
import { PantallaDeBandeja } from '../areas/personal/bandejas/PantallaDeBandeja'
import { DisenoDelPersonal } from '../areas/personal/DisenoDelPersonal'
import { GuardiaDelPersonal } from '../areas/personal/GuardiaDelPersonal'
import { GuardiaDeLaCuentaDeLaPlataforma } from '../areas/plataforma/cuenta/GuardiaDeLaCuentaDeLaPlataforma'
import { PantallaDeListaDeInstituciones } from '../areas/plataforma/instituciones/PantallaDeListaDeInstituciones'
import { PantallaDeRegistroDeInstitucion } from '../areas/plataforma/instituciones/PantallaDeRegistroDeInstitucion'
import { EstadoVacio } from '../componentes'
import { accesoDelAnfitrion, RUTAS, type Acceso } from './areas'
import { ErrorInesperado } from './ErrorInesperado'
import {
  AdjuntarDeLaRuta,
  ConstanciaDeLaRuta,
  NotificacionRecibidaDeLaRuta,
  DeclararDeLaRuta,
  PagoDeLaRuta,
  ParaQuienDeLaRuta,
  RetornoDelPagoDeLaRuta,
  SeguimientoDeLaRuta,
  SubsanarDeLaRuta,
} from './pantallasDePresentacion'
import { ExpedienteDeGestionDeLaRuta, NotificarDeLaRuta, ObservarDeLaRuta, ResolverDeLaRuta, VerificarYDerivarDeLaRuta } from './pantallasDeGestion'
import {
  CatalogoDeLaInstitucion,
  DetalleDelTramiteDeLaRuta,
  FormularioDeTramiteDeLaRuta,
  TramitesDeLaAdministracion,
} from './pantallasDeTramites'
import {
  DisenoDeAcceso,
  DisenoDeCelular,
  DisenoDelCatalogo,
  DisenoDeEscritorioDeInstitucion,
  DisenoDeEscritorioDePlataforma,
  DisenoDeMiCuenta,
  RaizDeInstitucion,
} from './disenos'

type ClienteDeApi = ReturnType<typeof crearClienteDeApi>

function NoEncontrada() {
  return <EstadoVacio titulo="No encontramos esta página" descripcion="Revise la dirección o vuelva al inicio." />
}

function rutasDeInstitucion(cliente?: ClienteDeApi): RouteObject[] {
  return [
    {
      // Si una pantalla falla, la persona ve el mensaje en español de la pantalla 34, no la pantalla técnica del router (T163).
      errorElement: <ErrorInesperado inicio={RUTAS.administrado.portada} />,
      element: (
        <ProveedorDeInstitucion {...(cliente === undefined ? {} : { cliente })}>
          <RaizDeInstitucion />
        </ProveedorDeInstitucion>
      ),
      children: [
        {
          element: <DisenoDeAcceso />,
          children: [
            { path: RUTAS.administrado.portada, element: <PantallaDePortada /> },
            { path: RUTAS.administrado.ingresar, element: <PantallaDeInicioDeSesion {...(cliente === undefined ? {} : { cliente })} /> },
            { path: RUTAS.administrado.verificacion, element: <PantallaDeVerificacion {...(cliente === undefined ? {} : { cliente })} /> },
            {
              path: RUTAS.administrado.configurarSegundoFactor,
              element: <PantallaDeConfiguracionDelSegundoFactor {...(cliente === undefined ? {} : { cliente })} />,
            },
            { path: RUTAS.administrado.invitacion, element: <PantallaDeActivacionDeInvitacion {...(cliente === undefined ? {} : { cliente })} /> },
            { path: RUTAS.administrado.registro, element: <PantallaDeRegistro {...(cliente === undefined ? {} : { cliente })} /> },
            { path: RUTAS.administrado.olvideContrasena, element: <PantallaDeOlvideContrasena {...(cliente === undefined ? {} : { cliente })} /> },
            // El enlace del correo de recuperación llega aquí con el token en el fragmento (T115, FR-019).
            { path: RUTAS.administrado.restablecerContrasena, element: <PantallaDeContrasenaNueva {...(cliente === undefined ? {} : { cliente })} /> },
          ],
        },
        {
          // Pantallas 37 y 38 (T232): el catálogo público no necesita sesión; con sesión y casilla lleva la navegación (T365).
          element: <DisenoDelCatalogo {...(cliente === undefined ? {} : { cliente })} />,
          children: [
            { path: RUTAS.administrado.tramites, element: <CatalogoDeLaInstitucion {...(cliente === undefined ? {} : { cliente })} /> },
            { path: `${RUTAS.administrado.tramites}/:tramiteId`, element: <DetalleDelTramiteDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
          ],
        },
        {
          element: <DisenoDeCelular {...(cliente === undefined ? {} : { cliente })} />,
          children: [
            { path: RUTAS.administrado.casilla, element: <PantallaDeCasilla {...(cliente === undefined ? {} : { cliente })} /> },
            // Presentación (pantallas 60, 39 y 40, T255) y expedientes del administrado (45 y 48, T256): con sesión.
            { path: `${RUTAS.administrado.tramites}/:tramiteId/presentar`, element: <ParaQuienDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
            { path: '/presentar/:borradorId/documentos', element: <AdjuntarDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
            { path: '/presentar/:borradorId/enviar', element: <DeclararDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
            { path: '/expedientes/:expedienteId', element: <SeguimientoDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
            // Pantalla 46 (T293): subsanar la observación.
            { path: '/expedientes/:expedienteId/subsanar', element: <SubsanarDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
            { path: '/constancias/:constanciaId', element: <ConstanciaDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
            // Pantalla 47 (T447): la respuesta notificada en la casilla; abrirla registra la lectura.
            {
              path: `${RUTAS.administrado.casilla}/notificaciones/:notificacionId`,
              element: <NotificacionRecibidaDeLaRuta {...(cliente === undefined ? {} : { cliente })} />,
            },
            // Pago (pantallas 41 a 43, T274): con sesión; el retorno de Mercado Pago solo consulta el estado guardado.
            { path: '/expedientes/:expedienteId/pagar', element: <PagoDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
            { path: RUTAS.administrado.retornoDelPago, element: <RetornoDelPagoDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
            {
              path: RUTAS.administrado.desactivarSegundoFactor,
              element: <PantallaDeDesactivarSegundoFactor {...(cliente === undefined ? {} : { cliente })} />,
            },
          ],
        },
        {
          // T176: Mi cuenta se ve en el diseño del inicio de cada rol. «Cerrar sesión» ya está en el encabezado de cada diseño
          // con sesión (T146, T098): Mi cuenta no lo repite.
          element: <DisenoDeMiCuenta {...(cliente === undefined ? {} : { cliente })} />,
          children: [{ path: RUTAS.administrado.cuenta, element: <PantallaDeMiCuenta {...(cliente === undefined ? {} : { cliente })} /> }],
        },
        {
          element: <DisenoDeEscritorioDeInstitucion />,
          children: [
            {
              // Pantallas 52 a 54 (T291): mesa de partes, responsable de área y director, con su menú y sin el del administrador.
              element: <GuardiaDelPersonal {...(cliente === undefined ? {} : { cliente })} />,
              children: [
                {
                  element: <DisenoDelPersonal />,
                  children: [
                    { path: RUTAS.institucion.bandeja, element: <PantallaDeBandeja {...(cliente === undefined ? {} : { cliente })} /> },
                    // Pantallas 55 a 57 (T292): el expediente, verificar y derivar, y observar.
                    { path: `${RUTAS.institucion.expedientes}/:expedienteId`, element: <ExpedienteDeGestionDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
                    { path: `${RUTAS.institucion.expedientes}/:expedienteId/verificar`, element: <VerificarYDerivarDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
                    { path: `${RUTAS.institucion.expedientes}/:expedienteId/observar`, element: <ObservarDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
                    // Pantalla 58 (T305): aprobar o denegar y firmar.
                    { path: `${RUTAS.institucion.expedientes}/:expedienteId/resolver`, element: <ResolverDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
                    // Pantalla 59 (T447): notificar la respuesta o ver la notificación ya depositada.
                    { path: `${RUTAS.institucion.expedientes}/:expedienteId/notificar`, element: <NotificarDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
                  ],
                },
              ],
            },
            {
              // Solo el administrador de la institución ve el panel; el resto del personal vuelve a su bandeja (T169, T291).
              element: <GuardiaDelPanel {...(cliente === undefined ? {} : { cliente })} />,
              children: [
                {
                  // Panel de administración de la institución (T126, pantallas 7 y 23 a 29): navegación de secciones y su contenido.
                  element: <DisenoDeAdministracion />,
                  children: [
                    { path: RUTAS.institucion.inicio, element: <PantallaDePersonal {...(cliente === undefined ? {} : { cliente })} /> },
                    { path: RUTAS.institucion.areas, element: <PantallaDeAreas {...(cliente === undefined ? {} : { cliente })} /> },
                    { path: RUTAS.institucion.invitarPersonal, element: <PantallaDeInvitarPersonal {...(cliente === undefined ? {} : { cliente })} /> },
                    { path: RUTAS.institucion.horario, element: <PantallaDeHorario {...(cliente === undefined ? {} : { cliente })} /> },
                    { path: RUTAS.institucion.diasInhabiles, element: <PantallaDeDiasInhabiles {...(cliente === undefined ? {} : { cliente })} /> },
                    // Pantallas 49 y 50 (T233): lista de trámites y su formulario (nuevo o edición).
                    { path: RUTAS.institucion.tramites, element: <TramitesDeLaAdministracion {...(cliente === undefined ? {} : { cliente })} /> },
                    { path: RUTAS.institucion.tramiteNuevo, element: <FormularioDeTramiteDeLaRuta {...(cliente === undefined ? {} : { cliente })} /> },
                    {
                      path: `${RUTAS.institucion.tramites}/:tramiteId`,
                      element: <FormularioDeTramiteDeLaRuta {...(cliente === undefined ? {} : { cliente })} />,
                    },
                    // Pantalla 51 (T274): credenciales de Mercado Pago.
                    { path: RUTAS.institucion.pagos, element: <PantallaDePagosEnLinea {...(cliente === undefined ? {} : { cliente })} /> },
                    { path: RUTAS.institucion.auditoria, element: <PantallaDeAuditoria {...(cliente === undefined ? {} : { cliente })} /> },
                    {
                      path: RUTAS.institucion.administrados,
                      element: <PantallaDeBuscarAdministrado {...(cliente === undefined ? {} : { cliente })} />,
                    },
                  ],
                },
              ],
            },
          ],
        },
        { path: '*', element: <NoEncontrada /> },
      ],
    },
  ]
}

/** Columna centrada de ancho máximo para las pantallas de acceso en el escritorio de la plataforma. */
function ColumnaDeAcceso({ children }: { children: ReactNode }) {
  return <div className="mx-auto w-full max-w-md py-6">{children}</div>
}

function rutasDePlataforma(cliente?: ClienteDeApi): RouteObject[] {
  const conCliente = cliente === undefined ? {} : { cliente }
  const rutas: RouteObject[] = [
    { path: '/', element: <Navigate to={RUTAS.plataforma.inicio} replace /> },
    {
      element: <DisenoDeEscritorioDePlataforma conSesion />,
      children: [
        { path: RUTAS.plataforma.inicio, element: <PantallaDeListaDeInstituciones {...conCliente} /> },
        { path: RUTAS.plataforma.nuevaInstitucion, element: <PantallaDeRegistroDeInstitucion {...conCliente} /> },
        // T512 (FR-324): «Mi cuenta» solo para el superadministrador; otra cuenta o la falta de sesión llevan a ingresar.
        {
          element: <GuardiaDeLaCuentaDeLaPlataforma {...conCliente} />,
          children: [{ path: RUTAS.plataforma.cuenta, element: <PantallaDeMiCuenta {...conCliente} /> }],
        },
      ],
    },
    {
      element: <DisenoDeEscritorioDePlataforma />,
      children: [
        {
          path: RUTAS.administrado.ingresar,
          element: (
            <ColumnaDeAcceso>
              <PantallaDeInicioDeSesion {...conCliente} titulo="Ingrese a la plataforma" conRegistro={false} />
            </ColumnaDeAcceso>
          ),
        },
        {
          path: RUTAS.administrado.verificacion,
          element: (
            <ColumnaDeAcceso>
              <PantallaDeVerificacion {...conCliente} />
            </ColumnaDeAcceso>
          ),
        },
        {
          path: RUTAS.administrado.configurarSegundoFactor,
          element: (
            <ColumnaDeAcceso>
              <PantallaDeConfiguracionDelSegundoFactor {...conCliente} />
            </ColumnaDeAcceso>
          ),
        },
        // La recuperación de contraseña también sirve a la plataforma: su enlace apunta a admin.<dominio>/restablecer-contrasena.
        {
          path: RUTAS.administrado.olvideContrasena,
          element: (
            <ColumnaDeAcceso>
              <PantallaDeOlvideContrasena {...conCliente} />
            </ColumnaDeAcceso>
          ),
        },
        {
          path: RUTAS.administrado.restablecerContrasena,
          element: (
            <ColumnaDeAcceso>
              <PantallaDeContrasenaNueva {...conCliente} />
            </ColumnaDeAcceso>
          ),
        },
        // El enlace de invitación de un superadministrador apunta a admin.<dominio>/invitacion (ConstructorDeEnlaces).
        {
          path: RUTAS.administrado.invitacion,
          element: (
            <ColumnaDeAcceso>
              <PantallaDeActivacionDeInvitacion {...conCliente} />
            </ColumnaDeAcceso>
          ),
        },
      ],
    },
    { path: '*', element: <NoEncontrada /> },
  ]
  // Raíz sin ruta propia: solo da a todas las pantallas de la plataforma la pantalla de error en español (T163).
  return [{ errorElement: <ErrorInesperado inicio={RUTAS.plataforma.inicio} />, children: rutas }]
}

/** Tabla de rutas del acceso indicado. */
export function crearRutas(acceso: Acceso, cliente?: ClienteDeApi): RouteObject[] {
  return acceso === 'plataforma' ? rutasDePlataforma(cliente) : rutasDeInstitucion(cliente)
}

/** Router del navegador para el anfitrión actual. */
export function crearEnrutadorDelNavegador(anfitrion: string = window.location.hostname) {
  return createBrowserRouter(crearRutas(accesoDelAnfitrion(anfitrion)))
}

/** Router en memoria para pruebas. */
export function crearEnrutadorEnMemoria(acceso: Acceso, rutaInicial: string, cliente?: ClienteDeApi) {
  return createMemoryRouter(crearRutas(acceso, cliente), { initialEntries: [rutaInicial] })
}
