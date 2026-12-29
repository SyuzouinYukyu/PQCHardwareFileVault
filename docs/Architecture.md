# 構成と再ビルド

## 実行経路

Program.cs が日本語 WinForms の8画面を一つのフォームで切り替えます。操作開始時に入力一覧を固定し、バックグラウンドで処理します。再入は操作の無効化とローカルセッションの名前付き Mutex で防ぎます。進捗は原則125 ms 間隔。全体はファイル件数基準、速度は成功済み入力と現工程のデータ量を経過時間で割った概算です。署名の二重読取りや認証の待ち時間で変動します。

- Probe.cs が OS 暗号実装を実演算で判定します。WebAuthn.cs が PnP の候補確認、SDK x64 の呼出し、署名検証を担当します。
- Keys.cs が登録、鍵解除、信頼基準を管理します。Batch.cs は明示的な1バッチに限り復元済み鍵を保持し、認証失敗時は後続を取り消します。通常処理と回復を排他的に選択します。
- Container.cs が固定形式と逐次暗号を担当します。Storage.cs がパス、ACL、保存先、同一フォルダ下のステージング、Flush(true)、非上書きの移動を管理します。Settings.cs は非秘密設定のみを EXE の隣で一時ファイルから置換します。
- ログはメモリ内のみ。選択時だけ TXT/CSV またはクリップボードに出力し、既定でパスを除きます。詳細出力と INI の出力先はプライバシーに注意してください。

## 再ビルド

Windows x64、PowerShell 7、.NET SDK 10.0.405、Windows Desktop / Core runtime pack 10.0.16 を使用します。Source で以下を実行します。公式 NuGet の復元および監査には接続が必要です。

~~~powershell
.\Build.ps1 -Gui -Publish
~~~

18 GiB を超える空き容量がある場合は -Large を付けます。テストの作業先は Source\Run-<GUID>、再発行先は Source\publish-<GUID> です。既存 EXE を上書きしません。テストの終了コードと SKIP を確認します。シンボリックリンク作成権限がない場合は専用ケースを SKIP します。テスト用の PowerShell 呼出しとモックは製品に含まれません。
Gates\Layout.cpp は Windows SDK 10.0.26100.0 と x64 開発コマンドプロンプトで cl /nologo Layout.cpp として実測できます。Gates プロジェクトは暗号と WebAuthn の読み取り専用確認用です。Resources\Icon.ps1 は独自の編集可能な WPF ベクター描画原本です。再生成時は素材を上書きするため作業コピーで実行します。

Release、net10.0-windows、win-x64、SelfContained、Single-file、製品のデバッグシンボルなし。トリム・AOT・ReadyToRun 無効。実行時は Python・外部コマンド・別途導入した .NET が不要です。ネイティブライブラリは [Microsoft の単一ファイル仕様](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview) に従い Windows では通常 %TEMP%\.net 配下に展開されます。DOTNET_BUNDLE_EXTRACT_BASE_DIR 設定時はその場所を使います。信頼できる本人専用の場所が必要です。製品の復号ステージングとは別です。

## 文字サイズとヘッダー

メイン画面のヘッダーには盾の専用アイコンと PQC Hardware File Vault v1.0.1 を表示します。Advanced Technology Research & Development Division（ATRDD）は About に表示します。

Appearance.cs が ProcessCmdKey で Ctrl と主キー・テンキーのプラス、マイナスを処理します。Shift 併用とキーボード配列を考慮し、Alt 併用、通常入力、貼り付け等は既存処理へ渡します。設定の数値欄も Ctrl＋ホイールでは変更しません。文字サイズはポイント単位で指定し、見出しは Segoe UI Semibold で本文より5 pt大きく保ちます。所有フォントを最大9組まで再利用し、フォーム破棄時に解放します。画面の作り直しは行いません。DPI、表示文字列、文字サイズ、ウィンドウ寸法から各行と列の必要寸法を再計算します。小さなウィンドウではページ全体をスクロールできます。

INI の [Appearance] セクション内の FontSize を優先し、初期形式の [Window] Font も読み込みます。値なし・非数は10、下限9、上限17。変更は即時に画面へ反映し、UI スレッドの300 msタイマーで文字サイズのみを保存します。限界値への追加入力ではタイマーを起動しません。正常終了時は保留分と通常設定を一括保存します。書込みはロックで直列化し、対象外のキー・コメントを保持して同一ディレクトリで置換します。既存の UTF-8 設定を使用してください。認証画面、標準ファイル選択、システムのタイトルバー等は OS 管理です。
