# Runs the Unity editor in batch mode for this project.
#   .\Tools\Unity\run-unity.ps1 compile       import + compile, then quit
#   .\Tools\Unity\run-unity.ps1 tests         run the EditMode tests (results in Logs/editmode-results.xml)
#   .\Tools\Unity\run-unity.ps1 screenshots   play the game and capture screenshots into Screenshots/
#   .\Tools\Unity\run-unity.ps1 textures      download the CC0 photo textures (ambientCG) and pack them for Unity
#   .\Tools\Unity\run-unity.ps1 build         Windows player into Builds/Windows, zipped as Builds/Nachtwache-Windows.zip
# Logs go to Logs/unity-<mode>.log. Set $env:UNITY_EXE to override the editor path.
param(
    [Parameter(Mandatory = $true)][ValidateSet('compile', 'tests', 'screenshots', 'build', 'textures')][string]$Mode
)

$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$unity = $env:UNITY_EXE
if (-not $unity) { $unity = 'E:\Unity\Editor\Unity.exe' }
if (-not (Test-Path $unity)) { throw "Unity nicht gefunden: $unity (UNITY_EXE setzen)" }

$logDir = Join-Path $project 'Logs'
New-Item -ItemType Directory -Force $logDir | Out-Null
$log = Join-Path $logDir "unity-$Mode.log"

$unityArgs = @('-batchmode', '-projectPath', $project, '-logFile', $log)
switch ($Mode) {
    'compile' { $unityArgs += @('-nographics', '-quit') }
    'tests' {
        $unityArgs += @('-nographics', '-runTests', '-testPlatform', 'EditMode',
            '-testResults', (Join-Path $logDir 'editmode-results.xml'))
    }
    # needs a graphics device: no -nographics; the method quits the editor itself
    'screenshots' { $unityArgs += @('-executeMethod', 'Nachtwache.EditorTools.ScreenshotCapture.Run') }
    # download first (PowerShell), then Unity packs the maps; the method quits the editor itself
    'textures' {
        & (Join-Path $PSScriptRoot 'fetch-textures.ps1')
        if ($LASTEXITCODE -ne 0) { "Download unvollstaendig - packe, was da ist." }
        $unityArgs += @('-executeMethod', 'Nachtwache.EditorTools.PhotoTextures.Run')
    }
    # the method quits the editor itself (exit code = build result)
    'build' { $unityArgs += @('-buildTarget', 'Win64', '-executeMethod', 'Nachtwache.EditorTools.BuildWindows.Run') }
}

$sw = [Diagnostics.Stopwatch]::StartNew()
# not -Wait: that also waits for helpers Unity leaves running (compiler server, licensing client)
$p = Start-Process -FilePath $unity -ArgumentList $unityArgs -PassThru -NoNewWindow
$null = $p.Handle # keep a handle so ExitCode is available after exit
$p.WaitForExit()
$code = $p.ExitCode
"Unity ($Mode) beendet mit Code $code nach $([int]$sw.Elapsed.TotalSeconds) s. Log: $log"
Set-Content -Path (Join-Path $logDir "unity-$Mode.exitcode") -Value $code
if ($Mode -eq 'build' -and $code -eq 0) {
    $zip = Join-Path $project 'Builds\Nachtwache-Windows.zip'
    if (Test-Path $zip) { Remove-Item $zip }
    # the *_DoNotShip folders (debug symbols) must not be shipped
    $items = Get-ChildItem (Join-Path $project 'Builds\Windows') | Where-Object { $_.Name -notlike '*DoNotShip*' }
    Compress-Archive -Path $items.FullName -DestinationPath $zip
    "Zum Teilen: $zip ($([math]::Round((Get-Item $zip).Length / 1MB)) MB)"
}
exit $code
