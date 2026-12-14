<#
.SYNOPSIS
    Crea las invitaciones de los dos superadministradores iniciales contra producción (T464, enmienda 27, R-227).

.DESCRIPTION
    Render gratuito no tiene consola, así que el comando de un solo uso --configuracion-inicial (T065, R-19) se ejecuta desde
    el equipo de la persona responsable. Este script:
    1. Recibe la ruta de un archivo de credenciales con una variable por línea, NOMBRE=valor (las mismas variables del
       servicio de Render más Plataforma__SuperadministradoresIniciales). Las líneas vacías y las que empiezan con # se
       ignoran. El valor es todo lo que sigue al primer =, sin comillas ni espacios de más.
    2. Se niega a correr si el archivo no existe o está dentro del repositorio.
    3. Carga las variables solo en este proceso, con ASPNETCORE_ENVIRONMENT y DOTNET_ENVIRONMENT en Production (así no se
       leen los User Secrets de desarrollo ni launchSettings.json), y ejecuta desde la raíz del repositorio:
       dotnet run --project src/MesaPartes.Api --no-launch-profile -- --configuracion-inicial
    4. Nunca imprime un valor: solo muestra la línea de resultado de la API, con los correos tapados y cualquier valor del
       archivo reemplazado por ***.
    5. Al terminar, bien o mal, borra del proceso las variables que cargó (o restaura el valor previo si ya existían) y
       devuelve el código de salida del comando.
    Las invitaciones se guardan en la base y sus correos se encolan en Hangfire: los envía el servicio de Render, que debe
    estar despierto. Compatible con Windows PowerShell 5.1.

.PARAMETER ArchivoDeCredenciales
    Ruta del archivo NOMBRE=valor, fuera del repositorio.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\tools\produccion\Configuracion-Inicial-Produccion.ps1 -ArchivoDeCredenciales "$env:USERPROFILE\mpv-produccion\credenciales.env"
#>
[CmdletBinding()]
param([string]$ArchivoDeCredenciales)

$ErrorActionPreference = 'Stop'

$variableDeSuperadministradores = 'Plataforma__SuperadministradoresIniciales'

# Ruta completa: las relativas se resuelven contra la carpeta actual de PowerShell (no la de .NET).
function Get-RutaCompleta([string]$ruta) {
    if (-not [IO.Path]::IsPathRooted($ruta)) { $ruta = Join-Path (Get-Location).Path $ruta }
    return [IO.Path]::GetFullPath($ruta)
}

