using System.Text;
using MesaPartes.Application.Expedientes;
using MesaPartes.Application.Tests.Expedientes;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Notificaciones;

/// <summary>
/// T441 (enmienda 23, FR-248): el titular descarga el documento de la respuesta solo después de que se le notificó, y solo el
/// documento notificado. Antes, o si es otro documento de respuesta (por ejemplo, el que se devolvió para corregir), no existe para
/// él. Sus propios documentos y lo que descarga el personal no cambian.
/// </summary>
public sealed class DescargaDeLaRespuestaTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Area = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 9, 10, 15, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\ncertificado de estudios\n%%EOF");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeExpedientesFalso _repositorio = new();
    private readonly AlmacenDeDocumentosFalso _almacen = new();
    private readonly ServicioDeMisExpedientes _servicio;
    private readonly Guid _titular = Guid.NewGuid();
    private readonly Expediente _expediente;

    public DescargaDeLaRespuestaTests()
    {
        _servicio = new ServicioDeMisExpedientes(
            _repositorio, _almacen, new AuditoriaDePresentacionFalsa(), new ContextoDePresentacionFalso(Institucion), new RelojDePresentacion(Ahora));
        var tramite = Tramite.Crear(Institucion, "Certificado de estudios", "Certificado.", Dinero.Crear(0m).Valor, 3, Area,
            [new NuevoRequisito("Solicitud", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [new NuevoPaso(Area, AccionDePaso.RevisarRequisitos)]).Valor;
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;
        _expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 7), TramiteCongelado.Desde(tramite), _titular,
            Guid.NewGuid(), Ahora.AddDays(-7), horario, new HashSet<DateOnly>()).Valor.Expediente;
        _repositorio.Expedientes.Add(_expediente);
    }

    private Adjunto Respuesta()
    {
        var adjunto = Adjunto.DeRespuesta(Institucion, _expediente.Id, "Certificado.pdf", ReglasDeDocumentos.Validar(Pdf).Valor, Ahora.AddDays(-2));
        _repositorio.Adjuntos.Add(adjunto);
        _almacen.Objetos[adjunto.ClaveObjeto] = Pdf;
        return adjunto;
    }

    private Task<Resultado<DocumentoDescargado>> DescargarAsync(Guid usuario, IReadOnlyCollection<string> roles, Adjunto adjunto)
        => _servicio.DescargarAdjuntoAsync(usuario, roles, _expediente.Id, adjunto.Id, null, Ct);

    [Fact]
    public async Task Antes_de_notificar_el_titular_no_descarga_el_documento_de_la_respuesta()
    {
        var respuesta = Respuesta();

        var descarga = await DescargarAsync(_titular, [Roles.Administrado], respuesta);

        Assert.Equal("no_encontrado", descarga.Error!.Codigo);
    }

    [Fact]
    public async Task Ya_notificada_el_titular_descarga_el_documento_notificado()
    {
        var respuesta = Respuesta();
        _repositorio.DocumentosNotificados[_expediente.Id] = respuesta.Id;

        var descarga = await DescargarAsync(_titular, [Roles.Administrado], respuesta);

        Assert.True(descarga.EsExito, descarga.Error?.Codigo);
        Assert.Equal(Pdf, descarga.Valor.Contenido);
    }

    [Fact]
    public async Task El_titular_no_descarga_otro_documento_de_respuesta_que_no_es_el_notificado()
    {
        var devuelto = Respuesta();
        var notificado = Respuesta();
        _repositorio.DocumentosNotificados[_expediente.Id] = notificado.Id;

        var descarga = await DescargarAsync(_titular, [Roles.Administrado], devuelto);

        Assert.Equal("no_encontrado", descarga.Error!.Codigo);
    }

    [Fact]
    public async Task El_personal_con_acceso_descarga_la_respuesta_antes_de_notificar()
    {
        var respuesta = Respuesta();

        var descarga = await DescargarAsync(Guid.NewGuid(), [Roles.MesaDePartes], respuesta);

        Assert.True(descarga.EsExito, descarga.Error?.Codigo);
    }

    // T497 (FR-316, FR-317): el titular recibe el entregable con la hoja de firma y no el original.

    private static readonly byte[] PdfEntregable = Encoding.ASCII.GetBytes("%PDF-1.7\nentregable con hoja de firma\n%%EOF");

    private void Entregar(Adjunto respuesta)
    {
        var notificacion = Guid.NewGuid();
        var clave = $"instituciones/{Institucion:D}/expedientes/{_expediente.Id:D}/{notificacion:D}";
        _repositorio.DocumentosNotificados[_expediente.Id] = respuesta.Id;
        _repositorio.Entregables[_expediente.Id] = new EntregableDeRespuesta(notificacion, clave);
        _almacen.Objetos[clave] = PdfEntregable;
    }

    [Fact]
    public async Task El_titular_descarga_el_entregable_de_la_respuesta_notificada_y_no_el_original()
    {
        var respuesta = Respuesta();
        Entregar(respuesta);

        var descarga = await DescargarAsync(_titular, [Roles.Administrado], respuesta);

        Assert.True(descarga.EsExito, descarga.Error?.Codigo);
        Assert.Equal(PdfEntregable, descarga.Valor.Contenido);
        Assert.Equal("Certificado.pdf", descarga.Valor.NombreDeArchivo);
    }

    [Fact]
    public async Task El_personal_sigue_descargando_el_original_aunque_haya_entregable()
    {
        var respuesta = Respuesta();
        Entregar(respuesta);

        var descarga = await DescargarAsync(Guid.NewGuid(), [Roles.MesaDePartes], respuesta);

        Assert.True(descarga.EsExito, descarga.Error?.Codigo);
        Assert.Equal(Pdf, descarga.Valor.Contenido);
    }

    [Fact]
    public async Task Una_respuesta_notificada_antes_del_entregable_se_descarga_como_el_original()
    {
        var respuesta = Respuesta();
        _repositorio.DocumentosNotificados[_expediente.Id] = respuesta.Id;

        var descarga = await DescargarAsync(_titular, [Roles.Administrado], respuesta);

        Assert.Equal(Pdf, descarga.Valor.Contenido);
    }

    [Fact]
    public async Task El_titular_sigue_descargando_sus_propios_documentos()
    {
        var solicitud = Adjunto.DeSubsanacion(Institucion, _expediente.Id, null, "Solicitud.pdf", ReglasDeDocumentos.Validar(Pdf).Valor, Ahora.AddDays(-1));
        _repositorio.Adjuntos.Add(solicitud);
        _almacen.Objetos[solicitud.ClaveObjeto] = Pdf;

        var descarga = await DescargarAsync(_titular, [Roles.Administrado], solicitud);

        Assert.True(descarga.EsExito, descarga.Error?.Codigo);
    }
}
