param([switch]$AppOnly,[switch]$Stage)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$outDir=if($Stage){"obj\stage"}else{"dist"}
New-Item -ItemType Directory -Force $outDir,.\obj | Out-Null
Add-Type -AssemblyName System.Drawing
$bmp=New-Object Drawing.Bitmap 64,64
$g=[Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode='AntiAlias'
$brush=New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(8,123,103))
$g.FillRectangle($brush,2,14,60,36)
$g.FillRectangle($brush,14,2,36,60)
foreach($x in 2,38){foreach($y in 2,38){$g.FillEllipse($brush,$x,$y,24,24)}}
$pen=New-Object Drawing.Pen ([Drawing.Color]::White),4
$pen.StartCap=$pen.EndCap='Round'
foreach($l in @(@(15,23,48,23),@(39,14,48,23),@(48,23,39,32),@(16,41,49,41),@(16,41,25,32),@(16,41,25,50))){$g.DrawLine($pen,$l[0],$l[1],$l[2],$l[3])}
$ico=[Drawing.Icon]::FromHandle($bmp.GetHicon())
$f=[IO.File]::Create("$PSScriptRoot\obj\app.ico")
$ico.Save($f);$f.Close();$ico.Dispose();$g.Dispose();$bmp.Dispose()
$refs=@('System.Security','System.Xaml','System.Web.Extensions','System.Drawing','System.Windows.Forms','System.Management','System.Xml.Linq') | ForEach-Object {"/r:$_.dll"}
$refs+=@('PresentationCore','PresentationFramework','WindowsBase') | ForEach-Object {"/r:$fx\WPF\$_.dll"}
$res=Get-ChildItem .\assets\icons\*.svg | ForEach-Object {"/resource:$($_.FullName),icons.$($_.BaseName)"}
$base=@('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001','/win32icon:obj\app.ico')
& "$fx\csc.exe" @base @refs @res /resource:assets\LICENSE,Lucide.LICENSE "/out:$outDir\GPTSwitch.exe" src\*.cs
if($LASTEXITCODE){throw 'Application build failed'}
if($AppOnly){return}
& "$fx\csc.exe" @base /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$outDir\GPTSwitch-Setup.exe" "/resource:$outDir\GPTSwitch.exe,GPTSwitch.exe" /resource:assets\LICENSE,Lucide-LICENSE.txt installer\Setup.cs
if($LASTEXITCODE){throw 'Setup build failed'}
Copy-Item .\assets\LICENSE "$outDir\Lucide-LICENSE.txt" -Force
& "$fx\csc.exe" /nologo /target:exe /platform:x64 /codepage:65001 /win32icon:obj\app.ico @refs @res /out:obj\Integration.exe /main:Switcher.Integration src\*.cs tests\Integration.cs
if($LASTEXITCODE){throw 'Integration test compilation failed'}
$files=@('src','assets','installer','tests\GatewayTests.cs','tests\probe.py','tests\RelayTests.cs','tests\CoreTests.cs','tests\Integration.cs','tests\test.ps1','tests\verify.ps1','build.ps1','build.cmd','dev.cmd','README.md','LICENSE','docs\preview.png','.gitignore')
tar.exe -a -cf "$outDir\GPTSwitch-source.zip" @files
if($LASTEXITCODE){throw 'Source packaging failed'}
Write-Host "Built GPTSwitch in $outDir"
