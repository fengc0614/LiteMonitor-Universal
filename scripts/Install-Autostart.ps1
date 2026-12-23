#Requires -Version 5.1
# Registers ONLY the LiteMonitor Universal autostart task (LiteMonitor_Universal_Autostart).
# SAFETY CONTRACT:
# - Never creates, modifies, or deletes any task other than "LiteMonitor_Universal_Autostart".
# - Never stops or kills any LiteMonitor process.
# - Requires an explicit or verified local LiteMonitor.exe path; does not modify that binary.

[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [string]$TargetExe = ""
)

$ErrorActionPreference = 'Stop'

# Hard safety guard on task name: refuse any accidental edit of the constant.
$TaskName = 'LiteMonitor_Universal_Autostart'
$ExpectedTaskName = ('LiteMonitor' + '_Universal_' + 'Autostart')
if ($TaskName -cne $ExpectedTaskName) {
    throw "Safety guard failed: task name mismatch."
}

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Administrator privileges are required to register the highest-privilege autostart task. Re-run PowerShell as Administrator."
}

if ([string]::IsNullOrWhiteSpace($TargetExe)) {
    $parentDir = Split-Path -Parent $PSScriptRoot
    $candidate = Join-Path $parentDir 'LiteMonitor.exe'
    if (-not (Test-Path -LiteralPath $candidate)) {
        $candidate = Join-Path $parentDir 'build\LiteMonitor.exe'
    }
    $TargetExe = $candidate
}

$resolved = Resolve-Path -LiteralPath $TargetExe -ErrorAction Stop
$exeFullPath = $resolved.ProviderPath
if ((Split-Path -Leaf $exeFullPath) -ine 'LiteMonitor.exe') {
    throw "TargetExe must point to a file named LiteMonitor.exe. Got: $exeFullPath"
}

$workDir = Split-Path -Parent $exeFullPath
$action = New-ScheduledTaskAction -Execute $exeFullPath -WorkingDirectory $workDir
$trigger = New-ScheduledTaskTrigger -AtLogOn -User ([Security.Principal.WindowsIdentity]::GetCurrent().Name)
$principalObj = New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType Interactive -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -MultipleInstances IgnoreNew

Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Principal $principalObj -Settings $settings -Description "LiteMonitor Universal elevated autostart (independent task)" -Force | Out-Null

Write-Output "OK: Registered scheduled task '$TaskName' -> $exeFullPath (RunLevel=Highest)."
Write-Output "Note: PawnIO drivers load at boot; starting via this task at logon or with 'Start-ScheduledTask -TaskName $TaskName' avoids UAC prompts."
