# Windows hardware acceptance · Windows 実機受入結果

**v1.0.0 only · 2026-12-29** — The following figures summarize the seven-stage acceptance test reported by the project. Timing depends on the system and operator. No new hardware acceptance run was performed for [v1.0.1](Verification.md).

全7工程で確認した項目を以下にまとめます。実測値は旧版固有の結果であり、新版の性能保証ではありません。

| Check | 試験項目 | v1.0.0 |
|---|---|---|
| Read-only diagnostics | 読み取り専用環境診断 | PASS |
| .NET PQC operations | .NET 耐量子暗号実演算 | PASS |
| Enrollment and both factors | Vault 作成・二重認証 | PASS |
| Encryption and normal decryption | 暗号化・通常復号 | PASS |
| Decryption after Windows restart | Windows 再起動後の復号 | PASS |
| Independent recovery | 独立緊急回復 | PASS |
| Reject modified data | 改竄データ拒否 | PASS |
| Reject truncated data | 切断データ拒否 | PASS |
| Reject wrong recovery key | 誤回復キー拒否 | PASS |
| 5 GiB file | 5 GiB 大容量ファイル処理 | PASS |
| Multiple files | 複数ファイル一括処理 | PASS |
| Deny access without Titan | Titan 欠落時のアクセス拒否 | PASS |
| GUI and INI persistence | GUI・INI 設定永続化 | PASS on retest（再検証） |

| Measurement · 実測項目 | v1.0.0 |
|---|---:|
| Recovery integrity · 緊急回復完全性 | 15/15 |
| Invalid cases rejected · 異常系拒否 | 5/5 |
| Protected files unchanged afterwards · 保護ファイル非改変 | 9/9 |
| Large / batch integrity · 大容量・一括処理完全性 | 24/24 |
| Largest file demonstrated · 最大実証サイズ | 5 GiB |
| Batch total · 一括処理総容量 | 5,372,903,426 bytes |
| Encryption · 暗号化 | 31.40 s |
| Normal decryption · 通常復号 | 42.80 s |
| Size increase · 暗号化容量増加率 | 0.00175196% |
| Denial without Titan · Titan 欠落時の拒否 | 70.37 s |
| Data mismatches · データ不一致 | 0 |
| Decrypted outputs left in designated destination after negative tests · 異常系後の指定先の復号出力 | 0 |

The initial INI save discrepancy remains unexplained. Recovery on another PC, loss of Hello alone and an independent third-party security audit have not been performed.

初回の INI 保存不整合は原因未特定です。再検証で合格しました。別 PC での緊急回復、Windows Hello 側のみの欠落試験、独立第三者セキュリティ監査は未実施です。
