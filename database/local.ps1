param(
    [Parameter(Mandatory)]
    [ValidateSet('initialize', 'run')]
    [string] $Action,
    [string] $Dotnet = 'dotnet',
    [int] $Port = 5186
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$settings = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $repoRoot '.env')) {
    if ($line -match '^([A-Z_]+)=(.*)$') {
        $settings[$Matches[1]] = $Matches[2]
    }
}

$env:URS_DB_PORT = $settings['URS_DB_PORT']
$appProject = Join-Path $repoRoot 'source/UniversityRecords'
Push-Location -LiteralPath $repoRoot
try {
    if ($Action -eq 'initialize') {
        $env:URS_MIGRATION_PASSWORD = $settings['URS_MIGRATION_PASSWORD']
        $env:URS_DEMO_PASSWORD = $settings['URS_DEMO_PASSWORD']
        & $Dotnet run --project $appProject --no-launch-profile -- --initialize-db
    }
    else {
        $env:URS_RUNTIME_PASSWORD = $settings['URS_RUNTIME_PASSWORD']
        & $Dotnet run --project $appProject --no-launch-profile -- --urls "http://127.0.0.1:$Port"
    }
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
