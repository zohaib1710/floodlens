$ErrorActionPreference = 'Stop'
$dashboardRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$python = Join-Path $dashboardRoot '.venv\Scripts\python.exe'

if (-not (Test-Path -LiteralPath $python)) {
    throw 'Dashboard environment is missing. Run .\setup.ps1 first.'
}

& $python -m streamlit run (Join-Path $dashboardRoot 'app.py') --server.headless false
