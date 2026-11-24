<#
.SYNOPSIS
    Genera la contraseña de cada rol de Neon y guarda sus cadenas de conexión en User Secrets (T039, P032).

.DESCRIPTION
    Para cada rol (mpv_app, mpv_cifrado, mpv_hangfire, mpv_migrador):
      1. Genera una contraseña aleatoria de 64 caracteres hexadecimales y la copia al portapapeles.
      2. Espera a que la asignes en psql con \prompt y ALTER ROLE (Neon rechaza \password, porque exige recibir la
         contraseña en texto plano) y presiones Enter aquí.
      3. Comprueba que el rol se autentica con esa contraseña (docker y psql; hasta 3 intentos). Si no, no guarda nada.
      4. Guarda en User Secrets de src/MesaPartes.Api la cadena directa clave=valor
         (ConnectionStrings:<Nombre>) y la del pooler (Neon:Pooler:<Nombre>, mismo host con -pooler).
    La contraseña no se muestra nunca ni se escribe en archivos; el portapapeles se vacía al terminar cada rol.
    Durante un instante el valor viaja en la línea de comandos del proceso dotnet (visible solo en esta máquina).

.PARAMETER HostDirecto
    Servidor directo de Neon, sin -pooler (por ejemplo ep-nombre-123456.us-east-1.aws.neon.tech).

.PARAMETER Roles
    Roles que se procesan; por defecto los cuatro. Sirve para repetir uno solo (genera una contraseña nueva).

.EXAMPLE
    .\tools\neon\Asignar-ContrasenasDeRoles.ps1 -HostDirecto ep-nombre-123456.us-east-1.aws.neon.tech
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$HostDirecto,

    [ValidateSet('mpv_app', 'mpv_cifrado', 'mpv_hangfire', 'mpv_migrador')]
    [string[]]$Roles = @('mpv_app', 'mpv_cifrado', 'mpv_hangfire', 'mpv_migrador')
)

$ErrorActionPreference = 'Stop'

$base = 'mesapartes'
$proyectoApi = Join-Path (Resolve-Path (Join-Path $PSScriptRoot '..\..')) 'src\MesaPartes.Api'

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

# El host del pooler es el mismo con -pooler al final de la primera etiqueta.
$etiquetas = $HostDirecto.Split('.', 2)
$hostPooler = '{0}-pooler.{1}' -f $etiquetas[0], $etiquetas[1]

function New-ContrasenaHexadecimal {
    $bytes = New-Object byte[] 32
    $generador = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $generador.GetBytes($bytes) } finally { $generador.Dispose() }
    return ([BitConverter]::ToString($bytes) -replace '-', '').ToLowerInvariant()
}

function Test-Autenticacion([string]$servidor, [string]$rol, [string]$contrasena) {
    # La contraseña viaja por la variable de entorno PGPASSWORD (docker la toma del proceso actual) y no se muestra.
    $env:PGPASSWORD = $contrasena
    try {
        $salida = docker run --rm -e PGPASSWORD postgres:18 psql "host=$servidor port=5432 dbname=$base user=$rol sslmode=require connect_timeout=30" -t -A -c 'SELECT 1' 2>&1
        $correcto = ($LASTEXITCODE -eq 0)
        if (-not $correcto) { Write-Warning ("  psql: " + ($salida | Select-Object -First 1)) }
        return $correcto
    }
    finally {
        Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
    }
}

function Save-Secreto([string]$clave, [string]$valor) {
    # El resultado se descarta: dotnet user-secrets set imprime el valor guardado.
    dotnet user-secrets set $clave $valor --project $proyectoApi | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No se pudo guardar el secreto $clave." }
}

try {
    foreach ($rol in $Roles) {
        $contrasena = New-ContrasenaHexadecimal
        Set-Clipboard -Value $contrasena

        Write-Host ''
        Write-Host "Rol $rol : la contraseña está en el portapapeles."
        Write-Host '  En psql (conectado como propietario) ejecuta estas líneas, una a la vez. No uses \password: Neon lo rechaza'
        Write-Host '  porque exige recibir la contraseña en texto plano, y \password la envía ya cifrada.'
        Write-Host "      \prompt 'Pega la contraseña: ' pw"
        Write-Host '      (pega la contraseña y presiona Enter; psql la muestra en pantalla)'
        Write-Host "      ALTER ROLE $rol WITH PASSWORD :'pw';"
        Write-Host '      \unset pw'
        Write-Host '      \! clear'

        $intento = 0
        do {
            Read-Host '  Cuando psql confirme ALTER ROLE, presiona Enter aquí para verificar la conexión' | Out-Null
            $intento++
            $correcto = Test-Autenticacion $HostDirecto $rol $contrasena
            if (-not $correcto -and $intento -lt 3) {
                Write-Warning "  $rol no se autentica con la contraseña generada (intento $intento de 3). Sigue en el portapapeles: repite el ALTER ROLE."
            }
        } while (-not $correcto -and $intento -lt 3)

        if (-not $correcto) {
            throw "El rol $rol no se autentica con la contraseña generada; no se guardó nada para él. Repite con -Roles $rol."
        }

        $nombre = $nombres[$rol]
        $parteComun = "Port=5432;Database=$base;Username=$rol;Password=$contrasena;SSL Mode=Require"
        Save-Secreto "ConnectionStrings:$nombre" "Host=$HostDirecto;$parteComun"
        Save-Secreto "Neon:Pooler:$nombre" "Host=$hostPooler;$parteComun"

        $contrasena = $null
        $parteComun = $null
        Set-Clipboard -Value ' '
        Write-Host "  Guardados ConnectionStrings:$nombre y Neon:Pooler:$nombre."
    }
}
finally {
    # Si se interrumpe el script, el portapapeles no debe conservar la última contraseña.
    Set-Clipboard -Value ' '
}

Write-Host ''
Write-Host 'Claves presentes en User Secrets (solo nombres):'
dotnet user-secrets list --project $proyectoApi | ForEach-Object { '  ' + ($_ -split ' = ')[0] }
