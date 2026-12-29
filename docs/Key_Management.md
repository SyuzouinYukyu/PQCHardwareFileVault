# 鍵管理

[形式仕様](Container_Format_v1.md) に固定長・順序・用途番号を定義します。Vault ごとに乱数 ID、独立した認証器入力、salt、回復秘密値、独立した2種類の PQC 鍵を生成します。公開鍵から得られる情報や GUI の成功表示による鍵の代用はありません。

## 通常処理

Windows Hello と Titan のアサーションを順に検証します。各 PRF 結果 H と T は32 byte です。H || T を HKDF-SHA-512 に入力し、Vault ID と用途の違いで独立した2個の KEK を得ます。GCM による保護を解除した KEM シード64 byte、暗号化時のみ DSA シード32 byte から秘密鍵を復元し、対応する公開鍵を照合します。登録時にもこの照合を行います。

初回セットアップはキットの排他保存と読み戻し、回復用鍵の復元、プロファイルのステージング読み戻し、正式確定、再照合の順です。完了表示前に中断した場合は結果を利用せず新しい Vault を作成してください。作成済みの外部クレデンシャルやキットは自動削除されません。

## 回復

回復秘密値 R は乱数32 byte。別 salt と用途3で KEM シードだけを保護します。回復用の UnlockedKeys に署名鍵はありません。ローカルプロファイルなしでキットの Vault ID、公開鍵ハッシュ、プロファイルハッシュをコンテナと比較し、署名成功後に回復鍵を使用します。

## ライフサイクル

認証はバッチ限定です。新規バッチは再度認証します。キャンセル、ロック・切断通知、終了要求ではキャンセルを要求し、次のチェック地点で終了します。同期 I/O やネイティブ API の完了までは破棄が遅れる場合があります。取得済み鍵は Dispose、秘密配列と平文バッファは可能な範囲で ZeroMemory を使います。GC による複製、文字列、OS・暗号ライブラリ内部メモリ、ページファイルの完全消去は保証できません。

暗号実装は .NET 10 System.Security.Cryptography と Windows の対応実装を使用します。参照規格は [FIPS 203](https://csrc.nist.gov/pubs/fips/203/final)、[FIPS 204](https://csrc.nist.gov/pubs/fips/204/final)、[SP 800-38D](https://csrc.nist.gov/pubs/sp/800/38/d/final)、[RFC 5869](https://www.rfc-editor.org/rfc/rfc5869)、[.NET 10 ライブラリ](https://learn.microsoft.com/dotnet/core/whats-new/dotnet-10/libraries) です。認証器の ES256 は WebAuthn のアサーション用です。PQC 暗号の代替には使用しません。
