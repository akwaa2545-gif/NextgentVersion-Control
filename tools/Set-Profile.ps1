#requires -RunAsAdministrator
#requires -Version 5.1
[CmdletBinding(DefaultParameterSetName='Profile')]
param(
    [Parameter(Mandatory)][string]$ServerName,
    [Parameter(ParameterSetName='Profile')][switch]$Replace,
    [Parameter(ParameterSetName='Code',Mandatory)][switch]$ActionCode
)
$ErrorActionPreference='Stop'
$root=Join-Path $env:ProgramFiles TokinAdmin
if($env:COMPUTERNAME -ne $ServerName -or $PSScriptRoot -ne $root){throw 'Use the installed tool on the approved server.'}
# Machine-scope DPAPI requires a restrictive ACL before writing either file.
$acl=Get-Acl -LiteralPath $root
$service=([Security.Principal.NTAccount]'NT SERVICE\TokinAdmin').Translate([Security.Principal.SecurityIdentifier])
$trusted=@('BuiltinAdministratorsSid','LocalSystemSid') | ForEach-Object {[Security.Principal.SecurityIdentifier]::new([Security.Principal.WellKnownSidType]$_,$null)}
if(!$acl.AreAccessRulesProtected -or $acl.GetOwner([Security.Principal.SecurityIdentifier]) -notin $trusted){throw 'Check directory owner and disable inheritance first.'}
foreach($rule in $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])){
    if($rule.AccessControlType -ne 'Allow' -or $rule.IdentityReference -in $trusted){continue}
    $readOnly=[Security.AccessControl.FileSystemRights]'ReadAndExecute, Synchronize'
    if($rule.IdentityReference -ne $service -or ($rule.FileSystemRights -band (-bnot [int]$readOnly))){throw 'Check dashboard directory access before saving credentials.'}
}
Add-Type -AssemblyName System.Security
function Read-ActionCode([string]$prompt){
    $v=Read-Host $prompt -AsSecureString
    $ptr=[IntPtr]::Zero
    try{
        $ptr=[Runtime.InteropServices.Marshal]::SecureStringToBSTR($v)
        $code=[Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
        if($code -cnotmatch '\A[0-9]{4}\z'){throw 'Enter four digits. No changes.'}
        return $code
    }finally{
        if($ptr -ne [IntPtr]::Zero){[Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)}
        $v.Dispose()
    }
}
function Protect-ActionCode([string]$code){
    $salt=New-Object byte[] 16
    $rng=[Security.Cryptography.RandomNumberGenerator]::Create()
    try{$rng.GetBytes($salt)}finally{$rng.Dispose()}
    $prf=[Security.Cryptography.HashAlgorithmName]::SHA256
    $kdf=[Security.Cryptography.Rfc2898DeriveBytes]::new($code,$salt,150000,$prf)
    try{
        $bytes=[byte[]]($salt+$kdf.GetBytes(32))
        $cipher=[Security.Cryptography.ProtectedData]::Protect($bytes,$null,[Security.Cryptography.DataProtectionScope]::LocalMachine)
        $file=[IO.File]::Open("$root\actions.bin",[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
        try{$file.Write($cipher,0,$cipher.Length)}finally{$file.Dispose()}
    }finally{$kdf.Dispose();if($bytes){[Array]::Clear($bytes,0,$bytes.Length)}}
}

if($ActionCode){
    if(Test-Path -LiteralPath "$root\actions.bin"){throw 'An action code is already configured.'}
    $pin=Read-ActionCode 'Set four-digit admin code for Publish and QR actions'
    if($pin -cne (Read-ActionCode 'Repeat admin code')){throw 'Codes differ. No changes.'}
    try{Protect-ActionCode $pin}finally{$pin=$null}
    Write-Host 'Action code saved. Start the dashboard service to load it.'
    return
}
$dest=Join-Path $root profile.bin
$exists=Test-Path -LiteralPath $dest
if($Replace -and $exists){
    $existing=Get-Acl -LiteralPath $dest
    if(((Get-Item -LiteralPath $dest).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
       $existing.AreAccessRulesProtected -or $existing.GetOwner([Security.Principal.SecurityIdentifier]) -notin $trusted -or
       $existing.GetAccessRules($true,$false,[Security.Principal.SecurityIdentifier]).Count -ne 0){
        throw 'Review the existing file owner, link type and permissions before replacement.'
    }
}
if($exists -and !$Replace){throw 'Profile exists. Use -Replace only to correct or rotate the activation profile.'}
if($Replace -and (!$exists -or (Read-Host 'Existing QR codes will expire. Type REPLACE to continue') -cne 'REPLACE')){throw 'No changes.'}

function Read-PrivateField([string]$name){
    $secure=Read-Host $name -AsSecureString
    $ptr=[IntPtr]::Zero
    try{
        $ptr=[Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
        $value=[Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
        if([string]::IsNullOrWhiteSpace($value) -or $value.Length -gt 1024 -or $value.Contains(';') -or $value.Contains([char]0)){throw 'Invalid input. Please run this tool again.'}
        return $value
    }finally{
        if($ptr -ne [IntPtr]::Zero){[Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)}
        $secure.Dispose()
    }
}
Write-Host 'Enter the existing database profile here. Keep this window private. All inputs are hidden.'
$config=@{}
try{
    $config.host=Read-PrivateField 'SQL host (IP or DNS only, port 1433)'
    if($config.host.Contains('..') -or $config.host -notmatch '\A[a-zA-Z0-9](?:[a-zA-Z0-9.-]{0,251}[a-zA-Z0-9])?\z' -or [Uri]::CheckHostName($config.host) -eq 'Unknown'){throw 'Invalid SQL host.'}
    $config.production=Read-PrivateField 'Production database name'
    $config.warehouse=Read-PrivateField 'Warehouse database name'
    $config.username=Read-PrivateField 'Database username'
    $config.password=Read-PrivateField 'Database password'
    if(![string]::Equals($config.password,(Read-PrivateField 'Repeat database password'),[StringComparison]::Ordinal)){throw 'Passwords did not match. No changes.'}
    $bytes=[Text.Encoding]::UTF8.GetBytes(($config|ConvertTo-Json -Compress))
    $cipher=[Security.Cryptography.ProtectedData]::Protect($bytes,$null,[Security.Cryptography.DataProtectionScope]::LocalMachine)
    $tmp=Join-Path $root ([guid]::NewGuid().ToString('N')+'.bin')
    [IO.File]::WriteAllBytes($tmp,$cipher)
    if($Replace){[IO.File]::Replace($tmp,$dest,[NullString]::Value)}else{[IO.File]::Move($tmp,$dest)}
    Write-Host 'PROFILE READY - refresh the dashboard. Database checks run on the scanner at activation.'
}finally{
    if($bytes){[Array]::Clear($bytes,0,$bytes.Length)}
    $config.Clear()
}
