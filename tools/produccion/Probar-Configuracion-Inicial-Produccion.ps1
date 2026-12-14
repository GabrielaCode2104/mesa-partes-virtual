<#
.SYNOPSIS
    Prueba Configuracion-Inicial-Produccion.ps1 (T464, enmienda 27, R-227).

.DESCRIPTION
    No usa la red, la base de datos ni secretos reales: define un `dotnet` falso y archivos de credenciales en una carpeta
    temporal. Todos los valores son ficticios. Termina con código 1 si alguna comprobación falla.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\tools\produccion\Probar-Configuracion-Inicial-Produccion.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Configuracion-Inicial-Produccion.ps1')

$base = Join-Path ([IO.Path]::GetTempPath()) ('probar-configuracion-inicial-produccion-' + [guid]::NewGuid().ToString('N'))
$fallos = 0
$claveFicticia = 'CLAVE-MAESTRA-FICTICIA-789'
$cadenaFicticia = 'Host=servidor.ejemplo;Database=mesapartes_entrega;Username=mpv_app;Password=CONTRASENA-FICTICIA-123;SSL Mode=VerifyFull'
$superadministradores = 'Ana Pérez <ana@ejemplo.pe>,Luis Rojas <luis@ejemplo.pe>'

function Assert-Igual([string]$nombre, $esperado, $obtenido) {
    if (($esperado -join '|') -ceq ($obtenido -join '|')) { Write-Host "  ok   $nombre" }
    else { Write-Host "  FALLA ${nombre}: esperado '$($esperado -join ',')' y se obtuvo '$($obtenido -join ',')'"; $script:fallos++ }
}

# La acción debe lanzar; el mensaje debe contener $debeContener (si no está vacío) y ninguno de $noDebeContener.
function Assert-Lanza([string]$nombre, [scriptblock]$accion, [string]$debeContener = '', [string[]]$noDebeContener = @()) {
    try { & $accion | Out-Null; Write-Host "  FALLA ${nombre}: no lanzó"; $script:fallos++; return }
    catch { $mensaje = $_.Exception.Message }
    foreach ($valor in $noDebeContener) {
        if ($valor -ne '' -and $mensaje.Contains($valor)) { Write-Host "  FALLA ${nombre}: el mensaje muestra un valor"; $script:fallos++; return }
    }
    if ($debeContener -ne '' -and -not $mensaje.Contains($debeContener)) {
        Write-Host "  FALLA ${nombre}: el mensaje no menciona '$debeContener' ($mensaje)"; $script:fallos++; return
    }
    Write-Host "  ok   $nombre"
}

function New-Archivo([string]$ruta, [string[]]$lineas) {
    New-Item -ItemType Directory -Force (Split-Path $ruta) | Out-Null
    [IO.File]::WriteAllLines($ruta, $lineas, (New-Object Text.UTF8Encoding($true)))
    return $ruta
}

