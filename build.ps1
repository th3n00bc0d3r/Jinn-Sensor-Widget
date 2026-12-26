# Tests the widget and builds the installer into dist\. Needs the .NET 10 SDK and Inno Setup 6.
param([string]$Version = '1.0.0')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Test-Exit { if ($LASTEXITCODE -ne 0) { throw "Failed with exit code $LASTEXITCODE" } }

dotnet test tests -c Release; Test-Exit
if (Test-Path publish) { Remove-Item publish -Recurse -Force }
dotnet publish src -c Release -r win-x64 --self-contained true -p:Version=$Version -p:DebugType=none -o publish; Test-Exit

$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 was not found.' }
& $iscc /Qp "/DVersion=$Version" "/DPublishDir=$PSScriptRoot\publish" installer\setup.iss; Test-Exit
Get-ChildItem dist
