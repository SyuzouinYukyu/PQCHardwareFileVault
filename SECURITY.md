# Security policy · セキュリティ方針

## Reporting

This policy covers **v1.0.1**, the current public release. Identify the exact version when reporting older behavior. No separate maintenance commitment is made for v1.0.0.

Use GitHub's **Security → Report a vulnerability** if available. Otherwise consult the [official site](https://atrdd.0523.jp/) for a private contact route. If none is available, request a private channel without describing the vulnerability. Do not put sensitive details in public issues. Provide a redacted error category, impact, version and steps using synthetic data. Never send real files, keys, PINs, recovery kits, profiles, vault or credential IDs, paths, diagnostic dumps or unredacted screenshots, even privately.

対象は公開版 **v1.0.1** です。GitHub の非公開報告機能が利用可能なら使用してください。利用できない場合は[公式サイト](https://atrdd.0523.jp/)で非公開の連絡方法を確認し、見つからなければ詳細を伏せて連絡経路のみを問い合わせてください。公開 Issue への機密情報の掲載は禁止です。報告は版、影響、匿名化したエラー分類、合成データでの再現手順に限ります。秘密値・実データ・パス・認証情報・未加工のログや画像は非公開でも送らないでください。

## Operational limits

- Keep originals and independent backups. Confirm a restore before relying on either path. Loss of both paths can permanently prevent recovery.
- Anyone with a matching recovery kit and ciphertext can decrypt without either authenticator. Keep redundant offline copies physically separate from ciphertext and the profile. A compromised kit cannot be revoked for existing ciphertext. Move to a new vault and re-encrypt if exposed.
- Use a trusted, private, non-synced local NTFS destination. Plaintext can remain in temporary staging after interruption. See [recovery guidance](docs/Recovery_Guide.md). Deletion does not guarantee physical erasure.
- Running memory, dumps, paging, plaintext after decryption and a compromised OS or account are outside the protection boundary. Protect the EXE, INI, runtime extraction directory and profile from modification. Logs, INI and container metadata may identify files or credentials. External records are needed to detect rollback.
- The application has no automatic update, service or direct HID path. OS dialogs and cloud synchronization are outside its control. The EXE is unsigned. Container signatures do not authenticate the publisher. No independent audit, FIPS validation or third-party certification is claimed. No system-wide quantum security guarantee is made.

原本と独立バックアップを残し、復号確認を行ってください。両経路を失うと復号できません。回復キットだけで対応する暗号文を復号できるため、暗号文・プロファイルと物理的に分離して保管してください。既存暗号文に対する回復権限は取り消せません。漏えい時は新規 Vault に移行し再暗号化してください。

本人専用の非共有・非同期 NTFS を使用します。中断時には一時平文が残ることがあります。[回復手順](docs/Recovery_Guide.md)に従ってください。メモリ、復号済み平文、侵害された OS やアカウントは保護対象外です。実行ファイルと展開先、INI、プロファイルの書換えを防止してください。ログや設定にも注意が必要です。[脅威モデル](docs/Threat_Model.md)に限界を記載しています。独立監査は未実施で、FIPS 認証や製品全体の耐量子性を保証しません。
