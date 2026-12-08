$ErrorActionPreference = 'Stop'
$dashboardRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$environmentPath = Join-Path $dashboardRoot '.venv'

if (-not (Test-Path -LiteralPath $environmentPath)) {
    python -m venv $environmentPath
}

$python = Join-Path $environmentPath 'Scripts\python.exe'
& $python -m pip install --upgrade pip
& $python -m pip install -r (Join-Path $dashboardRoot 'requirements.txt')
try {
    Push-Location $dashboardRoot
    & $python -c "from flood_ml import train_or_load_models; bundle=train_or_load_models(); print('FloodLens ML model ready:', bundle['version'])"
    if ($LASTEXITCODE -ne 0) { throw "Model preparation exited with code $LASTEXITCODE" }
}
catch {
    Write-Warning "Dashboard dependencies were installed, but the advisory ML model could not be prepared: $($_.Exception.Message)"
}
finally {
    Pop-Location
}
Write-Host 'FloodLens dashboard environment is ready.' -ForegroundColor Green
