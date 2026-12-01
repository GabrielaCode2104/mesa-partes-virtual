<#
.SYNOPSIS
    Único camino para publicar la rama de trabajo en GitHub (P071, P085).

.DESCRIPTION
    Antes de publicar comprueba, sin cambiar nada:
    1. que la rama actual cumpla ^[0-9]{3}-[a-z0-9-]+$ (por ejemplo 002-modulo-2) y nunca sea main;
    2. que el árbol esté limpio (sin cambios ni archivos sin seguimiento).
    Si alguna comprobación falla, termina con código 1 sin ejecutar git push.
    Si pasan, ejecuta únicamente `git push origin <rama>` con la rama actual, sin opciones ni argumentos externos
    (el script no acepta parámetros), muestra el resultado y el enlace a las acciones de GitHub.
    Compatible con Windows PowerShell 5.1.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\tools\dev\Publicar.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$patronDeRama = '^[0-9]{3}-[a-z0-9-]+$'
$enlaceDeAcciones = 'https://github.com/GabrielaCode2104/mesa-partes-virtual/actions'

# Devuelve la rama actual si cumple el patrón y no es main; si no, lanza. No cambia nada.
function Get-RamaPublicable {
    $rama = (@(git rev-parse --abbrev-ref HEAD) -join '').Trim()
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo leer la rama actual. No se publicó nada.' }
    if ($rama -ceq 'main') {
        throw 'La rama actual es main y nunca se publica main desde este script. No se publicó nada.'
    }
    if ($rama -cnotmatch $patronDeRama) {
        throw "La rama actual '$rama' no cumple el patrón $patronDeRama. No se publicó nada."
    }
    return $rama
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
    $rama = Get-RamaPublicable
    Assert-ArbolLimpio

    Write-Host "Publicando $rama ..."
    $salida = @(git push origin $rama)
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
