# AIDefect
雛森Mod向けAI研究の初期基盤。現段階では既存キャラクターの自動プレイを確認します。雛森対応・学習は未実装です。

## Windows (WSL2 Ubuntu)
Steamでゲーム v0.113.1 を用意してください。WSLに git, rsync, gh, .NET SDK 9, Python 3.12 (venv含む) をインストールしてください。必要に応じて gh auth login を実行してください。

```bash
git clone https://github.com/WataruMaeda/AIDefect.git
cd AIDefect
bash bootstrap.sh
bash smoke.sh
```
Steamの場所が違う場合は STS2_DIR 環境変数で指定します。ゲーム本体は配布しません。上流の MIT LICENSE / NOTICE.md は取得先に保持されます。

上流: https://github.com/hmty-CHEN/AlphaDefect-Public (固定コミット f77831b6ea77b8ece32daf1912154ae081da875c)
論文: https://arxiv.org/abs/2611.31076

実機検証は未実施。ゲームバージョンが一致しない場合は実行しないでください。
