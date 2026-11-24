<#
.SYNOPSIS
    Guarda en User Secrets la cadena de conexión de Redis de Upstash, tras comprobarla con un PING (T057, P036).

.DESCRIPTION
    1. Lee del portapapeles la URL rediss://default:<contraseña>@<host>:<puerto> que se copia de la pestaña TCP de Upstash,
       tal cual o como la copia su botón: REDIS_URL="rediss://..." (con o sin espacios, comillas o "export"). No se muestra nunca.
    2. La convierte al formato de StackExchange.Redis: <host>:<puerto>,password=<contraseña>,ssl=True,abortConnect=False.
    3. Verifica la conexión con un PING usando docker (redis:8, redis-cli --tls) con validación del certificado del servidor.
       La contraseña viaja por la variable de entorno REDISCLI_AUTH del contenedor, nunca en la línea de comandos. La imagen
       redis:8 no trae certificados de autoridades, así que el contenedor instala el paquete ca-certificates antes del PING
       (unos segundos); no se usa --insecure.
    4. Solo si responde PONG guarda Upstash:Redis en el almacén de User Secrets propio de las pruebas de la nube y de estos
       scripts (el del proyecto tests/MesaPartes.Api.IntegrationTests, no el de la API; P041), vacía el portapapeles y
       muestra solo los nombres de las claves. Si falla, no guarda nada y deja el portapapeles como estaba para reintentar.
    Requiere Docker. Al guardar, el valor viaja un instante en la línea de comandos de dotnet (visible solo en esta máquina).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\tools\upstash\Configurar-RedisDeUpstash.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$clave = 'Upstash:Redis'
$imagen = 'redis:8'
$proyectoDeSecretos = Join-Path (Resolve-Path (Join-Path $PSScriptRoot '..\..')) 'tests\MesaPartes.Api.IntegrationTests'
. (Join-Path $PSScriptRoot '..\comun\NombresDeSecretos.ps1')

# Convierte la URL de Upstash al formato de StackExchange.Redis. No muestra la contraseña, ni siquiera al fallar.
function ConvertTo-CadenaDeRedis([string]$url) {
    $texto = $url.Trim()

    # El botón de copiar de Upstash copia la línea completa REDIS_URL="rediss://...": se quita el nombre de la variable
    # (con o sin "export" y con o sin espacios alrededor del "=") y las comillas simples o dobles que rodean la URL.
    if ($texto -match '^(?:export\s+)?REDIS_URL\s*=\s*(?<valor>.*)$') {
        $texto = $Matches['valor'].Trim()
    }
    if ($texto.Length -ge 2 -and ($texto[0] -eq '"' -or $texto[0] -eq "'") -and $texto[$texto.Length - 1] -eq $texto[0]) {
        $texto = $texto.Substring(1, $texto.Length - 2).Trim()
    }

    if ($texto -notmatch '^rediss://[^:@/\s]*:[^@/\s]+@[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?:\d{1,5}/?$') {
        throw 'El portapapeles no contiene una URL rediss://default:<contraseña>@<host>:<puerto> (copiada de la pestaña TCP de Upstash).'
    }

    $uri = [Uri]$texto
    $partes = $uri.UserInfo.Split(':', 2)
    $contrasena = [Uri]::UnescapeDataString($partes[1])
    if ($contrasena -match '[,\s]') {
        throw 'La contraseña contiene una coma o un espacio, que el formato de StackExchange.Redis no admite sin comillas.'
    }

    return [pscustomobject]@{
        Servidor   = $uri.Host
        Puerto     = $uri.Port
        Contrasena = $contrasena
        Cadena     = ('{0}:{1},password={2},ssl=True,abortConnect=False' -f $uri.Host, $uri.Port, $contrasena)
    }
}

# PING con redis-cli en un contenedor. La contraseña va en REDISCLI_AUTH, variable de entorno del proceso hijo que docker
# reenvía con "-e REDISCLI_AUTH" (sin valor en la línea de comandos). El servidor y el puerto ya se validaron en ConvertTo-CadenaDeRedis.
function Test-PingDeRedis([string]$servidor, [int]$puerto, [string]$contrasena) {
    $orden = "apt-get update -qq >/dev/null 2>&1; apt-get install -y -qq --no-install-recommends ca-certificates >/dev/null 2>&1; " +
        "redis-cli --tls --cacert /etc/ssl/certs/ca-certificates.crt -h $servidor -p $puerto PING"

    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = 'docker'
    $info.Arguments = "run --rm -e REDISCLI_AUTH $imagen sh -c `"$orden`""
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.EnvironmentVariables['REDISCLI_AUTH'] = $contrasena

    $proceso = [Diagnostics.Process]::Start($info)
    try {
        $salida = $proceso.StandardOutput.ReadToEnd()
        $textoDeError = $proceso.StandardError.ReadToEnd()
        $proceso.WaitForExit()
    }
    finally {
        $proceso.Dispose()
    }

    $respuesta = (($salida + "`n" + $textoDeError) -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -Last 1)
    if ($respuesta) { $respuesta = $respuesta.Replace($contrasena, '***') }
    return [pscustomobject]@{ Correcto = ($salida.Trim() -eq 'PONG'); Respuesta = $respuesta }
}

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw 'No se encontró docker. Se necesita para ejecutar redis-cli en un contenedor.'
}

$conexion = ConvertTo-CadenaDeRedis (Get-Clipboard -Raw)
try {
    Write-Host "Comprobando $($conexion.Servidor):$($conexion.Puerto) con PING (TLS validado; tarda unos segundos)..."
    $ping = Test-PingDeRedis $conexion.Servidor $conexion.Puerto $conexion.Contrasena
    if (-not $ping.Correcto) {
        throw "Redis no respondió PONG: $($ping.Respuesta). No se guardó nada. Una contraseña incorrecta suele verse como conexión cerrada por el servidor o como WRONGPASS; vuelve a copiar la URL de la pestaña TCP."
    }

    # El resultado se descarta: dotnet user-secrets set imprime el valor guardado.
    dotnet user-secrets set $clave $conexion.Cadena --project $proyectoDeSecretos | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No se pudo guardar el secreto $clave." }
    Set-Clipboard -Value ' '
    Write-Host "PONG recibido. $clave guardada y portapapeles vaciado."
}
finally {
    $conexion = $null
}

Write-Host ''
Write-Host 'Claves presentes en el almacén de User Secrets de las pruebas de la nube (solo nombres):'
Get-NombresDeSecretos $proyectoDeSecretos | ForEach-Object { '  ' + $_ }
