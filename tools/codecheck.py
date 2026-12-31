#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
TOH_Zero のコードの点検 (ビルドの後に自動で動く。手で動かしてもよい: python3 tools/codecheck.py)

・Zero の役職(Roles/**/Zero/*.cs)が Zero闇鍋のリスト(ZeroSettingUI.ZeroOriginalRoles)に入っているか
・役職の名前・説明(〇〇 / 〇〇Info / 〇〇InfoLong)が string.Japanese.tsv にあるか
・string.Japanese.tsv に同じキーが 2 回書かれていないか(後のほうしか使われない)
・string.Japanese.tsv にタブの無い行(説明文の途中の本物の改行)がないか
・役職の設定 ID(offsetId.〇〇 + 数字)が、ほかの役職と重複していないか
・役職が実際に使う ID(基本の ID・+1 の人数・Create(RoleInfo, 10 …) の設定)が、ほかの役職と 1 つでも重なっていないか
・Hacking 切断の原因になった書き方 (2026/12/15 の切断で見つかったもの)
  - キルの判定(OnCheckMurder〜)の中で自滅したのに、info.DoKill = false にしていない (死んだ人のキルが続いて切断)
  - キルフラッシュ用のサボの合図(RpcDesyncUpdateSystem)を、決まった所(ReactorFlash・KillFlashGuard)以外から送っている (サボ中に重なって切断)
  - 名前の合図(RpcCalls.SetName)を、NameSender を通さずにたくさん送っている (送りすぎで切断)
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
        if not line.strip() or line.startswith("#"):
            continue
        if "\t" not in line:
            # 説明文に本物の改行が入ると、続きの行がここに来て読み込まれない(改行は \n と書く)
            warnings.append(f"翻訳ファイルの {n} 行目にタブがありません(前の行の説明文に本物の改行が入っていませんか? 改行は \\n と書きます): {line[:30]}")
            continue
        key = line.split("\t", 1)[0]
        if key == "":
            continue
        if key in tsv_keys:
            warnings.append(f"翻訳のキーが 2 回あります: {key} ({tsv_keys[key]}行目と{n}行目)")
        else:
            tsv_keys[key] = n

    # offsetId の基準の数(区分をまたいだ重なりも、実際の番号で比べるため)
    offsets = {k: int(v) for k, v in re.findall(r"^\s*(\w+)\s*=\s*(\d+)\s*,", read("Modules/OptionHolder.cs").split("enum offsetId", 1)[1].split("}", 1)[0], re.M)}
    used_ids = {}  # 実際の番号 → (役職, 区分 + 数字)

    # 役職の一覧
    zero_list = set(re.findall(r"CustomRoles\.(\w+)", read("Patches/ZeroSettingUI.cs").split("ZeroOriginalRoles = new()", 1)[1].split("};", 1)[0]))
    role_ids = {}
    ported = read("Modules/RoleFrom.cs")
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
                # 実際に使う ID: 基本(出現率)・+1(人数)・設定(Create(RoleInfo, n …))
                if offset in offsets:
                    base = offsets[offset] + num
                    parts = {0, 1} | {int(n) for n in re.findall(r"Create\(\s*RoleInfo\s*,\s*(\d+)\s*,", src)}
                    for d in sorted(parts):
                        rid = base + d
                        owner = used_ids.get(rid)
                        if owner and owner[0] != role:
                            warnings.append(f"役職の設定 ID が重なっています: {role}(offsetId.{offset} + {num + d}) と {owner[0]}({owner[1]}) が同じ番号 {rid} を使います。"
                                            f"役職は基本の ID から +1 と +10 以降も使うので、100 ずつ空けてください")
                        else:
                            used_ids[rid] = (role, f"offsetId.{offset} + {num + d}")
            if f"{os.sep}Zero{os.sep}" in rel and role not in zero_list and role not in ("Brawler", "Creature"):  # 乱闘者は大乱闘モード専用・クリーチャーはディミアージュが作る役職なので闇鍋には入れない
                warnings.append(f"Zero の役職 {role} が Zero闇鍋のリスト(ZeroSettingUI.ZeroOriginalRoles)にありません")
            if re.search(r"^///.*(から移植|を移植)", src, re.M) and f"[CustomRoles.{role}]" not in ported:
                warnings.append(f"移植した役職 {role} が Modules/RoleFrom.cs の Ported にありません(説明の From が TownOfHost Zero になります)")
            for k in (role, role + "Info", role + "InfoLong"):
                if k not in tsv_keys:
                    warnings.append(f"翻訳がありません: {k} ({rel})")

    warnings += check_pitfalls()

    for w in warnings:
        # MSBuild が「警告」として表示する形
        print(f"codecheck : warning : {w}")
    if not warnings:
        print("codecheck: 問題なし")
    return 0


# わざと直接送っている所 (中で間隔をあけている・1 人にしか送らない など)。ファイル名で許す
DESYNC_SABO_OK = {"ExtendedPlayerControl.cs", "KillFlashGuard.cs", "DisableDevice.cs"}
SETNAME_OK = {"NameSender.cs", "RPC.cs", "ChatCommandPatch.cs", "CheckGameEndPatch.cs"}


def method_bodies(src, name_re):
    """name_re に合うメソッドの (開始位置, 本体) を返す (かっこを数えて切り出すだけの簡単なもの)"""
    for m in re.finditer(r"\b(" + name_re + r")\s*\([^;{)]*\)\s*\{", src):
        i, depth = m.end(), 1
        while depth and i < len(src):
            depth += {"{": 1, "}": -1}.get(src[i], 0)
            i += 1
        yield m.end(), src[m.end():i]


def check_pitfalls():
    out = []
    for path in sorted(glob.glob(os.path.join(ROOT, "**", "*.cs"), recursive=True)):
        rel = os.path.relpath(path, ROOT)
        if rel.startswith(("obj", "bin")):
            continue
        src = read(rel)
        base = os.path.basename(rel)
        line_of = lambda pos: src.count("\n", 0, pos) + 1
        # キルの判定の中の自滅
        for start, body in method_bodies(src, r"OnCheckMurder\w*"):
            for m in re.finditer(r"\b(\w+)\.RpcMurderPlayer\(\s*\1\s*[,)]", body):
                if m.group(1) == "target":
                    continue  # 相手を自爆させるのはキルの代わりなので別
                if "DoKill = false" not in body[:m.start()] and "CanKill = false" not in body[:m.start()]:
                    out.append(f"キルの判定の中で自滅しているのに、先に info.DoKill = false にしていません (死んだ人のキルが続いて Hacking 切断になることがある): {rel}({line_of(start + m.start())})")
        # キルフラッシュ用のサボの合図
        if base not in DESYNC_SABO_OK:
            for m in re.finditer(r"\.RpcDesyncUpdateSystem\(", src):
                out.append(f"サボの合図を直接送っています。キルフラッシュは Utils.KillFlash / ReactorFlash を使ってください (サボ中に重なると Hacking 切断): {rel}({line_of(m.start())})")
        # 名前の合図
        if base not in SETNAME_OK:
            for m in re.finditer(r"RpcCalls\.SetName\b", src):
                out.append(f"名前の合図を直接送っています。RpcSetNamePrivate (NameSender が送る量を守る) を使ってください: {rel}({line_of(m.start())})")
    return out


if __name__ == "__main__":
    sys.exit(main())
