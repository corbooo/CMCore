param(
    [string]$Pi = "pi"
)

$ErrorActionPreference = "Stop"

$id = [guid]::NewGuid().ToString("N")
$project = Join-Path $PSScriptRoot "src/CMCore.Hub"
$localStage = Join-Path $project "bin/deploy-$id"
$publishDir = Join-Path $localStage "hub-linux-arm64"
$activate = Join-Path $PSScriptRoot "activate.sh"
$remoteStage = "/home/corbin/cmcore-hub/next-$id"

function Invoke-Checked {
    param(
        [string]$Program,
        [string[]]$Arguments
    )

    & $Program @Arguments

    if ($LASTEXITCODE -ne 0) { throw "$Program failed with exit code $LASTEXITCODE" }
}

try {
    Write-Host "`nPublishing CMCore Hub..." -ForegroundColor Cyan

    Invoke-Checked dotnet @(
        "publish", $project,
        "-c", "Release",
        "-r", "linux-arm64",
        "--self-contained", "true",
        "-o", $publishDir
    )

    Write-Host "`nPreparing Raspberry Pi..." -ForegroundColor Cyan

    Invoke-Checked ssh @($Pi, "mkdir '$remoteStage'")

    Write-Host "`nUploading application..." -ForegroundColor Cyan

    Invoke-Checked scp @("-r", $publishDir, $activate, "${Pi}:$remoteStage/")

    Write-Host "`nActivating application..." -ForegroundColor Cyan

    Invoke-Checked ssh @(
        "-t", $Pi,
        "sed -i 's/\r$//' '$remoteStage/activate.sh' && bash '$remoteStage/activate.sh'"
    )

    Write-Host "`nDeployment complete!" -ForegroundColor Green
}
finally { if (Test-Path $localStage) { Remove-Item -LiteralPath $localStage -Recurse -Force } }