[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$ServiceName = 'Wgnest',
    [string]$DisplayName = 'Wgnest VPN Service',
    [string]$BinaryPath,
    [string]$AllowedClientPath
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($BinaryPath)) {
    $BinaryPath = Join-Path $repoRoot 'src\Wgnest.Service\bin\Release\net10.0-windows\Wgnest.Service.exe'
}

$BinaryPath = [System.IO.Path]::GetFullPath($BinaryPath)
if (-not (Test-Path -LiteralPath $BinaryPath) -and -not $WhatIfPreference) {
    throw "Service binary was not found: $BinaryPath. Run 'dotnet build Wgnest.sln -c Release' first."
}

$scArguments = @(
    'create', $ServiceName,
    'binPath=', $BinaryPath,
    'start=', 'auto',
    'obj=', 'LocalSystem',
    'DisplayName=', $DisplayName
)

function Format-CommandArgument([string]$Value) {
    if ($Value -match '[\s"]') {
        return '"' + ($Value -replace '"', '\"') + '"'
    }

    return $Value
}

$renderedCommand = 'sc.exe ' + (($scArguments | ForEach-Object { Format-CommandArgument $_ }) -join ' ')

if (-not [string]::IsNullOrWhiteSpace($AllowedClientPath)) {
    $AllowedClientPath = [System.IO.Path]::GetFullPath($AllowedClientPath)
    $configurationPath = Join-Path (Split-Path -Parent $BinaryPath) 'appsettings.Production.json'
    $configuration = @{
        Wgnest = @{
            AllowedClientPaths = @($AllowedClientPath)
        }
    } | ConvertTo-Json -Depth 5

    if ($PSCmdlet.ShouldProcess(
            $configurationPath,
            "Write allowed client path '$AllowedClientPath'")) {
        Set-Content -LiteralPath $configurationPath -Value $configuration -Encoding utf8
    }
}

if ($PSCmdlet.ShouldProcess($ServiceName, "Create Windows service with: $renderedCommand")) {
    & sc.exe @scArguments
    if ($LASTEXITCODE -ne 0) {
        throw "sc.exe create failed with exit code $LASTEXITCODE."
    }

    Write-Host "Installed '$ServiceName' as a LocalSystem automatic-start service."
    Write-Host "Start it with: sc.exe start $ServiceName"
}
