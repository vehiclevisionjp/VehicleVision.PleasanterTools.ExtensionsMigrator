# VehicleVision.PleasanterTools.ExtensionsMigrator

Pleasanter の拡張機能を、**ファイルで管理する形から Extensions テーブル（Extensions API）へ移す**ためのコマンドラインツールです。
`App_Data/Parameters/` 配下の `ExtendedScripts`・`ExtendedStyles`・`ExtendedHtmls`・`ExtendedSqls`・`ExtendedServerScripts`・`ExtendedNavigationMenus` を読み、
設定の意味を保ったまま Extensions API へ移すことを目指しています（今できるのは、その前段の読み取りと照合までです。下の注記を参照）。

> **現在は、読み取り専用のコマンド（`check`・`inventory`・`validate`・`plan`）だけが使えます。**
> 登録・適用・復旧など、Pleasanter やファイルを変更するコマンドは、まだ実装していません。
> 実機の Pleasanter に対する動作確認は、まだ行っていません（合成データによる単体テストまでです）。
> 確認したことだけを、確認した版とともに書きます。
> 仕様と事実確認の結果、未決定の事項は [アーキテクチャ方針](_documents/アーキテクチャ方針.md) にあります。

## コマンド

| コマンド | 役割 | 書き込み先 | 状態 |
| --- | --- | --- | --- |
| `check` | 対象の Pleasanter へ届き、API キーが拒否されないことを確かめる | なし | 実装済み |
| `inventory` | 読み込まれるファイルを棚卸しし、移行・再生成置換・保持・要確認に分類する | 出力先のファイルだけ | 実装済み |
| `validate` | 変換結果・重複・前回の棚卸しとのずれを検査する | なし | 実装済み |
| `plan` | ソースと対象 API の差分・競合・保持を確定する | 出力先のファイルだけ | 実装済み（読み取りだけ） |
| `register` | 無効状態で登録し、読み戻して照合する | Extensions API | 未実装 |
| `apply` | 対象ファイルを探索範囲外へ退避し、DB 側を有効にして再反映する | ソースと API | 未実装 |
| `verify` | 台帳・ファイル・API・反映の状態を確認する | 出力先のファイルだけ | 未実装 |
| `resume` | 途中の状態と結果不明の操作を照合して再開する | 明示した段階だけ | 未実装 |
| `rollback` | 記録した ID とバックアップで、機能単位に元へ戻す | ソースと API | 未実装 |

最終的には、読んだ設定を、意味を保ったまま無効状態で登録し、読み戻して照合し、確認できたものだけをファイルから外して DB 側を有効にすることを目指します（上の未実装のコマンド）。
未実装のコマンドを実行すると `Unknown command` となり、終了コード 2 で終わります（何も実行しません）。
`--help` で一覧、`--version` で版を表示します。

変更を伴うコマンドは、`plan` で確認した plan の ID・ハッシュと journal を指定して実行する設計です。確認していない plan へ黙って適用しません。

## 大事な前提

読み取り専用の部分（`inventory`・`validate`・`plan`）は実装済みです。登録・退避・有効化・復旧に関わる項目は、未実装の部分の**設計方針**です。

- **元の設定の意味を変えません。** 名前・Description・無効状態・適用条件・未知の設定を維持します（変換の規則は実装済みで、登録は未実装です）。名前を自動で変えません
- **ファイルと DB は共存します。** 同じ名前でも置き換えにならず、両方が読み込まれます（Pleasanter の読み込み規則の確認結果。実機では未確認）。二重に読み込まないよう、退避と有効化の順序を plan に示す設計です（未実装）
- **移行後に元ファイルが無いのは正常な状態です。** 「ファイルが無いから DB のレコードを消す」動きはしません（`plan` は削除をしません）
- **「対象外」「保持」「置換」は別の分類です。** 出力でも区別します。削除の状態は、削除を扱うコマンドを作るときに足します
- 対象の DB は API の背後にあります。通常の処理は SQL Server 固有の SQL や DB への直接接続に依存しません
- API キーは、引数の履歴・設定ファイル・plan・journal へ保存しません（環境変数などから読みます）
- Pleasanter のパラメーター再読込は、通常ログイン（Cookie 認証）と特権ユーザーが要り、API キーだけでは行えると仮定しません。
  最初は手動で反映する前提で、その状態（`AwaitingReload`）を持つ設計です（未実装）

## 導入

.NET 10 ランタイム（SDK）が要ります。NuGet で dotnet tool のプレビュー版 `0.1.0-preview.1` を公開しています。

```bash
dotnet tool install --global VehicleVision.PleasanterTools.ExtensionsMigrator --version 0.1.0-preview.1
extensions-migrator --help
```

## 使い方（`inventory`・`validate`）

どちらも何も書きません（`--out` で指定した出力先だけ）。`--source` には、Pleasanter の `App_Data/Parameters` に相当するフォルダを指定します。

```bash
extensions-migrator inventory --source <Parameters のフォルダ> --out inventory.json [--source-id <名前>] [--rules rules.json]
extensions-migrator validate  --source <Parameters のフォルダ> [--inventory inventory.json] [--rules rules.json]
```

- `Extended*` で始まるフォルダだけを読みます。分類は、移行（`Migrate`）・置換（`Replace`）・保持（`Keep`）・対象外（`Exclude`）・要確認（`NeedsReview`）です
- 出力の JSON には、本文は入りません（SHA-256 のハッシュだけ）。ソースのフルパスも入りません
- `--out` をソースのフォルダの中へ指定することはできません。保存は一時ファイルからの置き換えです
- `validate` は、要確認の設定があるとき、`--inventory` との差（変更・追加・削除）があるときに終了コード 1 を返します。同名・空名は警告です
- リンクと reparse point は辿らず、要確認にします

