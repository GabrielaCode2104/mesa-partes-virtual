using MesaPartes.Application.Instituciones;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Almacenamiento.Falso;

namespace MesaPartes.Application.Tests.Instituciones;

/// <summary>
/// T079 (FR-001, FR-003, FR-004, FR-005, FR-036): casos de uso de plataforma sobre las instituciones, con dobles de los puertos.
/// Registrar designa al primer administrador, editar, cambiar el logotipo, desactivar (revoca sesiones e invalida la caché),
/// reactivar, comprobar disponibilidad, listar, buscar y obtener la identidad pública, todo con auditoría.
/// </summary>
public class ServicioDeInstitucionesTests
{
    private const string Dominio = "mesadepartesvirtual.win";

    private static readonly Guid Actor = Guid.Parse("0197a000-0000-7000-8000-0000000000aa");
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly RepositorioEnMemoria _repositorio = new();
    private readonly InvitadorDePrueba _invitador = new();
    private readonly RevocadorDePrueba _revocador = new();
    private readonly AlmacenDeLogotiposFalso _almacen = new(Dominio);
    private readonly CacheDePrueba _cache = new();
    private readonly AuditoriaDePrueba _auditoria = new();
    private readonly BandejaDePrueba _bandeja = new();
    private readonly ContextoDePrueba _contexto = new();
    private readonly RelojDePrueba _reloj = new(Ahora);
    private readonly ServicioDeInstituciones _servicio;

    public ServicioDeInstitucionesTests()
    {
        _servicio = new ServicioDeInstituciones(
            _repositorio, _invitador, _revocador, _almacen, _cache, _auditoria, _bandeja, _contexto, _reloj);
    }

    private static ActorDePlataforma ElActor => new(Actor, "190.10.20.30");

    private static RegistroDeInstitucion Solicitud(
        string subdominio = "colegio-nuevo", string nombre = "Colegio Nuevo", string tipo = "privada", string color = "#1F3A5F",
        string nombres = "Rosa Quispe Mamani", string correo = "rosa.quispe@ejemplo.pe")
        => new(nombre, tipo, subdominio, color, new NuevoAdministrador(nombres, correo));

    private Institucion Sembrar(string subdominio = "colegio-a", string nombre = "Colegio A", string estado = Institucion.EstadoActiva)
    {
        var institucion = Institucion.Registrar(Guid.CreateVersion7(), nombre, Institucion.TipoPrivada, subdominio, "#1F3A5F", Ahora).Valor;
        institucion.Estado = estado;
        _repositorio.Sembrar(institucion);
        return institucion;
    }

    private static byte[] Png(int lado) => LogotipoDePrueba.Png(lado, lado);

    // ---------- registrar ----------

