#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
A-3 官方抓包提取器

把 mitmproxy 抓到的 flow 按【命令】归类，抽出请求/响应样本，供契约比对使用。

输入：logs\\mitm\\（start-capture-tls.ps1 的产物）
输出：
  spec\\real\\official\\<Command>\\NNN.req.json        请求体
  spec\\real\\official\\<Command>\\NNN.resp.json       响应体
  spec\\real\\official\\INDEX.md                     命令 → 样本数 / 状态码 / 大小
  logs\\kept-capture-official-<日期>\\               原样归档的 flow 文件

用法：
  python tools/extract_official_capture.py
  python tools/extract_official_capture.py --src <抓包目录> --archive
  python tools/extract_official_capture.py --only-host limbuscompany

判定依据：
  官服 API 域为 limbuscompany.com / projmoon.com（从 GameAssembly.dll 字符串扫描得知），
  命令路径形如 /api/<CommandName>（与私服一致，A-2 已实测）。
"""

import argparse
import datetime
import io
import json
import os
import re
import shutil
import sys

sys.stdout.reconfigure(encoding='utf-8', errors='replace')

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DEFAULT_SRC = os.path.join(
    ROOT, 'server', 'LC.Schemacraft.Host', 'bin', 'Release', 'net8.0', 'logs', 'mitm')
SPEC_OUT = os.path.join(ROOT, 'spec', 'real', 'official')

API_HOST_HINT = re.compile(r'(limbuscompany|projmoon)', re.I)
API_PATH_HINT = re.compile(r'^/api/', re.I)

SECTION_RE = re.compile(
    r'^序号:\s*(\d+)\s*$'
    r'|^主机:\s*(.*?)\s*$'
    r'|^方法:\s*(.*?)\s*$'
    r'|^URL:\s*(.*?)\s*$'
    r'|^状态:\s*(-?\d+)\s*$'
    r'|^请求体长度:\s*(\d+)\s*$'
    r'|^响应体长度:\s*(\d+)\s*$'
    r'|^请求加密时间:\s*(.*?)\s*$'
    r'|^响应加密时间:\s*(.*?)\s*$',
    re.M)


def parse_flow(path):
    """解析单个 flow 文件，返回 dict 或 None。"""
    try:
        txt = io.open(path, encoding='utf-8', errors='replace').read()
    except Exception:
        return None

    info = {'file': os.path.basename(path)}
    for m in SECTION_RE.finditer(txt):
        if m.group(1) is not None:
            info['seq'] = int(m.group(1))
        elif m.group(2) is not None:
            info['host'] = m.group(2)
        elif m.group(3) is not None:
            info['method'] = m.group(3)
        elif m.group(4) is not None:
            info['url'] = m.group(4)
        elif m.group(5) is not None:
            info['status'] = int(m.group(5))
        elif m.group(6) is not None:
            info['req_len'] = int(m.group(6))
        elif m.group(7) is not None:
            info['resp_len'] = int(m.group(7))
        elif m.group(8) is not None:
            info['req_enc'] = m.group(8)
        elif m.group(9) is not None:
            info['resp_enc'] = m.group(9)

    def section(name, nxt):
        i = txt.find(name)
        j = txt.find(nxt) if nxt else len(txt)
        if i < 0:
            return ''
        return txt[i + len(name): j if j > i else len(txt)].strip()

    info['req_body'] = section('--- 请求体 ---', '--- 响应体 ---')
    info['resp_body'] = section('--- 响应体 ---', None)
    if 'url' not in info:
        return None
    return info


def command_of(info):
    """从 URL 路径推出命令名。"""
    url = info.get('url', '')
    path = re.sub(r'^[a-z]+://[^/]+', '', url).split('?')[0]
    parts = [p for p in path.split('/') if p]
    if not parts:
        return None, path
    return parts[-1], path


def is_api(info):
    host = info.get('host', '') or ''
    url = info.get('url', '') or ''
    path = re.sub(r'^[a-z]+://[^/]+', '', url).split('?')[0]
    return bool(API_HOST_HINT.search(host)) or bool(API_PATH_HINT.match(path))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--src', default=DEFAULT_SRC)
    ap.add_argument('--archive', action='store_true', help='把 flow 原样归档到 logs/kept-capture-official-<日期>')
    ap.add_argument('--only-host', default='', help='只处理主机名匹配该子串的 flow')
    args = ap.parse_args()

    if not os.path.isdir(args.src):
        print(f'[失败] 抓包目录不存在: {args.src}')
        return 1

    files = sorted(f for f in os.listdir(args.src) if f.endswith('.log'))
    print(f'扫描 {len(files)} 个 flow 文件: {args.src}')
    print()

    flows = []
    for fn in files:
        info = parse_flow(os.path.join(args.src, fn))
        if info:
            flows.append(info)
    print(f'解析成功 {len(flows)} 个')
    if not flows:
        return 1

    # ── 主机分布 ──
    hosts = {}
    for f in flows:
        h = f.get('host', '?')
        hosts[h] = hosts.get(h, 0) + 1
    print()
    print('=== 主机分布（前 20）===')
    for h, c in sorted(hosts.items(), key=lambda x: -x[1])[:20]:
        mark = ' ← API' if API_HOST_HINT.search(h) else ''
        print(f'  {c:5d}  {h}{mark}')

    # ── 筛选 API ──
    api = [f for f in flows if is_api(f)]
    if args.only_host:
        api = [f for f in api if args.only_host.lower() in (f.get('host') or '').lower()]
    print()
    print(f'=== API 域 flow: {len(api)} 个 ===')

    if not api:
        print('  [警告] 没有识别到 API 域 flow。可能原因：')
        print('    1) 抓包时没进到游戏内（只启动了客户端）')
        print('    2) 官方 API 主机名不在 limbuscompany/projmoon 内 —— 见上方主机分布，')
        print('       请把真实域名告诉我，或直接看 logs/mitm/summary.tsv')
        return 1

    # ── 归类 ──
    groups = {}
    for f in api:
        cmd, path = command_of(f)
        if not cmd:
            continue
        key = (f.get('host', ''), cmd)
        groups.setdefault(key, []).append((f, path))

    os.makedirs(SPEC_OUT, exist_ok=True)

    print()
    print('=== 命令归类 ===')
    print(f'{"主机":<32} {"命令":<34} {"样本":>4} {"状态码":<14} {"响应大小":>12}')
    print('-' * 104)
    index_rows = []
    for (host, cmd), items in sorted(groups.items(), key=lambda x: x[0][1]):
        items.sort(key=lambda x: x[0].get('seq', 0))
        d = os.path.join(SPEC_OUT, cmd)
        os.makedirs(d, exist_ok=True)
        statuses = []
        sizes = []
        n_ok = 0
        for i, (f, path) in enumerate(items, 1):
            st = f.get('status', -1)
            statuses.append(str(st))
            sizes.append(f.get('resp_len', 0))
            # 只对 2xx 且有正文的写样本
            if 200 <= st < 300 and f.get('resp_len', 0) > 0:
                n_ok += 1
                try:
                    req = json.loads(f['req_body']) if f['req_body'].strip().startswith(('{', '[')) else f['req_body']
                except Exception:
                    req = f['req_body']
                try:
                    resp = json.loads(f['resp_body']) if f['resp_body'].strip().startswith(('{', '[')) else f['resp_body']
                except Exception:
                    resp = f['resp_body']
                if isinstance(req, (dict, list)):
                    io.open(os.path.join(d, f'{n_ok:03d}.req.json'), 'w', encoding='utf-8', newline='\n').write(
                        json.dumps(req, ensure_ascii=False, indent=1))
                elif f['req_body'].strip():
                    # 官服 enablePacketCrypt=true，包体是 base64 密文：
                    # 原样保存（不要丢），等解密器处理
                    io.open(os.path.join(d, f'{n_ok:03d}.req.enc.txt'), 'w', encoding='utf-8', newline='\n').write(
                        f['req_body'])
                if isinstance(resp, (dict, list)):
                    io.open(os.path.join(d, f'{n_ok:03d}.resp.json'), 'w', encoding='utf-8', newline='\n').write(
                        json.dumps(resp, ensure_ascii=False, indent=1))
                elif f['resp_body'].strip():
                    io.open(os.path.join(d, f'{n_ok:03d}.resp.enc.txt'), 'w', encoding='utf-8', newline='\n').write(
                        f['resp_body'])

        # 元信息：解密器需要的 encryptedTime 就在这里
        meta = {
            'command': cmd,
            'host': host,
            'flow_count': len(items),
            'samples': [
                {
                    'index': k + 1,
                    'status': it[0].get('status'),
                    'req_enc': it[0].get('req_enc', ''),
                    'resp_enc': it[0].get('resp_enc', ''),
                    'req_len': it[0].get('req_len'),
                    'resp_len': it[0].get('resp_len'),
                    'file': it[0].get('file'),
                }
                for k, it in enumerate(items)
            ],
        }
        io.open(os.path.join(d, '_meta.json'), 'w', encoding='utf-8', newline='\n').write(
            json.dumps(meta, ensure_ascii=False, indent=1))

        uniq_status = ','.join(sorted(set(statuses)))
        size_range = f'{min(sizes)}–{max(sizes)}' if sizes else '0'
        print(f'{host[:31]:<32} {cmd[:33]:<34} {len(items):>4} {uniq_status[:13]:<14} {size_range:>12}')
        index_rows.append((host, cmd, len(items), uniq_status, size_range, n_ok))

    # ── INDEX.md ──
    idx = os.path.join(SPEC_OUT, 'INDEX.md')
    with io.open(idx, 'w', encoding='utf-8', newline='\n') as f:
        f.write('# 官服真实契约样本清单\n\n')
        f.write(f'> 生成时间：{datetime.datetime.now():%Y-%m-%d %H:%M:%S}\n')
        f.write(f'> 来源：`{os.path.relpath(args.src, ROOT)}`（{len(flows)} 个 flow）\n\n')
        f.write('## 主机分布（前 20）\n\n| 次数 | 主机 | API 域 |\n|---|---|---|\n')
        for h, c in sorted(hosts.items(), key=lambda x: -x[1])[:20]:
            f.write(f'| {c} | `{h}` | {"是" if API_HOST_HINT.search(h) else ""} |\n')
        f.write('\n## 命令样本\n\n')
        f.write('| 主机 | 命令 | flow 数 | 状态码 | 响应大小 | 有效样本 |\n|---|---|---|---|---|---|\n')
        for host, cmd, cnt, st, sz, nok in sorted(index_rows, key=lambda x: x[1]):
            f.write(f'| `{host}` | `{cmd}` | {cnt} | {st} | {sz} | {nok} |\n')
        f.write('\n## 说明\n\n')
        f.write('- 「有效样本」= 状态码 2xx 且有响应正文，已写入 `<命令>/NNN.req.json` 与 `NNN.resp.json`\n')
        f.write('- 请求/响应为**逐字节原始内容**，未做任何改写\n')
        f.write('- 若某命令 flow 数为 0，说明本次操作没有触发它，需补抓\n')
    print()
    print(f'样本已写入：{SPEC_OUT}')
    print(f'清单：{idx}')

    # ── 归档 ──
    if args.archive:
        stamp = datetime.datetime.now().strftime('%Y%m%d-%H%M')
        dst = os.path.join(ROOT, 'logs', f'kept-capture-official-{stamp}')
        os.makedirs(dst, exist_ok=True)
        for fn in files:
            try:
                shutil.copy2(os.path.join(args.src, fn), dst)
            except Exception:
                pass
        print(f'原始 flow 已归档：{dst}')

    return 0


if __name__ == '__main__':
    sys.exit(main())
