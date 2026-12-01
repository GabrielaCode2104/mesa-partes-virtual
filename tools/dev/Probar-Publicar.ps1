<#
.SYNOPSIS
    Prueba Publicar.ps1 (P071, P085): solo publica ramas NNN-nombre (nunca main) con el árbol limpio y ejecuta únicamente el push esperado.

.DESCRIPTION
    No usa la red ni el repositorio real: define un `git` falso que registra cada llamada. Termina con código 1 si alguna
    comprobación falla.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\tools\dev\Probar-Publicar.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Publicar.ps1')

$fallos = 0

function Assert-Igual([string]$nombre, $esperado, $obtenido) {
    if (($esperado -join '|') -ceq ($obtenido -join '|')) { Write-Host "  ok   $nombre" }
    else { Write-Host "  FALLA ${nombre}: esperado '$($esperado -join ',')' y se obtuvo '$($obtenido -join ',')'"; $script:fallos++ }
}

# git falso: responde según el escenario y registra las llamadas.
$script:rama = '001-instituciones-auth-casilla'
$script:estado = @()
$script:codigoDelPush = 0
$script:llamadas = @()
function git {
    $script:llamadas += ($args -join ' ')
    switch ($args[0]) {
        'rev-parse' { $global:LASTEXITCODE = 0; return $script:rama }
        'status' { $global:LASTEXITCODE = 0; return $script:estado }
        'push' { $global:LASTEXITCODE = $script:codigoDelPush; return 'To github.com:ejemplo (falso)' }
        default { $global:LASTEXITCODE = 1 }
    }
}

function Ejecutar-Escenario([string]$rama, [string[]]$estado, [int]$codigoDelPush = 0) {
    $script:rama = $rama
    $script:estado = $estado
    $script:codigoDelPush = $codigoDelPush
    $script:llamadas = @()
    $mensaje = ''
    $salida = ''
    try { $salida = (Invoke-Publicacion 6>&1 | ForEach-Object { "$_" }) -join "`n" }
    catch { $mensaje = $_.Exception.Message }
    return @{ Mensaje = $mensaje; Salida = $salida; Pushes = @($script:llamadas | Where-Object { $_ -like 'push*' }) }
}

Write-Host 'Rama:'
$r = Ejecutar-Escenario 'main' @()
Assert-Igual 'en main falla' $true ($r.Mensaje -match 'nunca se publica main')
Assert-Igual 'en main no hace push' 0 $r.Pushes.Count
foreach ($invalida in @('otra-rama', 'feature/x', '1-corta', '0001-demasiados-digitos', '002-', '002-Mayuscula', '002-con_guion_bajo', '002-con espacio', 'dependabot/npm_and_yarn/web', 'HEAD')) {
    $r = Ejecutar-Escenario $invalida @()
    Assert-Igual "nombre inválido '$invalida' falla" $true ($r.Mensaje -match 'no cumple')
    Assert-Igual "nombre inválido '$invalida' no hace push" 0 $r.Pushes.Count
}

Write-Host 'Árbol:'
$r = Ejecutar-Escenario '002-modulo-2' @(' M src/archivo.cs')
Assert-Igual 'con cambios falla' $true ($r.Mensaje -match 'no está limpio')
Assert-Igual 'con cambios no hace push' 0 $r.Pushes.Count
$r = Ejecutar-Escenario '002-modulo-2' @('?? nuevo.txt')
Assert-Igual 'con archivos sin seguimiento falla sin push' 0 $r.Pushes.Count

Write-Host 'Publicación:'
foreach ($valida in @('001-instituciones-auth-casilla', '002-modulo-2', '123-a')) {
    $r = Ejecutar-Escenario $valida @()
    Assert-Igual "rama válida '$valida' no falla" '' $r.Mensaje
    Assert-Igual "rama válida '$valida': un único push" 1 $r.Pushes.Count
    Assert-Igual "rama válida '$valida': push exacto, sin opciones" "push origin $valida" $r.Pushes[0]
}
$r = Ejecutar-Escenario '002-modulo-2' @()
Assert-Igual 'muestra el resultado de git' $true ($r.Salida -match 'To github.com')
Assert-Igual 'muestra el enlace a las acciones' $true ($r.Salida.Contains('https://github.com/GabrielaCode2104/mesa-partes-virtual/actions'))
$r = Ejecutar-Escenario '002-modulo-2' @() 1
Assert-Igual 'si el push falla lanza con su código' $true ($r.Mensaje -match 'código 1')

Write-Host 'Archivos:'
$texto = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Publicar.ps1') -Raw
Assert-Igual 'el script no declara parámetros' $false ($texto -match '(?m)^\s*\[Parameter|param\(\s*\[')
Assert-Igual 'no usa --force ni -f' $false ($texto -match '--force|--force-with-lease|push\s+(-f|--delete)')
Assert-Igual 'solo hay una llamada a git push' 1 ([regex]::Matches($texto, '@\(git push ').Count)

if ($fallos -gt 0) {
    Write-Host "`n$fallos comprobación(es) fallaron."
    exit 1
}

Write-Host "`nTodas las comprobaciones pasaron."
