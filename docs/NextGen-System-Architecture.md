# Tokin NextGen system architecture

**Technical guide for scanner support, IT and developers**

15 December 2026

Open this file in a Markdown preview with Mermaid support to see the six diagrams.

The BT-A500 runs the Android app and connects directly to SQL Server for business data. Two Windows services handle device setup and over-the-air (OTA) updates. The dashboard can publish an update and show a scanner’s last reported build. Android still asks the operator to install it.

| Component | Verified state on 15 December |
| --- | --- |
| Regular NextGen | Build 6 on the private feed. The activated BT-A500 reported build 6. |
| NextGen candidate | Build 7 tested on an emulator. The 60-second idle check and expanded Packing confirmation are **not live in build 6**. |
| OTA Test | Build 12 on a separate feed. Its build numbers are independent. |
| Original Tokin Scanner | Separate Android package. Regular NextGen updates leave it installed. |

[System layout](#1-system-layout) / [Scanning and data](#2-scanning-and-data) / [Activation](#3-device-activation) / [Publishing](#4-release-and-installation) / [Idle updates](#5-idle-updates-in-build-7) / [Network](#6-network-and-access) / [Support](#7-troubleshooting) / [Source](#8-source-map)

## 1. System layout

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

The release operator and dashboard operator can use the same computer. Both scanner connections to the Windows server use HTTPS on port 8443. The Windows services share HTTPS port 8443 under different paths. The scanner initiates all network requests. GitHub holds the [dashboard source](https://github.com/akwaa2545-gif/NextgentVersion-Control/tree/639ca029cf65f5dfdc63057b04fbe5d030c8f539). Private builds fetch updates from the Windows server.

**Operational consequence.** A successful APK download proves the delivery path works. It says nothing about SQL access. A valid scan confirms local acceptance. Only a successful Save confirms a transfer for a workflow that writes to Warehouse.

## 2. Scanning and data

### Workbench routes

```mermaid
flowchart TB
    HOME["Workbench"] --> FG["FG Product<br/>Anode Mat"]
    HOME --> PICK["Picking"]
    HOME --> PACK["Packing"]
    HOME --> PLP["PLP Check"]
    FG --> COUNT["Count labels"]
    PICK --> DONE["Validate lots<br/>locally"]
    PACK --> FULL["Match carton<br/>and all lots"]
    PLP --> PAIR["Match labels"]
    PAIR -->|Look up| PROD[("Production")]
    COUNT --> SAVE["Save"]
    FULL --> SAVE
    PAIR --> SAVE
    SAVE --> WH[("Warehouse")]
    classDef main fill:#103964,color:#fff,stroke:#103964
    classDef data fill:#e3f4ef,color:#0b4b42,stroke:#448d85
    class HOME main
    class PROD,WH data
```

| Workflow | Operator sequence | Result |
| --- | --- | --- |
| FG Product | Scan SC or TA product labels. Use **Same Part No Only** when applicable. | Review the local count and Save to Warehouse. |
| Anode Mat | Use the same counting screen with the material session identifier. | Save to Warehouse. |
| Picking | Scan a request, then product labels in any listed lot order. | Validate quantities locally. There is no SQL Save step. |
| Packing | Scan the carton and request reference, then the matching packing request and product labels. | Save becomes available when the picked total matches the request. |
| PLP Check | Scan the carton reference, manufacturing label and matching customer label. | Read Production for verification and Save matched records to Warehouse. |

**Work area** and **Same Part No Only** persist between launches. The work area identifies the session. Selecting QA alone does not establish a separate test database. Use isolated test data and avoid Save during dummy scans.

### Scan key and feedback

The app uses the KEYENCE SDK to enable reading only when the activity is resumed, the window has focus and a visible, enabled barcode or carton field has focus. The app checks readiness again after processing each label or closing a dialog. The diagram follows a Picking or Packing request.

```mermaid
flowchart TD
    A{"Scan field ready?"}
    A -->|No| C["Block scan key"]
    A -->|Yes| D["Enable reading"]
    D --> E["Receive label and pause reading"]
    E --> F{"Label valid?"}
    F -->|No| G["Show error<br/>Keep current step"]
    F -->|Yes| H["Apply label and update quantities"]
    H --> I{"Request complete?"}
    I -->|No| J["Beep and focus<br/>the next field"]
    I -->|Yes| K["Play completion sound<br/>Disable scan input"]
    classDef done fill:#e3f4ef,color:#0b4b42,stroke:#448d85
    class K done
    style G fill:#fff3ef,stroke:#ad5245,color:#752322
```

An incomplete lot stays red. A completed lot turns green. Use **Request Qty**, **Picking Qty** and **Remain** to check progress when lots arrive out of order. A dialog takes focus, so the active scan field cannot keep reading behind it.

**Unsaved work.** SQLite holds temporary rows. Opening or resetting a workflow can clear them. Finish the job before reinstalling, clearing app data or leaving the workflow. For a completed Picking request, local completion is the endpoint.

## 3. Device activation

For a new BT-A500, connect to the approved scanner Wi-Fi and open `/nextgen/install/` on the private HTTPS host. Install regular NextGen build 5 or newer. If the browser cannot verify the host certificate, ask IT to establish trust before proceeding. The APK supplies the app. A fresh device also needs an activation QR.

```mermaid
sequenceDiagram
    participant UI as Dashboard
    participant A as TokinAdmin
    participant S as BT-A500
    participant DB as SQL Server
    UI->>A: Issue QR with action code
    A-->>UI: Single-use token
    UI-->>S: Operator scans QR
    S->>A: Redeem token
    A-->>S: Profile and reporting key
    S->>DB: Test both databases
    DB-->>S: Result and names
    alt Both match
        S->>S: Encrypt and store
        S->>A: Report build and area
        A-->>UI: Active on refresh
    else Check fails
        Note over S: Show data check error
        Note over UI,S: Fix connection and issue a fresh QR
    end
```

- **One code at a time.** The server accepts one active QR across the fleet. Replacing or revoking it, changing the protected profile, expiry or successful redemption invalidates the token.
- **What the QR carries.** It contains a token only. The app uses its configured HTTPS host and trusted certificate to redeem it. Anyone able to redeem a valid token on the approved network can receive database access. Keep the QR private.
- **What the scanner stores.** The app checks both databases with `SELECT 1, DB_NAME()`. After both pass, it encrypts the profile and reporting identity with AES-GCM using a device-local Android Keystore key. A copied profile file alone cannot provision a second scanner.
- **What the dashboard knows.** The first authenticated device report marks the device active. Enrolled devices report their ID, build and area on Workbench resume. The server records source IP and last-seen time. A stale timestamp can mean a delayed report. Older USB-provisioned devices may lack a reporting identity.

## 4. Release and installation

```mermaid
sequenceDiagram
    participant PC as Release PC
    participant A as Admin host
    participant OTA as OTA service
    participant S as BT-A500
    PC->>A: Stage APK and signature
    A-->>PC: Show verified digest
    PC->>A: Approve publication
    A->>OTA: Publish APK and manifest
    S->>OTA: Check version
    OTA-->>S: Version, size and hash
    alt New build available
        S->>OTA: Request APK
        OTA-->>S: Signed APK
        S->>S: Verify APK
        alt Install approved
            S->>S: Android installs
            S->>A: Report build on resume
        else Later
            Note over S: Keep working
        end
    else Current build
        Note over S: No installation
    end
```

### Release checklist

1. Build `com.sungsan.thaiscannerv1.nextgen` with a higher Android version code, the existing APK signer and the private HTTPS trust settings. Run unit tests and lint. Check that the APK contains no database credentials.
2. Run the configured `Stage-Release.ps1` on the paired workstation. It verifies the APK and signs the build number, byte count and SHA-256 with the Windows operator key. Upload the APK and detached signature to the restricted staging folder.
3. Open **OTA updates → Review update**. Confirm the regular channel, build, file size and full digest against the local APK. Enter the action code to publish. Staging alone leaves the live version unchanged.
4. Verify the manifest and download the advertised APK over HTTPS. Compare its SHA-256 with the staged file. Verify the install shortcut serves the same build.
5. On an enrolled scanner, approve Android installation, reopen Workbench and compare **Options → Update status** with the dashboard’s latest check-in. A published version and an installed version are separate facts.

**Release recovery.** The service rejects equal or lower builds. A scanner can remember a higher required version across failed downloads. To reverse a bad release, rebuild the known-good source with a higher version code and the same Android signer. Test it, then publish through the normal process.

## 5. Idle updates in build 7

**Candidate behavior.** Build 6 can show a blocking check on resume. Build 7 moves regular NextGen automatic checks to the focused Workbench. The 60 seconds measure inactivity before the check starts. Network and APK verification can add time before the install controls appear.

```mermaid
flowchart TD
    A{"On Workbench<br/>with focus?"}
    A -->|No| C["Protect current task<br/>No automatic check"]
    A -->|Yes| D{"Later selected?"}
    D -->|Yes| E["Defer for this session"]
    D -->|No| F["Wait 60 idle seconds"]
    F -->|Input| F
    F -->|Idle| G["Check feed silently"]
    G --> H{"Still idle and<br/>update available?"}
    H -->|No| J["Keep current screen"]
    H -->|Yes| I["Show update page"]
    I -->|Later| E
    I -->|Install| K["Android requests<br/>confirmation"]
    classDef main fill:#103964,color:#fff,stroke:#103964
    class I main
```

| Situation | Expected behavior in regular build 7 |
| --- | --- |
| Operator scans, reviews a lot or pauses before Save | No automatic update page, even after 60 seconds or after returning to a restored workflow. |
| Operator taps Workbench, presses a key or leaves the screen | Start a fresh idle interval when Workbench is eligible again. |
| A response arrives after input or navigation | Recheck eligibility before showing anything. Keep the current task visible. |
| Operator chooses Later | Return to Workbench. Automatic prompts resume after the app fully leaves the foreground and reopens. Rotation and internal navigation preserve the deferral. |
| Operator taps the update row in Options | Run the requested manual check immediately, including after Later. |
| Operator presses an enabled Packing Clear button | Ask for confirmation on both partial and complete requests. Yes resets the request. No or Back preserves the rows. |

**Test evidence.** All 60 Android unit tests passed. The isolated emulator logged an idle check 60.003 seconds after the last touch. A partial packing request survived the wait, the final label completed the request and the cancel paths preserved the rows. The emulator used a simulated higher release. The physical scanner last reported build 6.

## 6. Network and access

The paths below are relative to the private host at `https://<OTA_HOST>:8443`. Use the address covered by the configured certificate. The public repository contains example addresses. Keep actual addresses, keys, admin codes, QR tokens and database settings in the private deployment.

| Initiator | Destination | Protocol | Purpose |
| --- | --- | --- | --- |
| Release workstation | Restricted upload account | SFTP over SSH, TCP 22 | Stage APK and signature. |
| Approved admin PC | TokinAdmin | HTTPS, TCP 8443 | Dashboard, QR actions and publication. |
| BT-A500 | TokinAdmin | HTTPS, TCP 8443 | Redeem token and report build. |
| BT-A500 | TokinNextGenOTA | HTTPS, TCP 8443 | First install, release metadata and APK. |
| BT-A500 | SQL Server | jTDS JDBC, TCP 1433 | Check both databases, look up manufacturing data and save business records. |

The scanner rule accepts host addresses in the configured company IPv4 `/22`. It checks the source address only. It does not verify the device model or Wi-Fi name. Dashboard access has its own approved address list. The SQL client configuration does not explicitly require TLS. Verify SQL transport protection separately from the HTTPS service.

### HTTP interface

| Method | Path under the private host | Caller and purpose |
| --- | --- | --- |
| GET | `/admin/` and `/admin/api/state` | Dashboard and current state. The designated PC also has a limited status view. |
| GET / POST | `/admin/auth/challenge` and `/admin/auth/login` | Paired launcher requests a challenge and posts its signature. |
| POST | `/admin/auth/link` | Exchange a private link token for a session on an approved PC. |
| POST | `/admin/api/issue` and `/admin/api/revoke` | Authorized operator manages the active QR. |
| POST | `/admin/api/publish` | Approve a verified staged regular release. |
| POST | `/admin/device/redeem` and `/admin/device/report` | Scanner activation and authenticated check-in. |
| GET | `/nextgen/install/` and `/nextgen/install/Tokin-NextGen.apk` | First-install page and current regular APK. |
| GET | `/nextgen/regular/version.json` | Regular feed metadata. |
| GET | `/nextgen/regular/{build}/Tokin-NextGen.apk` | Specific regular release. Replace `{build}` with its numeric code. |
| GET | `/nextgen/health` and `/nextgen/version.json` | Restricted health and pilot endpoints. General scanner access does not include them. |

### Protected state

- **Operator workstation.** The WebView2 launcher checks the server certificate and signs a 60-second challenge with a Windows key. Approved private links also grant management sessions. Sessions last 30 minutes and bind to the client IP.
- **Dashboard.** Publish, issue and revoke require a valid session, origin and CSRF checks, and the action code. Five failures within 15 minutes trigger a temporary lockout. Keep the code separate from the link.
- **Windows host.** Machine-scope DPAPI protects the database profile and action-code verifier. Restrict file access to the service and administrators. The registry supports 256 devices and retains 250 events. Only a successful device test proves the profile works.
- **Certificate changes.** Coordinate server certificate replacement with the trust settings in deployed apps and the launcher. Test the transition while the old endpoint still works. A certificate mismatch can prevent devices from downloading the release that changes their trust settings.

## 7. Troubleshooting

| Symptom | First checks and safe response |
| --- | --- |
| APK download works but activation says data check failed | Confirm the SQL host resolves from the scanner and TCP 1433 is reachable. Verify both database names and login privately. Correct the profile, then issue a fresh QR. |
| QR rejected | Check expiry, replacement, prior use and the approved scanner subnet. A redeemed token is spent even if the later SQL check fails. |
| No update appears | Confirm regular versus pilot, compare the installed build with the regular manifest, then check Wi-Fi and certificate trust. For build 7, check Later and Workbench inactivity. Use Options for a manual check. |
| Android blocks installation | Verify the APK source, package name and signer. Inspect the Android install permission for the app initiating installation. The OTA Test permission is separate. |
| Dashboard still shows an old build | Reopen Workbench and check the device’s own version. Compare the last-seen timestamp and device identity. Enrollment and reporting can fail separately from installation. |
| Scanner is silent | Check window focus, open dialogs, the active input and completion state. A completed request blocks further reads. Test a valid label in a ready field. |
| Packing Save timed out | Preserve the request and carton references. Verify the destination records before retrying. Existing records may be deleted separately from insertion of their replacements. |
| Install shortcut returns 503 | Check that the feed has a verified regular APK at build 5 or newer. A version-only baseline cannot support first installation. |

## 8. Source map

The [dashboard source snapshot](https://github.com/akwaa2545-gif/NextgentVersion-Control/commit/639ca029cf65f5dfdc63057b04fbe5d030c8f539) uses example deployment settings. The Android implementation lives in the separate scanner project.

| Area | Implementation |
| --- | --- |
| Android workbench and trigger | `MainActivity.kt`, `WorkbenchUi.kt`, `ScannerActivity.kt`, `KeyenceScanner.kt` under `app/src/main` |
| Business workflows | `ProductCountActivity.kt`, `FG_Picking.kt`, `PackingActivity.kt`, `Confirm_Label_Activity.kt` |
| Local and remote data | `DBHelper.kt`, `DbConfig.kt`, `SQLServer.kt` |
| Activation and encrypted profile | `NextGenApplication.kt`, `ActivationClient.kt`, `Activation.kt`, `DbVault.kt`, `DbEnvelope.kt` under `app/src/nextgen` |
| Android OTA | `WorkbenchUpdate.kt`, `WorkbenchIdle.kt` (build 7), `UpdatePolicy.kt`, `UpdateSource.kt`, `ReleaseStore.kt` |
| Dashboard and launcher | `ui/app.js`, `client/Dashboard.cs`, `client/Transport.cs`, `client/PrivateLink.cs` |
| Access, activation and publishing | `server/Host.cs`, `server/Access.cs`, `server/Core.cs`, `server/ReleaseStore.cs`, `server/ScannerNetwork.cs` |
| Distribution and operator tools | `network/Delivery.cs`, `network/Published.cs`, `tools/Stage-Release.ps1`, `tools/Set-Profile.ps1` |
