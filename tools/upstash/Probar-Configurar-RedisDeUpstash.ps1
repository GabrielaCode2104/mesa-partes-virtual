<#
.SYNOPSIS
    Prueba la conversión de la URL de Upstash de Configurar-RedisDeUpstash.ps1 (P036) sin Docker, sin red y sin tocar secretos.

.DESCRIPTION
    Extrae del script la función ConvertTo-CadenaDeRedis y comprueba los formatos que acepta (la URL sola y la línea
    REDIS_URL="..." que copia el botón de Upstash, con o sin espacios, comillas y "export") y los que rechaza. Usa una
    contraseña ficticia. Termina con código 1 si alguna comprobación falla.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\tools\upstash\Probar-Configurar-RedisDeUpstash.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$script = Join-Path $PSScriptRoot 'Configurar-RedisDeUpstash.ps1'
$arbol = [Management.Automation.Language.Parser]::ParseFile($script, [ref]$null, [ref]$null)
$funcion = $arbol.Find({ param($nodo) $nodo -is [Management.Automation.Language.FunctionDefinitionAst] -and $nodo.Name -eq 'ConvertTo-CadenaDeRedis' }, $true)
. ([scriptblock]::Create($funcion.Extent.Text))

$contrasena = 'ClaveFicticiaDePrueba123'
$url = "rediss://default:$contrasena@ejemplo-1234.upstash.io:6379"
$esperada = "ejemplo-1234.upstash.io:6379,password=$contrasena,ssl=True,abortConnect=False"
$fallos = 0

function Assert-Acepta([string]$nombre, [string]$entrada, [string]$cadenaEsperada = $esperada) {
    try {
        $resultado = ConvertTo-CadenaDeRedis $entrada
        if ($resultado.Cadena -ceq $cadenaEsperada) { Write-Host "  ok   $nombre" }
        else { Write-Host "  FALLA ${nombre}: la cadena obtenida no es la esperada"; $script:fallos++ }
    }
    catch { Write-Host "  FALLA ${nombre}: la rechazó ($($_.Exception.Message))"; $script:fallos++ }
}

function Assert-Rechaza([string]$nombre, [string]$entrada) {
    try {
        [void](ConvertTo-CadenaDeRedis $entrada)
        Write-Host "  FALLA ${nombre}: la aceptó"; $script:fallos++
    }
    catch {
        if ($_.Exception.Message.Contains($contrasena)) { Write-Host "  FALLA ${nombre}: el mensaje muestra la contraseña"; $script:fallos++ }
        else { Write-Host "  ok   $nombre" }
    }
}

Write-Host 'Formatos que acepta:'
Assert-Acepta 'la URL sola' $url
Assert-Acepta 'la URL con espacios y saltos de línea alrededor' "  $url`r`n"
Assert-Acepta 'REDIS_URL="..." (lo que copia Upstash)' "REDIS_URL=`"$url`""
Assert-Acepta 'REDIS_URL = "..." con espacios' "REDIS_URL = `"$url`""
Assert-Acepta 'REDIS_URL="..." con espacios y salto de línea alrededor' "  REDIS_URL=`"$url`"  `r`n"
Assert-Acepta "REDIS_URL='...' con comillas simples" "REDIS_URL='$url'"
Assert-Acepta 'REDIS_URL=... sin comillas' "REDIS_URL=$url"
Assert-Acepta 'export REDIS_URL="..."' "export REDIS_URL=`"$url`""
Assert-Acepta 'la URL entre comillas, sin el nombre' "`"$url`""
Assert-Acepta 'comillas con espacios por dentro' "REDIS_URL=`" $url `""
Assert-Acepta 'contraseña con caracteres codificados (%2B)' 'REDIS_URL="rediss://default:a%2Bb@h.upstash.io:6379"' 'h.upstash.io:6379,password=a+b,ssl=True,abortConnect=False'

Write-Host 'Formatos que rechaza (sin mostrar la contraseña):'
Assert-Rechaza 'redis:// sin TLS' "REDIS_URL=`"redis://default:$contrasena@ejemplo-1234.upstash.io:6379`""
Assert-Rechaza 'comillas sin cerrar' "REDIS_URL=`"$url"
Assert-Rechaza 'comillas distintas' "REDIS_URL=`"$url'"
Assert-Rechaza 'otro nombre de variable' "OTRA_URL=`"$url`""
Assert-Rechaza 'REDIS_URL vacía' 'REDIS_URL='
Assert-Rechaza 'sin contraseña' 'REDIS_URL="rediss://default@ejemplo-1234.upstash.io:6379"'
Assert-Rechaza 'texto cualquiera' 'hola'
Assert-Rechaza 'contraseña con coma' 'REDIS_URL="rediss://default:a,b@ejemplo-1234.upstash.io:6379"'

if ($fallos -gt 0) {
    Write-Host "`n$fallos comprobación(es) fallaron."
    exit 1
}

Write-Host "`nTodas las comprobaciones pasaron."
