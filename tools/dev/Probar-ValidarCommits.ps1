<#
.SYNOPSIS
    Prueba .github/scripts/validar-commits.ps1 (P075): métodos HTTP en mayúsculas, excepciones documentadas y texto entre el identificador y los dos puntos.

.DESCRIPTION
    No usa la red ni el repositorio real. Termina con código 1 si alguna comprobación falla.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\tools\dev\Probar-ValidarCommits.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\..\.github\scripts\validar-commits.ps1')

$fallos = 0

function Assert-Igual([string]$nombre, $esperado, $obtenido) {
    if (($esperado -join '|') -ceq ($obtenido -join '|')) { Write-Host "  ok   $nombre" }
    else { Write-Host "  FALLA ${nombre}: esperado '$($esperado -join ',')' y se obtuvo '$($obtenido -join ',')'"; $script:fallos++ }
}

function Cantidad-Motivos([string]$asunto) { return @(Get-MotivosDeRechazo -Asunto $asunto).Count }

Write-Host 'Convención básica:'
Assert-Igual 'un asunto correcto es válido' 0 (Cantidad-Motivos 'T012: validación del formato del documento de identidad')
Assert-Igual 'sin identificador se rechaza' 1 (Cantidad-Motivos 'corrección de la validación del documento')
Assert-Igual 'verbo en inglés se rechaza' 1 (Cantidad-Motivos 'T012: Add validación del documento de identidad')

Write-Host 'Texto entre el identificador y los dos puntos:'
Assert-Igual '"T125 (parcial): ..." se rechaza' 1 (Cantidad-Motivos 'T125 (parcial): endpoints de horario y días inhábiles')
Assert-Igual 'el motivo explica el texto sobrante' $true ((Get-MotivosDeRechazo -Asunto 'T125 (parcial): endpoints de horario') -match 'entre el identificador y los dos puntos')
Assert-Igual '"P009 enmienda: ..." se rechaza' 1 (Cantidad-Motivos 'P009 enmienda: texto de la especificación')

Write-Host 'Métodos HTTP en mayúsculas seguidos de una ruta:'
foreach ($metodo in 'GET', 'POST', 'PUT', 'PATCH', 'DELETE') {
    Assert-Igual "$metodo /ruta es válido" 0 (Cantidad-Motivos "T113: $metodo /cuenta/segundo-factor solo para administrados")
}
Assert-Igual 'DELETE en minúsculas sigue rechazado' 1 (Cantidad-Motivos 'T113: delete /cuenta/segundo-factor solo para administrados')
Assert-Igual 'Delete con inicial mayúscula sigue rechazado' 1 (Cantidad-Motivos 'T113: Delete /cuenta/segundo-factor solo para administrados')
Assert-Igual 'DELETE sin ruta sigue rechazado' 1 (Cantidad-Motivos 'T113: DELETE la cuenta del administrado en la institución')
Assert-Igual 'otro verbo en inglés con ruta sigue rechazado' 1 (Cantidad-Motivos 'T113: Add /cuenta/segundo-factor solo para administrados')

Write-Host 'Excepciones documentadas:'
$shaExceptuado = '803edb2cfbb4c6046a289e93cc4e96815be48a2d'
Assert-Igual 'el commit 803edb2 está exceptuado' $true (Test-ExcepcionDocumentada -Sha $shaExceptuado)
Assert-Igual 'otro commit no está exceptuado' $false (Test-ExcepcionDocumentada -Sha '0000000000000000000000000000000000000000')
Assert-Igual 'el identificador corto no basta' $false (Test-ExcepcionDocumentada -Sha '803edb2')
Assert-Igual 'un identificador vacío no está exceptuado' $false (Test-ExcepcionDocumentada -Sha '')
Assert-Igual 'solo hay una excepción' 1 $excepciones.Count
Assert-Igual 'la excepción tiene motivo' $true ($excepciones[$shaExceptuado].Length -gt 20)

$asuntoMalo = 'T125 (parcial): endpoints de horario y días inhábiles'
$lista = @([pscustomobject]@{ Sha = $shaExceptuado; Id = '803edb2'; Asunto = $asuntoMalo })
Assert-Igual 'el commit exceptuado no cuenta como inválido' 0 (Test-Commits -Asuntos $lista 6>$null)
$lista = @([pscustomobject]@{ Sha = '1111111111111111111111111111111111111111'; Id = '1111111'; Asunto = $asuntoMalo })
Assert-Igual 'el mismo asunto en otro commit sí es inválido' 1 (Test-Commits -Asuntos $lista 6>$null)

if ($fallos -gt 0) { Write-Host "$fallos comprobaciones fallaron."; exit 1 }
Write-Host 'Todas las comprobaciones pasaron.'
exit 0
