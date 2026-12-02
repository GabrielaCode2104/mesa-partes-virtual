using MesaPartes.Domain.Expedientes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MesaPartes.Infrastructure.Persistencia.Expedientes;

/// <summary>
/// Entrega el siguiente número de expediente de la institución activa (FR-210, R-204) con una sola sentencia
/// <c>INSERT ... ON CONFLICT DO UPDATE ... RETURNING</c> sobre <c>contadores_expediente</c>. Debe llamarse dentro de la
/// transacción de la presentación: la fila del contador queda bloqueada hasta confirmar, así que las presentaciones
/// concurrentes reciben números seguidos sin huecos ni duplicados, y si la transacción se revierte el número no se consume.
/// El año es el de America/Lima en el instante de la presentación.
/// </summary>
public sealed class ContadorDeExpedientes(MesaPartesDbContext db)
{
    private const string SentenciaSiguiente =
        "INSERT INTO contadores_expediente (institucion_id, anio, ultimo) VALUES (@institucion, @anio, 1) " +
        "ON CONFLICT (institucion_id, anio) DO UPDATE SET ultimo = contadores_expediente.ultimo + 1 " +
        "RETURNING ultimo;";

    public async Task<NumeroDeExpediente> SiguienteAsync(DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var transaccion = db.Database.CurrentTransaction
            ?? throw new InvalidOperationException("El número de expediente se toma dentro de la transacción de la presentación.");
        var institucion = db.InstitucionActual; // falla cerrado sin institución activa
        var anio = NumeroDeExpediente.AnioEnLima(ahora);

        var conexion = db.Database.GetDbConnection();
        await using var comando = conexion.CreateCommand();
        comando.Transaction = transaccion.GetDbTransaction();
        comando.CommandText = SentenciaSiguiente;
        Agregar(comando, "institucion", institucion);
        Agregar(comando, "anio", anio);

        var ultimo = Convert.ToInt32(await comando.ExecuteScalarAsync(cancelacion), System.Globalization.CultureInfo.InvariantCulture);
        return NumeroDeExpediente.Crear(anio, ultimo);
    }

    private static void Agregar(System.Data.Common.DbCommand comando, string nombre, object valor)
    {
        var parametro = comando.CreateParameter();
        parametro.ParameterName = nombre;
        parametro.Value = valor;
        comando.Parameters.Add(parametro);
    }
}
