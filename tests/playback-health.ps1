param([string]$OutputDirectory = 'dist/v1.5.0')
$ErrorActionPreference = 'Stop'
$dir = Join-Path (Split-Path $PSScriptRoot -Parent) $OutputDirectory
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $dir 'TwitchPin.exe'))
$type = $assembly.GetType('TwitchPinLauncher.ControlPanelForm+PlaybackHealth', $true)
$start = [DateTime]::UtcNow
function Assert-PlaybackAction($second, $state, $expected, $auth='in') {
    $actual = $monitor.Observe($start.AddSeconds($second), $state, $auth)
    if ($actual -ne $expected) { throw "At $second expected '$expected', got '$actual'" }
}
$monitor = [Activator]::CreateInstance($type)
Assert-PlaybackAction 0 waiting ''
Assert-PlaybackAction 20 waiting retry
Assert-PlaybackAction 40 waiting ''
Assert-PlaybackAction 60 waiting reload
$monitor.Reloaded($start.AddSeconds(60), $false)
Assert-PlaybackAction 80 error retry
Assert-PlaybackAction 100 error ''
Assert-PlaybackAction 120 error reload
$monitor.Reloaded($start.AddSeconds(120), $false)
Assert-PlaybackAction 140 error retry
foreach ($second in 160,180,200,220) { Assert-PlaybackAction $second error '' }
Assert-PlaybackAction 240 error reload
Assert-PlaybackAction 245 offline ''
Assert-PlaybackAction 300 offline ''
Assert-PlaybackAction 305 waiting retry
Assert-PlaybackAction 310 playing ''
Assert-PlaybackAction 410 waiting retry
Assert-PlaybackAction 415 blocked ''
Assert-PlaybackAction 420 playing '' out
Assert-PlaybackAction 440 playing '' out
if ($monitor.WarnLogin) { throw 'Premature login alert' }
Assert-PlaybackAction 450 playing '' out
if (!$monitor.WarnLogin) { throw 'No login alert' }
Assert-PlaybackAction 455 playing '' out
if ($monitor.WarnLogin) { throw 'Repeated login alert' }
Write-Output 'PASS stall, reload backoff, reconnect, wake and login debounce'
