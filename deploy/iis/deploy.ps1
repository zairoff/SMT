<#
  Deploys SMT.Api to the IIS folder(s) in targets.json on this machine.

  Steps: run tests -> dotnet publish -> find pending EF migrations in the target's database
  -> back up the current binaries -> take the site offline (app_offline.htm) -> apply the
  pending migrations -> copy the new binaries -> bring the site back -> health check.

  Never touched on the server: appsettings*.json and web.config (the server keeps its own
  connection strings / settings), wwwroot (uploaded images), documents, Logs. The only
  change made to the server's web.config is the IIS upload limit (Set-UploadLimit).

  Usage (from SMT/):
    deploy\deploy.cmd                     # full deploy
    deploy\deploy.cmd -DryRun             # show pending migrations, change nothing
    deploy\deploy.cmd -SkipTests
    deploy\deploy.cmd -SkipMigrations     # binaries only
    deploy\deploy.cmd -Rollback           # restore the latest backup (does NOT undo migrations)
#>
param(
  [string[]]$Only,
  [switch]$SkipTests,
  [switch]$SkipMigrations,
  [switch]$DryRun,
  [switch]$Rollback,
  [string]$TargetsFile = (Join-Path $PSScriptRoot 'targets.json')
)

$ErrorActionPreference = 'Stop'
$root       = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$apiProj    = Join-Path $root 'src\SMT.Api\SMT.Api.csproj'
$testProj   = Join-Path $root 'tests\IntegrationTests\SMT.Access.Test\SMT.Access.Test.csproj'
$accessProj = Join-Path $root 'src\SMT.Access'
$migDir     = Join-Path $root 'src\SMT.Access\Migrations'
$outDir     = Join-Path $root 'publish\api'          # publish/ is git-ignored
$sqlFile    = Join-Path $root 'publish\pending-migrations.sql'

# Server-owned files and folders that a deploy must never overwrite or back up.
$keepFiles = @('appsettings.json', 'appsettings.Development.json', 'web.config', 'app_offline.htm')
$dataDirs  = @('wwwroot', 'documents', 'Logs', 'logs', 'aspnet_client')

$targets = Get-Content $TargetsFile -Raw | ConvertFrom-Json
if ($Only) { $targets = $targets | Where-Object { $Only -contains $_.name } }
if (-not $targets) { throw "No matching targets in targets.json" }

function Step($text) { Write-Host "==> $text" -ForegroundColor Cyan }

function Invoke-Native([string]$what, [scriptblock]$cmd) {
  & $cmd
  if ($LASTEXITCODE -ne 0) { throw "$what failed ($LASTEXITCODE)" }
}

function Invoke-Robocopy([string]$from, [string]$to, [string[]]$extra) {
  $rcArgs = @($from, $to, '/E', '/R:10', '/W:3', '/NFL', '/NDL', '/NJH', '/NP') + $extra
  robocopy @rcArgs | Out-Host
  if ($LASTEXITCODE -ge 8) { throw "robocopy $from -> $to failed ($LASTEXITCODE)" }
  $global:LASTEXITCODE = 0
}

# --- database helpers (connection string comes from the server's own appsettings.json) ---

function Get-ConnectionString($t) {
  # ASP.NET tolerates comments and trailing commas in appsettings.json; PowerShell 5.1's
  # ConvertFrom-Json doesn't, so strip them first (whole-line // only, to keep "http://" intact).
  $json = Get-Content (Join-Path $t.path 'appsettings.json') -Raw
  $json = [regex]::Replace($json, '(?s)/\*.*?\*/', '')
  $json = [regex]::Replace($json, '(?m)^\s*//.*$', '')
  $json = [regex]::Replace($json, ',(\s*[}\]])', '$1')
  $cfg = $json | ConvertFrom-Json
  $cs = $cfg.ConnectionStrings.DbConnection
  if (-not $cs) { throw "No ConnectionStrings.DbConnection in $($t.path)\appsettings.json" }
  return $cs
}

function Get-LastAppliedMigration([string]$cs) {
  $conn = New-Object System.Data.SqlClient.SqlConnection $cs
  try {
    $conn.Open()
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = 'SELECT TOP 1 MigrationId FROM [__EFMigrationsHistory] ORDER BY MigrationId DESC'
    return [string]$cmd.ExecuteScalar()
  } finally { $conn.Dispose() }
}

