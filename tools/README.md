# Operator tools

The following steps are for a private deployment on Windows PowerShell 5.1 with .NET Framework 4.8. Prepare credentials and the operator tools in controlled locations outside the repository. The offline build tests require none of these actions.

## Pair a workstation

1. Obtain the HTTPS server's IPv4 address and the SHA-256 fingerprint of its DER certificate over a trusted channel. Build the launcher in the private copy with `client\build.ps1 -ServerIp $serverIp -TlsSha256 $tlsSha256`. The fingerprint is 64 hexadecimal characters without separators. Copy the two executables and their DLLs from `client\bin` to a protected operator directory.
2. Under the approved Windows user, run `New-AdminKey.ps1 -ApprovedAccount $account`. Pass the approved Windows identity including domain or computer name. This creates or reuses the user's non-exportable RSA signing key and writes only the public portion to `admin.public.xml` alongside the script. Confirm its digest independently before installing that file in the dashboard service directory. Keep a copy with the staging tool.
3. For optional shared access, run `PrivateLink.exe /prepare` with a new absolute destination path for `link.sha256`. Wait for the process to exit successfully. Only the hash goes on the server. The workstation stores the link secret in the current user's DPAPI profile. Running the helper without arguments offers to copy the private link. Keep it out of logs, source control and shared clipboard history. Enable access solely for trusted administrators on approved networks.

## Configure the protected host

Register the `TokinAdmin` service with its service SID enabled. Install `Set-Profile.ps1` in `%ProgramFiles%\TokinAdmin` on the server. Ensure SYSTEM or Administrators owns this directory, disable inheritance, grant SYSTEM and Administrators full control and grant only `NT SERVICE\TokinAdmin` read and execute. Apply these rights to child files. Give the service separate write access to the state and destination feed directories. Machine-scope DPAPI depends on restrictive file permissions.

From an elevated shell on that server, use the approved computer name for `$serverName`. Before starting the service, run the installed script twice.

```powershell
$tool = Join-Path $env:ProgramFiles 'TokinAdmin\Set-Profile.ps1'
& $tool -ServerName $serverName -ActionCode
& $tool -ServerName $serverName
```

The first invocation sets a four-digit action code for publication and QR management. The second collects the database profile in hidden prompts. Store the administrator code separately from the link. Back up the encrypted profile before a deliberate profile replacement with `-Replace`. Manage code rotation under your server change process.

## Stage an Android update

Use an approved signed APK. Have Android Build Tools 35.0.0, Java and Windows OpenSSH available. Specify an alternative Android Build Tools directory with `-BuildTools`. Verify the expected Android signing certificate and server fingerprint independently. Use the server's public certificate file without a private key.

```powershell
$release = @{
    Build           = $versionCode
    Apk             = $apkPath
    Package         = 'com.sungsan.thaiscannerv1.nextgen'
    ApkSignerSha256 = $androidSigningFingerprint
    TlsCertificate  = $publicCertificatePath
    TlsSha256       = $tlsSha256
    ServerIp        = $serverIp
}
.\Stage-Release.ps1 @release
```

This verifies the APK, creates a new local release directory and signs the build number, size and digest with the paired Windows key. Use `-Upload -SftpUser $user -IdentityFile $identity -KnownHostsFile $trustedHosts` on the same command to stage the files via SFTP. Configure the restricted SFTP account's `/approved/` directory to match the dashboard staging path. Pin the verified SSH host key in the supplied known-hosts file. Verify the candidate digest in the dashboard before separately authorizing publication.
