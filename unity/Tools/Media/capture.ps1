<#
Films the game playing itself, for the gameplay videos and photographs kept in the project's `media` folder
(media\videos, media\photos; see media\README.md).

    powershell -ExecutionPolicy Bypass -File unity\Tools\Media\capture.ps1 -Scenes treasure,camp
    powershell -ExecutionPolicy Bypass -File unity\Tools\Media\capture.ps1 -List

Each scene is one run of the build under `-autoshot-film <scene>` (Core/Film.cs): a new game of its own in a work folder
(the player's saves are never touched), played by the director step by step and recorded frame for frame at 60 frames a
second, the whole picture, sound included. A run is not tied to real time (it draws a frame, records it, draws the next),
so the film is smooth even though recording 4K is slower than playing.

The picture is as big as the window, so the run is put on a monitor that has the size asked for (3840x2160 by default:
-Monitor is that monitor's number as Unity counts them). The script checks the size that was really recorded.

The player's settings (the registry's PlayerPrefs) are backed up, replaced by the film's own for the run (high quality,
the sound on) and put back afterwards, as the other test scripts do (Tools\Parity\TestSettings.ps1). The window is sent
behind the others and never takes the mouse or the keyboard, and nothing is heard while it runs (the sound goes into the
film), so the PC stays usable.

Needs ffmpeg on the PATH (or -Ffmpeg <path>) and a current build (unity\Builds\Windows\Tidefinder.exe).
#>
param(
    [string[]]$Scenes = @(),
    [switch]$List,
    [string]$Exe = (Join-Path $PSScriptRoot "..\..\Builds\Windows\Tidefinder.exe"),
    [string]$Out = (Join-Path $PSScriptRoot "..\..\..\media"),
    [string]$Work = (Join-Path $env:TEMP "tidefinder-film"),
    [int]$Monitor = 2,
    [int]$Width = 3840,
    [int]$Height = 2160,
    [int]$Seed = 7,
    [int]$Crf = 14,
    [string]$Preset = "medium",
    [string]$Ffmpeg = "ffmpeg",
    [int]$TimeoutMinutes = 40,
    [switch]$KeepWork
)
$ErrorActionPreference = "Stop"
$Exe = [System.IO.Path]::GetFullPath($Exe)
$Out = [System.IO.Path]::GetFullPath($Out)
if (-not (Test-Path $Exe)) { throw "No build at $Exe. Build the game first (BuildScript.BuildWindows)." }
$ff = Get-Command $Ffmpeg -ErrorAction SilentlyContinue
if (-not $ff) { throw "ffmpeg was not found ($Ffmpeg). Install it, or pass -Ffmpeg <path to ffmpeg.exe>." }
$Ffmpeg = $ff.Source
if ($List) { $Scenes = @("list") }
if ($Scenes.Count -eq 0) { throw "Name the scenes to film (-Scenes a,b,c), or ask for the list (-List)." }
# a list given through `powershell -File` arrives as one string with commas
$Scenes = @($Scenes | ForEach-Object { $_.Split(",") } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
New-Item -ItemType Directory -Force (Join-Path $Out "videos"), (Join-Path $Out "photos"), $Work | Out-Null

. (Join-Path $PSScriptRoot "..\Parity\TestSettings.ps1")
# the film's settings: the game's defaults at their best, VSync off (a film frame does not wait for the screen), and the
# sound on (music a little under the sea and the tools)
$script:TestSettingsJson = '{"master":1.0,"music":0.4,"ambience":1.0,"sensitivity":1.0,"invertMouse":false,"invertStick":false,"vibration":false,"vibrationSensitivity":1.0,"fov":50.0,"shadows":true,"sharp":true,"renderScale":1.0,"quality":"high","vsync":false,"fpsLimit":0,"uiScale":1.0,"displayMode":"fullscreen","windowSize":"' + $Width + 'x' + $Height + '","language":"en"}'

$failed = @()
Use-TestSettings
try {
    foreach ($scene in $Scenes) {
        $dir = Join-Path $Work $scene
        if (Test-Path $dir) { Remove-Item -Recurse -Force $dir }
        New-Item -ItemType Directory -Force $dir | Out-Null
        $log = Join-Path $dir "Player.log"
        $argv = @("-autoshot", $dir, "-logFile", $log, "-autoshot-fixedstep", "-autoshot-seed", $Seed,
            "-autoshot-film", $scene, "-film-out", $Out, "-film-ffmpeg", $Ffmpeg, "-film-crf", $Crf, "-film-preset", $Preset,
            "-monitor", $Monitor, "-screen-width", $Width, "-screen-height", $Height, "-screen-fullscreen", 1, "-window-mode", "borderless")
        $quoted = $argv | ForEach-Object { if ("$_" -match '\s') { '"' + $_ + '"' } else { "$_" } }
        Write-Host "Filming $scene ..."
        $started = Get-Date
        $front = Get-FrontWindow
        $p = Start-Process -FilePath $Exe -ArgumentList $quoted -PassThru
        Hide-GameWindow $p $front
        if (-not $p.WaitForExit($TimeoutMinutes * 60 * 1000)) {
            Stop-Process -Id $p.Id -Force
            Write-Warning "$scene was still running after $TimeoutMinutes minutes and was stopped."
            $failed += $scene
            continue
        }
        $lines = if (Test-Path $log) { Get-Content $log } else { @() }
        $lines | Where-Object { $_ -match '^\[Film\] (rolling|cut|photo|scenes)' -or $_ -match '^\[AutoShot\] context' } | ForEach-Object { Write-Host "  $_" }
        $problems = @($lines | Where-Object { $_ -match '^\[Film\].*(could not|stopped taking|ended with code|no scene called|did not|was not|NOT available|changed size)' -or $_ -match 'Exception' })
        $problems | Select-Object -First 12 | ForEach-Object { Write-Warning $_ }
        $sizes = @($lines | Where-Object { $_ -match '^\[Film\] rolling: .*, (\d+)x(\d+) at' } | ForEach-Object { if ($_ -match ', (\d+)x(\d+) at') { "$($Matches[1])x$($Matches[2])" } } | Select-Object -Unique)
        foreach ($s in $sizes) { if ($s -ne "${Width}x${Height}") { Write-Warning "$scene was recorded at $s, not ${Width}x${Height}: is monitor $Monitor the right one?"; $problems += $s } }
        $done = @($lines | Where-Object { $_ -match '^\[AutoShot\] done' }).Count -gt 0
        if (-not $done) { Write-Warning "$scene did not run to its end (see $log)." }
        if (-not $done -or $problems.Count -gt 0) { $failed += $scene }
        Write-Host ("  {0} took {1:0} s" -f $scene, ((Get-Date) - $started).TotalSeconds)
        if (-not $KeepWork -and $done -and $problems.Count -eq 0) { Remove-Item -Recurse -Force $dir }
    }
}
finally { Restore-PlayerSettings }
if ($failed.Count -gt 0) { Write-Warning ("Scenes with problems: " + ($failed -join ", ") + ". Their work folders are kept in $Work."); exit 1 }
Write-Host "Done. Videos and photos are in $Out"
