# AIDefect Manager 初期版
既に動作確認した Ubuntu-24.04 の ~/AIDefect/upstream/game-v0.114.0 を再利用します。既存の bootstrap.sh / smoke.sh は変更しません。
Windows側に .NET 9 SDK を導入し、Windows PowerShell でこのフォルダに移動して dotnet run を実行してください。WSL側の ~/AIDefect に manager.py が必要です。
既定モデルはアイアンクラッドとネクロバインダー。他の既存キャラは信頼できる対応チェックポイントのWSLパスを指定。雛森・強化学習は未対応。
結果は ~/AIDefect/results/<character>/<batch>/ に JSONL・リプレイ・ログ・設定を保存し、results/runs.sqlite3 にバッチ集計を保存します。同一の TEST seed 系列で比較します。旧 smoke の結果は移行しません。
Windowsビルドと実ゲーム実行は未検証。
