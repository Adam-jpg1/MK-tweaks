# MK Fortnite Optimizer

Windows 10/11 x64 · .NET 10 WPF · MK Discord

Members run one EXE as their ordinary Windows account. No installer, administrator prompt or separate .NET runtime is required. **Configure your own license service and Discord invite before distributing a build.** The unconfigured build lets you inspect activation and recovery. It refuses activation.

## Send a Windows playtest to a friend

On GitHub open Actions → Windows build → a successful run → Artifacts → **MK-Tweaks-Playtest**. Extract the GitHub ZIP once. Share just **MK-Tweaks-Playtest.exe** for Windows 10/11 x64. This standalone Debug build needs no scripts, Node.js, administrator privileges or license server. Anyone with it can use it. Keep it within your test group. The Release build still requires activation.

Changes persist. Use Undo All before finishing and skip permanent cleanup.

### Windows security warnings

The GitHub build is unsigned. Compare its SHA-256 with the Windows workflow summary using PowerShell in the extracted folder.

```powershell
Get-FileHash .\MK-Tweaks-Playtest.exe -Algorithm SHA256
Get-AuthenticodeSignature .\MK-Tweaks-Playtest.exe
```

A matching hash confirms the file matches the build. It does not establish safety. If Windows blocks the file, leave protections enabled and record the exact warning. For a Defender detection, check Windows Security → Virus & threat protection → Protection history. Keep the file quarantined during investigation. The publisher can submit a suspected false positive to [Microsoft](https://www.microsoft.com/en-us/wdsi/filesubmission). For a managed PC contact the administrator.

For distribution, sign the final published EXE with a trusted Authenticode code-signing certificate or Microsoft Artifact Signing. Use a timestamp, verify the signature, and share the hash of the signed file. This is separate from MK license token signing. New signed apps may still receive SmartScreen reputation warnings.

## Quick in-game test on your own Windows PC

1. Install [Node.js 24 LTS](https://nodejs.org/en/download) and the [.NET 10 x64 SDK](https://dotnet.microsoft.com/download/dotnet/10). Close any other copy of Tweaks.
2. Download the [source ZIP](https://github.com/Adam-jpg1/MK-tweaks/archive/refs/heads/main.zip), extract all files, then double-click Playtest.cmd. Allow time for the first build.
3. Leave the terminal open. Copy its fresh MK key into Tweaks and select Activate. This runs a temporary Debug build with a local-only signing service, real signature checks and a separate token. It does not deploy a Worker or require a Discord invite.
4. Record a baseline in Fortnite. Exit the game, apply one setting, and repeat the same scene. Boost requires a running game. Changes affect your real Windows account and persist after closing. Skip cleanup. Use Undo All to restore reversible settings.
5. Close Tweaks to stop the local service. Reopen Playtest.cmd for a new key next time. Do not distribute this development setup. Follow the steps below for a production release.

## 1. Prepare the server

You need a Cloudflare account with Workers and D1 enabled, a GitHub account, [Node.js 24 LTS](https://nodejs.org/), [Git](https://git-scm.com/) and the [.NET 10 x64 SDK](https://dotnet.microsoft.com/download/dotnet/10). Install those on your build PC, then open a fresh PowerShell window. For the first checkout run

```powershell
git clone https://github.com/Adam-jpg1/MK-tweaks.git
cd MK-tweaks
cd server
npx.cmd wrangler@4 login
npx.cmd wrangler@4 d1 create mk-licenses
```

Approve the browser login. If prompted to update the configuration automatically, decline and edit it yourself. Copy the returned database UUID into the empty database_id quotes in server/wrangler.toml. Keep the binding named DB. If the CLI rejects an empty ID before creation, run the login and create commands from the repository root, then return to server.

```powershell
npx.cmd wrangler@4 d1 execute mk-licenses --remote --file schema.sql
node setup.mjs
```

Confirm creation of the table. Save the **public** key printed by setup. The script writes two secret lines to mk-secrets.key in your Windows home folder and refuses to overwrite the file. Store an encrypted backup. Never share the file, put it in Git, or paste either line into the desktop app. Losing or changing the signing key can invalidate existing licenses.

```powershell
notepad "$HOME\mk-secrets.key"
npx.cmd wrangler@4 secret put SIGNING_KEY
npx.cmd wrangler@4 secret put ADMIN_TOKEN
npx.cmd wrangler@4 deploy
```

Run each command separately. Paste line 1 at the SIGNING_KEY prompt and line 2 at the ADMIN_TOKEN prompt. Allow Wrangler to create the Worker if prompted. Choose a workers.dev subdomain if requested. Copy the HTTPS URL printed after deployment. Cloudflare free tier quotas and rate limits apply. The included Worker allows ten activation/check requests per IP per minute per Cloudflare location. Members sharing a public IP may need to wait.

## 2. Connect the desktop app

From server, run `cd ..` and open App/AppConfig.cs with a text editor. Fill the three strings inside the quotes.

| Constant | Value |
| --- | --- |
| DiscordInviteUrl | Your permanent HTTPS Discord invite |
| LicenseServerUrl | Your deployed HTTPS workers.dev origin without /activate |
| LicensePublicKey | The single base64 public key line from setup, excluding the label |

Only these public values belong in the app. Rebuild after changing them.

## 3. Test and publish

From the repository root in PowerShell run

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

This runs Worker tests with in-memory SQLite and a fresh WebCrypto signature, runs the C# fake-machine suite (including verification of that signature), and publishes the compressed self-contained Windows x64 executable to **out/MKFortniteOptimizer.exe**. Only this EXE needs distributing. The runtime unpacks native libraries on first launch. Keep free space in Temp.

Alternatively commit App/AppConfig.cs and push to main. In GitHub, open Actions → Windows build → the latest green run → Artifacts → MKFortniteOptimizer. Extract the ZIP. The workflow also checks that the published window opens on a Windows runner. That runner already has developer tools installed.

## 4. Issue keys

In PowerShell, from the repository root, set the deployed URL in the following commands. The second command loads line 2 privately. Close the terminal after administration.

```powershell
cd server
$env:MK_URL = 'https://YOUR-WORKER.YOUR-SUBDOMAIN.workers.dev'
$env:MK_ADMIN = (Get-Content "$HOME\mk-secrets.key")[1]
node admin.mjs generate 10
node admin.mjs list
```

The CLI prints each new key once and writes a timestamped CSV in the current directory. Keep it private and give each member one key privately. The database stores key hashes, hashed PC identifiers, creation time and revocation state. It cannot recover lost plaintext keys. Use the full 64-character hash from the CSV or list output for these commands.

```powershell
node admin.mjs reset HASH
node admin.mjs revoke HASH
```

Reset clears the PC binding so the next activation can claim the key. Revocation is permanent, including after reset. Reinstalling the app on the same Windows installation preserves eligibility. A fresh Windows installation can change MachineGuid and require a reset. Online launch checks enforce revocation. Offline use accepts a locally verified P-256 signature bound to the SHA-256 of MachineGuid. An offline machine cannot learn of a later revocation until it reconnects. MachineGuid is a Windows installation identifier, not proof of physical hardware.

## 5. Try it before sharing

1. Start the configured EXE on a clean x64 Windows PC without .NET installed. Check window resizing and keyboard navigation at 100%, 150% and 200% scaling. Activate a test key. Restart online and offline. Test the same key on a second PC and check that it is refused.
2. If detection fails, select Browse and choose FortniteClient-Win64-Shipping.exe under FortniteGame → Binaries → Win64. The app only checks the path. Presets are session-only checklists. System reports the drive's seek penalty as an SSD indicator. Virtual disks and storage arrays can report controller behavior.
3. Review each change. High Performance can drain a laptop battery faster. Some devices do not support this plan. Boost requests High only for a running Fortnite session. Access denial is respected. No game files, game memory, anti-cheat, security settings or services are changed. Results vary by PC.
4. Apply and undo reversible settings. Original values and types are stored in %APPDATA%\MKOptimizer\backup.json. Keep this file. If it is damaged, preserve both copies and restore a known good backup before retrying. If one setting fails, use Undo to retry restoration. From the activation screen choose **Restore changes without a key** for recovery. An ended process no longer has a priority to restore.
5. Cleanup is optional even with Apply All. It permanently removes eligible files older than seven days directly inside the standard user Temp directory. Custom Temp roots, folders, links, locked files and extraction subdirectories are skipped. Reported MB use logical file sizes. **Undo cannot recover deleted files.**
6. Test revoking a disposable key online and confirm recovery is accessible. Check the log for failures.

## 6. Share through GitHub Releases

Open the repository on GitHub, select Releases → Draft a new release, create a tag such as v1.0.0 at the tested commit, name the release and attach only MKFortniteOptimizer.exe. Include its SHA-256 hash from build.ps1 and release notes. Select Publish release and share the release link with your members. A private repository requires individual repository access for downloads. Never attach the CSV or secret file. Unsigned executables can trigger Windows SmartScreen warnings. Members should verify the source and checksum before opening. Code signing is recommended.

## Signing with an existing Windows publisher certificate

Install the Windows SDK Signing Tools and use a Developer PowerShell window with signtool.exe on PATH. Install your trusted RSA code-signing certificate in Current User → Personal following your provider's instructions. Keep its key on your signing device. Confirm the unsigned build hash first. From the project root run the commands below, using the actual path to the extracted EXE, the certificate thumbprint and the provider's RFC 3161 timestamp URL.

```powershell
Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Select-Object Subject, Thumbprint
.\sign.ps1 -Exe .\MK-Tweaks-Playtest.exe -Thumbprint 'YOUR_THUMBPRINT' -TimestampUrl 'https://YOUR_PROVIDER_TIMESTAMP_URL'
```

The script signs in place and reports the new hash after verification. Distribute the verified signed copy. For managed laptops ask the device administrator to review the signed app and publisher under their policy. Keep Smart App Control enabled.