# Indica si el archivo está dentro de la carpeta del repositorio (o es la carpeta misma), sin distinguir mayúsculas.
function Test-ArchivoDentroDelRepositorio([string]$archivo, [string]$raiz) {
    $separadores = [char[]]@([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    $rutaDelArchivo = (Get-RutaCompleta $archivo).TrimEnd($separadores)
    $rutaDeLaRaiz = (Get-RutaCompleta $raiz).TrimEnd($separadores)
    if ([string]::Equals($rutaDelArchivo, $rutaDeLaRaiz, [StringComparison]::OrdinalIgnoreCase)) { return $true }
    return $rutaDelArchivo.StartsWith($rutaDeLaRaiz + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
}

# Lee el archivo NOMBRE=valor (UTF-8). Los errores nombran solo el número de línea: nunca el nombre ni el valor.
function Read-ArchivoDeCredenciales([string]$archivo) {
    $variables = [ordered]@{}
    $lineas = [IO.File]::ReadAllLines((Get-RutaCompleta $archivo), [Text.Encoding]::UTF8)
    for ($i = 0; $i -lt $lineas.Length; $i++) {
        $linea = $lineas[$i]
        $numero = $i + 1
        if ($linea.Trim().Length -eq 0 -or $linea.TrimStart().StartsWith('#')) { continue }

        $igual = $linea.IndexOf('=')
        if ($igual -lt 0) { throw "La línea $numero del archivo de credenciales no tiene el formato NOMBRE=valor." }
        $nombre = $linea.Substring(0, $igual).Trim()
        $valor = $linea.Substring($igual + 1).Trim()
        if ($nombre -notmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
            throw "La línea $numero del archivo de credenciales tiene un nombre de variable inválido (solo letras, dígitos y _, sin empezar con un dígito)."
        }
        if ($variables.Contains($nombre)) { throw "La línea $numero del archivo de credenciales repite una variable de una línea anterior." }
        # Una variable vacía cuenta como configurada para .NET (por ejemplo, las dos del remitente de Twilio): se rechaza.
        if ($valor.Length -eq 0) { throw "La línea $numero del archivo de credenciales no tiene valor. Quite la línea si la variable no se usa." }
        $variables[$nombre] = $valor
    }
    return $variables
}

# Fija variables solo en este proceso y devuelve los valores anteriores para restaurarlos.
function Set-VariablesDelProceso([System.Collections.IDictionary]$variables) {
    $anteriores = @{}
    foreach ($nombre in @($variables.Keys)) {
        $anteriores[$nombre] = [Environment]::GetEnvironmentVariable($nombre, 'Process')
        [Environment]::SetEnvironmentVariable($nombre, [string]$variables[$nombre], 'Process')
    }
    return $anteriores
}

# Restaura los valores anteriores; las variables que no existían se borran (valor nulo).
function Restore-VariablesDelProceso([hashtable]$anteriores) {
    foreach ($nombre in @($anteriores.Keys)) {
        [Environment]::SetEnvironmentVariable($nombre, $anteriores[$nombre], 'Process')
    }
}

# Tapa los valores del archivo, contraseñas, correos y tokens de una línea antes de mostrarla.
function Hide-DatosSensibles([string]$texto, [string[]]$valores) {
    foreach ($valor in ($valores | Where-Object { $_.Length -ge 4 } | Sort-Object Length -Descending)) {
        $texto = $texto.Replace($valor, '***')
    }
    $texto = [regex]::Replace($texto, '(?i)(password|pwd|secret|clave)\s*=\s*[^;,\s"]+', '$1=***')
    $texto = [regex]::Replace($texto, '[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+', '<correo>')
    $texto = [regex]::Replace($texto, '(?i)token=[A-Za-z0-9_\-]+', 'token=<oculto>')
    return $texto
}

# Valida el archivo, ejecuta el comando y devuelve su código de salida. Lanza si el archivo no sirve, sin ejecutar nada.
function Invoke-ConfiguracionInicialProduccion([string]$archivo, [string]$raiz) {
    $rutaDelArchivo = Get-RutaCompleta $archivo
    if (-not (Test-Path -LiteralPath $rutaDelArchivo -PathType Leaf)) {
        throw "El archivo de credenciales no existe: $rutaDelArchivo"
    }
    if (Test-ArchivoDentroDelRepositorio $rutaDelArchivo $raiz) {
        throw 'El archivo de credenciales debe estar fuera del repositorio, para que nunca se agregue a un commit. Muévalo, por ejemplo, a una carpeta de su perfil y vuelva a ejecutar el script.'
    }

    $variables = Read-ArchivoDeCredenciales $rutaDelArchivo
    if (-not $variables.Contains($variableDeSuperadministradores)) {
        throw "Falta $variableDeSuperadministradores en el archivo de credenciales (dos correos distintos separados por coma)."
    }
    $valores = @($variables.Values | ForEach-Object { [string]$_ })
    $variables['ASPNETCORE_ENVIRONMENT'] = 'Production'
    $variables['DOTNET_ENVIRONMENT'] = 'Production'

    $anterior = $ErrorActionPreference
    $anteriores = Set-VariablesDelProceso $variables
    Push-Location $raiz
    try {
        Write-Host 'Ejecutando la configuración inicial en Production (compila la API si hace falta; puede tardar)...'
        # Con 'Stop', Windows PowerShell 5.1 convierte lo que el comando escribe en stderr en una excepción.
        $ErrorActionPreference = 'Continue'
        # '--' va entre comillas para que PowerShell lo pase como argumento y no lo tome como fin de parámetros.
        $lineas = @(& dotnet run --project (Join-Path $raiz 'src\MesaPartes.Api') --no-launch-profile '--' --configuracion-inicial 2>&1 |
                ForEach-Object { "$_" })
        $codigo = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $anterior
        Pop-Location
        Restore-VariablesDelProceso $anteriores
        $variables.Clear()
    }

    # Solo la línea de resultado de la API; la compilación y los registros de EF Core y Hangfire no se muestran.
    $resultado = $lineas | Where-Object { $_ -match '^(Invitaciones de los superadministradores|No se creó nada)' } | Select-Object -First 1
    if (-not $resultado -and $codigo -ne 0) {
        # La API detiene el arranque con un mensaje que nombra la configuración que falta, nunca su valor (falla cerrada).
        $resultado = $lineas | Where-Object { $_ -match 'Exception: ' } | Select-Object -First 1
        if (-not $resultado) {
            $resultado = "el comando terminó con el código $codigo. Si no compila, ejecute dotnet build src/MesaPartes.Api para ver el error (no necesita credenciales)."
        }
    }
    if ($resultado) { Write-Host (Hide-DatosSensibles $resultado $valores) }
    return [int]$codigo
}

# Al cargar el script con `. .\Configuracion-Inicial-Produccion.ps1` (como hace su prueba) solo se definen las funciones.
if ($MyInvocation.InvocationName -ne '.') {
    if ([string]::IsNullOrWhiteSpace($ArchivoDeCredenciales)) {
        Write-Host 'Indique el archivo de credenciales: -ArchivoDeCredenciales <ruta fuera del repositorio>.'
        exit 2
    }
    try {
        $codigoDeSalida = Invoke-ConfiguracionInicialProduccion $ArchivoDeCredenciales (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
        exit $codigoDeSalida
    }
    catch {
        Write-Host $_.Exception.Message
        exit 1
    }
}
