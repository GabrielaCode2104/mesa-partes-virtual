<#
.SYNOPSIS
    Lee los NOMBRES (nunca los valores) de los User Secrets de un proyecto (P041).

.DESCRIPTION
    Sustituye a `dotnet user-secrets list`, que imprime los valores. Busca el UserSecretsId en el .csproj del proyecto, abre su
    secrets.json y devuelve solo las claves. Los scripts de tools/ lo cargan con ". (Join-Path $PSScriptRoot '..\comun\NombresDeSecretos.ps1')".
#>

# Carpeta que contiene un subdirectorio por UserSecretsId.
function Get-RaizDeSecretos {
    if ($env:APPDATA) { return (Join-Path $env:APPDATA 'Microsoft\UserSecrets') }
    return (Join-Path $HOME '.microsoft/usersecrets')
}

# Nombres de las claves guardadas para el proyecto, ordenados. Sin secrets.json devuelve una lista vacía.
function Get-NombresDeSecretos([string]$proyecto, [string]$raiz = (Get-RaizDeSecretos)) {
    $csproj = Get-ChildItem -Path $proyecto -Filter '*.csproj' -File | Select-Object -First 1
    if (-not $csproj) { throw "No se encontró un .csproj en $proyecto." }

    $identificador = ([xml](Get-Content -LiteralPath $csproj.FullName -Raw)).Project.PropertyGroup |
        ForEach-Object { $_.UserSecretsId } | Where-Object { $_ } | Select-Object -First 1
    if (-not $identificador) { throw "El proyecto $($csproj.Name) no tiene UserSecretsId." }

    $archivo = Join-Path (Join-Path $raiz $identificador) 'secrets.json'
    if (-not (Test-Path -LiteralPath $archivo)) { return @() }

    $texto = ([IO.File]::ReadAllText($archivo)).TrimStart([char]0xFEFF)
    if ([string]::IsNullOrWhiteSpace($texto)) { return @() }
    return @(($texto | ConvertFrom-Json).PSObject.Properties.Name | Sort-Object)
}
