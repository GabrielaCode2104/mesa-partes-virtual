using System.Reflection;
using MesaPartes.Architecture.Tests.Simulacro.Modulo1;
using MesaPartes.Architecture.Tests.Simulacro.Modulo2;
using NetArchTest.Rules;

namespace MesaPartes.Architecture.Tests
{
/// <summary>
/// T204 (plan, «Reglas de arquitectura» 7 y 10; RNF-18, RNF-24, principio VI). Las reglas se comprueban sobre el código
/// real y, para demostrar que detectan la violación, sobre tipos de simulacro que las incumplen a propósito.
/// </summary>
public class ReglasDelModuloDosTests
{
    /// <summary>
    /// Primer segmento de espacio de nombres (bajo Domain y Application) que pertenece al módulo 2. Todo lo demás es del
    /// módulo 1. Agregar un segmento aquí es una decisión del plan.
    /// </summary>
    private static readonly string[] SegmentosDelModuloDos =
        ["Tramites", "Expedientes", "Pagos", "Plazos", "Gestion", "Firmas", "Constancias", "Adjuntos", "Seguimiento", "Presentacion", "Notificaciones"];

    /// <summary>Tablas de solo inserción del módulo 2 (data-model.md) y el nombre de su entidad de dominio.</summary>
    private static readonly string[] EntidadesDeSoloInsercion = ["Movimiento", "Firma", "Constancia", "EventoDePago"];

    private static readonly string[] PrefijosDeActualizacion = ["Actualizar", "Modificar", "Editar", "Eliminar", "Borrar", "Cambiar", "Reemplazar"];

    private static string[] EspaciosDelModuloDos() =>
        SegmentosDelModuloDos
            .SelectMany(s => new[] { $"{CapasDeLaSolucion.Domain}.{s}", $"{CapasDeLaSolucion.Application}.{s}" })
            .ToArray();

    // ---------- regla 7: el módulo 1 no referencia tipos del módulo 2 ----------

    [Fact]
    public void Application_y_Domain_del_modulo_1_no_referencian_tipos_del_modulo_2()
    {
        var prohibidos = EspaciosDelModuloDos();

        foreach (var capa in new[] { CapasDeLaSolucion.Domain, CapasDeLaSolucion.Application })
        {
            var resultado = Types.InAssembly(CapasDeLaSolucion.Cargar(capa))
                .That().DoNotResideInNamespaceMatching(PatronDeEspacios(prohibidos))
                .ShouldNot().HaveDependencyOnAny(prohibidos)
                .GetResult();

            Assert.True(resultado.IsSuccessful,
                $"{capa}: tipos del módulo 1 que referencian el módulo 2: {Describir(resultado)}");
        }
    }

    [Fact]
    public void La_regla_7_detecta_un_tipo_del_modulo_1_que_referencia_un_tipo_del_modulo_2()
    {
        var resultado = Types.InAssembly(typeof(ClaseDelModuloUno).Assembly)
            .That().ResideInNamespace(typeof(ClaseDelModuloUno).Namespace!)
            .ShouldNot().HaveDependencyOnAny(typeof(ClaseDelModuloDos).Namespace!)
            .GetResult();

        Assert.False(resultado.IsSuccessful);
        Assert.Contains(nameof(ClaseDelModuloUno), Describir(resultado));
    }

    [Fact]
    public void El_puerto_IConsultaDeTramitesActivos_es_del_modulo_1_y_no_pertenece_a_un_espacio_del_modulo_2()
    {
        // La única conexión permitida entre los módulos es un puerto declarado en Application del módulo 1 (R-215).
        var puerto = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Application).GetTypes()
            .SingleOrDefault(t => t.Name == "IConsultaDeTramitesActivos");

        Assert.True(puerto is null || !EspaciosDelModuloDos().Any(e => (puerto.Namespace ?? string.Empty).StartsWith(e, StringComparison.Ordinal)),
            "IConsultaDeTramitesActivos debe vivir fuera de los espacios del módulo 2.");
    }

    // ---------- regla 10: entidades por institución y tablas de solo inserción ----------

    [Fact]
    public void Toda_entidad_nueva_con_institucion_id_del_dominio_implementa_IPerteneceAInstitucion()
    {
        var dominio = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Domain);
        var entidadesDelModuloDos = dominio.GetTypes()
            .Where(t => EspaciosDelModuloDos().Any(e => (t.Namespace ?? string.Empty).StartsWith(e, StringComparison.Ordinal)));

        var incumplen = EntidadesConInstitucionSinInterfaz(entidadesDelModuloDos);

