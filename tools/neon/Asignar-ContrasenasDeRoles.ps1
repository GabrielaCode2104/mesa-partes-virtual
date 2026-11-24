<#
.SYNOPSIS
    Asigna la contraseña de cada rol de Neon y guarda sus cadenas de conexión en User Secrets (T039, P034).

.DESCRIPTION
    Pide una sola vez la contraseña del propietario de la base (sin mostrarla). Para cada rol (mpv_app, mpv_cifrado,
    mpv_hangfire, mpv_migrador):
      1. Genera una contraseña aleatoria de 64 caracteres hexadecimales.
      2. Ejecuta ALTER ROLE <rol> WITH PASSWORD con psql dentro de un contenedor (postgres:18). La contraseña nueva y la del
         propietario viajan por variables de entorno del contenedor y el script SQL por la entrada estándar: nunca van en la
         línea de comandos de docker, en un archivo, en el portapapeles ni en pantalla. No se usa \password, que Neon
         rechaza porque exige recibir la contraseña en texto plano, ni se pega nada en la terminal, donde el pegado puede
         añadir caracteres de control a la contraseña.
      3. Verifica que el rol se autentica con la cadena directa (SELECT current_user). Si falla, se detiene e indica el rol.
      4. Solo si la verificación pasa, guarda en el almacén de User Secrets propio de las pruebas de la nube y de estos scripts
         (el del proyecto tests/MesaPartes.Api.IntegrationTests, no el de la API; P041) la cadena directa clave=valor
         (Neon:Directo:<Nombre>) y la del pooler (Neon:Pooler:<Nombre>, mismo host con -pooler).
    Requiere Docker. Durante la ejecución del contenedor las contraseñas existen solo en su entorno y en la memoria de este
    proceso; al guardar, el valor viaja un instante en la línea de comandos de dotnet (visible solo en esta máquina).

.PARAMETER HostDirecto
    Servidor directo de Neon, sin -pooler (por ejemplo ep-nombre-123456.us-east-1.aws.neon.tech).

.PARAMETER Propietario
    Rol propietario de la base, el que ejecutó roles.sql (por defecto mesapartes_owner).

.PARAMETER Roles
    Roles que se procesan; por defecto los cuatro. Sirve para repetir uno solo (genera una contraseña nueva).

.EXAMPLE
    .\tools\neon\Asignar-ContrasenasDeRoles.ps1 -HostDirecto ep-nombre-123456.us-east-1.aws.neon.tech
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$HostDirecto,

    [string]$Propietario = 'mesapartes_owner',

    [ValidateSet('mpv_app', 'mpv_cifrado', 'mpv_hangfire', 'mpv_migrador')]
    [string[]]$Roles = @('mpv_app', 'mpv_cifrado', 'mpv_hangfire', 'mpv_migrador')
)

$ErrorActionPreference = 'Stop'

$base = 'mesapartes'
$imagen = 'postgres:18'
$intentosDeVerificacion = 3
$esperaEntreIntentos = 3
$opcionesDeDocker = ''   # Solo para probar el script contra un contenedor local (por ejemplo "--network red").
$proyectoDeSecretos = Join-Path (Resolve-Path (Join-Path $PSScriptRoot '..\..')) 'tests\MesaPartes.Api.IntegrationTests'
. (Join-Path $PSScriptRoot '..\comun\NombresDeSecretos.ps1')

# Nombre de configuración de cada rol (el que lee el código; ver T039, paso 5).
$nombres = @{
    mpv_app      = 'Aplicacion'
    mpv_cifrado  = 'Cifrado'
    mpv_hangfire = 'Hangfire'
    mpv_migrador = 'Migrador'
}

$HostDirecto = $HostDirecto.Trim().ToLowerInvariant()
if ($HostDirecto -notmatch '^[a-z0-9]([a-z0-9.-]*[a-z0-9])?\.[a-z0-9.-]+$' -or $HostDirecto -match '-pooler') {
    throw 'El host debe ser el directo de Neon: un nombre de servidor sin esquema, sin puerto y sin -pooler.'
}

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw 'No se encontró docker. Se necesita para ejecutar psql en un contenedor.'
}

# El host del pooler es el mismo con -pooler al final de la primera etiqueta.
$etiquetas = $HostDirecto.Split('.', 2)
$hostPooler = '{0}-pooler.{1}' -f $etiquetas[0], $etiquetas[1]

function New-ContrasenaHexadecimal {
    $bytes = New-Object byte[] 32
    $generador = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $generador.GetBytes($bytes) } finally { $generador.Dispose() }
    return ([BitConverter]::ToString($bytes) -replace '-', '').ToLowerInvariant()
}

