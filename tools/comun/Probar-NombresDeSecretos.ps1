<#
.SYNOPSIS
    Prueba Get-NombresDeSecretos (P041): devuelve solo nombres, nunca valores. No toca los secretos reales ni la red.

.DESCRIPTION
    Crea en una carpeta temporal un proyecto falso y un almacén de secretos falso, y comprueba el comportamiento. Termina con
    código 1 si alguna comprobación falla.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\tools\comun\Probar-NombresDeSecretos.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'NombresDeSecretos.ps1')

$base = Join-Path ([IO.Path]::GetTempPath()) ("probar-secretos-" + [guid]::NewGuid().ToString('N'))
$fallos = 0

function Assert-Igual([string]$nombre, $esperado, $obtenido) {
    if (($esperado -join '|') -ceq ($obtenido -join '|')) { Write-Host "  ok   $nombre" }
    else { Write-Host "  FALLA ${nombre}: esperado '$($esperado -join ',')' y se obtuvo '$($obtenido -join ',')'"; $script:fallos++ }
}

function Assert-Lanza([string]$nombre, [scriptblock]$accion) {
    try { & $accion | Out-Null; Write-Host "  FALLA ${nombre}: no lanzó"; $script:fallos++ }
    catch { Write-Host "  ok   $nombre" }
}

function Nuevo-Proyecto([string]$carpeta, [string]$contenidoDelProyecto) {
    New-Item -ItemType Directory -Force (Join-Path $base $carpeta) | Out-Null
    Set-Content -LiteralPath (Join-Path $base "$carpeta\Prueba.csproj") -Value $contenidoDelProyecto -Encoding UTF8
    return (Join-Path $base $carpeta)
}

try {
    $raiz = Join-Path $base 'almacen'
    $id = 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee'
    $conId = Nuevo-Proyecto 'con-id' "<Project Sdk=`"Microsoft.NET.Sdk`"><PropertyGroup><OutputType>Exe</OutputType></PropertyGroup><PropertyGroup><UserSecretsId>$id</UserSecretsId></PropertyGroup></Project>"
    $sinId = Nuevo-Proyecto 'sin-id' '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType></PropertyGroup></Project>'
    $vacio = Join-Path $base 'sin-csproj'; New-Item -ItemType Directory -Force $vacio | Out-Null

    Write-Host 'Nombres de secretos:'
    Assert-Igual 'sin secrets.json devuelve una lista vacía' @() (Get-NombresDeSecretos $conId $raiz)

    New-Item -ItemType Directory -Force (Join-Path $raiz $id) | Out-Null
    $archivo = Join-Path $raiz "$id\secrets.json"

    [IO.File]::WriteAllText($archivo, '{}')
    Assert-Igual 'un secrets.json vacío devuelve una lista vacía' @() (Get-NombresDeSecretos $conId $raiz)

    $json = '{ "Upstash:Redis": "VALOR-SECRETO-1", "Neon:Directo:Aplicacion": "VALOR-SECRETO-2", "Neon:Pooler:Aplicacion": "VALOR-SECRETO-3" }'
    [IO.File]::WriteAllText($archivo, $json)
    $nombres = Get-NombresDeSecretos $conId $raiz
    Assert-Igual 'devuelve los nombres ordenados' @('Neon:Directo:Aplicacion', 'Neon:Pooler:Aplicacion', 'Upstash:Redis') $nombres
    Assert-Igual 'no devuelve ningún valor' $false (($nombres -join ' ') -match 'VALOR-SECRETO')

    [IO.File]::WriteAllText($archivo, $json, (New-Object Text.UTF8Encoding($true)))
    Assert-Igual 'acepta un secrets.json con BOM (como lo escribe dotnet user-secrets)' 3 (Get-NombresDeSecretos $conId $raiz).Count

    Write-Host 'Errores:'
    Assert-Lanza 'un proyecto sin UserSecretsId lanza' { Get-NombresDeSecretos $sinId $raiz }
    Assert-Lanza 'una carpeta sin .csproj lanza' { Get-NombresDeSecretos $vacio $raiz }
}
finally {
    Remove-Item -LiteralPath $base -Recurse -Force -ErrorAction SilentlyContinue
}

if ($fallos -gt 0) {
    Write-Host "`n$fallos comprobación(es) fallaron."
    exit 1
}

Write-Host "`nTodas las comprobaciones pasaron."
