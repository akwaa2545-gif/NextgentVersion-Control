# Build only. No service installation, network calls, live credentials or APKs.
[CmdletBinding()]
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path $PSScriptRoot 'artifacts'
$admin = Join-Path $output 'server'
$delivery = Join-Path $output 'network'
$checks = Join-Path $output 'tests'
$shared = @('server\Site.cs', 'server\ScannerNetwork.cs')
$access = $shared + 'server\Access.cs'
$ota = $shared + @('network\Delivery.cs', 'network\Published.cs')

function Build-ServiceTarget([string]$Path, [string]$Entry, [string[]]$Files) {
    $sources = foreach ($file in $Files) { Join-Path $PSScriptRoot $file }
    & $compiler /nologo /warnaserror /optimize+ /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.ServiceProcess.dll "/main:$Entry" "/out:$Path" @sources
    if ($LASTEXITCODE) { throw "Compilation failed for $Entry." }
}

function Invoke-ServiceTest([string]$Entry, [string[]]$Files) {
    $exe = Join-Path $checks "$Entry.exe"
    Build-ServiceTarget $exe $Entry $Files
    & $exe
    if ($LASTEXITCODE) { throw "Offline test failed for $Entry." }
}

if (!(Test-Path -LiteralPath $compiler)) { throw 'Requires 64-bit Windows with .NET Framework 4.8.' }
foreach ($dir in @($admin, $delivery)) { [void][IO.Directory]::CreateDirectory($dir) }
Build-ServiceTarget "$admin\TokinAdmin.exe" Host ($access + @('server\Core.cs', 'server\Host.cs', 'server\ReleaseStore.cs'))
Build-ServiceTarget "$delivery\TokinNextGenOTA.exe" Delivery $ota
if ($Test) {
    [void][IO.Directory]::CreateDirectory($checks)
    Invoke-ServiceTest CoreTests ($access + @('server\Core.cs', 'core-tests\CoreTests.cs'))
    Invoke-ServiceTest Spec ($access + @('server\ReleaseStore.cs', 'tests\Spec.cs'))
    Invoke-ServiceTest Wifi ($ota + 'tests\Wifi.cs')
}

foreach ($file in @('index.html', 'bundle.js')) {
    $path = Join-Path $PSScriptRoot "ui\$file"
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw 'Build web assets first with npm ci and npm run build.' }
    Copy-Item -LiteralPath $path -Destination $admin
}
$logo = [Convert]::ToBase64String([IO.File]::ReadAllBytes("$PSScriptRoot\assets\tokin-header-logo.png"))
$page = [IO.File]::ReadAllText("$PSScriptRoot\network\Install.template.html")
[IO.File]::WriteAllText("$delivery\Install.html", $page.Replace('{{LOGO}}', $logo), [Text.UTF8Encoding]::new($false))
Write-Output "Service builds ready in $admin and $delivery."
