# Glossary: Japanese (ja)

Passenger's words in 日本語: how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**The file is `ja`**: .NET's chain takes ja-JP to it.

**Address:** none. Japanese software names no reader (never あなた); a sentence that must speak to the reader says what
to do (〜してください) or what Passenger will do. Sentences are polite (です/ます), as Microsoft's Japanese is; a clause
(its English begins in lower case and is said inside another message) ends in the plain form, with no 。.

**Sources:** Visual Studio's Japanese wherever Visual Studio shows the word every day (ソリューション, ブレークポイント,
ステップ オーバー, 呼び出し履歴, マイ コードのみ), Microsoft's Japanese terminology for general words (保存, 元に戻す,
設定); otherwise the word Japanese .NET developers write (デプロイ, リクエスト, コード補完).

**Titles** (a menu, an action, a button, a tab, a tool window, a dialog) take Visual Studio's form: a noun phrase naming
the act, its object first (ソリューションのビルド, デバッグの開始, ブレークポイントの切り替え, 宣言へ移動), or the short
form Visual Studio writes (開く, 閉じる, 保存, すべて保存, 元に戻す). A title never ends in 。.

**Katakana:** a loanword from -er, -or or -ar ends in ー, as Microsoft writes it since 2008 (フォルダー, エディター,
サーバー, ユーザー, パラメーター, ブラウザー, コンテナー); one from -ry or -ty does not (メモリ, リポジトリ, ライブラリ,
プロパティ, クエリ, ディレクトリ). インターフェイス, as Microsoft writes it. A compound of katakana words keeps a
half-width space between them, as Visual Studio does (ソリューション エクスプローラー, ツール ウィンドウ,
ステップ オーバー), but not before a kanji word (ローカル変数, 例外設定).

**Punctuation:** Visual Studio's: the full-width 、 and 。 in Japanese text, and the half-width colon, question mark,
exclamation mark and parentheses, a space after the colon and before an opening parenthesis (`エラー: {why}`,
`保存しますか?`, `既定 (推奨)`); never ：？！（）. A half-width space stands between Japanese and Latin letters, digits or an
`{argument}` (`{folder} を開く`, `Git リポジトリ`, `3 個のファイル`), none beside 、 and 。. Quotation marks around a name
are 「…」 (`「{name}」`), 『…』 inside them.

**Ellipsis:** an action title that asks more ends in the one character … (U+2026), exactly as in English (Passenger
takes it off by that character); never ... or ・・・.

**Plurals:** `other` alone (CLDR): Japanese has no plural forms. A plural may be written `{n, plural, other {# 個のファイル}}`,
but keep each exact case the English has (`=0 {ファイルが見つかりません}`), and a counter (個, 件, 行, 回) after `#`.

## Using this glossary

- A term here is the translation, wherever the English says it, in every file: the eleven languages each read one way.
  The English column is how Passenger says it; the note says what it is in Passenger where the word alone could mislead.
- **Keep** says `keep` for a word written exactly as in English (Latin letters, its own capitals).
- Names of products, programs, formats and code are never translated (README.md, "What stays as written"), and are not
  listed here.
