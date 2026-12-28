# Builds build\JasperArcade.exe with the compiler that ships with Windows, then runs the tests.
$ErrorActionPreference = 'Stop'; Set-Location $PSScriptRoot
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $wpf = "$net\WPF"
New-Item -ItemType Directory -Force build | Out-Null
$common = '/nologo','/optimize+','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll','/r:System.Runtime.Serialization.dll'
& "$net\csc.exe" $common /target:winexe /platform:x64 /win32icon:src\icon.ico /win32manifest:src\app.manifest "/resource:src\icon.ico,icon" "/r:$wpf\PresentationCore.dll" "/r:$wpf\PresentationFramework.dll" "/r:$wpf\WindowsBase.dll" /r:System.Xaml.dll /out:build\JasperArcade.exe src\Core.cs src\App.cs
if ($LASTEXITCODE) { exit 1 }
& "$net\csc.exe" $common /out:build\Tests.exe src\Core.cs tests\Tests.cs
if ($LASTEXITCODE) { exit 1 }
& build\Tests.exe build
exit $LASTEXITCODE
