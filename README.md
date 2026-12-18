# 麻雀 席決め・スコア管理

麻雀大会の席決め（同卓回数をなるべく均等に）と、対局ごとのスコア管理をするアプリです。
複数戦分のまとめて席決め、卓組表・スコア推移グラフのJPG出力にも対応しています。

| 版 | フォルダ | 技術 |
|---|---|---|
| Windows版 | [`windows-app/`](windows-app/) | C# / .NET 8 WinForms / SQLite / ClosedXML |
| iPhone版（PWA） | [`docs/`](docs/) | HTML + JavaScript / SheetJS |

- iPhone版: https://kanakame1598.github.io/mahjong/ （Safariで開き「ホーム画面に追加」）
- Windows版のビルド: .NET 8 SDK を入れたPCで `windows-app/build.bat` を実行 → `windows-app/dist/MahjongSeating.exe`

大会データ（参加者名・スコア）は各端末内に保存され、このリポジトリには含まれません。

仕様・経緯・未確認事項は [HANDOVER.md](HANDOVER.md) を参照してください。
