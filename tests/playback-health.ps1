param([string]$OutputDirectory = 'dist/v1.5.1')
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
if (!$monitor.RepeatedFailure) { throw 'Repeated failure should trigger rebuild on next timeout' }
Assert-PlaybackAction 140 error retry
foreach ($second in 160,180,200,220) { Assert-PlaybackAction $second error '' }
Assert-PlaybackAction 240 error reload
Assert-PlaybackAction 245 offline ''
Assert-PlaybackAction 300 offline ''
Assert-PlaybackAction 305 waiting retry
Assert-PlaybackAction 310 playing ''
if ($monitor.RepeatedFailure) { throw 'Successful playback must clear failure counter' }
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
$gate = [Activator]::CreateInstance($assembly.GetType('TwitchPinLauncher.ControlPanelForm+RecoveryGate', $true))
if ($gate.Schedule('a','error','reload',$start) -ne 'reload') {throw 'First attempt blocked'}
if ($gate.Schedule('b','error','retry',$start) -ne 'queued') {throw 'Retry not staggered'}
if ($gate.Schedule('c','error','rebuild',$start) -ne 'queued') {throw 'Rebuild not staggered'}
if ($gate.Schedule('b','playing','',$start.AddSeconds(5)) -ne '') {throw 'Recovered viewer retried'}
if ($gate.Schedule('c','error','',$start.AddSeconds(5)) -ne 'rebuild') {throw 'Pending rebuild lost'}
if (!$gate.Notify('a',$start) -or $gate.Notify('a',$start.AddSeconds(30)) -or !$gate.Notify('b',$start)) {throw 'Wrong profile alert'}
if (!$gate.Notify('a',$start.AddMinutes(6))) {throw 'Alert permanently suppressed'}
$monitor = [Activator]::CreateInstance($type)
foreach ($second in 0,20,40,60,80) { Assert-PlaybackAction $second buffering $(if ($second -eq 20) {'retry'} else {''}) }
Assert-PlaybackAction 90 buffering reload
foreach ($state in 'manual','ad','ended','blocked') { Assert-PlaybackAction 100 $state '' }
Write-Output 'PASS stagger, profile alerts, buffering and protected states'
