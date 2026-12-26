# Tests the real installer on a throwaway PC, such as a GitHub runner. It installs and removes software, so do not run it on your own PC.
param([Parameter(Mandatory)][string]$Setup, [string]$Out = 'smoke')
$ErrorActionPreference = 'Stop'
if (-not $env:CI) { throw 'Only for throwaway test PCs.' }
New-Item $Out -ItemType Directory -Force | Out-Null
$Out = (Resolve-Path $Out).Path
$exe = "$env:ProgramFiles\Jinn Widgets\Sensor Widget\JinnSensorWidget.exe"
function Invoke-Step([string]$Name, [string]$File, [string[]]$Arguments) {
    $p = Start-Process $File $Arguments -PassThru
    $null = $p.Handle # keeps the exit code readable
    if (-not $p.WaitForExit(120000)) { $p.Kill(); throw "$Name did not finish" }
    if ($p.ExitCode -ne 0) { throw "$Name failed with exit code $($p.ExitCode)" }
    "ok: $Name"
}
function Assert-That([string]$Name, [bool]$Passed) { if ($Passed) { "ok: $Name" } else { throw "Failed: $Name" } }
$driverKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO'

(Get-CimInstance Win32_OperatingSystem).Caption + ', ' + (Get-CimInstance Win32_Processor | Select-Object -First 1).Name
Assert-That 'driver is not there yet' (-not (Test-Path $driverKey[0]) -and -not (Test-Path $driverKey[1]))
Invoke-Step 'install' (Resolve-Path $Setup).Path '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/TASKS=driver,startup', "/LOG=`"$Out\install.log`""
Assert-That 'driver was downloaded and installed' ((Test-Path $driverKey[0]) -or (Test-Path $driverKey[1]))
Assert-That 'startup task exists' ($null -ne (Get-ScheduledTask 'Jinn Sensor Widget' -ErrorAction SilentlyContinue))

foreach ($picture in 'demo', 'demo-laptop') { Invoke-Step $picture $exe "--$picture", "`"$Out\$picture.png`"" }
Invoke-Step 'report' $exe '--report', "`"$Out\report.txt`""
Get-Content "$Out\report.txt"

$widget = Start-Process $exe '--settings' -PassThru
Start-Sleep 12
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$screen = [Windows.Forms.SystemInformation]::VirtualScreen
$bitmap = New-Object Drawing.Bitmap $screen.Width, $screen.Height
[Drawing.Graphics]::FromImage($bitmap).CopyFromScreen($screen.Location, [Drawing.Point]::Empty, $screen.Size)
$bitmap.Save("$Out\screen.png")
Assert-That 'widget keeps running' (-not $widget.HasExited)
Invoke-Step 'install again over the running widget' (Resolve-Path $Setup).Path '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
Assert-That 'the running widget was closed' $widget.HasExited

Invoke-Step 'uninstall' "$env:ProgramFiles\Jinn Widgets\Sensor Widget\unins000.exe" '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
Start-Sleep 5
Assert-That 'program is gone' (-not (Test-Path $exe))
Assert-That 'startup task is gone' ($null -eq (Get-ScheduledTask 'Jinn Sensor Widget' -ErrorAction SilentlyContinue))
$errors = Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime' } -MaxEvents 5 -ErrorAction SilentlyContinue | Where-Object Message -like '*JinnSensorWidget*'
Assert-That 'no crash in the event log' (-not $errors)
exit 0
