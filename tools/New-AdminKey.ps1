#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ApprovedAccount)
$ErrorActionPreference='Stop'
if([Security.Principal.WindowsIdentity]::GetCurrent().Name -ne $ApprovedAccount){throw 'Use the approved workstation profile.'}
if(Test-Path -LiteralPath "$PSScriptRoot\admin.public.xml"){throw 'Existing public key file. Check the pairing before proceeding.'}
$name='TokinAdmin-v1'
$provider=[Security.Cryptography.CngProvider]::MicrosoftSoftwareKeyStorageProvider
if(![Security.Cryptography.CngKey]::Exists($name,$provider)){
    $options=New-Object Security.Cryptography.CngKeyCreationParameters
    $options.Provider=$provider
    $options.KeyUsage=[Security.Cryptography.CngKeyUsages]::Signing
    $options.ExportPolicy=[Security.Cryptography.CngExportPolicies]::None
    $options.Parameters.Add([Security.Cryptography.CngProperty]::new('Length',[BitConverter]::GetBytes([int]3072),0))
    $newKey=[Security.Cryptography.CngKey]::Create([Security.Cryptography.CngAlgorithm]::Rsa,$name,$options)
    $newKey.Dispose()
}
$key=[Security.Cryptography.CngKey]::Open($name,$provider)
try{
    if($key.IsMachineKey -or $key.KeySize -ne 3072 -or $key.ExportPolicy -ne 0 -or $key.KeyUsage -ne 'Signing'){throw 'Unexpected existing key. Stop.'}
    $rsa=[Security.Cryptography.RSACng]::new($key)
    try{[IO.File]::WriteAllText("$PSScriptRoot\admin.public.xml",$rsa.ToXmlString($false),[Text.Encoding]::ASCII)}
    finally{$rsa.Dispose()}
    'Approved profile key is non-exportable. Public key digest = '+(Get-FileHash "$PSScriptRoot\admin.public.xml").Hash
}finally{$key.Dispose()}
