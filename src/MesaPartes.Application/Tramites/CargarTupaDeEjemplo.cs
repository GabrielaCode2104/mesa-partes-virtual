using MesaPartes.Application.Administracion;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tramites;

/// <summary>
/// Semilla de demostración del TUPA de un colegio (FR-206, FR-270, FR-271): cinco trámites con costos, plazos, requisitos y ruta;
/// crea las áreas que falten y un horario de demostración (lunes a viernes, 8:00 a 13:00 y 14:00 a 17:00) solo si la institución
/// no tiene uno. Es idempotente: un trámite cuyo nombre ya existe no se vuelve a crear. Ningún requisito pide copia del DNI y la
/// carta poder simple es un requisito condicional del representante que no es padre ni madre.
/// </summary>
public sealed class CargarTupaDeEjemplo(
    IRepositorioDeTramites repositorio,
    IHorarioDeAtencion horario,
    IRegistroDeAuditoria auditoria,
    IContextoDeInstitucion contexto)
{
    private const string AreaMesaDePartes = "Mesa de partes";
    private const string AreaSecretaria = "Secretaría académica";
    private const string AreaDireccion = "Dirección";

    private sealed record Ejemplo(string Nombre, string Descripcion, decimal Costo, int Plazo, string Area, NuevoRequisito[] Requisitos);

    private static NuevoRequisito Adjuntar(string texto, string documento)
        => new(texto, true, ModalidadDeRequisito.Adjuntar, documento, CondicionDeRequisito.Siempre);

    /// <summary>Requisito condicional: solo se pide si quien presenta no es el padre ni la madre.</summary>
    private static readonly NuevoRequisito CartaPoder = new(
        "Carta poder simple del padre o la madre, si presenta un apoderado", true, ModalidadDeRequisito.Adjuntar, "Carta poder simple",
        CondicionDeRequisito.RepresentanteNoPadreMadre);

    private static readonly Ejemplo[] Ejemplos =
    [
        new("Constancia de estudios", "Documento que acredita que el estudiante cursa el año escolar en curso.", 15m, 3, AreaSecretaria,
            [Adjuntar("Partida de nacimiento del estudiante", "Partida de nacimiento"), CartaPoder]),
        new("Certificado de estudios", "Documento oficial con las notas y los grados aprobados por el estudiante.", 30m, 5, AreaSecretaria,
            [Adjuntar("Constancia de no adeudo de la institución", "Constancia de no adeudo"), Adjuntar("Fotografía tamaño carné del estudiante", "Fotografía tamaño carné"), CartaPoder]),
        new("Constancia de matrícula", "Documento que acredita que el estudiante está matriculado en el año escolar.", 0m, 2, AreaMesaDePartes,
            [Adjuntar("Ficha de matrícula del año escolar", "Ficha de matrícula"), CartaPoder]),
        new("Traslado", "Solicitud para trasladar al estudiante a otra institución educativa.", 20m, 7, AreaDireccion,
            [Adjuntar("Constancia de vacante de la institución de destino", "Constancia de vacante"), Adjuntar("Libreta de notas del año anterior", "Libreta de notas"), CartaPoder]),
        new("Duplicado de libreta de notas", "Copia de la libreta de notas por pérdida o deterioro del original.", 20m, 5, AreaSecretaria,
            [new NuevoRequisito("Declaro bajo juramento la pérdida o el deterioro de la libreta", true, ModalidadDeRequisito.Declarar, null, CondicionDeRequisito.Siempre), CartaPoder]),
    ];

    /// <summary>Crea lo que falte y devuelve cuántos trámites creó y si tuvo que crear el horario de demostración.</summary>
    public async Task<Resultado<ResultadoDeSemilla>> EjecutarAsync(Guid actorId, string? direccionIp, CancellationToken cancelacion)
    {
        var horarioCreado = false;
        if (!await repositorio.InstitucionTieneHorarioAsync(cancelacion))
        {
            var guardado = await horario.ReemplazarAsync(actorId, HorarioDeDemostracion(), direccionIp, cancelacion);
            if (guardado.EsFallo)
            {
                return Resultado.Fallo<ResultadoDeSemilla>(guardado.Error!);
            }

            horarioCreado = true;
        }

        // Los trámites se activan con el horario ya confirmado, bajo el mismo bloqueo que usa el que vacía el horario.
        await repositorio.BloquearHorarioAsync(cancelacion);
        var creados = 0;
        foreach (var ejemplo in Ejemplos)
        {
            if (await repositorio.NombreEnUsoAsync(ejemplo.Nombre, null, cancelacion))
            {
                continue;
            }

            var areaId = await repositorio.ObtenerOCrearAreaAsync(ejemplo.Area, cancelacion);
            var mesaDePartes = await repositorio.ObtenerOCrearAreaAsync(AreaMesaDePartes, cancelacion);
            var direccion = await repositorio.ObtenerOCrearAreaAsync(AreaDireccion, cancelacion);
            var creado = Tramite.Crear(
                contexto.InstitucionId, ejemplo.Nombre, ejemplo.Descripcion, Dinero.Crear(ejemplo.Costo).Valor, ejemplo.Plazo, areaId,
                ejemplo.Requisitos,
                [
                    new NuevoPaso(mesaDePartes, AccionDePaso.RevisarRequisitos),
                    new NuevoPaso(areaId, AccionDePaso.RevisarVistoBueno),
                    new NuevoPaso(direccion, AccionDePaso.AprobarFirmar),
                    new NuevoPaso(mesaDePartes, AccionDePaso.Notificar),
                ]);
            if (creado.EsFallo)
            {
                return Resultado.Fallo<ResultadoDeSemilla>(creado.Error!);
            }

            var tramite = creado.Valor;
            tramite.Activar(await repositorio.InstitucionTieneHorarioAsync(cancelacion));
            repositorio.Agregar(tramite);
            Auditar(CatalogoDeAcciones.TramiteCreado, actorId, tramite.Id, direccionIp);
            creados++;
        }

        if (creados > 0)
        {
            Auditar(CatalogoDeAcciones.TramiteSemillaCargada, actorId, null, direccionIp);
        }

        await repositorio.GuardarCambiosAsync(cancelacion);
        return Resultado.Exito(new ResultadoDeSemilla(creados, horarioCreado));
    }

    private static List<TramoDeAtencion> HorarioDeDemostracion()
        => [.. Enumerable.Range(1, 5).SelectMany(dia => new[]
        {
            new TramoDeAtencion(dia, new TimeOnly(8, 0), new TimeOnly(13, 0)),
            new TramoDeAtencion(dia, new TimeOnly(14, 0), new TimeOnly(17, 0)),
        })];

    private void Auditar(string accion, Guid actorId, Guid? tramiteId, string? direccionIp)
        => auditoria.Registrar(new SolicitudDeAuditoria(accion, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = actorId,
            ActorRol = Roles.AdministradorDeInstitucion,
            EntidadTipo = "tramite",
            EntidadId = tramiteId,
            DireccionIp = direccionIp,
        });
}
