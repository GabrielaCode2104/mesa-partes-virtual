using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Domain.Tests.Expedientes;

/// <summary>
/// T279 (FR-228, FR-232, R-207): la tabla de transiciones de <c>data-model.md</c>, «Estados del expediente y transiciones
/// permitidas», probada de forma exhaustiva. La tabla esperada se escribe aquí aparte, fila por fila, y se compara con la del
/// dominio en cada combinación de estado de origen, acción y rol: lo que no está en la lista queda prohibido.
/// </summary>
public class TablaDeTransicionesTests
{
    private const string Sistema = Expediente.RolDelSistema;

    // «Personal» de la tabla (devolver para corregir y archivar un notificado): mesa de partes, responsable de área y director.
    // El administrador de la institución configura, no mueve expedientes.
    private static readonly string[] Personal = [Roles.MesaDePartes, Roles.ResponsableDeArea, Roles.Director];

    // «Personal del área notificadora»: el área la comprueba Application; aquí, quien atiende expedientes en un área.
    private static readonly string[] Notificadores = [Roles.MesaDePartes, Roles.ResponsableDeArea];

    /// <summary>Filas esperadas: (origen, acción, rol) y los destinos posibles.</summary>
    private static readonly Dictionary<(string Origen, string Accion, string Rol), string[]> Esperada = Construir();

    private static Dictionary<(string, string, string), string[]> Construir()
    {
        var tabla = new Dictionary<(string, string, string), string[]>
        {
            [(EstadoDeExpediente.PendientePago, AccionDeTransicion.PagoAprobado, Sistema)] = [EstadoDeExpediente.EnRevision],
            [(EstadoDeExpediente.PendientePago, AccionDeTransicion.ArchivoAutomatico, Sistema)] = [EstadoDeExpediente.Archivado],
            [(EstadoDeExpediente.EnRevision, AccionDeTransicion.VerificarYDerivar, Roles.MesaDePartes)] = [EstadoDeExpediente.Derivado],
            [(EstadoDeExpediente.EnRevision, AccionDeTransicion.Observar, Roles.MesaDePartes)] = [EstadoDeExpediente.Observado],
            [(EstadoDeExpediente.Observado, AccionDeTransicion.Subsanar, Roles.Administrado)] = [EstadoDeExpediente.EnRevision],
            [(EstadoDeExpediente.Observado, AccionDeTransicion.ArchivarNoPresentado, Roles.MesaDePartes)] = [EstadoDeExpediente.Archivado],
            [(EstadoDeExpediente.Derivado, AccionDeTransicion.Tomar, Roles.ResponsableDeArea)] = [EstadoDeExpediente.EnAtencion],
            [(EstadoDeExpediente.Derivado, AccionDeTransicion.Devolver, Roles.ResponsableDeArea)] =
                [EstadoDeExpediente.Derivado, EstadoDeExpediente.EnRevision],
            [(EstadoDeExpediente.EnAtencion, AccionDeTransicion.Devolver, Roles.ResponsableDeArea)] =
                [EstadoDeExpediente.Derivado, EstadoDeExpediente.EnRevision],
            [(EstadoDeExpediente.EnAtencion, AccionDeTransicion.EnviarAAprobacion, Roles.ResponsableDeArea)] = [EstadoDeExpediente.ParaAprobacion],
            [(EstadoDeExpediente.EnAtencion, AccionDeTransicion.Derivar, Roles.ResponsableDeArea)] = [EstadoDeExpediente.Derivado],
            [(EstadoDeExpediente.ParaAprobacion, AccionDeTransicion.Resolver, Roles.Director)] = [EstadoDeExpediente.Resuelto],
            [(EstadoDeExpediente.ParaAprobacion, AccionDeTransicion.Devolver, Roles.Director)] = [EstadoDeExpediente.EnAtencion],

            // Enmienda 19 (FR-237): el director con área atiende lo derivado a su área como el responsable de área.
            [(EstadoDeExpediente.Derivado, AccionDeTransicion.Tomar, Roles.Director)] = [EstadoDeExpediente.EnAtencion],
            [(EstadoDeExpediente.Derivado, AccionDeTransicion.Devolver, Roles.Director)] =
                [EstadoDeExpediente.Derivado, EstadoDeExpediente.EnRevision],
            [(EstadoDeExpediente.EnAtencion, AccionDeTransicion.Devolver, Roles.Director)] =
                [EstadoDeExpediente.Derivado, EstadoDeExpediente.EnRevision],
            [(EstadoDeExpediente.EnAtencion, AccionDeTransicion.EnviarAAprobacion, Roles.Director)] = [EstadoDeExpediente.ParaAprobacion],
            [(EstadoDeExpediente.EnAtencion, AccionDeTransicion.Derivar, Roles.Director)] = [EstadoDeExpediente.Derivado],
        };

        foreach (var rol in Notificadores)
        {
            tabla[(EstadoDeExpediente.Resuelto, AccionDeTransicion.Notificar, rol)] = [EstadoDeExpediente.Notificado];
        }

        foreach (var rol in Personal)
        {
            tabla[(EstadoDeExpediente.Resuelto, AccionDeTransicion.Devolver, rol)] = [EstadoDeExpediente.EnAtencion];
            tabla[(EstadoDeExpediente.Notificado, AccionDeTransicion.Archivar, rol)] = [EstadoDeExpediente.Archivado];
        }

        return tabla;
    }