function Get-RepoMigrations {
  Get-ChildItem $migDir -Filter '*.cs' |
    Where-Object { $_.Name -match '^\d{14}_.+\.cs$' -and $_.Name -notlike '*.Designer.cs' } |
    ForEach-Object { $_.BaseName } | Sort-Object
}

function Invoke-SqlScript([string]$cs, [string]$file) {
  # EF scripts separate batches with "GO" lines; each migration has its own transaction.
  $batches = [regex]::Split((Get-Content $file -Raw -Encoding UTF8), '(?im)^\s*GO\s*$') |
    Where-Object { $_.Trim() }
  $conn = New-Object System.Data.SqlClient.SqlConnection $cs
  try {
    $conn.Open()
    foreach ($b in $batches) {
      $cmd = $conn.CreateCommand()
      $cmd.CommandTimeout = 600
      $cmd.CommandText = $b
      [void]$cmd.ExecuteNonQuery()
    }
  } finally { $conn.Dispose() }
}

# --- site helpers ---

function Set-Offline($t) {
  $html = '<html><body style="font-family:sans-serif"><h2>SMT is being updated</h2><p>Back in a minute.</p></body></html>'
  [IO.File]::WriteAllText((Join-Path $t.path 'app_offline.htm'), $html)
  Start-Sleep -Seconds 3   # let the ASP.NET Core module shut the app down and release the dlls
}

function Set-Online($t) {
  $f = Join-Path $t.path 'app_offline.htm'
  if (Test-Path $f) { Remove-Item $f -Force }
}

function Test-Health($t) {
  if (-not $t.healthUrl) { return }
  Step "health check $($t.healthUrl)"
  for ($i = 1; $i -le 15; $i++) {
    try {
      $r = Invoke-WebRequest $t.healthUrl -UseBasicParsing -TimeoutSec 20
      Write-Host "    OK ($($r.StatusCode))" -ForegroundColor Green
      return
    } catch {
      $code = if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { 0 }
      if ($code -gt 0 -and $code -lt 500) { Write-Host "    up ($code)" -ForegroundColor Green; return }
      Start-Sleep -Seconds 4
    }
  }
  throw "Site $($t.name) did not come back healthy at $($t.healthUrl) - check $($t.path)\Logs, or run -Rollback"
}

# The server keeps its own web.config, so settings the app depends on are merged into it
# here: IIS rejects request bodies over 30 MB by default, which breaks large document uploads.
# 4294967295 bytes (4 GB) is the IIS maximum; the app enforces Documents:MaxFileSizeMb itself.
function Set-UploadLimit($t) {
  $file = Join-Path $t.path 'web.config'
  if (-not (Test-Path $file)) { return }
  $xml = New-Object System.Xml.XmlDocument
  $xml.PreserveWhitespace = $true
  $xml.Load($file)
  $server = $xml.SelectSingleNode('/configuration/location/system.webServer')
  if (-not $server) { $server = $xml.SelectSingleNode('/configuration/system.webServer') }
  if (-not $server) { Write-Host "    web.config has no system.webServer - upload limit not set" -ForegroundColor Yellow; return }

  $node = $server
  foreach ($name in 'security', 'requestFiltering', 'requestLimits') {
    $child = $node.SelectSingleNode($name)
    if (-not $child) { $child = $node.AppendChild($xml.CreateElement($name)) }
    $node = $child
  }
  $wanted = '4294967295'
  if ($node.GetAttribute('maxAllowedContentLength') -eq $wanted) { return }
  $node.SetAttribute('maxAllowedContentLength', $wanted)
  $xml.Save($file)
  Step 'web.config: upload limit set to 4 GB'
}

function Get-BackupDir($t) { Join-Path $t.backupRoot $t.name }

function New-Backup($t) {
  $dir = Join-Path (Get-BackupDir $t) (Get-Date -Format 'yyyyMMdd-HHmmss')
  Step "backup -> $dir"
  Invoke-Robocopy $t.path $dir (@('/XF', 'app_offline.htm', '/XD') + $dataDirs)
  $keep = if ($t.keepBackups) { [int]$t.keepBackups } else { 5 }
  Get-ChildItem (Get-BackupDir $t) -Directory | Sort-Object Name -Descending |
    Select-Object -Skip $keep | ForEach-Object { Remove-Item $_.FullName -Recurse -Force }
  return $dir
}

