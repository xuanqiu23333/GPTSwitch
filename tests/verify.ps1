param([switch]$Stage)
$outDir=if($Stage){"obj\stage"}else{"dist"}
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
& .\obj\Integration.exe
if($LASTEXITCODE){throw 'Integration checks failed'}
$dest=Join-Path (Resolve-Path .\obj) ([Guid]::NewGuid().ToString('N'))
$extract=Join-Path $dest 'setup'
$views=Join-Path $dest 'views'
New-Item -ItemType Directory -Path $views -Force | Out-Null
$p=Start-Process $outDir\GPTSwitch-Setup.exe -WorkingDirectory (Get-Location).Path -NoNewWindow -Wait -PassThru -ArgumentList "/extract-test ""$extract"""
if ($p.ExitCode -ne 0){throw 'Setup extraction failed'}
foreach ($name in @('GPTSwitch.exe','Lucide-LICENSE.txt')) {
    if((Get-FileHash "$outDir\$name").Hash -ne (Get-FileHash (Join-Path $extract $name)).Hash){throw 'Payload mismatch'}
}
Write-Host 'PASS identical setup payload'
$p=Start-Process (Join-Path $extract 'GPTSwitch.exe') -NoNewWindow -Wait -PassThru -ArgumentList "--render-test ""$views"""
if ($p.ExitCode -ne 0 -or @(Get-ChildItem $views -Filter '*.png').Count -ne 12){throw 'Render error'}
Write-Host "PASS twelve offline WPF layouts in $views"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive=[IO.Compression.ZipFile]::OpenRead((Resolve-Path $outDir\GPTSwitch-source.zip).Path)
try {$files=@($archive.Entries | ForEach-Object FullName)}finally{$archive.Dispose()}
if($files.Count -lt 20 -or ($files -match 'scratch|auth\.json|\.sqlite|profiles\.json|\.env$|\.log$|\.exe$')){throw 'Unexpected source package content'}
Write-Host "PASS source ZIP entries: $($files.Count)"
Get-FileHash $outDir\*.exe | Format-List Hash,Path
