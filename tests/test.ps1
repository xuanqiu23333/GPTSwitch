$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
New-Item -ItemType Directory -Force .\obj | Out-Null
& "$fx\csc.exe" /nologo /codepage:65001 /out:obj\GatewayTests.exe /r:System.Web.Extensions.dll /r:System.Management.dll /r:System.Security.dll src\Core.cs src\Gateway.cs src\Conversations.cs tests\GatewayTests.cs
if($LASTEXITCODE){throw 'Gateway test compilation failed'}
& .\obj\GatewayTests.exe
if($LASTEXITCODE){throw 'Gateway tests failed'}
& "$fx\csc.exe" /nologo /codepage:65001 /out:obj\CoreTests.exe /r:System.Web.Extensions.dll /r:System.Management.dll /r:System.Security.dll src\Core.cs src\Gateway.cs tests\CoreTests.cs
if ($LASTEXITCODE) {throw 'Compile error'}
& .\obj\CoreTests.exe
if ($LASTEXITCODE) {throw 'Core tests failed'}
python .\tests\probe.py
if ($LASTEXITCODE) {throw 'Probe failed'}
& "$fx\csc.exe" /nologo /codepage:65001 /out:obj\RelayTests.exe /r:System.Web.Extensions.dll /r:System.Management.dll /r:System.Security.dll src\Core.cs src\Gateway.cs src\Conversations.cs tests\RelayTests.cs
if ($LASTEXITCODE) {throw 'Relay compile error'}
& .\obj\RelayTests.exe
if ($LASTEXITCODE) {throw 'Relay test failed'}
