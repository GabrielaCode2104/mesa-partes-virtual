<#
.SYNOPSIS
    Valida que los mensajes de commit cumplan la convención del proyecto (principio VIII).

.DESCRIPTION
    Cada commit debe empezar por un identificador de tarea o de proceso con el patrón
    ^(P|T)[0-9]{3} (prefijo P para el proceso SDD: especificación, plan, tareas y enmiendas;
    prefijo T para la implementación, con el identificador de la tarea de tasks.md), seguido de
    ": " y una descripción en español. Ver "Convención de identificadores de commit" en plan.md.

    Entre el identificador y los dos puntos no va ningún texto: "T125: ..." es válido y
    "T125 (parcial): ..." no lo es. Lo que haya que aclarar (parcial, correcciones) va después de
    los dos puntos.

    Dos modos:
      1. Rango de commits (integración continua):
           pwsh .github/scripts/validar-commits.ps1 -Base origin/main -Head HEAD
      2. Un archivo de mensaje (gancho opcional local commit-msg de Git):
           pwsh .github/scripts/validar-commits.ps1 -ArchivoMensaje .git/COMMIT_EDITMSG

    Para activarlo como gancho local, cree el archivo .git/hooks/commit-msg con el contenido
    (sin extensión, es opcional y no se versiona):
           #!/bin/sh
           pwsh -NoProfile -File .github/scripts/validar-commits.ps1 -ArchivoMensaje "$1"

    El idioma no puede verificarse por completo de forma automática: el script rechaza las
    descripciones que empiezan por un verbo en inglés muy habitual (Add, Fix, Update...).
    Excepción: una descripción que empieza por un método HTTP en mayúsculas (GET, POST, PUT,
    PATCH o DELETE) seguido de una ruta que empieza con "/" no se rechaza, porque ahí el método
    es el nombre del verbo HTTP del endpoint y no un verbo en inglés (por ejemplo
    "T113: DELETE /cuenta/segundo-factor ...").

    EXCEPCIONES POR COMMIT. Los commits ya publicados no se reescriben. Si uno incumple la
    convención y se detecta después de su publicación, se registra en $excepciones (más abajo)
    con su identificador completo de 40 caracteres y el motivo. Una excepción exime únicamente a
    ese commit; los demás se validan siempre.

.PARAMETER Base
    Commit o rama desde la que se cuenta (se excluye). Con -Head valida los commits Base..Head.

.PARAMETER Head
    Último commit a validar. Por omisión HEAD.

.PARAMETER ArchivoMensaje
    Ruta de un archivo con un único mensaje de commit.
#>
[CmdletBinding(DefaultParameterSetName = 'Rango')]
param(
    [Parameter(ParameterSetName = 'Rango')]
    [string] $Base,

    [Parameter(ParameterSetName = 'Rango')]
    [string] $Head = 'HEAD',

    [Parameter(ParameterSetName = 'Archivo', Mandatory = $true)]
    [string] $ArchivoMensaje
)

$ErrorActionPreference = 'Stop'

# Patrón del identificador: P o T seguido de tres dígitos, dos puntos y un espacio.
$patronIdentificador = '^(P|T)[0-9]{3}: \S'

# Verbos en inglés muy habituales al inicio de la descripción (el proyecto exige español).
$patronIngles = '^(add|added|adds|fix|fixed|fixes|update|updated|updates|remove|removed|implement|implemented|create|created|change|changed|refactor|merge|initial|bump|delete|deleted|improve|improved)\b'

# Método HTTP en mayúsculas seguido de una ruta ("DELETE /cuenta/..."): no es un verbo en inglés.
# Se compara distinguiendo mayúsculas (-cmatch), así "Delete /x" o "delete /x" siguen rechazados.
$patronMetodoHttp = '^(GET|POST|PUT|PATCH|DELETE) /'

# Excepciones documentadas: identificador completo del commit -> motivo.
# Solo para commits ya publicados que no se reescriben (el historial publicado no se modifica).
$excepciones = @{
    '803edb2cfbb4c6046a289e93cc4e96815be48a2d' =
        'Asunto "T125 (parcial): ..." con texto entre el identificador y los dos puntos. Se detectó en la integración continua después de publicarse; no se reescribe el historial publicado. Desde entonces ningún mensaje lleva texto entre el identificador y los dos puntos.'
}

