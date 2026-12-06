/*
 * Consultas y acciones del personal sobre los expedientes (T291, FR-229 a FR-240, FR-256). Los tipos salen de
 * `esquema-modulo2.d.ts`. Cada acción envía la versión que vio la persona (`versionEsperada`, FR-238).
 */
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { clienteDeApi, resolver } from './cliente'
import type { components } from './esquema-modulo2'

export type ElementoDeBandeja = components['schemas']['BandejaElemento']
export type PaginaDeBandeja = components['schemas']['BandejaPagina']
export type VistaDeBandeja = 'en_revision' | 'observados' | 'derivados' | 'en_atencion' | 'para_aprobacion'

type ClienteDeLaApi = typeof clienteDeApi

export const CLAVE_DE_GESTION = ['gestion'] as const

/** Una bandeja del rol, de a una página; cada página nueva se agrega a las anteriores (`Ver más expedientes`). */
export function useBandeja(vista: VistaDeBandeja, cliente: ClienteDeLaApi = clienteDeApi) {
  return useInfiniteQuery({
    queryKey: [...CLAVE_DE_GESTION, 'bandeja', vista],
    initialPageParam: 1,
    queryFn: ({ pageParam }) => resolver(cliente.GET('/gestion/bandeja', { params: { query: { vista, pagina: pageParam } } })),
    getNextPageParam: (ultima, paginas) => {
      const cargados = paginas.reduce((suma, pagina) => suma + pagina.elementos.length, 0)
      return ultima.elementos.length > 0 && cargados < ultima.total ? ultima.pagina + 1 : undefined
    },
    retry: false,
  })
}

/** Cuántos expedientes de la institución están por vencer o vencidos (FR-256). */
export function useAlertasDeGestion(cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: [...CLAVE_DE_GESTION, 'alertas'],
    queryFn: () => resolver(cliente.GET('/gestion/alertas')),
    retry: false,
  })
}

/** Archiva como no presentado un expediente observado con la subsanación vencida (FR-231). */
export function useArchivarExpediente(cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useMutation({
    mutationFn: (entrada: { expedienteId: string; versionEsperada: number; motivo: string }) =>
      resolver(
        cliente.POST('/gestion/expedientes/{expedienteId}/archivar', {
          params: { path: { expedienteId: entrada.expedienteId } },
          body: { versionEsperada: entrada.versionEsperada, motivo: entrada.motivo },
        }),
      ),
    onSuccess: () => consultas.invalidateQueries({ queryKey: CLAVE_DE_GESTION }),
  })
}