function Restore-Backup($t, [string]$dir) {
  Step "restore $dir -> $($t.path)"
  Invoke-Robocopy $dir $t.path @('/XF', 'app_offline.htm')
}

# --- rollback ---

if ($Rollback) {
  foreach ($t in $targets) {
    $latest = Get-ChildItem (Get-BackupDir $t) -Directory -ErrorAction SilentlyContinue |
      Sort-Object Name -Descending | Select-Object -First 1
    if (-not $latest) { throw "No backups for $($t.name) in $(Get-BackupDir $t)" }
    Write-Host "Rolling back $($t.name) to $($latest.Name). Database migrations are NOT undone." -ForegroundColor Yellow
    Set-Offline $t
    try { Restore-Backup $t $latest.FullName } finally { Set-Online $t }
    Test-Health $t
  }
  Write-Host "Rollback done." -ForegroundColor Green
  exit 0
}

# --- build ---

if (-not $SkipTests -and -not $DryRun) {
  Step 'tests'
  Invoke-Native 'dotnet test' { dotnet test $testProj --nologo -v q }
}

if (-not $DryRun) {
  Step "publish -> $outDir"
  if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
  Invoke-Native 'dotnet publish' { dotnet publish $apiProj -c Release -o $outDir --nologo -v q -clp:ErrorsOnly }
  if (-not (Test-Path (Join-Path $outDir 'SMT.Api.dll'))) { throw "Publish produced no SMT.Api.dll" }
}

# --- deploy each target ---

$repoMigrations = @(Get-RepoMigrations)
$latestMigration = $repoMigrations[-1]

foreach ($t in $targets) {
  Write-Host ""
  Write-Host "######## $($t.name) -> $($t.path)" -ForegroundColor Magenta
  if (-not (Test-Path (Join-Path $t.path 'SMT.Api.dll'))) { throw "$($t.path) doesn't look like an SMT.Api site" }

  $pending = @()
  $cs = $null
  if (-not $SkipMigrations) {
    Step 'check migrations'
    $cs = Get-ConnectionString $t
    $applied = Get-LastAppliedMigration $cs
    if ($applied -and $repoMigrations -notcontains $applied) {
      throw "Database is at migration '$applied', which this branch doesn't have. Deploy from the branch that has it."
    }
    $pending = @($repoMigrations | Where-Object { -not $applied -or $_ -gt $applied })
    Write-Host "    database at: $applied"
    if ($pending) { $pending | ForEach-Object { Write-Host "    pending:     $_" -ForegroundColor Yellow } }
    else { Write-Host "    no pending migrations" -ForegroundColor Green }

    if ($pending -and -not $DryRun) {
      # Script only the pending range: a full --idempotent script doesn't compile on this DB
      # (the Initial migration's CREATE TRIGGER can't sit inside an IF block).
      Invoke-Native 'dotnet ef migrations script' {
        dotnet ef migrations script $applied $latestMigration --project $accessProj --startup-project $accessProj --context AppDbContext -o $sqlFile
      }
      Write-Host "    SQL: $sqlFile"
    }
  }

  if ($DryRun) { Write-Host "    dry run - nothing changed" -ForegroundColor Yellow; continue }

  $backup = New-Backup $t
  Step 'site offline'
  Set-Offline $t
  try {
    if ($pending) {
      Step "apply $($pending.Count) migration(s)"
      Invoke-SqlScript $cs $sqlFile
    }
    Step 'copy binaries'
    try {
      Invoke-Robocopy $outDir $t.path (@('/XF') + $keepFiles + @('/XD') + $dataDirs)
      Set-UploadLimit $t
    } catch {
      Write-Host "Copy failed - restoring the previous version." -ForegroundColor Red
      Restore-Backup $t $backup
      throw
    }
  } finally {
    Set-Online $t
    Step 'site online'
  }
  Test-Health $t
}

$global:LASTEXITCODE = 0
Write-Host ""
Write-Host "Done." -ForegroundColor Green
