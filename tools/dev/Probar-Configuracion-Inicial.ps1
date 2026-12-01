<#
.SYNOPSIS
    Prueba Configuracion-Inicial.ps1 (T144): lee las variables de la API sin mostrarlas, las fija solo en el proceso y las restaura.

.DESCRIPTION
    No usa Aspire, Docker, la red ni los secretos reales: define `aspire` y `dotnet` falsos y una carpeta temporal con una
    DLL falsa. Todos los valores son ficticios. Termina con código 1 si alguna comprobación falla.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\tools\dev\Probar-Configuracion-Inicial.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Configuracion-Inicial.ps1')

$base = Join-Path ([IO.Path]::GetTempPath()) ('probar-configuracion-inicial-' + [guid]::NewGuid().ToString('N'))
$fallos = 0
$secretoBd = 'CLAVE-FICTICIA-BD-123'
$secretoOrigen = 'SECRETO-FICTICIO-ORIGEN-456'

function Assert-Igual([string]$nombre, $esperado, $obtenido) {
    if (($esperado -join '|') -ceq ($obtenido -join '|')) { Write-Host "  ok   $nombre" }
    else { Write-Host "  FALLA ${nombre}: esperado '$($esperado -join ',')' y se obtuvo '$($obtenido -join ',')'"; $script:fallos++ }
}

function Assert-Lanza([string]$nombre, [scriptblock]$accion, [string]$noDebeContener = '') {
    try { & $accion | Out-Null; Write-Host "  FALLA ${nombre}: no lanzó"; $script:fallos++ }
    catch {
        if ($noDebeContener -ne '' -and $_.Exception.Message.Contains($noDebeContener)) { Write-Host "  FALLA ${nombre}: el mensaje muestra un valor"; $script:fallos++ }
        else { Write-Host "  ok   $nombre" }
    }
}

function Nuevo-Json([bool]$conApi = $true) {
    $recursos = @(@{ displayName = 'postgres'; environment = @{ POSTGRES_PASSWORD = 'NO-DEBE-LEERSE' } })
    if ($conApi) {
        $recursos += @{
            displayName = 'api'
            environment = [ordered]@{
                ConnectionStrings__Aplicacion = "Host=localhost;Port=5432;Database=mesapartes;Username=mpv_app;Password=$secretoBd"
                Worker__SecretoOrigen         = $secretoOrigen
                Plataforma__DominioBase       = 'mpv.localhost'
                OTEL_SERVICE_NAME             = 'api'
                ASPNETCORE_URLS               = 'http://localhost:1'
            }
        }
    }
    return (@{ resources = $recursos } | ConvertTo-Json -Depth 6)
}