# Ejecuta psql en un contenedor y le envía el script por la entrada estándar. Las contraseñas van en variables de entorno del
# proceso hijo (docker las reenvía con "-e NOMBRE", sin valor en la línea de comandos), nunca en los argumentos.
# No usa 2>&1 sobre el ejecutable: en Windows PowerShell 5.1 convertiría su salida de error en excepciones.
function Invoke-PsqlEnContenedor {
    param(
        [string]$Usuario,
        [string]$Contrasena,
        [string]$Entrada,
        [hashtable]$Entorno = @{}
    )

    $variables = @('PGPASSWORD') + @($Entorno.Keys)
    $banderas = ($variables | ForEach-Object { "-e $_" }) -join ' '
    $conexion = "host=$HostDirecto port=5432 dbname=$base user=$Usuario sslmode=require connect_timeout=30"

    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = 'docker'
    $info.Arguments = "run --rm -i $opcionesDeDocker $banderas $imagen psql `"$conexion`" -X -q -t -A -v ON_ERROR_STOP=1"
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardInput = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.EnvironmentVariables['PGPASSWORD'] = $Contrasena
    foreach ($nombre in $Entorno.Keys) { $info.EnvironmentVariables[$nombre] = $Entorno[$nombre] }

    $proceso = [Diagnostics.Process]::Start($info)
    try {
        # Se escriben bytes ASCII directamente para que no se agregue una marca de orden de bytes al inicio del script.
        $bytes = [Text.Encoding]::ASCII.GetBytes($Entrada)
        $proceso.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
        $proceso.StandardInput.Close()
        $salida = $proceso.StandardOutput.ReadToEnd()
        $textoDeError = $proceso.StandardError.ReadToEnd()
        $proceso.WaitForExit()
        return [pscustomobject]@{ Codigo = $proceso.ExitCode; Salida = $salida.Trim(); Error = $textoDeError.Trim() }
    }
    finally {
        $proceso.Dispose()
    }
}

# Primera línea del error de psql, con cualquier contraseña tapada por si el mensaje la citara.
function Get-MensajeSeguro([string]$texto, [string[]]$secretos) {
    $linea = ($texto -split "`r?`n" | Select-Object -First 1)
    foreach ($secreto in $secretos) {
        if ($secreto) { $linea = $linea.Replace($secreto, '***') }
    }
    return $linea
}

function Save-Secreto([string]$clave, [string]$valor) {
    # El resultado se descarta: dotnet user-secrets set imprime el valor guardado.
    dotnet user-secrets set $clave $valor --project $proyectoDeSecretos | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No se pudo guardar el secreto $clave." }
}

$contrasenaDelPropietario = $null
$contrasena = $null
try {
    $segura = Read-Host "Contraseña de $Propietario (no se muestra)" -AsSecureString
    $puntero = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($segura)
    try { $contrasenaDelPropietario = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($puntero) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($puntero) }
    $segura.Dispose()
    if ([string]::IsNullOrEmpty($contrasenaDelPropietario)) { throw 'La contraseña del propietario está vacía.' }

    # Antes de cambiar nada, se comprueba que el propietario se conecta.
    $prueba = Invoke-PsqlEnContenedor -Usuario $Propietario -Contrasena $contrasenaDelPropietario -Entrada "SELECT current_user;`n"
    if ($prueba.Codigo -ne 0 -or $prueba.Salida -ne $Propietario) {
        throw ("No se pudo conectar como ${Propietario}: " + (Get-MensajeSeguro $prueba.Error @($contrasenaDelPropietario)))
    }
    Write-Host "Conectado como $Propietario."

    foreach ($rol in $Roles) {
        $contrasena = New-ContrasenaHexadecimal

        $asignar = "\getenv pw MPV_CONTRASENA_NUEVA`nALTER ROLE $rol WITH PASSWORD :'pw';`n\unset pw`n"
        $resultado = Invoke-PsqlEnContenedor -Usuario $Propietario -Contrasena $contrasenaDelPropietario `
            -Entrada $asignar -Entorno @{ MPV_CONTRASENA_NUEVA = $contrasena }
        if ($resultado.Codigo -ne 0) {
            throw ("No se pudo asignar la contraseña de ${rol}: " + (Get-MensajeSeguro $resultado.Error @($contrasena, $contrasenaDelPropietario)))
        }

        # Verificación con el propio rol y la cadena directa. Neon puede tardar un instante en aplicar el cambio.
        $verificado = $false
        for ($intento = 1; $intento -le $intentosDeVerificacion -and -not $verificado; $intento++) {
            $comprobacion = Invoke-PsqlEnContenedor -Usuario $rol -Contrasena $contrasena -Entrada "SELECT current_user;`n"
            $verificado = ($comprobacion.Codigo -eq 0 -and $comprobacion.Salida -eq $rol)
            if (-not $verificado -and $intento -lt $intentosDeVerificacion) { Start-Sleep -Seconds $esperaEntreIntentos }
        }

        if (-not $verificado) {
            throw ("El rol $rol no se autentica con la contraseña recién asignada; no se guardó nada para él ni para los siguientes. " +
                (Get-MensajeSeguro $comprobacion.Error @($contrasena, $contrasenaDelPropietario)) +
                " Repite con -Roles $rol.")
        }

        $nombre = $nombres[$rol]
        $parteComun = "Port=5432;Database=$base;Username=$rol;Password=$contrasena;SSL Mode=Require"
        Save-Secreto "Neon:Directo:$nombre" "Host=$HostDirecto;$parteComun"
        Save-Secreto "Neon:Pooler:$nombre" "Host=$hostPooler;$parteComun"
        $parteComun = $null
        $contrasena = $null
        Write-Host "$rol : contraseña asignada y verificada; guardados Neon:Directo:$nombre y Neon:Pooler:$nombre."
    }
}
finally {
    $contrasenaDelPropietario = $null
    $contrasena = $null
}

Write-Host ''
Write-Host 'Claves presentes en el almacén de User Secrets de las pruebas de la nube (solo nombres):'
Get-NombresDeSecretos $proyectoDeSecretos | ForEach-Object { '  ' + $_ }
