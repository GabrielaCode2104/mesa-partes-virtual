using System.Text;
using MesaPartes.Application.Expedientes;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Expedientes;

/// <summary>
/// T484 y T485 (enmienda 32, FR-310, R-234): el personal abre los documentos del administrado en la ruta de descarga. El
/// responsable de área, con el expediente ya tomado, recibía <c>no_encontrado</c> porque <c>PersonalConAcceso</c> solo incluía a mesa
/// de partes y al director. El administrador de la institución no es personal de gestión y no ve documentos.
/// </summary>
public sealed class DescargaDeAdjuntosDelPersonalTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Area = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 9, 10, 15, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\nsolicitud\n%%EOF");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeExpedientesFalso _repositorio = new();
    private readonly AlmacenDeDocumentosFalso _almacen = new();
    private readonly ServicioDeMisExpedientes _servicio;
    private readonly Expediente _expediente;
    private readonly Adjunto _solicitud;

    public DescargaDeAdjuntosDelPersonalTests()
    {
        _servicio = new ServicioDeMisExpedientes(
            _repositorio, _almacen, new AuditoriaDePresentacionFalsa(), new ContextoDePresentacionFalso(Institucion), new RelojDePresentacion(Ahora));
        var tramite = Tramite.Crear(Institucion, "Certificado de estudios", "Certificado.", Dinero.Crear(0m).Valor, 3, Area,
            [new NuevoRequisito("Solicitud", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [new NuevoPaso(Area, AccionDePaso.RevisarRequisitos)]).Valor;
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;
        _expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 7), TramiteCongelado.Desde(tramite), Guid.NewGuid(),
            Guid.NewGuid(), Ahora.AddDays(-7), horario, new HashSet<DateOnly>()).Valor.Expediente;
        _repositorio.Expedientes.Add(_expediente);
        _solicitud = Adjunto.DeSubsanacion(Institucion, _expediente.Id, null, "Solicitud.pdf", ReglasDeDocumentos.Validar(Pdf).Valor, Ahora.AddDays(-1));
        _repositorio.Adjuntos.Add(_solicitud);
        _almacen.Objetos[_solicitud.ClaveObjeto] = Pdf;
    }

    [Theory]
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.Director)]
    [InlineData(Roles.ResponsableDeArea)]
    public async Task El_personal_de_gestion_abre_un_documento_del_administrado(string rol)
    {
        var descarga = await _servicio.DescargarAdjuntoAsync(Guid.NewGuid(), [rol], _expediente.Id, _solicitud.Id, null, Ct);

        Assert.True(descarga.EsExito, $"{rol} recibió {descarga.Error?.Codigo}");
        Assert.Equal(Pdf, descarga.Valor.Contenido);
    }

    /// <summary>T487 (FR-309): un documento interno de una oficina no se entrega al administrado, aunque sea el titular.</summary>
    [Fact]
    public async Task El_titular_no_abre_un_documento_interno_pero_el_personal_si()
    {
        var interno = new Adjunto
        {
            Id = Guid.CreateVersion7(), InstitucionId = Institucion, ExpedienteId = _expediente.Id, Rol = RolDeAdjunto.Interno,
            NombreOriginalEnClaro = "Informe.pdf", TipoContenido = "pdf", TamanoBytes = Pdf.Length, Sha256 = _solicitud.Sha256,
            ClaveObjeto = "interno/1", SubidoEn = Ahora,
        };
        _repositorio.Adjuntos.Add(interno);
        _almacen.Objetos[interno.ClaveObjeto] = Pdf;

        var deLaTitular = await _servicio.DescargarAdjuntoAsync(_expediente.SolicitanteId, [Roles.Administrado], _expediente.Id, interno.Id, null, Ct);
        var delPersonal = await _servicio.DescargarAdjuntoAsync(Guid.NewGuid(), [Roles.MesaDePartes], _expediente.Id, interno.Id, null, Ct);

        Assert.Equal("no_encontrado", deLaTitular.Error!.Codigo);
        Assert.True(delPersonal.EsExito);
    }

    [Theory]
    [InlineData(Roles.AdministradorDeInstitucion)]
    [InlineData(Roles.Administrado)]
    public async Task Quien_no_es_personal_ni_el_solicitante_no_abre_documentos_ajenos(string rol)
    {
        var descarga = await _servicio.DescargarAdjuntoAsync(Guid.NewGuid(), [rol], _expediente.Id, _solicitud.Id, null, Ct);

        Assert.Equal("no_encontrado", descarga.Error!.Codigo);
    }
}