    [Fact]
    public async Task Registrar_guarda_la_institucion_activa_invita_al_primer_administrador_y_publica_el_correo()
    {
        var resultado = await _servicio.RegistrarAsync(Solicitud(), ElActor, TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        var dto = resultado.Valor;
        Assert.True(Identificadores.EsUuidV7(dto.Id));
        Assert.Equal(("Colegio Nuevo", "privada", "colegio-nuevo", "activa", "#1F3A5F"), (dto.Nombre, dto.Tipo, dto.Subdominio, dto.Estado, dto.ColorInstitucional));
        Assert.Null(dto.LogotipoUrl);
        var guardada = Assert.Single(_repositorio.Guardadas);
        Assert.Equal(dto.Id, guardada.Id);
        Assert.Equal(Ahora, guardada.CreadaEn);

        var invitacion = Assert.Single(_invitador.Llamadas);
        Assert.Equal((dto.Id, "colegio-nuevo", "Colegio Nuevo", Actor), (invitacion.Institucion, invitacion.Subdominio, invitacion.Nombre, invitacion.CreadaPor));
        Assert.Equal(new NuevoAdministrador("Rosa Quispe Mamani", "rosa.quispe@ejemplo.pe"), invitacion.Administrador);
        Assert.Equal(1, _bandeja.Publicaciones);
    }

    [Fact]
    public async Task Registrar_deja_en_la_auditoria_el_evento_sin_datos_personales()
    {
        var resultado = await _servicio.RegistrarAsync(Solicitud(), ElActor, TestContext.Current.CancellationToken);

        var evento = Assert.Single(_auditoria.Eventos);
        Assert.Equal(CatalogoDeAcciones.InstitucionRegistrada, evento.Accion);
        Assert.Equal(ResultadoDeAuditoria.Exito, evento.Resultado);
        Assert.Equal((Actor, Roles.Superadministrador, "institucion", resultado.Valor.Id), (evento.ActorUsuarioId, evento.ActorRol, evento.EntidadTipo, evento.EntidadId));
        Assert.Equal("190.10.20.30", evento.DireccionIp);
        Assert.Null(evento.Motivo);
    }

    [Fact]
    public async Task Registrar_con_un_subdominio_en_uso_responde_conflicto_y_no_guarda_ni_invita()
    {
        Sembrar("colegio-nuevo");

        var resultado = await _servicio.RegistrarAsync(Solicitud(), ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("subdominio_en_uso", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Conflicto, resultado.Error.Tipo);
        Assert.Empty(_invitador.Llamadas);
        Assert.Empty(_auditoria.Eventos);
        Assert.Single(_repositorio.Guardadas);
    }

    [Fact]
    public async Task Registrar_con_un_subdominio_en_uso_escrito_con_mayusculas_tambien_es_conflicto()
    {
        Sembrar("colegio-nuevo");

        var resultado = await _servicio.RegistrarAsync(Solicitud(subdominio: "COLEGIO-NUEVO"), ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("subdominio_en_uso", resultado.Error!.Codigo);
    }

    [Fact]
    public async Task Registrar_si_otro_registro_gano_la_carrera_responde_conflicto_sin_invitar()
    {
        _repositorio.RechazarGuardadoPorSubdominioRepetido = true;

        var resultado = await _servicio.RegistrarAsync(Solicitud(), ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("subdominio_en_uso", resultado.Error!.Codigo);
        Assert.Empty(_invitador.Llamadas);
        Assert.Equal(0, _bandeja.Publicaciones);
    }

    [Theory]
    [InlineData("www", "subdominio_reservado")]
    [InlineData("ab", "validacion")]
    public async Task Registrar_con_un_subdominio_invalido_o_reservado_falla_sin_guardar(string subdominio, string codigo)
    {
        var resultado = await _servicio.RegistrarAsync(Solicitud(subdominio: subdominio), ElActor, TestContext.Current.CancellationToken);

        Assert.Equal(codigo, resultado.Error!.Codigo);
        Assert.Empty(_repositorio.Guardadas);
        Assert.Empty(_invitador.Llamadas);
    }

    [Fact]
    public async Task Registrar_con_un_color_de_poco_contraste_un_tipo_o_un_nombre_invalidos_falla_sin_guardar()
    {
        var color = await _servicio.RegistrarAsync(Solicitud(color: "#FFFF00"), ElActor, TestContext.Current.CancellationToken);
        var tipo = await _servicio.RegistrarAsync(Solicitud(tipo: "mixta"), ElActor, TestContext.Current.CancellationToken);
        var nombre = await _servicio.RegistrarAsync(Solicitud(nombre: "ab"), ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("contraste_insuficiente", color.Error!.Codigo);
        Assert.Equal("validacion", tipo.Error!.Codigo);
        Assert.Equal("validacion", nombre.Error!.Codigo);
        Assert.Empty(_repositorio.Guardadas);
    }

    [Theory]
    [InlineData("", "rosa@ejemplo.pe")]
    [InlineData("R", "rosa@ejemplo.pe")]
    [InlineData("Rosa Quispe", "")]
    [InlineData("Rosa Quispe", "sin-arroba")]
    [InlineData("Rosa Quispe", "a@b")]
    public async Task Registrar_con_nombres_o_correo_del_administrador_invalidos_falla_sin_crear_la_institucion(string nombres, string correo)
    {
        var resultado = await _servicio.RegistrarAsync(Solicitud(nombres: nombres, correo: correo), ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("validacion", resultado.Error!.Codigo);
        Assert.Empty(_repositorio.Guardadas);
        Assert.Empty(_invitador.Llamadas);
    }

    [Fact]
    public async Task Registrar_si_la_invitacion_falla_conserva_la_institucion_y_devuelve_el_error()
    {
        _invitador.Fallo = ErrorDeDominio.Validacion("validacion", "No se pudo invitar.");

        var resultado = await _servicio.RegistrarAsync(Solicitud(), ElActor, TestContext.Current.CancellationToken);

        // La institución ya está confirmada y auditada: no se borra; el superadministrador reenvía la invitación (T143).
        Assert.Equal("validacion", resultado.Error!.Codigo);
        Assert.Single(_repositorio.Guardadas);
        Assert.Equal(CatalogoDeAcciones.InstitucionRegistrada, Assert.Single(_auditoria.Eventos).Accion);
        Assert.Equal(0, _bandeja.Publicaciones);
    }

    [Fact]
    public async Task Registrar_si_la_invitacion_lanza_una_excepcion_conserva_la_institucion_y_la_propaga()
    {
        _invitador.Excepcion = new InvalidOperationException("La base de datos no responde.");

        await Assert.ThrowsAsync<InvalidOperationException>(() => _servicio.RegistrarAsync(Solicitud(), ElActor, TestContext.Current.CancellationToken));

        Assert.Single(_repositorio.Guardadas);
    }

    // ---------- reenviar la invitación del primer administrador (T143) ----------

    private static NuevoAdministrador OtroAdministrador => new("Pedro Salas Ramos", "pedro.salas@ejemplo.pe");

    [Fact]
    public async Task Reenviar_invita_otra_vez_audita_sin_datos_personales_y_publica_el_correo()
    {
        var institucion = Sembrar();

        var resultado = await _servicio.ReenviarInvitacionDelAdministradorAsync(
            institucion.Id, OtroAdministrador, ElActor, TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        var llamada = Assert.Single(_invitador.Llamadas);
        Assert.Equal((institucion.Id, "colegio-a", "Colegio A", Actor), (llamada.Institucion, llamada.Subdominio, llamada.Nombre, llamada.CreadaPor));
        Assert.Equal(OtroAdministrador, llamada.Administrador);
        var evento = Assert.Single(_auditoria.Eventos);
        Assert.Equal((CatalogoDeAcciones.InstitucionEditada, "reenvio_invitacion_administrador", institucion.Id), (evento.Accion, evento.Motivo, evento.EntidadId));
        Assert.Equal(1, _bandeja.Publicaciones);
    }

    [Fact]
    public async Task Reenviar_a_una_institucion_inexistente_responde_no_encontrada()
    {
        var resultado = await _servicio.ReenviarInvitacionDelAdministradorAsync(
            Guid.CreateVersion7(), OtroAdministrador, ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("institucion_no_encontrada", resultado.Error!.Codigo);
        Assert.Empty(_invitador.Llamadas);
    }

    [Fact]
    public async Task Reenviar_a_una_institucion_desactivada_responde_conflicto_sin_invitar()
    {
        var institucion = Sembrar(estado: Institucion.EstadoDesactivada);

        var resultado = await _servicio.ReenviarInvitacionDelAdministradorAsync(
            institucion.Id, OtroAdministrador, ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("institucion_no_disponible", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Conflicto, resultado.Error.Tipo);
        Assert.Empty(_invitador.Llamadas);
    }

    [Theory]
    [InlineData("R", "rosa@ejemplo.pe")]
    [InlineData("Rosa Quispe", "sin-arroba")]
    [InlineData("", "")]
    public async Task Reenviar_con_nombres_o_correo_invalidos_falla_sin_invitar(string nombres, string correo)
    {
        var institucion = Sembrar();

        var resultado = await _servicio.ReenviarInvitacionDelAdministradorAsync(
            institucion.Id, new NuevoAdministrador(nombres, correo), ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("validacion", resultado.Error!.Codigo);
        Assert.Empty(_invitador.Llamadas);
        Assert.Empty(_auditoria.Eventos);
    }

    [Fact]
    public async Task Reenviar_a_una_institucion_que_ya_tiene_administrador_devuelve_el_conflicto_sin_publicar()
    {
        var institucion = Sembrar();
        _invitador.Fallo = ErrorDeDominio.Conflicto("institucion_con_administrador", "La institución ya tiene administrador.");

        var resultado = await _servicio.ReenviarInvitacionDelAdministradorAsync(
            institucion.Id, OtroAdministrador, ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("institucion_con_administrador", resultado.Error!.Codigo);
        Assert.Equal(0, _bandeja.Publicaciones);
    }

    [Fact]
    public async Task Reenviar_no_falla_si_no_hay_servidor_de_trabajos()
    {
        var institucion = Sembrar();
        _bandeja.FallarAlPublicar = true;

        var resultado = await _servicio.ReenviarInvitacionDelAdministradorAsync(
            institucion.Id, OtroAdministrador, ElActor, TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito);
    }

    [Fact]
    public async Task Registrar_no_falla_si_no_hay_servidor_de_trabajos_el_mensaje_queda_pendiente()
    {
        _bandeja.FallarAlPublicar = true;

        var resultado = await _servicio.RegistrarAsync(Solicitud(), ElActor, TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito);
        Assert.Single(_repositorio.Guardadas);
    }

    // ---------- editar ----------

    [Fact]
    public async Task Editar_cambia_los_datos_audita_e_invalida_la_cache_de_identidad_y_de_subdominio()
    {
        var institucion = Sembrar();

        var resultado = await _servicio.EditarAsync(
            institucion.Id, new EdicionDeInstitucion("Colegio Renovado", "publica", "#5B2A86"), ElActor, TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(("Colegio Renovado", "publica", "#5B2A86"), (institucion.Nombre, institucion.Tipo, institucion.ColorInstitucional));
        Assert.Equal(1, _repositorio.Guardados);
        var evento = Assert.Single(_auditoria.Eventos);
        Assert.Equal((CatalogoDeAcciones.InstitucionEditada, institucion.Id), (evento.Accion, evento.EntidadId));
        Assert.Contains((null, ClavesDeCache.Subdominio("colegio-a")), _cache.Invalidadas);
        Assert.Contains(((Guid?)institucion.Id, ClavesDeCache.Identidad(institucion.Id)), _cache.Invalidadas);
    }

    [Fact]
    public async Task Editar_con_datos_invalidos_no_guarda_ni_audita()
    {
        var institucion = Sembrar();

        var resultado = await _servicio.EditarAsync(
            institucion.Id, new EdicionDeInstitucion(null, null, "#FFFFFF"), ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("contraste_insuficiente", resultado.Error!.Codigo);
        Assert.Equal(0, _repositorio.Guardados);
        Assert.Empty(_auditoria.Eventos);
        Assert.Empty(_cache.Invalidadas);
    }

    [Fact]
    public async Task Editar_una_institucion_inexistente_responde_no_encontrada()
    {
        var resultado = await _servicio.EditarAsync(
            Guid.CreateVersion7(), new EdicionDeInstitucion("Otro nombre", null, null), ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("institucion_no_encontrada", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.NoEncontrado, resultado.Error.Tipo);
    }

    // ---------- logotipo ----------

    [Fact]
    public async Task Reemplazar_el_logotipo_guarda_el_archivo_asigna_la_clave_y_devuelve_la_URL()
    {
        var institucion = Sembrar();

        var resultado = await _servicio.ReemplazarLogotipoAsync(institucion.Id, Png(100), ElActor, TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.NotNull(institucion.LogotipoClave);
        Assert.StartsWith($"instituciones/{institucion.Id:D}/logotipo/", institucion.LogotipoClave, StringComparison.Ordinal);
        Assert.Equal($"https://static.{Dominio}/{institucion.LogotipoClave}", resultado.Valor.LogotipoUrl);
        Assert.Contains(institucion.LogotipoClave, _almacen.Objetos.Keys);
        Assert.Empty(_almacen.EliminacionesProgramadas);
        var evento = Assert.Single(_auditoria.Eventos);
        Assert.Equal(CatalogoDeAcciones.InstitucionEditada, evento.Accion);
        Assert.Equal("logotipo", evento.Motivo);
        Assert.Contains(((Guid?)institucion.Id, ClavesDeCache.Identidad(institucion.Id)), _cache.Invalidadas);
    }

    [Fact]
    public async Task Reemplazar_el_logotipo_programa_la_limpieza_del_anterior_a_las_24_horas()
    {
        var institucion = Sembrar();
        await _servicio.ReemplazarLogotipoAsync(institucion.Id, Png(100), ElActor, TestContext.Current.CancellationToken);
        var anterior = institucion.LogotipoClave!;

        await _servicio.ReemplazarLogotipoAsync(institucion.Id, Png(110), ElActor, TestContext.Current.CancellationToken);

        Assert.NotEqual(anterior, institucion.LogotipoClave);
        Assert.Equal([(anterior, TimeSpan.FromHours(24))], _almacen.EliminacionesProgramadas);
    }

    [Fact]
    public async Task Subir_el_mismo_logotipo_otra_vez_no_programa_ninguna_limpieza()
    {
        var institucion = Sembrar();
        await _servicio.ReemplazarLogotipoAsync(institucion.Id, Png(100), ElActor, TestContext.Current.CancellationToken);

        await _servicio.ReemplazarLogotipoAsync(institucion.Id, Png(100), ElActor, TestContext.Current.CancellationToken);

        Assert.Empty(_almacen.EliminacionesProgramadas);
    }

    [Fact]
    public async Task Un_logotipo_invalido_o_demasiado_grande_no_cambia_nada()
    {
        var institucion = Sembrar();
        await _servicio.ReemplazarLogotipoAsync(institucion.Id, Png(100), ElActor, TestContext.Current.CancellationToken);
        var vigente = institucion.LogotipoClave;
        var guardadosAntes = _repositorio.Guardados;

        var svg = await _servicio.ReemplazarLogotipoAsync(institucion.Id, "<svg/>"u8.ToArray(), ElActor, TestContext.Current.CancellationToken);
        var grande = await _servicio.ReemplazarLogotipoAsync(institucion.Id, LogotipoDePrueba.Png(100, 100, 1_048_576), ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("logotipo_formato_invalido", svg.Error!.Codigo);
        Assert.Equal("logotipo_demasiado_grande", grande.Error!.Codigo);
        Assert.Equal(vigente, institucion.LogotipoClave);
        Assert.Equal(guardadosAntes, _repositorio.Guardados);
        Assert.Single(_auditoria.Eventos);
    }

    [Fact]
    public async Task Reemplazar_el_logotipo_de_una_institucion_inexistente_responde_no_encontrada_sin_guardar_el_archivo()
    {
        var resultado = await _servicio.ReemplazarLogotipoAsync(Guid.CreateVersion7(), Png(100), ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("institucion_no_encontrada", resultado.Error!.Codigo);
        Assert.Empty(_almacen.Objetos);
    }

    // ---------- desactivar y reactivar ----------

    [Fact]
    public async Task Desactivar_revoca_las_sesiones_invalida_la_cache_y_audita()
    {
        var institucion = Sembrar();

        var resultado = await _servicio.DesactivarAsync(institucion.Id, ElActor, TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito);
        Assert.Equal(Institucion.EstadoDesactivada, institucion.Estado);
        Assert.Equal([(institucion.Id, "institucion_desactivada")], _revocador.Llamadas);
        Assert.Contains((null, ClavesDeCache.Subdominio("colegio-a")), _cache.Invalidadas);
        Assert.Contains(((Guid?)institucion.Id, ClavesDeCache.Identidad(institucion.Id)), _cache.Invalidadas);
        Assert.Equal(CatalogoDeAcciones.InstitucionDesactivada, Assert.Single(_auditoria.Eventos).Accion);
    }

    [Fact]
    public async Task Desactivar_una_desactivada_responde_conflicto_y_no_revoca_ni_audita()
    {
        var institucion = Sembrar(estado: Institucion.EstadoDesactivada);

        var resultado = await _servicio.DesactivarAsync(institucion.Id, ElActor, TestContext.Current.CancellationToken);

        Assert.Equal("institucion_ya_desactivada", resultado.Error!.Codigo);
        Assert.Empty(_revocador.Llamadas);
        Assert.Empty(_auditoria.Eventos);
    }

    [Fact]
    public async Task Reactivar_vuelve_a_activar_invalida_la_cache_y_audita_sin_tocar_sesiones()
    {
        var institucion = Sembrar(estado: Institucion.EstadoDesactivada);

        var resultado = await _servicio.ReactivarAsync(institucion.Id, ElActor, TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito);
        Assert.Equal(Institucion.EstadoActiva, institucion.Estado);
        Assert.Empty(_revocador.Llamadas);
        Assert.Contains((null, ClavesDeCache.Subdominio("colegio-a")), _cache.Invalidadas);
        Assert.Equal(CatalogoDeAcciones.InstitucionReactivada, Assert.Single(_auditoria.Eventos).Accion);
    }

    [Fact]
    public async Task Reactivar_una_activa_o_inexistente_falla()
    {
        var activa = Sembrar();

        Assert.Equal("institucion_ya_activa", (await _servicio.ReactivarAsync(activa.Id, ElActor, TestContext.Current.CancellationToken)).Error!.Codigo);
        Assert.Equal("institucion_no_encontrada", (await _servicio.ReactivarAsync(Guid.CreateVersion7(), ElActor, TestContext.Current.CancellationToken)).Error!.Codigo);
        Assert.Equal("institucion_no_encontrada", (await _servicio.DesactivarAsync(Guid.CreateVersion7(), ElActor, TestContext.Current.CancellationToken)).Error!.Codigo);
    }

    // ---------- disponibilidad ----------

    [Theory]
    [InlineData("colegio-libre", true, null)]
    [InlineData("colegio-a", false, "en_uso")]
    [InlineData("COLEGIO-A", false, "en_uso")]
    [InlineData("www", false, "reservado")]
    [InlineData("ab", false, "formato_invalido")]
    [InlineData("", false, "formato_invalido")]
    [InlineData(null, false, "formato_invalido")]
    public async Task La_disponibilidad_indica_el_motivo(string? valor, bool disponible, string? motivo)
    {
        Sembrar("colegio-a");

        var resultado = await _servicio.ComprobarSubdominioAsync(valor, TestContext.Current.CancellationToken);

        Assert.Equal(new DisponibilidadDeSubdominio(disponible, motivo), resultado);
    }

    // ---------- listar, buscar y obtener ----------

    [Fact]
    public async Task Listar_devuelve_todas_ordenadas_con_la_URL_del_logotipo_y_los_superadministradores_activos()
    {
        var zeta = Sembrar("zeta-cole", "Zeta");
        Sembrar("alfa-cole", "Alfa");
        zeta.AsignarLogotipo(ClavesDeLogotipo.Construir(zeta.Id, new string('a', 64), "png"), Ahora);
        _repositorio.SuperadministradoresActivos = 2;

        var lista = await _servicio.ListarAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Alfa", "Zeta"], lista.Instituciones.Select(i => i.Nombre));
        Assert.Equal(2, lista.SuperadministradoresActivos);
        Assert.Null(lista.Instituciones[0].LogotipoUrl);
        Assert.Equal($"https://static.{Dominio}/{zeta.LogotipoClave}", lista.Instituciones[1].LogotipoUrl);
        Assert.Null(_repositorio.UltimaBusqueda!.Value.Termino);
    }

    [Fact]
    public async Task Buscar_pasa_el_termino_recortado_y_la_pagina_con_el_tamano_fijo()
    {
        Sembrar("alfa-cole", "Alfa Colegio");
        Sembrar("beta-cole", "Beta");

        var resultado = await _servicio.BuscarAsync("  alfa ", 1, TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito);
        Assert.Equal(["Alfa Colegio"], resultado.Valor.Instituciones.Select(i => i.Nombre));
        Assert.Equal(("alfa", 1, ServicioDeInstituciones.TamanoDePagina), _repositorio.UltimaBusqueda);
    }

    [Theory]
    [InlineData("a", 1)]
    [InlineData(" a ", 1)]
    [InlineData("", 1)]
    [InlineData(null, 1)]
    [InlineData("colegio", 0)]
    [InlineData("colegio", -2)]
    public async Task Buscar_con_un_termino_corto_o_una_pagina_invalida_falla(string? termino, int pagina)
    {
        var resultado = await _servicio.BuscarAsync(termino, pagina, TestContext.Current.CancellationToken);

        Assert.Equal("validacion", resultado.Error!.Codigo);
        Assert.Null(_repositorio.UltimaBusqueda);
    }

    [Fact]
    public async Task Buscar_con_un_termino_de_mas_de_100_caracteres_falla()
    {
        var resultado = await _servicio.BuscarAsync(new string('a', 101), 1, TestContext.Current.CancellationToken);

        Assert.Equal("validacion", resultado.Error!.Codigo);
    }

    [Fact]
    public async Task Obtener_devuelve_el_detalle_o_no_encontrada()
    {
        var institucion = Sembrar();

        var detalle = await _servicio.ObtenerAsync(institucion.Id, TestContext.Current.CancellationToken);
        var inexistente = await _servicio.ObtenerAsync(Guid.CreateVersion7(), TestContext.Current.CancellationToken);

        Assert.Equal(institucion.Id, detalle.Valor.Id);
        Assert.Equal("institucion_no_encontrada", inexistente.Error!.Codigo);
    }

    // ---------- identidad pública ----------

    [Fact]
    public async Task La_identidad_actual_muestra_solo_los_datos_publicos_de_la_institucion_del_contexto()
    {
        var institucion = Sembrar();
        Sembrar("colegio-b", "Colegio B");
        _contexto.Institucion = institucion.Id;

        var resultado = await _servicio.ObtenerIdentidadActualAsync(TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito);
        Assert.Equal(new IdentidadPublica("Colegio A", "privada", "colegio-a", null, "#1F3A5F"), resultado.Valor);
    }

    [Fact]
    public async Task La_identidad_actual_se_guarda_en_cache_y_la_edicion_la_invalida()
    {
        var institucion = Sembrar();
        _contexto.Institucion = institucion.Id;

        await _servicio.ObtenerIdentidadActualAsync(TestContext.Current.CancellationToken);
        await _servicio.ObtenerIdentidadActualAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, _cache.Fabricaciones);

        await _servicio.EditarAsync(institucion.Id, new EdicionDeInstitucion("Colegio Renovado", null, null), ElActor, TestContext.Current.CancellationToken);
        var despues = await _servicio.ObtenerIdentidadActualAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, _cache.Fabricaciones);
        Assert.Equal("Colegio Renovado", despues.Valor.Nombre);
    }

    [Fact]
    public async Task La_identidad_actual_de_una_institucion_que_ya_no_existe_responde_no_encontrada()
    {
        _contexto.Institucion = Guid.CreateVersion7();

        var resultado = await _servicio.ObtenerIdentidadActualAsync(TestContext.Current.CancellationToken);

        Assert.Equal("institucion_no_encontrada", resultado.Error!.Codigo);
    }

    [Fact]
    public async Task El_acceso_de_plataforma_o_sin_contexto_no_tiene_identidad_publica()
    {
        _contexto.Plataforma = true;
        var enPlataforma = await _servicio.ObtenerIdentidadActualAsync(TestContext.Current.CancellationToken);
        _contexto.Plataforma = false;
        _contexto.Institucion = null;
        var sinContexto = await _servicio.ObtenerIdentidadActualAsync(TestContext.Current.CancellationToken);

        Assert.Equal("institucion_no_encontrada", enPlataforma.Error!.Codigo);
        Assert.Equal("institucion_no_encontrada", sinContexto.Error!.Codigo);
    }

    [Fact]
    public async Task La_identidad_actual_incluye_la_URL_del_logotipo_cuando_lo_hay()
    {
        var institucion = Sembrar();
        _contexto.Institucion = institucion.Id;
        await _servicio.ReemplazarLogotipoAsync(institucion.Id, Png(100), ElActor, TestContext.Current.CancellationToken);

        var resultado = await _servicio.ObtenerIdentidadActualAsync(TestContext.Current.CancellationToken);

        Assert.Equal($"https://static.{Dominio}/{institucion.LogotipoClave}", resultado.Valor.LogotipoUrl);
    }
}

/// <summary>PNG mínimo con encabezado válido (firma e IHDR) para los casos de uso del logotipo.</summary>
internal static class LogotipoDePrueba
{
    public static byte[] Png(int ancho, int alto, int relleno = 0)
    {
        var bytes = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' };
        bytes.AddRange([(byte)(ancho >> 24), (byte)(ancho >> 16), (byte)(ancho >> 8), (byte)ancho]);
        bytes.AddRange([(byte)(alto >> 24), (byte)(alto >> 16), (byte)(alto >> 8), (byte)alto]);
        bytes.AddRange([8, 6, 0, 0, 0, 0, 0, 0, 0]);
        bytes.AddRange(new byte[relleno]);
        return [.. bytes];
    }
}
