# Builds TouchpadBooster.exe with the C# compiler that ships with Windows (.NET Framework 4.8).
# No SDK or download needed. Run:  powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$obj = Join-Path $root 'obj'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $obj, $dist | Out-Null

# 1. Icon
& $csc /nologo /target:exe /out:"$obj\MakeIcon.exe" /r:System.Drawing.dll "$root\tools\MakeIcon.cs"
if ($LASTEXITCODE) { throw 'MakeIcon build failed' }
& "$obj\MakeIcon.exe" "$obj\icon.ico" "$obj\icon.png"
if ($LASTEXITCODE) { throw 'Icon generation failed' }

# 2. App
& $csc /nologo /target:winexe /optimize+ /unsafe /platform:anycpu /codepage:65001 `
    /out:"$dist\TouchpadBooster.exe" `
    /win32icon:"$obj\icon.ico" /win32manifest:"$root\src\app.manifest" `
    /resource:"$obj\icon.ico",TouchpadBooster.icon.ico `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    "$root\src\*.cs"
if ($LASTEXITCODE) { throw 'App build failed' }
Get-Item "$dist\TouchpadBooster.exe" | Select-Object Name, Length
