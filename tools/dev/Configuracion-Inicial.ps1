<#
.SYNOPSIS
    Ejecuta el comando de configuración inicial de los superadministradores con el AppHost levantado (T065, T144).

.DESCRIPTION
    La API necesita sus cadenas de conexión y su configuración para ejecutar --configuracion-inicial, y en desarrollo las
    entrega el AppHost de Aspire. Este script:
    1. Lee las variables del recurso api con `aspire describe --format json` (ConnectionStrings__*, Worker__* y
       Plataforma__*). No imprime ningún valor.
    2. Las fija solo dentro de este proceso (y del comando que lanza) y las restaura al terminar; no escribe en el perfil,
       en variables de usuario ni en archivos.
    3. Usa la compilación de MesaPartes.Api si está al día; si el código cambió, compila a una carpeta temporal (así no choca
       con la API que el AppHost mantiene en ejecución).
    4. Ejecuta MesaPartes.Api con --configuracion-inicial y muestra solo la línea de resultado de la API, con las
       direcciones de correo y los tokens enmascarados, y la dirección donde leer los enlaces de activación.
    Requiere el AppHost en ejecución (dotnet run --project src/MesaPartes.AppHost --launch-profile http) y la CLI de Aspire.
    Compatible con Windows PowerShell 5.1.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\tools\dev\Configuracion-Inicial.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$prefijosDeLaApi = @('ConnectionStrings__', 'Worker__', 'Plataforma__')
$direccionDeLosMensajes = 'http://admin.mpv.localhost:5173/api/dev/mensajes'

# Variables del recurso api que necesita el comando. Devuelve nombre -> valor; no muestra ningún valor, ni al fallar.
function ConvertTo-VariablesDeLaApi([string]$json) {
    $descripcion = $null
    try { $descripcion = $json | ConvertFrom-Json }
    catch { throw 'aspire describe no devolvió un JSON válido. ¿Está levantado el AppHost?' }

    $api = @($descripcion.resources) | Where-Object { $_.displayName -eq 'api' } | Select-Object -First 1
    if ($null -eq $api -or $null -eq $api.environment) {
        throw 'No se encontró el recurso api del AppHost. Levántelo con: dotnet run --project src/MesaPartes.AppHost --launch-profile http'
    }

    $variables = @{}
    foreach ($propiedad in $api.environment.PSObject.Properties) {
        foreach ($prefijo in $prefijosDeLaApi) {
            if ($propiedad.Name.StartsWith($prefijo, [StringComparison]::Ordinal)) {
                $variables[$propiedad.Name] = [string]$propiedad.Value
                break
            }
        }
    }
    if ($variables.Count -eq 0) {
        throw 'El recurso api del AppHost no trae las variables de configuración (ConnectionStrings__*, Worker__*, Plataforma__*).'
    }
    return $variables
}

# Fija variables solo en este proceso y devuelve los valores anteriores para restaurarlos.
function Set-VariablesDelProceso([hashtable]$variables) {
    $anteriores = @{}
    foreach ($nombre in @($variables.Keys)) {
        $anteriores[$nombre] = [Environment]::GetEnvironmentVariable($nombre, 'Process')
        [Environment]::SetEnvironmentVariable($nombre, [string]$variables[$nombre], 'Process')
    }
    return $anteriores
}

function Restore-VariablesDelProceso([hashtable]$anteriores) {
    foreach ($nombre in @($anteriores.Keys)) {
        [Environment]::SetEnvironmentVariable($nombre, $anteriores[$nombre], 'Process')
    }
}

# Enmascara contraseñas, correos y tokens de una línea antes de mostrarla.
function Hide-DatosSensibles([string]$texto) {
    $texto = [regex]::Replace($texto, '(?i)(password|pwd|secret|clave)\s*=\s*[^;,\s"]+', '$1=***')
    $texto = [regex]::Replace($texto, '[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+', '<correo>')
    $texto = [regex]::Replace($texto, '(?i)token=[A-Za-z0-9_\-]+', 'token=<oculto>')
    return $texto
}

