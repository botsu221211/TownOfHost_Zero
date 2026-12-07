#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
TOH_Zero のログ点検 (遊んだ後に実行する)

BepInEx/LogOutput.log から、エラー・警告を種類ごとにまとめて、多い順に出す。
・同じエラーは 1 つにまとめて回数を出す(時刻や数字の違いは無視)
・エラーの場所(スタックの最初の行)も出す
・MOD の起動時チェック(StartupCheck)・試合中のエラー(MatchErrors)・無視した例外(Swallowed)は別にまとめる

使い方:
  python3 tools/logcheck.py               … いつもの場所のログ(下の DEFAULT_LOGS)を見る
  python3 tools/logcheck.py ログのパス      … 指定したログを見る
"""
import os
import re
import sys
from collections import OrderedDict

DEFAULT_LOGS = [
    # Mac (Whisky)
    os.path.expanduser("~/Library/Containers/com.franke.Whisky/Bottles/93DC6AD3-E9AA-46BB-9AFD-106B989A5413/drive_c/Program Files (x86)/Steam/steamapps/common/Among Us/BepInEx/LogOutput.log"),
    # Windows (Steam の標準の場所)
    r"C:\Program Files (x86)\Steam\steamapps\common\Among Us\BepInEx\LogOutput.log",
]

HEAD = re.compile(r"^\[(Error|Warning|Fatal)\s*:\s*([^\]]+)\]\s*(.*)$")
ANY_HEAD = re.compile(r"^\[(Info|Message|Debug|Error|Warning|Fatal)\s*:")
TIME = re.compile(r"^\[\d{2}:\d{2}:\d{2}\]")


def normalize(text):
    """時刻・数字・名前っぽいものを消して、同じ種類のエラーをまとめる"""
    text = TIME.sub("", text).strip()
    text = re.sub(r"\d+(\.\d+)?", "N", text)
    return text[:160]


def main():
    path = sys.argv[1] if len(sys.argv) > 1 else next((p for p in DEFAULT_LOGS if os.path.exists(p)), None)
    if not path or not os.path.exists(path):
        print("ログが見つかりません。パスを指定してください: python3 tools/logcheck.py <LogOutput.log>")
        return 1
    with open(path, encoding="utf-8", errors="replace") as f:
        lines = f.read().splitlines()

    groups = OrderedDict()  # key -> [count, level, first_time, sample, where]
    special = {"StartupCheck": [], "MatchErrors": [], "Swallowed": []}

    i = 0
    while i < len(lines):
        m = HEAD.match(lines[i])
        if not m:
            i += 1
            continue
        level, source, rest = m.group(1), m.group(2).strip(), m.group(3)
        tm = TIME.match(rest)
        time = tm.group(0) if tm else ""
        # 続きの行(スタックトレースなど)を集める
        body = [rest]
        j = i + 1
        while j < len(lines) and not ANY_HEAD.match(lines[j]):
            body.append(lines[j])
            j += 1
        where = next((b.strip() for b in body[1:] if b.strip().startswith("at ") and "Il2CppInterop" not in b), "")
        message = next((b for b in body if b.strip() and not b.strip().startswith("at ")), rest)
        # 先頭の [時刻][タグ] は消す
        message = re.sub(r"^\[\d{2}:\d{2}:\d{2}\]\[[^\]]+\]", "", message)
        tag = re.search(r"\]\[([^\]]+)\]", rest)
        tag = tag.group(1) if tag else source
        if tag in special:
            special[tag].append(message.strip())
        else:
            key = (level, tag, normalize(message), where)
            g = groups.setdefault(key, [0, level, time, message.strip(), where])
            g[0] += 1
        i = j

    print(f"ログ: {path}")
    print(f"全 {len(lines)} 行\n")

    def section(title, items, limit=20):
        print(f"■ {title} ({len(items)} 件)")
        seen = OrderedDict()
        for it in items:
            seen[it] = seen.get(it, 0) + 1
        for text, n in list(seen.items())[:limit]:
            print(f"  ・{text}" + (f"  ×{n}" if n > 1 else ""))
        if not items:
            print("  なし")
        print()

    section("起動時チェック(設定のID・翻訳・Zero闇鍋のリスト)", special["StartupCheck"])
    section("試合中に飛ばしたエラー・廃村(MatchErrors)", special["MatchErrors"])
    section("今までは無視していた例外(Swallowed)", special["Swallowed"])

    print(f"■ エラー・警告(種類ごと、多い順) {len(groups)} 種類")
    if not groups:
        print("  なし")
    for (level, tag, _, _), (count, _, time, sample, where) in sorted(groups.items(), key=lambda kv: -kv[1][0]):
        mark = "!!" if level in ("Error", "Fatal") else "  "
        print(f"{mark} {count:>5}回  [{level}][{tag}] {sample[:150]}")
        if where:
            print(f"          場所: {where[:150]}")
        if time:
            print(f"          最初: {time}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
