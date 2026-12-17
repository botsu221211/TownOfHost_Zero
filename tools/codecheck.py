#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
TOH_Zero のコードの点検 (ビルドの後に自動で動く。手で動かしてもよい: python3 tools/codecheck.py)

・Zero の役職(Roles/**/Zero/*.cs)が Zero闇鍋のリスト(ZeroSettingUI.ZeroOriginalRoles)に入っているか
・役職の名前・説明(〇〇 / 〇〇Info / 〇〇InfoLong)が string.Japanese.tsv にあるか
・string.Japanese.tsv に同じキーが 2 回書かれていないか(後のほうしか使われない)
・役職の設定 ID(offsetId.〇〇 + 数字)が、ほかの役職と重複していないか
問題があっても「警告」を出すだけで、ビルドは止めない
"""
import glob
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def read(path):
    with open(os.path.join(ROOT, path), encoding="utf-8-sig", errors="replace") as f:
        return f.read()


def main():
    warnings = []

    # 翻訳のキー
    tsv_keys = {}
    for n, line in enumerate(read("Resources/string.Japanese.tsv").splitlines(), 1):
        if not line or line.startswith("#") or "\t" not in line:
            continue
        key = line.split("\t", 1)[0]
        if key == "":
            continue
        if key in tsv_keys:
            warnings.append(f"翻訳のキーが 2 回あります: {key} ({tsv_keys[key]}行目と{n}行目)")
        else:
            tsv_keys[key] = n

    # 役職の一覧
    zero_list = set(re.findall(r"CustomRoles\.(\w+)", read("Patches/ZeroSettingUI.cs").split("ZeroOriginalRoles = new()", 1)[1].split("};", 1)[0]))
    role_ids = {}
    for path in sorted(glob.glob(os.path.join(ROOT, "Roles", "**", "*.cs"), recursive=True)):
        rel = os.path.relpath(path, ROOT)
        # バニラの役職(Default)とコンビの役職(UnitRole)は、ID の共有・説明なしが正しい
        if f"{os.sep}Default{os.sep}" in rel or f"{os.sep}UnitRole{os.sep}" in rel:
            continue
        src = read(rel)
        for m in re.finditer(r"SimpleRoleInfo\.Create\(\s*typeof\(\w+\),[^,]+,\s*CustomRoles\.(\w+),.*?\(int\)Options\.offsetId\.(\w+)\s*\+\s*(\d+)", src, re.S):
            role, offset, num = m.group(1), m.group(2), int(m.group(3))
            key = (offset, num)
            line_end = src.find("\n", m.end())
            unused = "使用しない" in src[m.end():line_end]  # わざと同じ ID にしているもの(海賊の手下など)
            if not unused:
                if key in role_ids and role_ids[key] != role:
                    warnings.append(f"役職の設定 ID が重複しています: {role} と {role_ids[key]} (offsetId.{offset} + {num})")
                role_ids[key] = role
            if f"{os.sep}Zero{os.sep}" in rel and role not in zero_list and role not in ("Brawler", "Creature"):  # 乱闘者は大乱闘モード専用・クリーチャーはディミアージュが作る役職なので闇鍋には入れない
                warnings.append(f"Zero の役職 {role} が Zero闇鍋のリスト(ZeroSettingUI.ZeroOriginalRoles)にありません")
            for k in (role, role + "Info", role + "InfoLong"):
                if k not in tsv_keys:
                    warnings.append(f"翻訳がありません: {k} ({rel})")

    for w in warnings:
        # MSBuild が「警告」として表示する形
        print(f"codecheck : warning : {w}")
    if not warnings:
        print("codecheck: 問題なし")
    return 0


if __name__ == "__main__":
    sys.exit(main())