# La compilación está al día si la DLL es más nueva que todos los fuentes de las capas que usa la API.
function Test-CompilacionVigente([string]$dll, [string[]]$carpetasDeFuentes) {
    if (-not (Test-Path -LiteralPath $dll)) { return $false }
    $mas = $null
    foreach ($carpeta in $carpetasDeFuentes) {
        if (-not (Test-Path -LiteralPath $carpeta)) { continue }
        $archivos = Get-ChildItem -LiteralPath $carpeta -Recurse -File -Include '*.cs', '*.csproj', '*.json' |
            Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }
        foreach ($archivo in $archivos) {
            if ($null -eq $mas -or $archivo.LastWriteTimeUtc -gt $mas) { $mas = $archivo.LastWriteTimeUtc }
        }
    }
    if ($null -eq $mas) { return $true }
    return (Get-Item -LiteralPath $dll).LastWriteTimeUtc -ge $mas
}

# DLL de la API lista para ejecutar: la de siempre si está al día; si no, una compilación en una carpeta temporal.
function Get-DllDeLaApi([string]$raiz) {
    $dll = Join-Path $raiz 'src\MesaPartes.Api\bin\Debug\net10.0\MesaPartes.Api.dll'
    $fuentes = 'MesaPartes.Api', 'MesaPartes.Application', 'MesaPartes.Domain', 'MesaPartes.Infrastructure' |
        ForEach-Object { Join-Path $raiz "src\$_" }
    if (Test-CompilacionVigente $dll $fuentes) { return $dll }

    Write-Host 'Compilando MesaPartes.Api (el código cambió desde la última compilación)...'
    $salida = Join-Path ([IO.Path]::GetTempPath()) 'mpv-configuracion-inicial'
    & dotnet build (Join-Path $raiz 'src\MesaPartes.Api\MesaPartes.Api.csproj') --nologo -v q -o $salida | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "La compilación de MesaPartes.Api falló (código $LASTEXITCODE). Ejecute dotnet build src/MesaPartes.Api para ver el detalle." }
    return (Join-Path $salida 'MesaPartes.Api.dll')
}

function Invoke-ConfiguracionInicial([string]$raiz) {
    if (-not (Get-Command aspire -ErrorAction SilentlyContinue)) {
        throw 'No se encontró la CLI de Aspire (aspire). Instálela o use el panel del AppHost.'
    }

    # La CLI escribe «Scanning for running AppHosts...» en stderr: con 'Stop', Windows PowerShell 5.1 lo convierte en una
    # excepción incluso con 2>$null. Solo se toma stdout, que es el JSON.
    $anterior = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $json = (@(& aspire describe --format json 2>$null) | ForEach-Object { "$_" }) -join "`n"
    }
    finally { $ErrorActionPreference = $anterior }
    $variables = ConvertTo-VariablesDeLaApi $json
    $variables['ASPNETCORE_ENVIRONMENT'] = 'Development'
    $variables['DOTNET_ENVIRONMENT'] = 'Development'
    $dll = Get-DllDeLaApi $raiz

    $anteriores = Set-VariablesDelProceso $variables
    Push-Location (Join-Path $raiz 'src\MesaPartes.Api')
    try {
        # Con 'Stop', Windows PowerShell 5.1 convierte lo que el comando escribe en stderr en una excepción.
        $ErrorActionPreference = 'Continue'
        $lineas = @(& dotnet $dll '--configuracion-inicial' 2>&1 | ForEach-Object { "$_" })
        $codigo = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $anterior
        Pop-Location
        Restore-VariablesDelProceso $anteriores
    }

    # Solo la línea de resultado de la API; el resto son registros de EF Core y de Hangfire que no se muestran.
    $resultado = $lineas | Where-Object { $_ -match '^(Invitaciones de los superadministradores|No se creó nada)' } | Select-Object -First 1
    if ($codigo -ne 0) {
        $detalle = if ($resultado) { Hide-DatosSensibles $resultado } else { "el comando terminó con el código $codigo" }
        throw "La configuración inicial no se completó: $detalle"
    }

    Write-Host (Hide-DatosSensibles $(if ($resultado) { $resultado } else { 'Configuración inicial completada.' }))
    Write-Host "Lea los enlaces de activación en: $direccionDeLosMensajes"
}

# Al cargar el script con `. .\Configuracion-Inicial.ps1` (como hace su prueba) solo se definen las funciones.
if ($MyInvocation.InvocationName -ne '.') {
    try { Invoke-ConfiguracionInicial (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path }
    catch {
        Write-Host $_.Exception.Message
        exit 1
    }
}
