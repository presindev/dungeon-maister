param([string]$Player = "")
$ErrorActionPreference = "Stop"
$repository = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
if (-not $Player) { $Player = Join-Path $repository "var/builds/windows/Dungeon mAIster.exe" }
$Player = (Resolve-Path $Player).Path
$directory = Join-Path ([System.IO.Path]::GetTempPath()) ("dm-native-smoke-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path (Join-Path $directory "saves") | Out-Null
$previousSaveDirectory = $env:DM_UNITY_SAVE_DIR
try {
    $env:DM_UNITY_SAVE_DIR = Join-Path $directory "saves"
    Write-Output "Isolated smoke output: $directory"
    $playerProcess = Start-Process -FilePath $Player -ArgumentList @("--dm-smoke", "`"$directory`"", "-logFile", "`"$(Join-Path $directory 'player.log')`"") -Wait -PassThru
    if ($playerProcess.ExitCode -ne 0) { throw "Player exited $($playerProcess.ExitCode); inspect $directory/player.log" }
    $result = Get-Content -Raw (Join-Path $directory "result.json") | ConvertFrom-Json
    if (-not $result.passed) { throw "Runtime smoke failed: $($result.error)" }
    Write-Output "PASS: native runtime smoke on Unity $($result.unity)"
} finally {
    $env:DM_UNITY_SAVE_DIR = $previousSaveDirectory
}