- A term that is missing: choose it by the same sources and rules (Microsoft's terminology for Visual Studio first,
  then what the language's developers say), and add it under "Added while translating" at the end of this file, with
  the file and key where it first appears, in the change that first uses it, so every translation after uses it too.
- Plural forms, quotation marks and spacing follow the conventions above; a title (a menu, an action, a tool window, a
  button) follows the title style above, a sentence the sentence style.

## Terms (302)


### Solutions and projects

| English | 日本語 | Keep | Note |
|---|---|---|---|
| solution | ソリューション |  | a .sln or .slnx and the projects it lists |
| project | プロジェクト |  | a .csproj or other project file |
| solution folder | ソリューション フォルダー |  | a folder inside a solution |
| open folder | 開いているフォルダー |  | the folder the window has open |
| file | ファイル |  |  |
| folder | フォルダー |  |  |
| path | パス |  | a file's place on disk |
| item | 項目 |  | a file a project includes (新しい項目の追加, as Visual Studio's Add New Item) |
| reference | 参照 |  | a project's, package's or assembly's |
| target framework | ターゲット フレームワーク |  | net10.0 and the like |
| template | テンプレート |  | a project or item template |
| workload | ワークロード |  | a .NET workload (Android, iOS) |
| SDK | SDK | keep | the .NET SDK |
| runtime | ランタイム |  | the .NET runtime |

### Build and run

| English | 日本語 | Keep | Note |
|---|---|---|---|
| build | ビルド |  | noun; and the verb (Build Solution: ソリューションのビルド) |
| rebuild | リビルド |  | Rebuild Solution: ソリューションのリビルド |
| clean | クリーン |  | Clean Solution: ソリューションのクリーン |
| run | 実行 |  | the verb (実行する); the Run window takes the noun |
| run configuration | 実行構成 |  | what Run and Debug start |
| launch profile | 起動プロファイル |  | launchSettings.json's profiles |
| startup project | スタートアップ プロジェクト |  |  |
| build configuration | ビルド構成 |  | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | 発行 |  | Visual Studio's Publish |
| deploy | デプロイ |  | as Japanese developers say it, to a device or a host |
| output | 出力 |  | a build's or a program's |
| console | コンソール |  |  |
| terminal | ターミナル |  | also the Terminal window |
| process | プロセス |  | a running program's |
| program | プログラム |  |  |
| app | アプリ |  |  |
| environment variable | 環境変数 |  |  |
| device | デバイス |  | a phone, tablet or this machine |
| emulator | エミュレーター |  | Android's |
| simulator | シミュレーター |  | an iOS simulator |

### Debugging

| English | 日本語 | Keep | Note |
|---|---|---|---|
| debug | デバッグ |  | the verb (デバッグする); the Debug window |
| debugger | デバッガー |  |  |
| breakpoint | ブレークポイント |  |  |
| method breakpoint | メソッド ブレークポイント |  |  |
| data breakpoint | データ ブレークポイント |  | breaks when a value changes |
| condition | 条件 |  | a breakpoint's |
| tracepoint | トレースポイント |  | a breakpoint that logs a message |
| exception | 例外 |  |  |
| exception settings | 例外設定 |  |  |
| watch | ウォッチ |  | an expression watched while paused |
| evaluate expression | 式の評価 |  |  |
| expression | 式 |  |  |
| value | 値 |  |  |
| variable | 変数 |  |  |
| local variable | ローカル変数 |  | also the Locals: ローカル |
| call stack | 呼び出し履歴 |  | Visual Studio's word; the Frames |
| frame (stack) | フレーム |  | a stack frame |
| thread | スレッド |  |  |
| step over | ステップ オーバー |  |  |
| step into | ステップ イン |  |  |
| step out | ステップ アウト |  |  |
| smart step into | スマート ステップ イン |  | chooses which call to step into |
| run to cursor | カーソル位置まで実行 |  |  |
| set next statement | 次のステートメントの設定 |  |  |
| Just My Code | マイ コードのみ |  |  |
| attach to process | プロセスにアタッチ |  |  |
| detach | デタッチ |  |  |
| pause | 一時停止 |  | Pause Program |
| resume | 続行 |  | Resume Program: プログラムの続行 |
| stop | 停止 |  |  |
| restart | 再起動 |  |  |
| Hot Reload | ホット リロード |  | Microsoft's Japanese name for it |
| Step Back | ステップ バック |  | goes back to a recorded moment |
| Step Forward | ステップ フォワード |  |  |
| Record Calls | 呼び出しの記録 |  | turns step back debugging's recording on |
| step back debugging | ステップ バック デバッグ |  | the feature's name; never 履歴デバッグ (historical debugging) |
| decompile | 逆コンパイル |  |  |
| Compiled Code | コンパイル済みコード |  | tool window: IL and decompiled C# |
| module | モジュール |  | a loaded assembly (Modules) |
| symbol | シンボル |  | a code symbol; debug symbols |
| Live Visual Tree | ライブ ビジュアル ツリー |  | tool window: a running app's elements |
| Select Element | 要素の選択 |  | picks an element in the running app |
| inspector | インスペクター |  | Passenger's part inside a running app |

### Code

| English | 日本語 | Keep | Note |
|---|---|---|---|
| code | コード |  |  |
| refactor | リファクタリング |  | Refactor This…: リファクタリング… |
| rename | 名前の変更 |  |  |
| extract method | メソッドの抽出 |  |  |
| inline | インライン化 |  |  |
| change signature | シグネチャの変更 |  |  |
| safe delete | 安全な削除 |  |  |
| move | 移動 |  | Move… (a type, a file) |
| pull members up / push members down | メンバーのプル アップ / メンバーのプッシュ ダウン |  |  |
| optimize imports | インポートの最適化 |  | removes and sorts the usings |
| code cleanup | コードのクリーンアップ |  |  |
| reformat code | コードの再フォーマット |  |  |
| fixes and refactorings | 修正とリファクタリング |  | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | 電球 |  | the gutter's mark of fixes; SettingsWords, MarkFixesLabel |
| completion | コード補完 |  | the code completion list; an item in it is a 候補 |
| parameter info | パラメーター ヒント |  |  |
| go to declaration | 宣言へ移動 |  |  |
| find usages | 使用箇所の検索 |  |  |
| usage | 使用箇所 |  |  |
| hierarchy | 階層 |  | Call Hierarchy: 呼び出し階層, Type Hierarchy: 型階層 |
| declaration | 宣言 |  |  |
| definition | 定義 |  |  |
| implementation | 実装 |  |  |
| namespace | 名前空間 |  |  |
| type | 型 |  | a code type (class, struct) |
| class | クラス |  |  |
| interface | インターフェイス |  |  |
| struct | 構造体 |  |  |
| enum | 列挙型 |  |  |
| member | メンバー |  |  |
| method | メソッド |  |  |
| function | 関数 |  |  |
| property | プロパティ |  |  |
| field | フィールド |  |  |
| event | イベント |  |  |
| parameter | パラメーター |  |  |
| argument | 引数 |  |  |
| attribute | 属性 |  | a C# attribute; an XML attribute is the language's own word for one |
| keyword | キーワード |  |  |
| statement | ステートメント |  |  |
| generated code | 生成されたコード |  |  |
| source generator | ソース ジェネレーター |  |  |
| analyzer | アナライザー |  |  |
| language server | 言語サーバー |  |  |
| error | エラー |  |  |
| warning | 警告 |  |  |
| Problems | 問題 |  | tool window |
| solution-wide analysis | ソリューション全体の解析 |  |  |
| code clones | コード クローン |  | Find Code Clones |
| Dependency Map | 依存関係マップ |  | tool window |

### The editor

| English | 日本語 | Keep | Note |
|---|---|---|---|
| editor | エディター |  |  |
| tab | タブ |  | an editor's tab |
| split | 分割; 分割の解除 |  | Split Right, Unsplit |
| caret | キャレット |  | the text cursor |
| selection | 選択範囲 |  |  |
| line | 行 |  | a line of text |
| column | 列 |  | a column of text or of a table |
| line break | 改行 |  |  |
| indent | インデント |  | indentation |
| whitespace | 空白 |  | Show Whitespaces |
| soft wrap | ソフト折り返し |  |  |
| collapse, expand | 折りたたむ, 展開する |  | folding |
| bookmark | ブックマーク |  |  |
| gutter | ガター |  | the editor's margin of marks |
| encoding | エンコード |  | a file's |
| undo, redo | 元に戻す, やり直し |  |  |
| copy, paste, cut | コピー, 貼り付け, 切り取り |  |  |
| save, save all | 保存, すべて保存 |  |  |
| open, close | 開く, 閉じる |  |  |
| reload | 再読み込み |  |  |
| delete | 削除 |  | a file, a row: gone |
| remove | 削除 |  | from a list or a project, as Visual Studio says it; 除外 only where the English says exclude |
| add | 追加 |  |  |
| new | 新規 |  | New File: 新しいファイル, New Project: 新しいプロジェクト |
| duplicate | 複製 |  |  |
| comment | コメント |  | a code comment |
| find, replace | 検索, 置換 |  |  |
| find in files | ファイル内検索 |  | Visual Studio's Find in Files; Replace in Files: ファイル内置換 |
| find action | アクションの検索 |  |  |
| go to | 移動 |  | Go to File: ファイルへ移動, Go to Line: 行へ移動, Go to Symbol: シンボルへ移動 |
| navigate | ナビゲート |  | the menu |
| preview | プレビュー |  | XAML, Markdown, HTML preview |
| designer | デザイナー |  | View Designer |
| Toolbox | ツールボックス |  | tool window |
| control | コントロール |  | a UI control |
| element | 要素 |  | a XAML or UI element |
| binding | バインディング |  | a data binding |
| read-only | 読み取り専用 |  |  |

### The window

| English | 日本語 | Keep | Note |
|---|---|---|---|
| tool window | ツール ウィンドウ |  |  |
| Explorer | エクスプローラー |  | tool window: the folder's and solution's files |
| Structure | 構造 |  | tool window: the file's outline |
| stripe | サイド バー |  | the bars of tool window buttons down the window's sides |
| layout | レイアウト |  |  |
| dock, float, pin | ドッキング, フローティング, ピン留め |  |  |
| toolbar | ツール バー |  |  |
| title bar | タイトル バー |  |  |
| status bar | ステータス バー |  |  |
| menu | メニュー |  |  |
| context menu | コンテキスト メニュー |  |  |
| dialog | ダイアログ |  |  |
| window | ウィンドウ |  |  |
| action | アクション |  | an IDE command |
| shortcut | ショートカット |  | a key that runs an action |
| keymap | キーマップ |  |  |
| Welcome | ようこそ |  | the start page |
| recent | 最近使用した |  | Recent Files: 最近使用したファイル |
| What's New | 新機能 |  |  |
| update | 更新 |  | Passenger's own update |
| Restart to Update | 再起動して更新 |  |  |
| download | ダウンロード |  |  |
| install, uninstall | インストール, アンインストール |  |  |
| sign in | サインイン |  |  |
| password | パスワード |  |  |
| browser | ブラウザー |  |  |

### Settings and the look

| English | 日本語 | Keep | Note |
|---|---|---|---|
| Settings | 設定 |  | the dialog, and its pages |
| setting, option | 設定, オプション |  | a row of Settings |
| Apply, Cancel, OK | 適用, キャンセル, OK |  | a dialog's buttons |
| Appearance | 外観 |  | Settings page |
| theme | テーマ |  |  |
| dark, light | ダーク, ライト |  | a theme's variant |
| color scheme | 配色 |  | the code's colors |
| icon theme | アイコン テーマ |  |  |
| font, font size | フォント, フォント サイズ |  |  |
| display scale | 表示スケール |  |  |
| high contrast | ハイ コントラスト |  |  |
| language | 言語 |  | the language a person reads (Settings \| General \| Language) |
| programming language | 言語 |  | C#, XAML, GDScript |
| system | システム |  | as in "System follows your system's languages" |

### Trust and agents

| English | 日本語 | Keep | Note |
|---|---|---|---|
| trusted folder | 信頼済みフォルダー |  |  |
| trust | 信頼 |  | Trust Folder |
| untrusted | 信頼されていない |  |  |
| agent | エージェント |  | a coding agent connected over MCP |
| MCP server | MCP サーバー |  |  |
| tool | ツール |  | an agent's MCP tool |
| allow, deny | 許可, 拒否 |  | an agent's question |
| Local History | ローカル履歴 |  |  |
| change set | 変更セット |  | an entry of Local History |
| label | ラベル |  | Put Label |

### Git

| English | 日本語 | Keep | Note |
|---|---|---|---|
| repository | リポジトリ |  |  |
| commit | コミット |  | noun and verb |
| amend | コミットの修正 |  | change the last commit |
| push | プッシュ |  |  |
| pull | プル |  |  |
| fetch | フェッチ |  |  |
| branch | ブランチ |  |  |
| tag | タグ |  | a Git tag |
| remote | リモート |  |  |
| merge | マージ |  |  |
| rebase | リベース |  |  |
| cherry-pick | チェリーピック |  |  |
| stash, unstash | スタッシュ, スタッシュの適用 |  |  |
| stage, unstage | ステージ, ステージング解除 |  | Git's index |
| conflict | 競合 |  |  |
| resolve | 解決 |  |  |
| Accept Yours, Accept Theirs | 現在の変更を採用, 受信した変更を採用 |  | a conflict's sides: the branch checked out, the one coming in |
| working tree | 作業ツリー |  | the files checked out |
| worktree | ワークツリー |  | git worktree |
| diff | 差分 |  | Show Diff |
| compare | 比較 |  | Compare Files, Compare with Branch |
| revision | リビジョン |  |  |
| history | 履歴 |  | Show History, the log |
| roll back | ロールバック |  | Rollback Lines: put lines back as committed |
| revert | リバート |  | a commit undone by a new one; never 元に戻す, which is Undo |
| check out | チェックアウト |  |  |
| clone | クローン |  |  |
| annotate | 注釈 |  | Annotate with Git Blame |
| submodule | サブモジュール |  |  |
| detached HEAD | デタッチされた HEAD |  |  |
| signing | 署名 |  | Commit Signing |

### Packages and tests

| English | 日本語 | Keep | Note |
|---|---|---|---|
| package | パッケージ |  | a NuGet package |
| feed | フィード |  | a NuGet feed |
| version | バージョン |  |  |
| vulnerability | 脆弱性 |  |  |
| deprecated | 非推奨 |  |  |
| transitive | 推移的 |  | a package another brings in |
| restore | 復元 |  | NuGet's restore |
| user secrets | ユーザー シークレット |  | Manage User Secrets |
| development certificate | 開発証明書 |  | the HTTPS one |
| test | テスト |  |  |
| Unit Tests | 単体テスト |  | tool window |
| test session | テスト セッション |  |  |
| continuous testing | 継続的テスト |  |  |
| coverage | カバレッジ |  | Coverage window |
| passed, failed, skipped | 成功, 失敗, スキップ |  | a test's outcome |
| step definition | ステップ定義 |  | a Reqnroll binding |
| Step Library | ステップ ライブラリ |  | tool window |
| feature file, scenario, step | フィーチャー ファイル, シナリオ, ステップ |  | Gherkin's |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | 日本語 | Keep | Note |
|---|---|---|---|
| container | コンテナー |  |  |
| image | イメージ |  | a container image |
| service | サービス |  | a Compose or .NET service |
| replica | レプリカ |  |  |
| resource | リソース |  | an Aspire resource |
| orchestration | オーケストレーション |  | Add Aspire Orchestration |
| dashboard | ダッシュボード |  |  |
| logs, traces, metrics | ログ, トレース, メトリック |  |  |
| structured logs | 構造化ログ |  |  |
| telemetry | テレメトリ |  |  |
| endpoint | エンドポイント |  |  |
| request, response | リクエスト, レスポンス |  | as Japanese web developers say them |
| port | ポート |  |  |
| volume | ボリューム |  | a container volume |

### Profiling

| English | 日本語 | Keep | Note |
|---|---|---|---|
| Performance Profiler | パフォーマンス プロファイラー |  | tool window |
| profile | プロファイル |  | the verb (プロファイルする): run under the profiler |
| snapshot | スナップショット |  |  |
| memory snapshot | メモリ スナップショット |  | Get Memory Snapshot |
| heap | ヒープ |  |  |
| allocation | 割り当て |  |  |
| recording | 記録 |  |  |

### Databases

| English | 日本語 | Keep | Note |
|---|---|---|---|
| database | データベース |  |  |
| DB Deck | DB デッキ |  | Passenger's database tool window: the language's short form for database, and a ship's deck |
| connection | 接続 |  | a database connection |
| connection string | 接続文字列 |  |  |
| table, row | テーブル, 行 |  |  |
| query | クエリ |  |  |
| schema | スキーマ |  |  |
| migration | 移行 |  | an EF Core migration, as EF Core's Japanese documentation names it |

### Godot

| English | 日本語 | Keep | Note |
|---|---|---|---|
| game | ゲーム |  | a Godot game |
| scene, node, script | シーン, ノード, スクリプト |  | as Godot's editor names them |
| signal | シグナル |  |  |
| shader | シェーダー |  |  |
| addon | アドオン |  | Passenger's Godot addon |
| export, export template | エクスポート, エクスポート テンプレート |  |  |
| game loop | ゲーム ループ |  | Pause Game Loop |
| frame (game) | フレーム |  | a game's frame (Next Frame) |
| Godot's editor | Godot エディター |  | the person's Godot editor |

## Added while translating

| English | 日本語 | Keep | First at (file, key) |
|---|---|---|---|
| Trash | ごみ箱 |  | Trash.resx, Moved |
| Refresh | 更新 |  | ActionTitles, Refresh |
| usage, Find Usages | 使用箇所, 使用箇所の検索 |  | ActionTitles, FindUsages |
| General, Input, Languages & Frameworks (Settings' pages) | 全般, 入力, 言語とフレームワーク |  | SettingsWords, pages |
| signpost | 道しるべ |  | SignpostWords |
| moment (step back debugging) | 時点 |  | Moments |
| live stop | ライブ停止位置 |  | DebuggerWords |
| Prune | 未使用のものを削除 |  | ActionTitles, ContainerPrune |
| autoload (Godot) | 自動読み込み |  | GodotWording, Kind: as Godot's own Japanese |
| Godot's own menus and settings | プロジェクト設定, エディター設定, メインシーン |  | GodotWording, ProjectSettingsItem: as Godot's Japanese names them; Passenger's own Main Scene is メイン シーン |
| Input Map | インプット マップ |  | GodotWording, InputMapSection |
| production (a connection) | 本番環境, 本番 (a tag) |  | DatabaseWords, ProductionTag |
| Offset (the memory view's column) | Offset | yes | DebuggerWords, MemoryHeading: kept for the columns' alignment |
| display (X's, which a window opens on); desktop session; X forwarding | ディスプレイ; デスクトップ セッション; X 転送 |  | CommandLineWords, NoDisplaySet |
| class diagram (a .cd file, shown in the Dependency Map) | クラス図 |  | MapWords, DiagramHeading |
| compartment (a type's box's group of fields, properties, methods or events) | コンパートメント |  | MapWords, KindCompartment |
| interceptor (C#, the method that runs in place of a call) | インターセプター |  | ActionTitles, GoToInterceptor; Microsoft Learn's Japanese |
