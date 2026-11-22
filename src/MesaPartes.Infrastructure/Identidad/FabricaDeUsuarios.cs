using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Cifrado;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Crea usuarios con el identificador (UUID v7) generado por la aplicación antes de guardar, de modo que el
/// cifrado de sus campos ya conozca la fila, y con los índices ciegos calculados con la clave de su institución.
/// </summary>
public sealed class FabricaDeUsuarios(CalculadorDeIndiceCiego indices, IContextoDeInstitucion contexto)
{
    public Usuario Crear(string dni, string correo, string celular, string nombres)
        => new()
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = contexto.EsPlataforma ? null : contexto.InstitucionId,
            UserName = indices.DeDni(dni),
            CorreoIdx = indices.DeCorreo(correo),
            Dni = dni,
            Correo = correo,
            Celular = celular,
            Nombres = nombres,
        };

    /// <summary>Índice con el que se busca a una persona por DNI dentro de la institución del contexto.</summary>
    public string IndiceDeDni(string dni) => indices.DeDni(dni);
}
