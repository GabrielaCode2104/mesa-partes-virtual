<#
.SYNOPSIS
    Único camino para publicar la rama de trabajo en GitHub (P071).

.DESCRIPTION
    Antes de publicar comprueba, sin cambiar nada:
    1. que la rama actual sea exactamente 001-instituciones-auth-casilla (nunca main);
    2. que el árbol esté limpio (sin cambios ni archivos sin seguimiento).
    Si alguna comprobación falla, termina con código 1 sin ejecutar git push.
    Si pasan, ejecuta únicamente `git push origin 001-instituciones-auth-casilla`, sin opciones ni argumentos externos
    (el script no acepta parámetros), muestra el resultado y el enlace a las acciones de GitHub.
    Compatible con Windows PowerShell 5.1.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\tools\dev\Publicar.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$ramaPermitida = '001-instituciones-auth-casilla'
$enlaceDeAcciones = 'https://github.com/GabrielaCode2104/mesa-partes-virtual/actions'

# Lanza si la rama actual no es exactamente la permitida. No cambia nada.
function Assert-RamaPermitida {
    $rama = (@(git rev-parse --abbrev-ref HEAD) -join '').Trim()
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo leer la rama actual. No se publicó nada.' }
    if ($rama -cne $ramaPermitida) {
        throw "La rama actual es '$rama' y solo se publica '$ramaPermitida'. No se publicó nada."
    }
}

# Lanza si hay cambios sin confirmar o archivos sin seguimiento. No cambia nada.
function Assert-ArbolLimpio {
    $estado = @(git status --porcelain) | Where-Object { "$_".Trim() -ne '' }
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo leer el estado del árbol. No se publicó nada.' }
    if (@($estado).Count -gt 0) {
        throw 'El árbol de trabajo no está limpio (hay cambios o archivos sin seguimiento). Confirme o descarte los cambios y vuelva a intentarlo. No se publicó nada.'
    }
}

function Invoke-Publicacion {
    Assert-RamaPermitida
    Assert-ArbolLimpio

    Write-Host "Publicando $ramaPermitida ..."
    $salida = @(git push origin 001-instituciones-auth-casilla)
    $codigo = $LASTEXITCODE
    $salida | ForEach-Object { Write-Host "$_" }
    if ($codigo -ne 0) { throw "git push terminó con código $codigo. Revise el mensaje anterior." }

    Write-Host ''
    Write-Host "Publicado. Siga las verificaciones en: $enlaceDeAcciones"
}

# Al cargar el script con `. .\Publicar.ps1` (como hace su prueba) solo se definen las funciones.
if ($MyInvocation.InvocationName -ne '.') {
    try { Invoke-Publicacion }
    catch {
        Write-Host $_.Exception.Message
        exit 1
    }
}
