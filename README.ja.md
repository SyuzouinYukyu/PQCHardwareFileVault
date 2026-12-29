# PQC Hardware File Vault v1.0.1

**Hardware-backed Post-Quantum File Encryption & Decryption**

Intellect Archives · [Advanced Technology Research & Development Division (ATRDD)](https://atrdd.0523.jp/)

[English](README.md) · [Windows x64 版の配布ページ](https://github.com/SyuzouinYukyu/PQCHardwareFileVault/releases/tag/v1.0.1) · [セキュリティ方針](SECURITY.md)

オフライン保管用にファイルを一つずつ暗号化する Windows アプリです。通常利用では2つの認証器を必須とし、端末故障や紛失時には別媒体のキットで復号できるように設計しました。

**重要データの唯一の保管先にしないでください。原本と独立したバックアップを保持してください。回復キットと対応する暗号文が揃うと、認証器なしで復号できます。**

## 仕組み

- 暗号化と通常復号では、バッチごとに Windows Hello と Google Titan Security Key v2 の両方が必要です。WebAuthn の PRF 出力を組み合わせて鍵を保護します。Hello は指紋、顔、PIN などを利用でき、アプリは方式を区別できません。
- ML-KEM-1024 でファイルごとに秘密を共有し、HKDF-SHA-512 で鍵を導出します。4 MiB 単位で AES-256-GCM を使用し、ML-DSA-87 による署名と SHA-512 による完全性を検証します。複数ファイルは順次処理し、同名の出力は上書きせずスキップします。
- 緊急回復は対応キットで復号だけを行う独立経路です。元のプロファイルや両認証器は不要です。署名やキットの再発行はできません。

## 必要な環境と導入

Windows 11 x64、WebAuthn API 9 以上、.NET 10 の対象暗号演算に対応する OS、ローカル Windows Hello、PIN と PRF に対応する USB 接続の Titan v2 が1台必要です。[対応機種と制約](docs/Hardware_Compatibility.md)を確認してください。出力は本人専用の非同期・非共有ローカル NTFS、キットは別の物理ディスクの NTFS または exFAT に保存します。

書き込み可能な信頼できる空フォルダに[配布 ZIP](https://github.com/SyuzouinYukyu/PQCHardwareFileVault/releases/download/v1.0.1/PQC_Hardware_File_Vault_v1.0.1.zip) と [SHA-256 ファイル](https://github.com/SyuzouinYukyu/PQCHardwareFileVault/releases/download/v1.0.1/PQC_Hardware_File_Vault_v1.0.1.zip.sha256)を保存し、その場所で以下を実行します。[配布ページ](https://github.com/SyuzouinYukyu/PQCHardwareFileVault/releases/tag/v1.0.1)の値とも照合し、エラーや不一致があれば起動を中止してください。配布元自体が侵害された場合、チェックサムだけでは発行者を確認できません。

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

展開した `PQC_Hardware_File_Vault_v1.0.1.exe` を標準ユーザーで起動します。.NET 同梱、Authenticode 未署名です。初回起動で隣に INI が生成されます。v1.0.0 のプロファイルや設定を引き続き利用でき、再登録は不要です。別製品の PQC File Vault と PoC の形式は非対応です。

## 基本操作

1. 「診断」で「読み取り専用診断」「.NET 暗号実演算」を確認します。登録は行われません。最初は合成ファイルを使ってください。
2. 新規の場合は「Vault 管理」→「Vault 新規作成」で Windows の案内に従います。別の物理ディスクにキットを保存し、安全な複製も暗号文と離してオフラインで保管します。作成後に Vault ID を選択します。
3. 「暗号化」にファイルをドロップし、出力先を指定して開始します。両方の認証後、ランダム名の `.pqhv` が生成されます。件数とログを確認します。
4. 別の空フォルダに「通常復号」し、元のファイル名とハッシュを確認します。「緊急回復」では明示的に対応キットを選択します。[回復と中断時の手順](docs/Recovery_Guide.md)を参照してください。
5. Ctrl ＋ プラス／マイナスで9〜17 ptに変更できます。INI には出力先や選択 ID が残るため、ローカルプロファイルとともに保護してください。

## 注意事項と実績

実行中のメモリや復号後のファイルは保護対象外です。中断時に一時平文が残る場合があります。OS 侵害、ファイル長などのメタデータ露出にも注意してください。WebAuthn には古典暗号も使われ、製品全体があらゆる量子攻撃に耐える保証はありません。FIPS 認証や第三者認証の取得を表明するものではありません。

2026年12月29日の [v1.0.0 実機受入試験](docs/Acceptance.md)は全7工程合格です。最大5 GiB、回復15/15、大容量・一括24/24が一致しました。初回の INI 保存不整合は原因未特定で、再検証に合格しました。[v1.0.1 の自動検証](docs/Verification.md)では実機受入を再実施していません。別 PC 回復、Hello 単独欠落、独立第三者監査は未実施です。

## ソースからのビルド

Windows x64、PowerShell 7、.NET SDK 10.0.405、ランタイムパック 10.0.16 を使用します。NuGet の復元・監査には接続が必要です。

~~~powershell
Set-Location Source
.\Build.ps1 -Gui -Publish
~~~

18 GiB を超える空き容量があれば `-Large` で5 GiB 試験を追加できます。発行先は新しい `publish-*` フォルダ、テストは `Source/tests` にあります。[構成](docs/Architecture.md)・[形式](docs/Container_Format_v1.md)・[鍵管理](docs/Key_Management.md)・[脅威モデル](docs/Threat_Model.md)・[第三者表示](docs/Notices.md)も参照してください。製品自体のライセンスは未指定です。
