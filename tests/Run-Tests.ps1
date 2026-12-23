#Requires -Version 5.1
# LiteMonitor Universal - Zero-dependency unit test runner (uses built-in csc.exe, runs foreground with timeout).
# Never starts GUI windows. Only runs the console test executable and `LiteMonitor.exe --diag`.
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$buildDir = Join-Path $repoRoot 'build'
$logDir   = Join-Path $repoRoot 'build_logs'
New-Item -ItemType Directory -Path $buildDir -Force | Out-Null
New-Item -ItemType Directory -Path $logDir -Force | Out-Null

$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }

function Invoke-Foreground {
    param(
        [string]$FilePath,
        [string]$Arguments,
        [string]$WorkingDir,
        [int]$TimeoutMs = 60000,
        [int]$CodePage = 936
    )
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $FilePath
    $psi.Arguments = $Arguments
    $psi.WorkingDirectory = $WorkingDir
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $enc = [System.Text.Encoding]::GetEncoding($CodePage)
    $psi.StandardOutputEncoding = $enc
    $psi.StandardErrorEncoding = $enc

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $p = [System.Diagnostics.Process]::Start($psi)
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($TimeoutMs)) {
        try { $p.Kill() } catch {}
        throw "Process timed out after ${TimeoutMs} ms: $FilePath $Arguments"
    }
    $sw.Stop()
    $stdout = $outTask.Result
    $stderr = $errTask.Result
    return [pscustomobject]@{
        ExitCode = $p.ExitCode
        StdOut   = $stdout
        StdErr   = $stderr
        ElapsedMs = $sw.ElapsedMilliseconds
    }
}

$mainExe = Join-Path $buildDir 'LiteMonitor.exe'
$testExe = Join-Path $buildDir 'UniversalTests.exe'

function Get-CompileArgs {
    param([string]$OutExe, [string]$Target, [bool]$IncludeTests)
    $files = @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'src') -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { '"' + $_.FullName + '"' })
    if ($IncludeTests) { $files += '"' + (Join-Path $repoRoot 'tests\UnitTests.cs') + '"' }
    $a = "/nologo /target:$Target /optimize+ /platform:x64 /langversion:5 /codepage:65001 /warn:4 /warnaserror+ " +
         "/out:`"$OutExe`" " +
         "/win32icon:`"$(Join-Path $repoRoot 'assets\app.ico')`" " +
         "/resource:`"$(Join-Path $repoRoot 'assets\IntelMSR.bin')`",LiteMonitor.IntelMSR.bin " +
         "/resource:`"$(Join-Path $repoRoot 'assets\AMDFamily17.bin')`",LiteMonitor.AMDFamily17.bin " +
         "/resource:`"$(Join-Path $repoRoot 'assets\tray_dark.ico')`",LiteMonitor.tray_dark.ico " +
         "/resource:`"$(Join-Path $repoRoot 'assets\tray_light.ico')`",LiteMonitor.tray_light.ico " +
         "/r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll " + ($files -join ' ')
    if ($IncludeTests) { $a += ' /main:UniversalTests' }
    return $a
}

Write-Output "[1/3] Compiling main LiteMonitor.exe with /warnaserror+ ..."
$c1 = Invoke-Foreground -FilePath $csc -Arguments (Get-CompileArgs -OutExe $mainExe -Target 'winexe' -IncludeTests $false) -WorkingDir $repoRoot -TimeoutMs 60000 -CodePage 936
$c1.StdOut | Out-File -LiteralPath (Join-Path $logDir 'csc_build_main.log') -Encoding UTF8
$warnMain = ([regex]::Matches($c1.StdOut + "`n" + $c1.StdErr, 'warning\s+CS\d+', 'IgnoreCase')).Count
$errMain  = ([regex]::Matches($c1.StdOut + "`n" + $c1.StdErr, 'error\s+CS\d+', 'IgnoreCase')).Count
Write-Output ("Main build: exit={0}, errors={1}, warnings={2}" -f $c1.ExitCode, $errMain, $warnMain)
if ($c1.ExitCode -ne 0 -or $errMain -ne 0 -or $warnMain -ne 0) {
    Write-Output $c1.StdOut
    Write-Output $c1.StdErr
    exit 1
}

Write-Output "[2/3] Compiling UniversalTests.exe (zero external framework) ..."
$c2 = Invoke-Foreground -FilePath $csc -Arguments (Get-CompileArgs -OutExe $testExe -Target 'exe' -IncludeTests $true) -WorkingDir $repoRoot -TimeoutMs 60000 -CodePage 936
$c2.StdOut | Out-File -LiteralPath (Join-Path $logDir 'csc_build_tests.log') -Encoding UTF8
$warnTest = ([regex]::Matches($c2.StdOut + "`n" + $c2.StdErr, 'warning\s+CS\d+', 'IgnoreCase')).Count
$errTest  = ([regex]::Matches($c2.StdOut + "`n" + $c2.StdErr, 'error\s+CS\d+', 'IgnoreCase')).Count
Write-Output ("Test build: exit={0}, errors={1}, warnings={2}" -f $c2.ExitCode, $errTest, $warnTest)
if ($c2.ExitCode -ne 0 -or $errTest -ne 0 -or $warnTest -ne 0) {
    Write-Output $c2.StdOut
    Write-Output $c2.StdErr
    exit 1
}

Write-Output "[3/3] Running UniversalTests.exe (foreground timeout 90s) ..."
$t = Invoke-Foreground -FilePath $testExe -Arguments ('"' + $mainExe + '" "' + $repoRoot + '"') -WorkingDir $buildDir -TimeoutMs 90000 -CodePage 65001
$testLog = Join-Path $logDir 'unit_tests.log'
[IO.File]::WriteAllText($testLog, $t.StdOut, (New-Object System.Text.UTF8Encoding($false)))
Write-Output $t.StdOut
if ($t.StdErr) { Write-Output ("Test STDERR: " + $t.StdErr) }
Write-Output ("Unit test exit code = " + $t.ExitCode + ", elapsedMs = " + $t.ElapsedMs)
if ($t.ExitCode -ne 0) { exit $t.ExitCode }
