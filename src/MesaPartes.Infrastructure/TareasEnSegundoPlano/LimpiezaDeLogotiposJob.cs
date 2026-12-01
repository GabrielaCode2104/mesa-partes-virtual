using Hangfire;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Almacenamiento;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.TareasEnSegundoPlano;

/// <summary>Programa en Hangfire la eliminación del logotipo anterior (T081, R-09); el argumento del trabajo es solo la clave.</summary>
public sealed class ProgramadorDeLimpiezaDeLogotipos(IBackgroundJobClient cliente) : IProgramadorDeLimpiezaDeLogotipos
{
    public void Programar(string clave, TimeSpan espera)
        => cliente.Schedule<LimpiezaDeLogotiposJob>(trabajo => trabajo.EliminarSiNoEstaEnUsoAsync(clave, CancellationToken.None), espera);
}

/// <summary>
/// Programador que se usa cuando no hay servidor de trabajos (<c>ConnectionStrings:Hangfire</c>): no hace nada. El logotipo anterior
/// queda en el bucket, que es inofensivo (nadie lo referencia) y no impide ninguna operación.
/// </summary>
public sealed class ProgramadorDeLimpiezaInactivo : IProgramadorDeLimpiezaDeLogotipos
{
    public void Programar(string clave, TimeSpan espera)
    {
    }
}

/// <summary>
/// Trabajo diferido que borra el logotipo anterior de una institución (T081, R-09). Antes de borrar comprueba que ninguna
/// institución lo tenga como vigente: si se volvió a subir el mismo contenido (misma clave por hash) durante la espera, el objeto
/// sigue en uso y se conserva. Es idempotente y solo acepta claves de logotipo.
/// </summary>
public sealed class LimpiezaDeLogotiposJob(MesaPartesDbContext db, IFijadorDeContexto fijador, IAlmacenDeLogotipos almacen)
{
    public async Task EliminarSiNoEstaEnUsoAsync(string clave, CancellationToken cancelacion = default)
    {
        if (!ClavesDeLogotipo.EsValida(clave))
        {
            return;
        }

        // Las instituciones son datos de plataforma: el trabajo lee con el ámbito de plataforma.
        fijador.FijarPlataforma();
        var enUso = await db.Set<Institucion>().AnyAsync(i => i.LogotipoClave == clave, cancelacion);
        if (!enUso)
        {
            await almacen.EliminarAsync(clave, cancelacion);
        }
    }
}
