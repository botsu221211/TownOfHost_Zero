# TOH_Zero

TownOfHost_Y をもとにした、ホストだけが入れれば遊べる Among Us の MOD。GitHub: botsu221211/TownOfHost_Zero(共同開発: akebono-1382)。

## 決まり
- 説明・コメント・コミットメッセージは**日本語**。コミットメッセージは Discord に流れるので、何をしたか一目でわかるように書く
- コミットメッセージに「Co-Authored-By: Claude」などの Claude の名前は入れない
- コミットは頼まれた時だけ。プッシュは GitHub Desktop で本人がする
- 試合の流れを変えない変更か、試合に影響する変更かをはっきり伝える

## ビルドとインストール
```bash
G="$HOME/Library/Containers/com.franke.Whisky/Bottles/93DC6AD3-E9AA-46BB-9AFD-106B989A5413/drive_c/Program Files (x86)/Steam/steamapps/common/Among Us"
dotnet build TownOfHost.csproj -c Release "-p:AmongUs=$G" -o <出力先>
cp <出力先>/TownOfHost_Zero.dll bin/Release/
cp <出力先>/TownOfHost_Zero.dll "$G/BepInEx/plugins/"
```
- ビルドの後に `tools/codecheck.py` が自動で動き、翻訳の抜け・設定 ID の重複などを警告する(ビルドは止めない)
- `~/.tohzero/auto-pull.sh` … GitHub の新しいコミットを取り込んでビルドする。「確認」と言われたらこれを動かす

## ログ
- ゲームのログ: `$G/BepInEx/LogOutput.log`
- `python3 tools/logcheck.py` … エラー・警告を種類ごとにまとめて多い順に出す(「ログ見て」と言われたらまずこれ)
- ログのタグ
  - `StartupCheck` … MOD 起動時のチェック(設定 ID の重複・翻訳の抜け)
  - `MatchErrors` … 試合中に飛ばしたエラー・エラーでの廃村(ロビーで全員に知らせる)
  - `Swallowed` … 今までは黙って無視していた例外(同じ場所は 1 回だけ)
  - `NameSendStats` … 1 分ごとの名前の送信回数(通信の重さの目安)

## コードの決まり
- 試合中の処理で例外が起きても試合が止まらないようにする
  - 役職ごとの処理は `Modules.MatchErrors.RunRole` などで 1 つずつ守る
  - 試合を進められない処理(会議を終わらせる処理など)が失敗したら `MatchErrors.Abort` で廃村にする
- 空の `catch { }` は書かない。`catch (System.Exception ex) { Logger.Swallowed(ex); }` にする
- 保存・記録の処理は、何件保存したか・失敗したかをログに出す
- 設定の ID は `(int)Options.offsetId.〇〇 + 数字`。新しく足す時は `grep "offsetId.〇〇 +"` で空きを確かめる
- 翻訳は `Resources/string.Japanese.tsv`(キー<TAB>日本語)。ファイルは BOM 付き UTF-8
- Zero で足した処理は、できるだけ Zero 用のファイル(`Modules/` の新しいファイルなど)に書き、本家 Y のファイルには呼び出しを 1 行足すだけにする(本家の更新を取り込みやすくするため)

## 本家 TownOfHost_Y の取り込み
- コードの中の名前(namespace)は、本家の `TownOfHostY` から `TownOfHostZero` に変えてある。取り込む時は、先に本家のコードの `TownOfHostY` を `TownOfHostZero` に置き換えてから比べる
- 本家のファイルとの差分が小さいほど取り込みが楽。本家のファイルを大きく書き換えたり分けたりしない
- 取り込む前に `git branch` などで戻せる場所を残す
- 本家が消した機能でも Zero で使っているもの(RPC の同期など)は残す

## 更新のお知らせ
- バージョンを上げる時は `modNews.json` に、そのバージョンの新役職・新機能・変更・修正を書く
