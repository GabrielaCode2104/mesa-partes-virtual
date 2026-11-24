<#
.SYNOPSIS
    Genera la contraseña de cada rol de Neon y guarda sus cadenas de conexión en User Secrets (T039, P032).

.DESCRIPTION
    Para cada rol (mpv_app, mpv_cifrado, mpv_hangfire, mpv_migrador):
      1. Genera una contraseña aleatoria de 64 caracteres hexadecimales y la copia al portapapeles.
      2. Espera a que la pegues en psql (\password <rol>, dos veces) y presiones Enter aquí.
      3. Guarda en User Secrets de src/MesaPartes.Api la cadena directa clave=valor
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
        Write-Host "  1. En psql ejecuta  \password $rol  y pega la contraseña las dos veces."
        Read-Host '  2. Cuando psql confirme, presiona Enter aquí' | Out-Null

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
