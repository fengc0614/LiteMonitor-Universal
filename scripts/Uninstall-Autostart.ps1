#Requires -Version 5.1
# Removes ONLY the LiteMonitor Universal autostart task (LiteMonitor_Universal_Autostart).
# Never touches any other scheduled task and never stops any process.

[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$TaskName = 'LiteMonitor_Universal_Autostart'
$ExpectedTaskName = ('LiteMonitor' + '_Universal_' + 'Autostart')
if ($TaskName -cne $ExpectedTaskName) {
    throw "Safety guard failed: task name mismatch."
}

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Administrator privileges are required to remove the autostart task. Re-run PowerShell as Administrator."
}

$existing = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
if ($null -eq $existing) {
    Write-Output "Nothing to do: task '$TaskName' is not registered."
    exit 0
}

Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction Stop
Write-Output "OK: Unregistered scheduled task '$TaskName'."
