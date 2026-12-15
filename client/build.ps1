#requires -Version 5.1
[CmdletBinding()]
param(
    [switch]$Test,
    [string]$ServerIp = '10.20.10.10',
    [string]$TlsSha256 = '',
    [string]$WebView2Path = "$HOME\.nuget\packages\microsoft.web.webview2\1.0.4370.26"
)
$ErrorActionPreference='Stop'
$ip = [Net.IPAddress]::Parse($ServerIp)
if ($ip.AddressFamily -ne 'InterNetwork' -or $ip.ToString() -cne $ServerIp) {throw 'Expected an IPv4 address.'}
if ($TlsSha256 -and $TlsSha256 -notmatch '\A[0-9A-Fa-f]{64}\z') {throw 'Expected a SHA-256 fingerprint in hex.'}
if (!$TlsSha256) {Write-Warning 'No TLS fingerprint supplied. Only offline tests will work.'}
$bin=Join-Path $PSScriptRoot 'bin'
$null=New-Item -ItemType Directory -Path $bin -Force
@"
internal static class Deployment {
    public const string Origin="https://$($ip):8443";
    public const string CertPin="$($TlsSha256.ToUpperInvariant())";
}
"@ | Set-Content -LiteralPath "$bin\Deployment.cs" -Encoding Ascii
$wv=(Resolve-Path -LiteralPath $WebView2Path).Path
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs=@('/r:System.Web.Extensions.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll')
foreach($library in @('Core','WinForms')){
    $file="Microsoft.Web.WebView2.$library.dll"
    Copy-Item -LiteralPath "$wv\lib\net462\$file" -Destination $bin -Force
    $refs+="/r:$bin\$file"
}
Copy-Item -LiteralPath "$wv\runtimes\win-x64\native\WebView2Loader.dll" -Destination $bin -Force
$files=@("$bin\Deployment.cs","$PSScriptRoot\Transport.cs","$PSScriptRoot\Dashboard.cs")
$options=@('/nologo','/platform:x64','/optimize+','/langversion:5') + $refs
if ($Test) {
    & $csc @options /target:exe "/out:$bin\ClientTests.exe" /main:ClientTests @files "$PSScriptRoot\ClientTests.cs"
    if ($LASTEXITCODE) { throw 'Test build failed' }
    & "$bin\ClientTests.exe"
    if ($LASTEXITCODE) { throw 'Client tests failed' }
}
& $csc @options /target:winexe "/out:$bin\TokinAdmin.exe" @files
if ($LASTEXITCODE) {throw 'Launcher build failed'}
& $csc @options /r:System.Security.dll /target:winexe "/out:$bin\PrivateLink.exe" "$bin\Deployment.cs" "$PSScriptRoot\PrivateLink.cs"
if ($LASTEXITCODE) {throw 'Private link tool build failed'}
Write-Host "Launcher and private link tool built in $bin"
