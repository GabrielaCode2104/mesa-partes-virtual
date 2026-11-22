<#
.SYNOPSIS
    Valida que los mensajes de commit cumplan la convención del proyecto (principio VIII).

.DESCRIPTION
    Cada commit debe empezar por un identificador de tarea o de proceso con el patrón
    ^(P|T)[0-9]{3} (prefijo P para el proceso SDD: especificación, plan, tareas y enmiendas;
    prefijo T para la implementación, con el identificador de la tarea de tasks.md), seguido de
    ": " y una descripción en español. Ver "Convención de identificadores de commit" en plan.md.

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

<#
.SYNOPSIS
    Devuelve los motivos de rechazo de un asunto de commit (lista vacía si es válido).
#>
function Get-MotivosDeRechazo {
    param([string] $Asunto)

    $motivos = @()
    if ($Asunto -notmatch $patronIdentificador) {
        $motivos += 'debe empezar por el identificador "P000: " o "T000: " (patrón ^(P|T)[0-9]{3}) y una descripción'
        return $motivos
    }

    $descripcion = $Asunto.Substring(6).Trim()
    if ($descripcion.Length -lt 10) {
        $motivos += 'la descripción es demasiado corta (mínimo 10 caracteres)'
    }
    if ($descripcion -imatch $patronIngles) {
        $motivos += 'la descripción debe estar en español (empieza por un verbo en inglés)'
    }
    return $motivos
}

# Se reúnen los asuntos (primera línea) con el identificador corto del commit.
$asuntos = @()
if ($PSCmdlet.ParameterSetName -eq 'Archivo') {
    if (-not (Test-Path -LiteralPath $ArchivoMensaje)) {
        throw "No existe el archivo de mensaje: $ArchivoMensaje"
    }
    $primeraLinea = (Get-Content -LiteralPath $ArchivoMensaje -TotalCount 1)
    $asuntos += [pscustomobject]@{ Id = 'mensaje'; Asunto = "$primeraLinea" }
} else {
    $rango = if ($Base) { "$Base..$Head" } else { $Head }
    # --no-merges: los commits de fusión generados por GitHub no llevan identificador.
    $lineas = git log --no-merges --format='%h%x09%s' $rango
    if ($LASTEXITCODE -ne 0) {
        throw "git log falló para el rango $rango"
    }
    foreach ($linea in $lineas) {
        $partes = $linea -split "`t", 2
        $asuntos += [pscustomobject]@{ Id = $partes[0]; Asunto = $partes[1] }
    }
}

$invalidos = 0
foreach ($elemento in $asuntos) {
    $motivos = Get-MotivosDeRechazo -Asunto $elemento.Asunto
    if ($motivos.Count -gt 0) {
        $invalidos++
        Write-Host "COMMIT NO VÁLIDO $($elemento.Id): $($elemento.Asunto)"
        foreach ($motivo in $motivos) {
            Write-Host "  - $motivo"
        }
    }
}

if ($invalidos -gt 0) {
    Write-Host "$invalidos de $($asuntos.Count) commits incumplen la convención (ejemplo: ""T012: mensaje en español"")."
    exit 1
}

Write-Host "Los $($asuntos.Count) commits cumplen la convención de identificadores."
exit 0