try {
    $raiz = Join-Path $base 'mesa-partes-virtual'
    New-Item -ItemType Directory -Force (Join-Path $raiz 'src\MesaPartes.Api') | Out-Null
    $fuera = Join-Path $base 'credenciales-fuera'

    Write-Host 'Ubicación del archivo:'
    Assert-Igual 'un archivo dentro del repositorio está dentro' $true (Test-ArchivoDentroDelRepositorio (Join-Path $raiz 'credenciales.env') $raiz)
    Assert-Igual 'en una subcarpeta del repositorio también' $true (Test-ArchivoDentroDelRepositorio (Join-Path $raiz 'tools\x\c.env') $raiz)
    Assert-Igual 'sin distinguir mayúsculas' $true (Test-ArchivoDentroDelRepositorio ((Join-Path $raiz 'c.env').ToUpperInvariant()) $raiz)
    Assert-Igual 'con .. que vuelve al repositorio' $true (Test-ArchivoDentroDelRepositorio (Join-Path $fuera '..\mesa-partes-virtual\c.env') $raiz)
    Assert-Igual 'un archivo fuera del repositorio está fuera' $false (Test-ArchivoDentroDelRepositorio (Join-Path $fuera 'c.env') $raiz)
    Assert-Igual 'una carpeta hermana con el mismo prefijo está fuera' $false (Test-ArchivoDentroDelRepositorio (Join-Path ($raiz + '-secretos') 'c.env') $raiz)

    Write-Host 'Lectura del archivo:'
    $valido = New-Archivo (Join-Path $fuera 'valido.env') @(
        '# credenciales de producción (comentario)',
        '',
        "ConnectionStrings__Aplicacion=$cadenaFicticia",
        "Cifrado__ClaveMaestra=$claveFicticia",
        "Plataforma__SuperadministradoresIniciales=$superadministradores")
    $variables = Read-ArchivoDeCredenciales $valido
    Assert-Igual 'lee solo las líneas NOMBRE=valor' @('Cifrado__ClaveMaestra', 'ConnectionStrings__Aplicacion', 'Plataforma__SuperadministradoresIniciales') ($variables.Keys | Sort-Object)
    Assert-Igual 'el valor es todo lo que sigue al primer =' $cadenaFicticia $variables['ConnectionStrings__Aplicacion']
    Assert-Igual 'conserva los acentos (UTF-8)' $superadministradores $variables['Plataforma__SuperadministradoresIniciales']

    $sinIgual = New-Archivo (Join-Path $fuera 'sin-igual.env') @("Plataforma__SuperadministradoresIniciales=$superadministradores", $claveFicticia)
    Assert-Lanza 'una línea sin = se rechaza con su número y sin el valor' { Read-ArchivoDeCredenciales $sinIgual } 'línea 2' @($claveFicticia)
    $nombreInvalido = New-Archivo (Join-Path $fuera 'nombre-invalido.env') @("1Clave=$claveFicticia")
    Assert-Lanza 'un nombre inválido se rechaza sin el valor' { Read-ArchivoDeCredenciales $nombreInvalido } 'línea 1' @($claveFicticia, '1Clave')
    $repetido = New-Archivo (Join-Path $fuera 'repetido.env') @("Cifrado__ClaveMaestra=$claveFicticia", "Cifrado__ClaveMaestra=$claveFicticia")
    Assert-Lanza 'un nombre repetido se rechaza sin el valor' { Read-ArchivoDeCredenciales $repetido } 'línea 2' @($claveFicticia)
    $vacio = New-Archivo (Join-Path $fuera 'vacio.env') @('Mensajeria__Sms__Twilio__ServicioDeMensajeriaSid=')
    Assert-Lanza 'un valor vacío se rechaza (una variable vacía cuenta como configurada)' { Read-ArchivoDeCredenciales $vacio } 'línea 1'

    Write-Host 'Validaciones antes de ejecutar:'
    $script:llamadas = 0
    function dotnet { $script:llamadas++; $global:LASTEXITCODE = 0 }
    Assert-Lanza 'un archivo que no existe se rechaza' { Invoke-ConfiguracionInicialProduccion (Join-Path $fuera 'no-existe.env') $raiz } 'no existe'
    $dentro = New-Archivo (Join-Path $raiz 'credenciales.env') @("Cifrado__ClaveMaestra=$claveFicticia", "Plataforma__SuperadministradoresIniciales=$superadministradores")
    Assert-Lanza 'un archivo dentro del repositorio se rechaza' { Invoke-ConfiguracionInicialProduccion $dentro $raiz } 'fuera del repositorio' @($claveFicticia)
    $sinSuper = New-Archivo (Join-Path $fuera 'sin-super.env') @("Cifrado__ClaveMaestra=$claveFicticia")
    Assert-Lanza 'sin Plataforma__SuperadministradoresIniciales se rechaza' { Invoke-ConfiguracionInicialProduccion $sinSuper $raiz } 'Plataforma__SuperadministradoresIniciales' @($claveFicticia)
    Assert-Igual 'si se rechaza, no ejecuta el comando' 0 $script:llamadas
    Assert-Igual 'si se rechaza, no deja variables en el proceso' '' ([string][Environment]::GetEnvironmentVariable('Cifrado__ClaveMaestra', 'Process'))

    Write-Host 'Ejecución con dotnet falso:'
    $script:codigoDeSalida = 0
    $script:argumentos = $null
    $script:vistoClave = $null
    $script:vistoEntorno = $null
    $script:vistoEntornoDotnet = $null
    $script:carpeta = $null
    function dotnet {
        $script:argumentos = $args -join ' '
        $script:vistoClave = [Environment]::GetEnvironmentVariable('Cifrado__ClaveMaestra', 'Process')
        $script:vistoEntorno = [Environment]::GetEnvironmentVariable('ASPNETCORE_ENVIRONMENT', 'Process')
        $script:vistoEntornoDotnet = [Environment]::GetEnvironmentVariable('DOTNET_ENVIRONMENT', 'Process')
        $script:carpeta = (Get-Location).Path
        Write-Output 'Compilando...'
        Write-Output "info: Microsoft.EntityFrameworkCore[1] $cadenaFicticia registro que no debe mostrarse"
        if ($script:codigoDeSalida -eq 0) { Write-Output 'Invitaciones de los superadministradores iniciales creadas y enviadas a sus correos.' }
        else { Write-Output "No se creó nada: superadministradores_existentes. Ya existe un superadministrador ($claveFicticia, ana@ejemplo.pe)." }
        $global:LASTEXITCODE = $script:codigoDeSalida
    }

    [Environment]::SetEnvironmentVariable('ASPNETCORE_ENVIRONMENT', 'Development', 'Process')
    $salida = ''
    $codigo = $null
    $salida = (Invoke-ConfiguracionInicialProduccion $valido $raiz 6>&1 | ForEach-Object {
            if ($_ -is [int]) { $script:codigoObtenido = $_ } else { "$_" } }) -join "`n"
    Assert-Igual 'devuelve el código del comando' 0 $script:codigoObtenido
    Assert-Igual 'ejecuta dotnet run del proyecto de la API sin perfil y con --configuracion-inicial' $true (
        $script:argumentos -match '^run --project .*src[\\/]MesaPartes\.Api --no-launch-profile -- --configuracion-inicial$')
    Assert-Igual 'desde la raíz del repositorio' (Resolve-Path $raiz).Path $script:carpeta
    Assert-Igual 'el comando recibió las variables del archivo' $claveFicticia $script:vistoClave
    Assert-Igual 'en el entorno Production (ASPNETCORE_ENVIRONMENT)' 'Production' $script:vistoEntorno
    Assert-Igual 'en el entorno Production (DOTNET_ENVIRONMENT)' 'Production' $script:vistoEntornoDotnet
    Assert-Igual 'muestra la línea de resultado' $true ($salida -match 'Invitaciones de los superadministradores iniciales creadas')
    Assert-Igual 'no muestra valores ni registros del comando' $false ($salida -match 'CONTRASENA-FICTICIA|CLAVE-MAESTRA-FICTICIA|registro que no debe|ejemplo\.pe')
    Assert-Igual 'al terminar borra las variables que cargó' '' ([string][Environment]::GetEnvironmentVariable('Cifrado__ClaveMaestra', 'Process'))
    Assert-Igual 'y la lista de superadministradores' '' ([string][Environment]::GetEnvironmentVariable('Plataforma__SuperadministradoresIniciales', 'Process'))
    Assert-Igual 'y restaura el entorno previo' 'Development' ([Environment]::GetEnvironmentVariable('ASPNETCORE_ENVIRONMENT', 'Process'))
    Assert-Igual 'y quita DOTNET_ENVIRONMENT, que no existía' '' ([string][Environment]::GetEnvironmentVariable('DOTNET_ENVIRONMENT', 'Process'))
    [Environment]::SetEnvironmentVariable('ASPNETCORE_ENVIRONMENT', $null, 'Process')

    $script:codigoDeSalida = 1
    $script:codigoObtenido = $null
    $salidaFallida = (Invoke-ConfiguracionInicialProduccion $valido $raiz 6>&1 | ForEach-Object {
            if ($_ -is [int]) { $script:codigoObtenido = $_ } else { "$_" } }) -join "`n"
    Assert-Igual 'si el comando falla devuelve su código' 1 $script:codigoObtenido
    Assert-Igual 'y muestra la línea de resultado' $true ($salidaFallida -match 'No se creó nada: superadministradores_existentes')
    Assert-Igual 'enmascarada: sin correos ni valores del archivo' $false ($salidaFallida -match 'CLAVE-MAESTRA-FICTICIA|ejemplo\.pe')
    Assert-Igual 'tras fallar tampoco quedan variables' '' ([string][Environment]::GetEnvironmentVariable('Cifrado__ClaveMaestra', 'Process'))

    function dotnet { throw 'fallo inesperado del comando' }
    try { Invoke-ConfiguracionInicialProduccion $valido $raiz 6>$null | Out-Null } catch { }
    Assert-Igual 'si el comando lanza, también borra las variables' '' ([string][Environment]::GetEnvironmentVariable('Cifrado__ClaveMaestra', 'Process'))

    Write-Host 'Archivos:'
    $texto = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Configuracion-Inicial-Produccion.ps1') -Raw -Encoding UTF8
    Assert-Igual 'el script no escribe en variables de usuario ni de máquina' $false ($texto -match "'(User|Machine)'")
    Assert-Igual 'el script no usa Write-Host con los valores del archivo' $false ($texto -match 'Write-(Host|Output)\s+\$variables')
}
finally {
    foreach ($nombre in 'Cifrado__ClaveMaestra', 'ConnectionStrings__Aplicacion', 'Plataforma__SuperadministradoresIniciales', 'ASPNETCORE_ENVIRONMENT', 'DOTNET_ENVIRONMENT') {
        [Environment]::SetEnvironmentVariable($nombre, $null, 'Process')
    }
    if (Test-Path -LiteralPath $base) { Remove-Item -LiteralPath $base -Recurse -Force }
}

if ($fallos -gt 0) { Write-Host "$fallos comprobaciones fallaron."; exit 1 }
Write-Host 'Todas las comprobaciones pasaron.'
