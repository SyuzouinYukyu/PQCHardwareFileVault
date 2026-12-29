# 実機要件

Windows 11 x64、WebAuthn API 9 以上、下記の両認証器および OS の対応暗号実装が必要です。v1.0.0 の[実機受入結果](Acceptance.md)はすべての構成での動作を保証しません。

|属性|Windows Hello|Google Titan Security Key v2|
|---|---|---|
|RP ID|pqc-hardware-file-vault-hello.localhost|pqc-hardware-file-vault-titan.localhost|
|登録時 AAGUID|9ddd1817-af5a-4672-a2b9-3e3dd95000a9|42b4fb4a-2866-43b2-9bf7-6c6669c2e5d3|
|接続|platform / internal、常駐|cross-platform / USB、非常駐|
|要求|ローカル端末、UV|VID 18D1 / PID 9470 候補1台、UV、credProtect 3、hmac-secret|

本製品は上表の AAGUID と canonical ES256 COSE 鍵に限定します。登録では直接 attestation を要求し、初回アサーションで秘密鍵の所持を確認します。毎回保存済み ID、RP ID ハッシュ、UP と UV、BE と BS の無効、使用トランスポート、署名を検証します。challenge は毎回32 byte 乱数、origin は https:// と固定 RP ID の連結です。生成した clientDataJSON そのものを署名検証に使用し、OS から JSON が返る場合はバイト単位でも照合します。指紋・顔・PIN の区別は保証できません。生体データにはアクセスしません。

[Windows WebAuthn API](https://learn.microsoft.com/windows/win32/api/webauthn/) とインストール済み webauthn.h の API 9 に従い、登録と認証 options v9、応答はそれぞれ v8 と v6 を要求します。構造体のサイズとオフセットは Source/Gates/Layout.cpp で確認できます。各呼出しは120秒を指定し、取消 ID と125秒の取消要求を併用します。OS の処理で応答が遅れることがあります。

[WebAuthn Level 3](https://www.w3.org/TR/webauthn-3/#prf-extension) に従い両方とも未変換の入力を渡します。SDK ヘッダー555〜560行と955行の規則で Windows が SHA-256(UTF8("WebAuthn PRF") || 00 || input) に変換します。生 salt 用フラグは立てません。二重変換を避けます。実機上での変換結果の独立観測は行っていません。

Titan は登録・認証前に最大約60秒 PnP を再検出します。複数の FIDO HID は中断します。別の認証器、同期型パスキー、スマートフォン、クラウドを選択しないでください。必ず Windows の画面でキーの PIN を入力し、タッチしてください。アプリは PIN を取得せず、残り試行数や個別の操作を推定しません。認証エラー後の自動再試行はありません。OS が必要な拡張出力・接続情報・フラグを提供しない場合は停止します。権限昇格、直接 CTAP、ドライバ、サービスによる代替経路はありません。
