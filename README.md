# PQC Hardware File Vault v1.0.1

**Hardware-backed Post-Quantum File Encryption & Decryption**

Intellect Archives · [Advanced Technology Research & Development Division (ATRDD)](https://atrdd.0523.jp/)

[日本語](README.ja.md) · [Download for Windows x64](https://github.com/SyuzouinYukyu/PQCHardwareFileVault/releases/tag/v1.0.1) · [Security](SECURITY.md)

This Windows desktop application encrypts individual files for offline storage. The goal is to require two local authenticators for routine use while keeping a separate route to recover files after loss of a device. The interface is in Japanese.

**Keep your originals and independent backups. Anyone with the recovery kit and matching encrypted files can decrypt them.** Store the kit separately.

## How it works

- Normal encryption and decryption require **both Windows Hello and a Google Titan Security Key v2** for each batch. Verified WebAuthn PRF outputs protect the vault keys. Hello can use a PIN, face or fingerprint. The app cannot distinguish them.
- ML-KEM-1024 establishes a per-file secret. HKDF-SHA-512 derives keys. AES-256-GCM protects 4 MiB chunks. ML-DSA-87 signs the container digest and SHA-512 checks the restored content. Files are processed in sequence, without overwriting existing outputs.
- Emergency recovery uses the matching kit without the original profile or either authenticator. It only decrypts. It cannot create a signing key or replace a lost kit.

## Requirements and installation

Use Windows 11 x64 with WebAuthn API 9 or later, OS support for the .NET 10 cryptographic operations, local Windows Hello and one compatible USB Titan v2 with PIN and PRF support. Only the [listed models and capabilities](docs/Hardware_Compatibility.md) are accepted. Use private, non-synced local NTFS output and a separate physical NTFS or exFAT drive for the kit.

Download the [ZIP](https://github.com/SyuzouinYukyu/PQCHardwareFileVault/releases/download/v1.0.1/PQC_Hardware_File_Vault_v1.0.1.zip) and [external checksum](https://github.com/SyuzouinYukyu/PQCHardwareFileVault/releases/download/v1.0.1/PQC_Hardware_File_Vault_v1.0.1.zip.sha256) to an empty trusted writable folder. Run the following in PowerShell there. Stop on errors. Check the digest against the [release notes](https://github.com/SyuzouinYukyu/PQCHardwareFileVault/releases/tag/v1.0.1). Checksums detect changes but cannot establish publisher identity if the download source is compromised.

~~~powershell
$zip = 'PQC_Hardware_File_Vault_v1.0.1.zip'
$expected = ((Get-Content -LiteralPath "$zip.sha256" -Raw) -split '\s+')[0]
if ((Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash -ne $expected) { throw 'ZIP mismatch' }
Expand-Archive -LiteralPath $zip -DestinationPath .
Set-Location PQC_Hardware_File_Vault_v1.0.1
Get-Content SHA256SUMS.txt | ForEach-Object {
    $sum, $file = $_ -split '  ', 2
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash -ne $sum) { throw "Mismatch $file" }
}
~~~

Run `PQC_Hardware_File_Vault_v1.0.1.exe` as a standard user. The single file includes .NET and is unsigned. The first run creates an adjacent INI. Keep the folder private. Existing v1.0.0 users can retain their profile, authenticators and settings. Earlier PQC File Vault and proof-of-concept formats are unsupported.

## First use

1. On **診断**, run **読み取り専用診断** and **.NET 暗号実演算**. Neither enrolls a device. Start with disposable files.
2. For a new vault choose **Vault 管理 → Vault 新規作成**. Follow the Windows prompts, save the recovery kit on a separate physical drive and protect redundant offline copies away from the ciphertext. Select the vault ID. Never upload the kit.
3. Drop files onto **暗号化**, choose an output folder and start. Authenticate with both devices. Each output has a random name ending in `.pqhv`. Check counts and skipped files.
4. Try **通常復号** into a different empty folder. Compare the recovered names and hashes with the originals. **緊急回復** asks for the matching kit explicitly. See [recovery and interruption handling](docs/Recovery_Guide.md).
5. Ctrl plus/minus adjusts text from 9 to 17 pt. The INI may record paths and the selected vault ID. Protect it along with the local profile.

## Limits and evidence

Memory in use, a compromised OS and plaintext after decryption are outside the protection boundary. Temporary plaintext may survive interruption. File length and some vault metadata are visible. WebAuthn still uses classical cryptography. The use of post-quantum algorithms does not guarantee security against all quantum attacks. No FIPS or third-party certification is claimed.

The [v1.0.0 hardware acceptance run](docs/Acceptance.md) on 2026-12-29 passed all seven stages, including a 5 GiB file, 15/15 recovery checks and 24/24 large/batch checks. INI persistence passed on retest. The initial discrepancy remains unexplained. See [v1.0.1 verification](docs/Verification.md) for separate automated results. Hardware acceptance was not repeated. Recovery on a second PC, loss of Hello alone and an independent audit remain untested.

## Build and review

On Windows x64 use PowerShell 7, .NET SDK 10.0.405 and runtime packs 10.0.16. NuGet restore and audit require network access.

~~~powershell
Set-Location Source
.\Build.ps1 -Gui -Publish
~~~

Add `-Large` with more than 18 GiB free for the 5 GiB test. Find the EXE in a new `publish-*` folder. Tests under `Source/tests` use synthetic data and mock authentication. See [architecture](docs/Architecture.md), [format](docs/Container_Format_v1.md), [key management](docs/Key_Management.md), [threat model](docs/Threat_Model.md) and [notices](docs/Notices.md). No project-wide license is specified.
