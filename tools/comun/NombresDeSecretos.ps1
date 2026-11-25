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
    $csproj = Get-ChildItem -LiteralPath $proyecto -Filter '*.csproj' -File | Select-Object -First 1
    if (-not $csproj) { throw "No se encontró un .csproj en $proyecto." }

    # XPath en vez de la navegación por propiedades de [xml]: no depende de cuántos PropertyGroup, comentarios o atributos Sdk
    # (el AppHost usa Sdk="Aspire.AppHost.Sdk/13.6.5") tenga el proyecto.
    $xml = New-Object System.Xml.XmlDocument
    $xml.Load($csproj.FullName)
    $nodo = $xml.SelectSingleNode('//*[local-name()="UserSecretsId"]')
    $identificador = if ($nodo) { $nodo.InnerText.Trim() } else { '' }
    if (-not $identificador) { throw "El proyecto $($csproj.Name) no tiene UserSecretsId." }

    $archivo = Join-Path (Join-Path $raiz $identificador) 'secrets.json'
    if (-not (Test-Path -LiteralPath $archivo)) { return @() }

    $texto = ([IO.File]::ReadAllText($archivo)).TrimStart([char]0xFEFF)
    if ([string]::IsNullOrWhiteSpace($texto)) { return @() }

    # Solo se toman los nombres de las propiedades (ConvertFrom-Json existe igual en Windows PowerShell 5.1 y en PowerShell 7).
    $propiedades = @(($texto | ConvertFrom-Json).PSObject.Properties)
    return @($propiedades | ForEach-Object { $_.Name } | Sort-Object)
}