保持・対象外・置換は、利用者が JSON の規則（`classification` は `keep`・`exclude`・`replace`）で指定します（既定は規則なし。特定の環境の名前を前提にしません）。最初に一致した規則が使われます。

```json
{
  "formatVersion": 1,
  "rules": [
    { "match": "ExtendedSqls/Sample*.json", "classification": "keep", "reason": "サンプル" },
    { "match": "ExtendedStyles/generated/**", "classification": "replace", "reason": "再生成して置き換える" }
  ]
}
```

### `plan`（対象 API との照合。読み取りだけ）

```bash
export PLEASANTER_BASE_URL=https://pleasanter.example.com
export PLEASANTER_API_KEY=...   # 環境変数でだけ渡す（引数・設定・plan・ログには残りません）
extensions-migrator plan --source <Parameters のフォルダ> --tenant-id <テナント ID> [--ledger ledger.json] [--rules rules.json] --out plan.json
```

- 前提: 対象のテナントで Extensions API が許可され、特権ユーザーの API キーが要ります（参照ソースの読みによる。実機では未確認）
- 対象 API には `Get` だけを送ります（作成・更新・削除はしません）。接続先は HTTPS だけ（ローカルの検証環境の HTTP を除く）。リダイレクトは辿りません。通信には当社の DotNetClient を使います
- 設定ごとの予定: `CreateDisabled`（対象に無いので無効状態で作る予定）・`InSync`・`Retain`（保持・対象外・置換。対象には何もしない）・`Conflict`・`Blocked`（要確認）
- 台帳（`--ledger`）に無い既存レコードは、同じ内容・同じ名前でも自動では上書きせず `Conflict` にします。対象にしか無いレコードは数えるだけで、削除の対象にはしません
- 他のテナントのレコードは照合に使わず、件数だけ出します。`--tenant-id` は必須です
- 台帳が壊れている（チェックサム不一致・途切れ・別のソースのもの）ときは、空の台帳として扱わず、終了コード 1 で止まります
- plan の ID は内容から決まります（作成日時を含みません）。本文は埋め込まず、ハッシュだけです

### `check`（接続の確認。何も書かない）

```bash
export PLEASANTER_BASE_URL=https://pleasanter.example.com
export PLEASANTER_API_KEY=...
extensions-migrator check
```

Pleasanter の API（`api/users/Get`）へ読み取りの要求を 1 回送り、届くこと・API キーが拒否されないことだけを確かめます。
Extensions API の権限や、テナントごとの権限までは確かめません。

### 終了コード

| 終了コード | 意味 |
| --- | --- |
| 0 | 成功 |
| 1 | 処理は動いたが、失敗・検査の指摘がある（`validate` の指摘、接続失敗、台帳の破損など） |
| 2 | 引数・設定の誤り、または未実装のコマンド（何も実行していません） |

### 引数の書式とシェル補完

オプションは `--名前` のほか `-名前`・`/名前` でも指定でき、値は `名前 値`・`名前=値`・`名前:値` のいずれでも渡せます。
大文字小文字は区別しません（値は区別する場合があります）。`-?`・`/?` でもヘルプを表示します。
これまでの書式は、そのまま使えます。

シェル補完のスクリプトは `completion` で出力します。

```sh
# bash（zsh は zsh、PowerShell は powershell を指定）
source <(extensions-migrator completion bash)
```

```powershell
extensions-migrator completion powershell | Out-String | Invoke-Expression
```

## 制限と未確認の点

- **実機の Pleasanter では確認していません。** `inventory`・`validate`・`plan`・`check` は、合成データとスタブの API を使った単体テストで確認した範囲です。
  実機で確認した版・環境が出たら、ここへ書きます
- 読み取り専用のコマンドだけです。登録・適用・復旧・Azure（Kudu）上のソースは未実装です（最初はローカルのファイルだけを扱う予定です）

進み具合と順序は GitHub の Issue（親の Issue にまとめています）を見てください。実装の状況の詳細は [アーキテクチャ方針](_documents/アーキテクチャ方針.md) にあります。

## 対応する Pleasanter の版

設計は Pleasanter 1.5.9.1 の公式ソース（`664c833b144d9da9b6bb58e60f7e48eb01141e58`）を読んで確認した読み込み規則に基づきます。
実機での確認はまだです。対応する版を増やすときは、同じ規則が成り立つかを比べます。

## ライセンス

**AGPL-3.0-or-later と商用ライセンスのデュアルライセンス**です。詳細は [ライセンスについて](LICENSING.md) を参照してください。

| | ライセンス | 想定する利用 |
| --- | --- | --- |
| A | [GNU AGPL v3 以降](LICENSE) | オープンソースとして利用・改変・再配布する場合 |
| B | [株式会社ピー・エム・シー ITソリューション事業部の商用ライセンス](LICENSE-COMMERCIAL.md) | AGPL の義務を負わずに利用したい場合（個別契約） |

貢献には [CLA](CLA.md) への署名が要ります（[貢献のしかた](CONTRIBUTING.md)）。依存のライセンスは [NOTICE](NOTICE) にあります。

## 開発する人へ

ビルド・テスト・CI・規約は [開発ガイド](_documents/開発ガイド.md) と [開発運用](_documents/開発運用.md) を参照してください。
