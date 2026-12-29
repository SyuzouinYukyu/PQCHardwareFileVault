# PQHV バイナリ形式 v1

数値は符号なし little endian。単位は byte。配列は生バイト、引用符内は ASCII、暗黙の長さ・終端・パディングなし。連結は記載順。固定値不一致、未知形式・版・suite、範囲外、余剰、欠落は拒否。全長と添字は checked 64 bit。上限 L=2^40、C=4194304、N=ceil(L/C)（空なら0）。以下の L は実平文長。

## ヘッダー（固定8442）

|offset|幅|内容|
|---:|---:|---|
|0|8|ATRDPQHV|
|8|2|1|
|10|2|1 (ML-KEM-1024 / ML-DSA-87 / AES-256-GCM / HKDF-SHA-512)|
|12|4|8442|
|16|16|Vault ID|
|32|16|File ID（毎回乱数）|
|48|6770|プロファイル全体。Vault ID一致必須|
|6818|1568|ML-KEM ciphertext|
|8386|32|ファイル salt|
|8418|4|nonce 乱数部|
|8422|4|C|
|8426|8|L|
|8434|8|N|

## プロファイルとキット

P = "PQHVPR01" (8) || Vault ID (16) || normal salt (32) || recovery salt (32) || Hello (1123) || Titan (1123) || KEM公開鍵 (1568) || DSA公開鍵 (2592)。計6494。
各認証器は方式1 byte（Hello=1 / Titan=2、双方 Windows WebAuthn PRF、未変換入力、RP は Hardware_Compatibility.md 固定）、PRF入力32、ID長2 (1..1024)、ID右ゼロ埋め1024、ES256公開座標X,Y各32（big endian）。
P の後に通常KEM、通常DSA、回復KEMの順で wrap（92、60、92）。末尾に直前6738 byte の SHA-256。wrap は nonce12 || AES-GCM暗号文（seed 64/32/64）|| tag16。nonce は各乱数。AAD は SHA-512(P) || 用途1 byte。
キット154 byte = "PQHVRC01" (8) || 版1 (2) || Vault ID16 || R32 || SHA-256(DSA公開鍵)32 || SHA-256(6770 byteプロファイル)32 || 先頭122 byteのSHA-256。チェックサムは真正性保証を持たない。

## KDF

すべて HKDF-SHA-512 出力32。info 共通先頭は "ATRDPQHV/v1/" || Vault ID16 || 用途1 byte。
wrap 用途1,2 は IKM=H32 || T32 と normal salt、用途3は R32 と recovery salt。ファイルは用途4で共有秘密32 とファイル salt、info に File ID16 を追記。レコードは IKM=ファイル鍵32、同じファイル salt、用途=種別、info に File ID16 || index8 を追記。

## レコードと署名

各レコードは prefix（種別1 || index8 || 平文長4）|| 同長暗号文 || tag16。AAD=SHA-512(ヘッダー8442) || prefix。nonce=乱数部4 || index8。
1. 種別11、index 0、長さ1024。ファイル名 UTF-8 (厳格、BOM無し) のバイト数2、名前1..1022、残りゼロ。Windows単一名255 UTF-16単位まで。
2. 種別12、index 1..N。順番固定、長さ min(C, L-(index-1)*C)。
3. 種別13、index N+1、長さ80。L8 || N8 || SHA-512(平文全体)64。
4. ML-DSA-87 署名4627（context 空）直後に EOF。メッセージは "ATRDPQHV/v1/sign/" || SHA-512(先頭から最終tagまでの正確なバイト列)。アプリケーション定義のダイジェスト署名であり HashML-DSA とは区別する。

総長 = 8442 + 1024 + L + 80 + 29*(N+2) + 4627。外部信頼基準との一致と署名検証を済ませてから鍵解除。復号時にも同じハンドルで再ハッシュする。
