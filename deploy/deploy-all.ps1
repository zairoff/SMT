<#
  Deploys the backend (SMT) and then the front end (sibling smt-ui folder) in one go.
  Backend goes first so the new UI never calls API endpoints that don't exist yet;
  if the backend fails, the front end is not deployed.

  Usage:
    deploy\deploy-all.cmd                 # backend + frontend
    deploy\deploy-all.cmd -SkipTests
    deploy\deploy-all.cmd -DryRun         # backend dry run only (pending migrations), changes nothing
    deploy\deploy-all.cmd -BackendOnly
    deploy\deploy-all.cmd -FrontendOnly
#>
param(
  [switch]$SkipTests,
  [switch]$DryRun,
  [switch]$BackendOnly,
  [switch]$FrontendOnly
)

$ErrorActionPreference = 'Stop'
$smt   = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$smtUi = Join-Path (Split-Path $smt -Parent) 'smt-ui'
if (-not $BackendOnly -and -not (Test-Path (Join-Path $smtUi 'deploy\iis\deploy.ps1'))) {
  throw "smt-ui not found next to SMT ($smtUi)"
}

# Show what is about to go out - each repo deploys whatever branch is checked out.
foreach ($repo in @($smt, $smtUi)) {
  if (-not (Test-Path (Join-Path $repo '.git'))) { continue }
  $branch = git -C $repo branch --show-current
  $dirty  = @(git -C $repo status --porcelain).Count
  $note   = if ($dirty) { "  ($dirty uncommitted change(s) will be deployed too)" } else { '' }
  Write-Host ("{0,-8} branch {1}{2}" -f (Split-Path $repo -Leaf), $branch, $note) -ForegroundColor Yellow
}
$sw = [Diagnostics.Stopwatch]::StartNew()

if (-not $FrontendOnly) {
  Write-Host "`n================ BACKEND ================" -ForegroundColor Magenta
  $backendArgs = @{}
  if ($SkipTests) { $backendArgs.SkipTests = $true }
  if ($DryRun)    { $backendArgs.DryRun = $true }
  & (Join-Path $PSScriptRoot 'iis\deploy.ps1') @backendArgs
}

if ($DryRun) {
  Write-Host "`nDry run: front end skipped (it has no dry run)." -ForegroundColor Yellow
} elseif (-not $BackendOnly) {
  Write-Host "`n================ FRONTEND ================" -ForegroundColor Magenta
  Push-Location $smtUi
  try {
    npm run deploy
    if ($LASTEXITCODE -ne 0) { throw "smt-ui deploy failed ($LASTEXITCODE)" }
  } finally { Pop-Location }
}

$global:LASTEXITCODE = 0
Write-Host ("`nAll done in {0:mm\:ss}." -f $sw.Elapsed) -ForegroundColor Green
