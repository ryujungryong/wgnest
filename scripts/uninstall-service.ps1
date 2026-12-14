[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$ServiceName = 'Wgnest'
)

$ErrorActionPreference = 'Stop'

if ($PSCmdlet.ShouldProcess($ServiceName, "Stop Windows service: sc.exe stop $ServiceName")) {
    & sc.exe stop $ServiceName
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "sc.exe stop returned exit code $LASTEXITCODE; continuing with delete."
    }
}

if ($PSCmdlet.ShouldProcess($ServiceName, "Delete Windows service: sc.exe delete $ServiceName")) {
    & sc.exe delete $ServiceName
    if ($LASTEXITCODE -ne 0) {
        throw "sc.exe delete failed with exit code $LASTEXITCODE."
    }

    Write-Host "Removed Windows service '$ServiceName'."
}