    private static readonly string[] TodosLosRoles = [.. Roles.Todos, Sistema];

    public static TheoryData<string, string, string> TodasLasCombinaciones()
    {
        var datos = new TheoryData<string, string, string>();
        foreach (var estado in EstadoDeExpediente.Todos)
        {
            foreach (var accion in AccionDeTransicion.Todas)
            {
                foreach (var rol in TodosLosRoles)
                {
                    datos.Add(estado, accion, rol);
                }
            }
        }

        return datos;
    }

    [Theory]
    [MemberData(nameof(TodasLasCombinaciones))]
    public void Cada_combinacion_se_permite_solo_si_esta_en_la_tabla_y_con_sus_destinos(string estado, string accion, string rol)
    {
        var destinos = TablaDeTransiciones.Destinos(estado, accion, rol);

        if (Esperada.TryGetValue((estado, accion, rol), out var esperados))
        {
            Assert.True(TablaDeTransiciones.Permite(estado, accion, rol));
            Assert.Equal(esperados.Order(), destinos.Order());
        }
        else
        {
            Assert.False(TablaDeTransiciones.Permite(estado, accion, rol));
            Assert.Empty(destinos);
        }
    }

    [Fact]
    public void Los_nueve_estados_de_FR_228_y_ninguno_mas()
    {
        Assert.Equal(
            [
                "pendiente_pago", "en_revision", "observado", "derivado", "en_atencion", "para_aprobacion", "resuelto", "notificado",
                "archivado",
            ],
            EstadoDeExpediente.Todos);
    }

    [Fact]
    public void La_tabla_del_dominio_tiene_exactamente_las_filas_esperadas()
    {
        var filas = TablaDeTransiciones.Todas.Select(t => (t.Origen, t.Accion, t.Rol)).ToHashSet();

        Assert.Equal(Esperada.Count, TablaDeTransiciones.Todas.Count);
        Assert.True(filas.SetEquals(Esperada.Keys));
    }

    [Fact]
    public void Archivado_y_los_estados_desconocidos_no_tienen_ninguna_salida()
    {
        foreach (var accion in AccionDeTransicion.Todas)
        {
            foreach (var rol in TodosLosRoles)
            {
                Assert.False(TablaDeTransiciones.Permite(EstadoDeExpediente.Archivado, accion, rol));
                Assert.False(TablaDeTransiciones.Permite("registrado", accion, rol));
            }
        }
    }

    [Fact]
    public void El_superadministrador_y_el_administrador_de_la_institucion_no_mueven_expedientes()
    {
        Assert.DoesNotContain(TablaDeTransiciones.Todas, t => t.Rol is Roles.Superadministrador or Roles.AdministradorDeInstitucion);
    }
}
