param([switch]$Gui)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$destination = Join-Path $PSScriptRoot 'test-output'
New-Item -ItemType Directory -Force -Path $destination | Out-Null
& $compiler /nologo /target:exe /main:NetTrawler.Tests /platform:x64 /out:"$destination\NetTrawler.Tests.exe" /reference:System.Xml.dll /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "$PSScriptRoot\Dialogs.cs" "$PSScriptRoot\Library.cs" "$PSScriptRoot\Names.cs" "$PSScriptRoot\Network.cs" "$PSScriptRoot\App.cs" "$PSScriptRoot\Tests.cs"
if ($LASTEXITCODE -ne 0) { throw 'Testkompileringen misslyckades.' }
if ($Gui) { & "$destination\NetTrawler.Tests.exe" --render } else { & "$destination\NetTrawler.Tests.exe" }
if ($LASTEXITCODE -ne 0) { throw 'Testerna misslyckades.' }