        Assert.True(incumplen.Count == 0, $"Entidades con institución sin IPerteneceAInstitucion: {string.Join(", ", incumplen)}");
    }

    [Fact]
    public void La_regla_10_detecta_una_entidad_con_institucion_id_sin_la_interfaz()
    {
        var incumplen = EntidadesConInstitucionSinInterfaz([typeof(EntidadSinInterfaz), typeof(EntidadConInterfaz)]);

        var unica = Assert.Single(incumplen);
        Assert.EndsWith(nameof(EntidadSinInterfaz), unica);
    }

    [Fact]
    public void Las_entidades_de_solo_insercion_del_dominio_no_exponen_operaciones_de_actualizacion()
    {
        var dominio = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Domain);
        var entidades = dominio.GetTypes().Where(t => t.IsClass && EntidadesDeSoloInsercion.Contains(t.Name));

        var infracciones = OperacionesDeActualizacion(entidades);

        Assert.True(infracciones.Count == 0, $"Entidades de solo inserción con operaciones de actualización: {string.Join(", ", infracciones)}");
    }

    [Fact]
    public void Los_puertos_de_Application_de_las_tablas_de_solo_insercion_no_exponen_actualizar_ni_eliminar()
    {
        var aplicacion = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Application);
        var puertos = aplicacion.GetTypes()
            .Where(t => t.IsInterface && EntidadesDeSoloInsercion.Any(e => t.Name.Contains(e, StringComparison.Ordinal)));

        var infracciones = OperacionesDeActualizacion(puertos);

        Assert.True(infracciones.Count == 0, $"Puertos de solo inserción con operaciones de actualización: {string.Join(", ", infracciones)}");
    }

    [Fact]
    public void La_regla_10_detecta_una_entidad_de_solo_insercion_con_un_metodo_o_un_setter_de_actualizacion()
    {
        var infracciones = OperacionesDeActualizacion([typeof(MovimientoSimuladoMutable)]);

        Assert.Contains(infracciones, i => i.EndsWith("ActualizarMotivo", StringComparison.Ordinal));
        Assert.Contains(infracciones, i => i.EndsWith("set_Motivo", StringComparison.Ordinal));
    }

    [Fact]
    public void La_regla_10_acepta_una_entidad_de_solo_insercion_inmutable()
    {
        Assert.Empty(OperacionesDeActualizacion([typeof(MovimientoSimuladoInmutable)]));
    }

    // ---------- ayudantes ----------

    private static List<string> EntidadesConInstitucionSinInterfaz(IEnumerable<Type> tipos) =>
        tipos
            .Where(t => t.IsClass && !t.IsAbstract)
            .Where(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Any(p => p.Name.EndsWith("InstitucionId", StringComparison.Ordinal)))
            .Where(t => t.GetInterfaces().All(i => i.Name != "IPerteneceAInstitucion"))
            .Select(t => t.FullName!)
            .ToList();

    /// <summary>Métodos públicos de actualización y setters públicos o internos de los tipos (propiedades init no cuentan).</summary>
    private static List<string> OperacionesDeActualizacion(IEnumerable<Type> tipos)
    {
        var infracciones = new List<string>();
        foreach (var tipo in tipos)
        {
            foreach (var metodo in tipo.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var esSetterInit = metodo.IsSpecialName && metodo.ReturnParameter.GetRequiredCustomModifiers()
                    .Any(m => m.Name == "IsExternalInit");
                var esActualizacion = PrefijosDeActualizacion.Any(p => metodo.Name.StartsWith(p, StringComparison.Ordinal))
                    || (metodo.IsSpecialName && metodo.Name.StartsWith("set_", StringComparison.Ordinal) && !esSetterInit);
                if (esActualizacion)
                {
                    infracciones.Add($"{tipo.FullName}.{metodo.Name}");
                }
            }
        }

        return infracciones;
    }

    private static string PatronDeEspacios(string[] espacios) => "^(" + string.Join("|", espacios.Select(System.Text.RegularExpressions.Regex.Escape)) + ")";

    private static string Describir(NetArchTest.Rules.TestResult resultado) =>
        resultado.FailingTypeNames is null ? string.Empty : string.Join(", ", resultado.FailingTypeNames);
}
}

// Tipos de simulacro: incumplen las reglas a propósito para comprobar que se detectan. Viven en espacios propios para no
// mezclarse con el código real.
namespace MesaPartes.Architecture.Tests.Simulacro.Modulo1
{
    internal sealed class ClaseDelModuloUno
    {
        public Modulo2.ClaseDelModuloDos Referencia { get; } = new();
    }
}

namespace MesaPartes.Architecture.Tests.Simulacro.Modulo2
{
    internal sealed class ClaseDelModuloDos;

    internal sealed class EntidadSinInterfaz
    {
        public Guid InstitucionId { get; init; }
    }

    internal sealed class EntidadConInterfaz : MesaPartes.Domain.Compartido.IPerteneceAInstitucion
    {
        public Guid InstitucionId { get; init; }
    }

    internal sealed class MovimientoSimuladoMutable
    {
        public string Motivo { get; set; } = string.Empty;

        public void ActualizarMotivo(string motivo) => Motivo = motivo;
    }

    internal sealed class MovimientoSimuladoInmutable
    {
        public string Motivo { get; init; } = string.Empty;
    }
}
