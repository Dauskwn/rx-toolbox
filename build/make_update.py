#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""生成自动更新用的静态目录：dist/update/{exe, version.json, _headers}

用法：
    python build/make_update.py --base https://rx-toolbox.pages.dev --notes "修正 SCP-610"
    python build/make_update.py --base https://rx-toolbox.pages.dev --version 1.6.1

把 dist/update/ 整个文件夹拖到 Cloudflare Pages 就完成发布。
"""
from __future__ import print_function

import argparse
import hashlib
import io
import json
import os
import shutil
import sys

try:
    from urllib.parse import quote
except ImportError:                                    # python 2
    from urllib import quote

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DIST = os.path.join(ROOT, "dist")


def sha256_of(path):
    h = hashlib.sha256()
    with io.open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1024 * 256), b""):
            h.update(chunk)
    return h.hexdigest()


def read_version(is_player=False):
    """优先读对应版本的 VERSION 文件，其次解析 program.cs 里的 AssemblyVersion"""
    vf_list = ("VERSION_PLAYER", "VERSION") if is_player else ("VERSION",)
    for name in vf_list:
        p = os.path.join(ROOT, name)
        if os.path.isfile(p):
            v = io.open(p, encoding="utf-8").read().strip()
            if v:
                return v
    p = os.path.join(ROOT, "build", "program.cs")
    if os.path.isfile(p):
        in_else = False
        for line in io.open(p, encoding="utf-8"):
            s = line.strip()
            if s.startswith("#else"):
                in_else = True
            elif s.startswith("#endif"):
                in_else = False
            if "AssemblyVersion" in line and '"' in line:
                if not is_player or in_else:
                    return line.split('"')[1]
    return "0.0.0"


def parse_online_servers(path):
    """解析 servers-online.txt（每行 IP:端口|备注名，支持 # 注释）为 [{"addr":..., "alias":...}]"""
    items = []
    seen = set()
    if not path or not os.path.isfile(path):
        return items
    with io.open(path, "r", encoding="utf-8-sig", errors="replace") as f:
        for raw in f:
            line = raw.strip()
            if not line or line.startswith("#"):
                continue
            if "|" in line:
                addr, alias = line.split("|", 1)
            else:
                addr, alias = line, ""
            addr = addr.strip()
            alias = alias.replace("|", " ").replace("\r", "").replace("\n", "").strip()
            if ":" not in addr or any(c.isspace() for c in addr):
                continue
            host, port_s = addr.rsplit(":", 1)
            if not host.strip() or not port_s.isdigit():
                continue
            port = int(port_s)
            if port < 1 or port > 65535:
                continue
            key = addr.lower()
            if key in seen:
                continue
            seen.add(key)
            items.append({"addr": addr, "alias": alias})
    return items


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--edition", choices=("admin", "player"), default="admin", help="打包版本：admin（默认）或 player")
    ap.add_argument("--base", default="", help="站点根地址，例如 https://rx-toolbox.pages.dev")
    ap.add_argument("--version", default="", help="版本号，默认读 VERSION 文件")
    ap.add_argument("--notes", default="", help="更新说明，换行用 \\n")
    ap.add_argument("--exe", default="", help="指定 exe 路径")
    ap.add_argument("--servers", default="", help="可选线上服务器名单文件路径（默认仓库根 servers-online.txt）")
    ap.add_argument("--fallback", default="", help="备用下载地址，可留空")
    ap.add_argument("--out", default="", help="输出目录")
    args = ap.parse_args()

    is_player = (args.edition == "player")
    base_url = args.base or ("https://rx-tools.pages.dev" if is_player else "https://rx-toolbox.pages.dev")
    fallback_url = args.fallback or ("https://github.com/Dauskwn/rx-tools/releases" if is_player else "https://github.com/Dauskwn/rx-toolbox/releases")
    out = args.out or os.path.join(DIST, "update-player" if is_player else "update")

    exe = args.exe
    if not exe:
        if is_player:
            exe = os.path.join(DIST, "player", "Rx工具箱.exe")
        else:
            cands = [os.path.join(DIST, f) for f in os.listdir(DIST)
                     if f.lower().endswith(".exe") and "dev" not in f.lower()] if os.path.isdir(DIST) else []
            if not cands:
                print("找不到 exe，请用 --exe 指定", file=sys.stderr)
                return 1
            exe = max(cands, key=os.path.getmtime)

    if not os.path.isfile(exe):
        print("exe 不存在：" + exe, file=sys.stderr)
        return 1

    version = args.version or read_version(is_player)
    name = os.path.basename(exe)
    if base_url:
        url = base_url.rstrip("/") + "/" + quote(name)
    else:
        url = name
    notes = args.notes.replace("\\n", "\n")

    if not os.path.isdir(out):
        os.makedirs(out)
    else:
        abs_exe = os.path.abspath(exe)
        for fn in os.listdir(out):
            fp = os.path.join(out, fn)
            if os.path.abspath(fp) == abs_exe:
                continue
            if os.path.isdir(fp):
                shutil.rmtree(fp)
            else:
                os.remove(fp)
    shutil.copy2(exe, os.path.join(out, name))

    meta = {
        "version": version,
        "url": url,
        "fallback": fallback_url,
        "sha256": sha256_of(exe),
        "notes": notes,
        "minVersion": "1.8.0" if is_player else "1.5.0",
    }

    if not is_player:
        # 数据文件：管理版程序更新时一起同步
        data_src = os.path.join(ROOT, "phrases.json")
        data_url = ""
        data_sha = ""
        if os.path.isfile(data_src):
            shutil.copy2(data_src, os.path.join(out, "phrases.json"))
            data_url = (base_url.rstrip("/") + "/" + quote("phrases.json")) if base_url else "phrases.json"
            data_sha = sha256_of(data_src)
        else:
            print("警告：没找到 phrases.json，这次更新不带数据文件")
        meta["dataUrl"] = data_url
        meta["dataSha256"] = data_sha

    # 线上服务器列表（管理版与玩家版通用，从被 gitignore 的 servers-online.txt 生成，绝不入 GitHub）
    srv_src = args.servers or os.path.join(ROOT, "servers-online.txt")
    srv_items = parse_online_servers(srv_src)
    srv_url = ""
    srv_sha = ""
    if srv_items:
        srv_out = os.path.join(out, "servers.json")
        with io.open(srv_out, "w", encoding="utf-8", newline="\n") as sf:
            json.dump(srv_items, sf, ensure_ascii=False, indent=2)
            sf.write("\n")
        srv_url = (base_url.rstrip("/") + "/" + quote("servers.json")) if base_url else "servers.json"
        srv_sha = sha256_of(srv_out)
        print("  servers.json  " + str(len(srv_items)) + " 个服务器")
    meta["serversUrl"] = srv_url
    meta["serversSha256"] = srv_sha

    with io.open(os.path.join(out, "version.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)
        f.write("\n")

    if not is_player:
        # Pages 是「整站替换」：不把 _worker.js 带上，/api/* 就会 404，
        # 表现就是开发者工具里上传失败。每次部署管理版都必须一起发。
        worker_src = os.path.join(ROOT, "build", "pages", "_worker.js")
        if os.path.isfile(worker_src):
            shutil.copy2(worker_src, os.path.join(out, "_worker.js"))
        else:
            print("警告：没找到 build/pages/_worker.js，这次部署会让 /api/* 失效")
    else:
        pworker_src = os.path.join(ROOT, "build", "pages", "player_worker.js")
        if os.path.isfile(pworker_src):
            shutil.copy2(pworker_src, os.path.join(out, "_worker.js"))

    with io.open(os.path.join(out, "robots.txt"), "w", encoding="utf-8", newline="\n") as f:
        f.write("User-agent: *\nDisallow: /\n")
    with io.open(os.path.join(out, "_routes.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(
            {
                "version": 1,
                "include": ["/*"],
                "exclude": ["/robots.txt", "/favicon.ico"],
            },
            f,
            indent=2,
        )
        f.write("\n")

    if is_player:
        headers = (
            "/version.json\n"
            "  Cache-Control: no-store\n"
            "\n"
            "/servers.json\n"
            "  Cache-Control: no-store\n"
            "\n"
            "/*.exe\n"
            "  Cache-Control: public, max-age=3600\n"
            "  Content-Disposition: attachment\n"
        )
    else:
        headers = (
            "/version.json\n"
            "  Cache-Control: no-store\n"
            "\n"
            "/phrases.json\n"
            "  Cache-Control: no-store\n"
            "\n"
            "/servers.json\n"
            "  Cache-Control: no-store\n"
            "\n"
            "/*.exe\n"
            "  Cache-Control: public, max-age=3600\n"
            "  Content-Disposition: attachment\n"
        )
    with io.open(os.path.join(out, "_headers"), "w", encoding="utf-8", newline="\n") as f:
        f.write(headers)

    print("输出目录：" + out)
    print("  " + name + "  " + str(os.path.getsize(exe)) + " 字节")
    print("  version.json  version=" + version)
    print("                url=" + url)
    print("                sha256=" + meta["sha256"][:16] + "...")
    if base_url:
        print("把这个目录部署到 Cloudflare Pages（" + base_url + "）即可发布。")
    else:
        print("提示：加 --base https://xxx.pages.dev 才能生成完整下载地址。")
    return 0


if __name__ == "__main__":
    sys.exit(main())