<#
.SYNOPSIS
    Devuelve los motivos de rechazo de un asunto de commit (lista vacía si es válido).
#>
function Get-MotivosDeRechazo {
    param([string] $Asunto)

    $motivos = @()
    if ($Asunto -notmatch $patronIdentificador) {
        if ($Asunto -cmatch '^(P|T)[0-9]{3} ') {
            $motivos += 'hay texto entre el identificador y los dos puntos: use "T000: descripción" y deje las aclaraciones después de los dos puntos'
        } else {
            $motivos += 'debe empezar por el identificador "P000: " o "T000: " (patrón ^(P|T)[0-9]{3}) y una descripción'
        }
        return $motivos
    }

    $descripcion = $Asunto.Substring(6).Trim()
    if ($descripcion.Length -lt 10) {
        $motivos += 'la descripción es demasiado corta (mínimo 10 caracteres)'
    }
    if (($descripcion -cnotmatch $patronMetodoHttp) -and ($descripcion -imatch $patronIngles)) {
        $motivos += 'la descripción debe estar en español (empieza por un verbo en inglés)'
    }
    return $motivos
}

<#
.SYNOPSIS
    Indica si el commit (identificador completo) está en la lista de excepciones documentadas.
#>
function Test-ExcepcionDocumentada {
    param([string] $Sha)

    return (-not [string]::IsNullOrEmpty($Sha)) -and $excepciones.ContainsKey($Sha)
}

<#
.SYNOPSIS
    Valida una lista de commits (Sha, Id, Asunto) y devuelve la cantidad de inválidos.
#>
function Test-Commits {
    param([object[]] $Asuntos)

    $invalidos = 0
    foreach ($elemento in $Asuntos) {
        $motivos = Get-MotivosDeRechazo -Asunto $elemento.Asunto
        if ($motivos.Count -eq 0) { continue }

        if (Test-ExcepcionDocumentada -Sha $elemento.Sha) {
            Write-Host "COMMIT EXCEPTUADO $($elemento.Id): $($elemento.Asunto)"
            Write-Host "  - motivo documentado: $($excepciones[$elemento.Sha])"
            continue
        }

        $invalidos++
        Write-Host "COMMIT NO VÁLIDO $($elemento.Id): $($elemento.Asunto)"
        foreach ($motivo in $motivos) {
            Write-Host "  - $motivo"
        }
    }
    return $invalidos
}

function Invoke-Validacion {
    # Se reúnen los asuntos (primera línea) con el identificador del commit.
    $asuntos = @()
    if ($ArchivoMensaje) {
        if (-not (Test-Path -LiteralPath $ArchivoMensaje)) {
            throw "No existe el archivo de mensaje: $ArchivoMensaje"
        }
        $primeraLinea = (Get-Content -LiteralPath $ArchivoMensaje -TotalCount 1)
        $asuntos += [pscustomobject]@{ Sha = ''; Id = 'mensaje'; Asunto = "$primeraLinea" }
    } else {
        $rango = if ($Base) { "$Base..$Head" } else { $Head }
        # --no-merges: los commits de fusión generados por GitHub no llevan identificador.
        $lineas = git log --no-merges --format='%H%x09%h%x09%s' $rango
        if ($LASTEXITCODE -ne 0) {
            throw "git log falló para el rango $rango"
        }
        foreach ($linea in $lineas) {
            $partes = $linea -split "`t", 3
            $asuntos += [pscustomobject]@{ Sha = $partes[0]; Id = $partes[1]; Asunto = $partes[2] }
        }
    }

    $invalidos = Test-Commits -Asuntos $asuntos
    if ($invalidos -gt 0) {
        Write-Host "$invalidos de $($asuntos.Count) commits incumplen la convención (ejemplo: ""T012: mensaje en español"")."
        return 1
    }

    Write-Host "Los $($asuntos.Count) commits cumplen la convención de identificadores."
    return 0
}

# Al cargar el script con `. .\validar-commits.ps1` (como hace su prueba) solo se definen las funciones.
if ($MyInvocation.InvocationName -ne '.') {
    exit (Invoke-Validacion)
}
