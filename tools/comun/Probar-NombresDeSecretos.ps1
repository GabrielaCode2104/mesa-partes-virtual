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

    # Forma del AppHost real: Sdk con versión, varios PropertyGroup, comentario dentro del grupo, claves con ':' y una fecha.
    $apphost = Nuevo-Proyecto 'apphost' ("<Project Sdk=`"Aspire.AppHost.Sdk/13.6.5`"><PropertyGroup><OutputType>Exe</OutputType><!-- comentario --><UserSecretsId>$id</UserSecretsId></PropertyGroup><ItemGroup><PackageReference Include=`"X`" /></ItemGroup></Project>")
    [IO.File]::WriteAllText($archivo, '{ "Parameters:mpv-app-password": "VALOR-SECRETO-4", "Aspire:VersionCheck:LastCheckDate": "2026-11-25T02:19:14.1234567+00:00", "Parameters:postgres-password": "VALOR-SECRETO-5" }')
    $nombresApphost = Get-NombresDeSecretos $apphost $raiz
    Assert-Igual 'AppHost con Sdk versionado, comentario y fecha: devuelve los tres nombres' @('Aspire:VersionCheck:LastCheckDate', 'Parameters:mpv-app-password', 'Parameters:postgres-password') $nombresApphost
    Assert-Igual 'AppHost: no devuelve ningún valor' $false (($nombresApphost -join ' ') -match 'VALOR-SECRETO')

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
