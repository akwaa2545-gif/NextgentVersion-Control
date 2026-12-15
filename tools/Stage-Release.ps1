#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateRange(5,2100000000)][int]$Build,
    [Parameter(Mandatory)][string]$Apk,
    [ValidateSet('com.sungsan.thaiscannerv1.nextgen', IgnoreCase=$false)][string]$Package = 'com.sungsan.thaiscannerv1.nextgen',
    [Parameter(Mandatory)][ValidatePattern('\A[0-9a-fA-F]{64}\z')][string]$ApkSignerSha256,
    [Parameter(Mandatory)][ValidatePattern('\A[0-9a-fA-F]{64}\z')][string]$TlsSha256,
    [Parameter(Mandatory)][string]$TlsCertificate,
    [Parameter(Mandatory)][string]$ServerIp,
    [string]$BuildTools = "$env:LOCALAPPDATA\Android\Sdk\build-tools\35.0.0",
    [string]$PublicKey = "$PSScriptRoot\admin.public.xml",
    [switch]$Upload,
    [ValidatePattern('\A[a-zA-Z0-9_][a-zA-Z0-9_-]*\z')][string]$SftpUser,
    [string]$IdentityFile,
    [string]$KnownHostsFile
)
$ErrorActionPreference='Stop'
$ip=[Net.IPAddress]::Parse($ServerIp)
if($ip.AddressFamily -ne 'InterNetwork' -or $ip.ToString() -cne $ServerIp){throw 'Expected an IPv4 address.'}
if($Upload){
    if(!$IdentityFile -or !$KnownHostsFile -or !$SftpUser){throw 'Specify the SFTP user, identity and trusted host keys.'}
    $identity=(Get-Item -LiteralPath $IdentityFile).FullName
    $known=(Get-Item -LiteralPath $KnownHostsFile).FullName.Replace('\','/')
    if($known -match '[%$"]'){throw 'Avoid special characters in the trusted host key path.'}
}
if(!(Test-Path -LiteralPath $PublicKey -PathType Leaf)){throw 'Missing administrator public key.'}
$expectedKey=[IO.File]::ReadAllText((Resolve-Path -LiteralPath $PublicKey).Path)
$tools=(Resolve-Path -LiteralPath $BuildTools).Path
$cert=[Security.Cryptography.X509Certificates.X509Certificate2]::new((Resolve-Path -LiteralPath $TlsCertificate).Path)
if([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($cert.RawData)).Replace('-','') -ne $TlsSha256){throw 'TLS pin mismatch.'}

$source=(Get-Item -LiteralPath $Apk).FullName
$dir=Join-Path $PSScriptRoot ("release-"+$Build+"-"+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $dir
$file="$dir\Regular-$Build.apk"
Copy-Item -LiteralPath $source -Destination $file
$stream=[IO.File]::OpenRead($file)
try{
    $size=$stream.Length
    if($size -lt 1 -or $size -gt 100MB){throw 'Invalid APK size.'}
    $badging=& "$tools\aapt.exe" dump badging $file
    if($LASTEXITCODE -or !$badging[0].StartsWith("package: name='$Package' versionCode='$Build' ")){throw 'Wrong package or build.'}
    $sig=& "$tools\apksigner.bat" verify --print-certs $file
    $signatures=@($sig|Where-Object {$_ -match '^Signer #\d+ certificate SHA-256 digest:'})
    if($LASTEXITCODE -or $signatures.Count -ne 1 -or $signatures[0] -ne "Signer #1 certificate SHA-256 digest: $ApkSignerSha256"){throw 'APK signer verification failed.'}
    $res=(& "$tools\aapt.exe" dump --values resources $file) -join ' '
    if($LASTEXITCODE -or !$res.Contains([Convert]::ToBase64String($cert.RawData)) -or !$res.Contains("https://$($ip):8443")){throw 'Expected private TLS resources missing.'}
    $hash=(Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant()
    $key=[Security.Cryptography.CngKey]::Open('TokinAdmin-v1')
    $rsa=[Security.Cryptography.RSACng]::new($key)
    try{
        if($key.IsMachineKey -or $key.KeySize -ne 3072 -or $key.ExportPolicy -ne 0 -or $key.KeyUsage -ne 'Signing' -or $rsa.ToXmlString($false) -cne $expectedKey){throw 'Admin key mismatch.'}
        $data=[Text.Encoding]::UTF8.GetBytes("TokinRelease/v1|$Build|$size|$hash")
        $signature=$rsa.SignData($data,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
        [IO.File]::WriteAllText("$file.sig",[Convert]::ToBase64String($signature),[Text.Encoding]::ASCII)
    }finally{$rsa.Dispose();$key.Dispose()}
    Write-Host "Verified build $Build ($size bytes) SHA256 $hash"
    if($Upload){
        Push-Location -LiteralPath $dir
        try{
            @("put Regular-$Build.apk /approved/Regular-$Build.apk","put Regular-$Build.apk.sig /approved/Regular-$Build.apk.sig","quit") |
                sftp.exe -b - -F NUL -o BatchMode=yes -o ConnectTimeout=10 -o StrictHostKeyChecking=yes -o ('UserKnownHostsFile="'+$known+'"') -o IdentitiesOnly=yes -i $identity "$SftpUser@$ip"
            if($LASTEXITCODE){throw 'Staging transfer incomplete. Check dashboard before retrying.'}
        }finally{Pop-Location}
        Write-Host 'Staged only. Confirm SHA256 and publish in the dashboard.'
    }
}finally{$stream.Dispose()}
