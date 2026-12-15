# Tokin NextGen Admin

Manage Android scanner releases and first-time QR activation on an internal Windows network. The dashboard shows the current regular build, signed candidates, enrolled scanners, active codes and recent activity. Publishing a build makes it available to regular NextGen scanners. Android still asks the operator to confirm installation.

This repository contains the dashboard and its companion services. The Android application, signed APKs, production network settings, operator keys, private links and database profiles stay outside this repository.

## System layout

[Open the technical guide and all six diagrams](docs/NextGen-System-Architecture.md) for scanning, database access, QR activation, releases and the build 7 idle timer. The [Android scanner source](https://github.com/akwaa2545-gif/TokinScanner-Nextgen) lives in its own repository.

```mermaid
flowchart TB
    PC["Release PC<br/>Signed APK"]
    USER["Admin dashboard<br/>Browser or launcher"]
    APP["KEYENCE BT-A500<br/>NextGen on Wi-Fi"]

    subgraph WIN["Private Windows server"]
        DROP["Staging folder"]
        WEB["TokinAdmin<br/>QR and publishing"]
        OTA["TokinNextGenOTA<br/>Manifest and APKs"]
        DROP -->|Verify| WEB
        WEB -->|Publish| OTA
    end

    PC -->|SFTP 22| DROP
    USER --->|HTTPS 8443| WEB
    APP --->|Activate and report| WEB
    APP -->|Install and update| OTA
    APP -->|TCP 1433| DB[("SQL Server<br/>Production and Warehouse")]
    classDef main fill:#103964,color:#fff,stroke:#103964
    classDef data fill:#e3f4ef,color:#0b4b42,stroke:#448d85
    class APP main
    class DB data
    style WIN fill:#f0f6ff,stroke:#86a3c3,color:#133859
```

## Build and test on Windows

Use 64-bit Windows with Windows PowerShell 5.1, .NET Framework 4.8, Node.js 22 or later, npm, Microsoft Edge and the WebView2 Runtime. The launcher also needs the Microsoft.Web.WebView2 NuGet package at version `1.0.4370.26` in the user NuGet cache. Pass `-WebView2Path` to the client build if the package is elsewhere.

```powershell
npm ci
npm test
npm audit
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Build-Server.ps1 -Test
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\client\build.ps1 -Test
```

The browser tests use simulated responses. The server tests exercise release validation, permissions, enrollment and network boundaries with local fixtures. These commands compile and test the components without installing services or publishing a release.

| Source | Purpose | Build output |
| --- | --- | --- |
| [ui](ui) and [assets](assets) | Web interface and local QR rendering | `ui/index.html`, `ui/bundle.js` |
| [server](server) | Dashboard and activation API under `/admin/` | `artifacts/server/` |
| [network](network) | OTA metadata, APK downloads and the installation page under `/nextgen/` | `artifacts/network/` |
| [client](client) | Paired Windows launcher and private link helper | `client/bin/` |
| [tools](tools) | Operator setup and release staging | Run separately in a private environment |

Keep the server and launcher outputs separate. Both directories contain a different executable named `TokinAdmin.exe`. To rebuild just the web assets, run `npm run build`. The QR encoder attribution is in [QR-LICENSE.txt](ui/QR-LICENSE.txt).

## Configure a private deployment

Use a private deployment copy. The sample addresses are fictional and the launcher rejects server connections until configured with an independently verified TLS certificate fingerprint.

1. Set the server IP, operator workstation, pilot device, scanner network and staging directory in [server/Site.cs](server/Site.cs). The scanner subnet implementation expects an aligned IPv4 /22. Update the corresponding display values in [ui/app.js](ui/app.js) and [ui/page.html](ui/page.html), then rebuild. Keep client settings, Android settings, firewall rules and HTTPS bindings consistent.
2. Provision HTTPS on port 8443 with a certificate valid for the configured address. Register the two Windows services with separate identities and HTTP.sys URL reservations. Restrict access to approved networks. Scanner access and dashboard management have separate policies.
3. The dashboard service expects `admin.public.xml`, `actions.bin`, a writable `state/` directory and a readable staging directory. Supply `profile.bin` for activation, `link.sha256` for private-link access and `clients.txt` for additional approved admin addresses if needed. Keep these files and their backups on the protected host. See [operator tooling](tools/README.md).
4. Use an existing verified regular feed under `%ProgramFiles%\TokinNextGenOTA\public\regular\`. The dashboard needs a valid baseline manifest for build 4 or newer at startup. The installation page serves build 5 or newer. Give the dashboard write access only where publication and state updates require it. The delivery service needs read access to published files.
5. Validate the site in a test environment before rollout. These build scripts do not provision Windows identities, HTTP.sys, certificates, firewall rules or a baseline release.

## Operator workflow

- **Release** — Verify the Android package, signing certificate, build number and SHA-256. Stage the signed candidate, open **OTA updates**, select **Review update** and compare the digest. Confirm publication with the admin code. Check the regular feed and a device check-in separately. A correction requires a higher build number.
- **Activation** — Choose **Activate device** and issue a single-use QR code. Scan it on the intended device within five minutes. Revoke unused codes. Treat QR codes and private management links as sensitive.
- **Access** — Use the paired launcher or an approved private link. Keep the action code separate. Never share the database profile, deployment key or private link in an issue or commit.
