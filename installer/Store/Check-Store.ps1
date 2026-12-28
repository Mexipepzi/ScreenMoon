# Prüft vor dem Einreichen, was gerade im Store ist. Vorher: msstore reconfigure. Ändert dort nichts.
# Mit -Release (Name des Tags, etwa v1.5.0) muss alles zum Einreichen passen, ohne zeigt es nur den Stand.
param([Parameter(Mandatory)][string]$AppId, [string]$Release)
$ErrorActionPreference = 'Stop'
function Read-Store { $json = msstore @args; if ($LASTEXITCODE) { throw "msstore $args" }; $json | Out-String | ConvertFrom-Json }
function Fail([string]$text) { Write-Output "::error::$text"; exit 1 }

$app = Read-Store apps get $AppId
$submission = Read-Store submission get $AppId
$live = $submission.applicationPackages | Where-Object fileStatus -ne 'PendingDelete' | ForEach-Object { [version]$_.version } | Sort-Object | Select-Object -Last 1
$pending = $app.pendingApplicationSubmission.id
Write-Output "$($app.primaryName): version $live, submission in progress: $(if ($pending) { "yes ($($submission.status))" } else { 'no' })"
if (-not $Release) { exit 0 }

$version = ([xml](Get-Content "$PSScriptRoot\..\..\src\ScreenMoon.csproj" -Raw)).Project.PropertyGroup.Version | Where-Object { $_ }
if ($Release -ne "v$version") { Fail "The release is called $Release, but the program has version $version." }
if ($pending) { Fail 'Another submission is still in progress in Partner Center. Wait until it is published (or delete the draft), then press "Re-run jobs" here.' }
if (-not $live) { Fail 'The Store did not report the current version.' }
if ([version]"$version.0" -le $live) { Fail "The Store already has version $live." }