try {
    Write-Host 'Variables del recurso api:'
    $variables = ConvertTo-VariablesDeLaApi (Nuevo-Json)
    Assert-Igual 'solo las variables ConnectionStrings__, Worker__ y Plataforma__' @('ConnectionStrings__Aplicacion', 'Plataforma__DominioBase', 'Worker__SecretoOrigen') ($variables.Keys | Sort-Object)
    Assert-Igual 'conserva el valor sin cambios' $secretoOrigen $variables['Worker__SecretoOrigen']
    Assert-Lanza 'sin el recurso api lanza, sin mostrar valores' { ConvertTo-VariablesDeLaApi (Nuevo-Json $false) } 'NO-DEBE-LEERSE'
    Assert-Lanza 'un JSON inválido lanza' { ConvertTo-VariablesDeLaApi 'esto no es json' }
    Assert-Lanza 'una API sin variables de configuración lanza' { ConvertTo-VariablesDeLaApi '{"resources":[{"displayName":"api","environment":{"OTEL_X":"1"}}]}' }

    Write-Host 'Variables del proceso:'
    [Environment]::SetEnvironmentVariable('Worker__SecretoOrigen', 'VALOR-PREVIO', 'Process')
    $anteriores = Set-VariablesDelProceso $variables
    Assert-Igual 'las fija en el proceso' $secretoOrigen ([Environment]::GetEnvironmentVariable('Worker__SecretoOrigen', 'Process'))
    Assert-Igual 'no las fija en las variables de usuario' '' ([string][Environment]::GetEnvironmentVariable('Worker__SecretoOrigen', 'User'))
    Restore-VariablesDelProceso $anteriores
    Assert-Igual 'restaura el valor previo' 'VALOR-PREVIO' ([Environment]::GetEnvironmentVariable('Worker__SecretoOrigen', 'Process'))
    Assert-Igual 'quita las que no existían' '' ([string][Environment]::GetEnvironmentVariable('ConnectionStrings__Aplicacion', 'Process'))
    [Environment]::SetEnvironmentVariable('Worker__SecretoOrigen', $null, 'Process')

    Write-Host 'Enmascarado:'
    $mascara = Hide-DatosSensibles "fail: Host=h;Password=$secretoBd;x y@ejemplo.pe https://a/invitacion#token=abc123_-"
    Assert-Igual 'oculta contraseñas, correos y tokens' $false ($mascara -match "$secretoBd|ejemplo\.pe|abc123")

    Write-Host 'Compilación vigente:'
    $carpeta = Join-Path $base 'fuentes'; New-Item -ItemType Directory -Force $carpeta | Out-Null
    $fuente = Join-Path $carpeta 'Clase.cs'; Set-Content -LiteralPath $fuente -Value 'class C {}'
    $dllPrueba = Join-Path $base 'Api.dll'
    Assert-Igual 'sin DLL no está vigente' $false (Test-CompilacionVigente $dllPrueba @($carpeta))
    Set-Content -LiteralPath $dllPrueba -Value 'x'
    (Get-Item $fuente).LastWriteTimeUtc = (Get-Date).ToUniversalTime().AddMinutes(-10)
    (Get-Item $dllPrueba).LastWriteTimeUtc = (Get-Date).ToUniversalTime()
    Assert-Igual 'una DLL más nueva que los fuentes está vigente' $true (Test-CompilacionVigente $dllPrueba @($carpeta))
    (Get-Item $fuente).LastWriteTimeUtc = (Get-Date).ToUniversalTime().AddMinutes(10)
    Assert-Igual 'un fuente más nuevo que la DLL la vuelve obsoleta' $false (Test-CompilacionVigente $dllPrueba @($carpeta))
    $carpetaBin = Join-Path $carpeta 'bin'; New-Item -ItemType Directory -Force $carpetaBin | Out-Null
    (Get-Item $fuente).LastWriteTimeUtc = (Get-Date).ToUniversalTime().AddMinutes(-10)
    Set-Content -LiteralPath (Join-Path $carpetaBin 'Salida.cs') -Value 'x'
    Assert-Igual 'ignora lo que hay en bin y obj' $true (Test-CompilacionVigente $dllPrueba @($carpeta))

    Write-Host 'Ejecución completa con aspire y dotnet falsos:'
    $raiz = Join-Path $base 'raiz'
    $dllApi = Join-Path $raiz 'src\MesaPartes.Api\bin\Debug\net10.0\MesaPartes.Api.dll'
    New-Item -ItemType Directory -Force (Split-Path $dllApi) | Out-Null
    Set-Content -LiteralPath $dllApi -Value 'x'
    (Get-Item $dllApi).LastWriteTimeUtc = (Get-Date).ToUniversalTime().AddMinutes(5)
    $script:json = Nuevo-Json
    $script:codigoDeSalida = 0
    $script:vistoPorElComando = $null
    $script:argumentos = $null
    function aspire { $script:json }
    function dotnet {
        $script:argumentos = $args -join ' '
        $script:vistoPorElComando = [Environment]::GetEnvironmentVariable('Worker__SecretoOrigen', 'Process')
        Write-Output "info: Microsoft.EntityFrameworkCore[1] Password=$secretoBd registro de EF que no debe mostrarse"
        if ($script:codigoDeSalida -eq 0) { Write-Output 'Invitaciones de los superadministradores iniciales creadas y enviadas a sus correos.' }
        else { Write-Output 'No se creó nada: superadministradores_existentes. Ya existe un superadministrador en ana@ejemplo.pe.' }
        $global:LASTEXITCODE = $script:codigoDeSalida
    }

    $salida = (Invoke-ConfiguracionInicial $raiz 6>&1 | ForEach-Object { "$_" }) -join "`n"
    Assert-Igual 'el comando recibió las variables' $secretoOrigen $script:vistoPorElComando
    Assert-Igual 'el comando se ejecuta con --configuracion-inicial' $true ($script:argumentos -match '--configuracion-inicial')
    Assert-Igual 'al terminar el proceso ya no las tiene' '' ([string][Environment]::GetEnvironmentVariable('Worker__SecretoOrigen', 'Process'))
    Assert-Igual 'muestra la línea de resultado' $true ($salida -match 'Invitaciones de los superadministradores iniciales creadas')
    Assert-Igual 'muestra la dirección de los mensajes' $true ($salida.Contains('http://admin.mpv.localhost:5173/api/dev/mensajes'))
    Assert-Igual 'no muestra ningún valor ni los registros del comando' $false ($salida -match "$secretoBd|$secretoOrigen|registro de EF")

    $script:codigoDeSalida = 1
    $mensaje = ''
    try { Invoke-ConfiguracionInicial $raiz 6>$null } catch { $mensaje = $_.Exception.Message }
    Assert-Igual 'si el comando falla lanza con la línea de resultado' $true ($mensaje -match 'No se creó nada: superadministradores_existentes')
    Assert-Igual 'el mensaje de error enmascara el correo' $false ($mensaje -match 'ejemplo\.pe')
    Assert-Igual 'tras fallar tampoco quedan variables' '' ([string][Environment]::GetEnvironmentVariable('Worker__SecretoOrigen', 'Process'))

    Write-Host 'aspire real (aplicación nativa que escribe en stderr):'
    # La CLI real escribe «Scanning for running AppHosts...» en stderr; en Windows PowerShell 5.1 eso es una excepción si
    # $ErrorActionPreference es 'Stop', incluso con 2>$null. Se reproduce con un aspire.cmd falso al inicio del PATH.
    Remove-Item Function:\aspire
    $carpetaDeAspire = Join-Path $base 'aspire-falso'
    New-Item -ItemType Directory -Force $carpetaDeAspire | Out-Null
    Set-Content -LiteralPath (Join-Path $carpetaDeAspire 'describe.json') -Value $script:json -Encoding UTF8
    Set-Content -LiteralPath (Join-Path $carpetaDeAspire 'aspire.cmd') -Encoding ASCII -Value @(
        '@echo off', 'echo Scanning for running AppHosts... 1>&2', 'type "%~dp0describe.json"')
    $rutaOriginal = $env:PATH
    $env:PATH = "$carpetaDeAspire;$rutaOriginal"
    $script:codigoDeSalida = 0
    $mensajeNativo = ''
    $salidaNativa = ''
    try { $salidaNativa = (Invoke-ConfiguracionInicial $raiz 6>&1 | ForEach-Object { "$_" }) -join "`n" } catch { $mensajeNativo = $_.Exception.Message }
    finally { $env:PATH = $rutaOriginal }
    Assert-Igual 'una CLI que escribe en stderr no hace fallar la lectura de las variables' '' $mensajeNativo
    Assert-Igual 'y el comando se ejecuta' $true ($salidaNativa -match 'Invitaciones de los superadministradores iniciales creadas')

    Write-Host 'Archivos:'
    $texto = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Configuracion-Inicial.ps1') -Raw
    Assert-Igual 'el script no escribe en variables de usuario ni de máquina' $false ($texto -match "'(User|Machine)'")
}
finally {
    Remove-Item -LiteralPath $base -Recurse -Force -ErrorAction SilentlyContinue
}

if ($fallos -gt 0) {
    Write-Host "`n$fallos comprobación(es) fallaron."
    exit 1
}

Write-Host "`nTodas las comprobaciones pasaron."
