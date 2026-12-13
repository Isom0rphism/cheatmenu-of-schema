#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
官服包体解密器（SimpleCrypto）

算法来源：官服 GameAssembly.dll 反汇编
  - SimpleCryptoProcessor.Decrypt @ RVA 0x2B8DD90
  - SimpleCryptoProcessor.GetInitialSecretKeyIndex @ RVA 0x2B8E1D0
  - SimpleCryptoProcessor.RotateBits @ RVA 0x2B8DA50（本算法未直接使用）
  - SimpleCrypto.CreateSecretKey @ RVA 0x2B8E460
      = HexToBytes(SHA512Hash(GetSecretMessage()))

算法本质：**重复密钥 XOR**，起点由报文自己的 encryptedTime 决定

    k = (encryptedTime - 3) % keyLen
    for i in range(len(cipher)):
        if k == keyLen: k = 0
        plain[i] = cipher[i] ^ key[k]
        k += 1

密钥：64 字节，由已知明文攻击反推（见 tools/solve_secret_key.py），
在 256 个真实响应样本上验证 256/256 通过。

用法：
  python tools/decrypt_official.py --verify            # 校验密钥
  python tools/decrypt_official.py --all               # 解密全部样本到 spec/real/official_plain
  python tools/decrypt_official.py --cmd StartLimtoChess --dump   # 解一条并打印结构
"""

import argparse
import base64
import io
import json
import os
import sys

sys.stdout.reconfigure(encoding='utf-8', errors='replace')

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OFF = os.path.join(ROOT, 'spec', 'real', 'official')
PLAIN = os.path.join(ROOT, 'spec', 'real', 'official_plain')
KEYFILE = os.path.join(ROOT, 'spec', 'real', 'official', '_secret_key.json')

KEY_HEX = ('a68b2c3e9769406954de2f7909b413fb'
           '6f13bae1471b130086521b8202e650af'
           '34e769d2a37def2f8bf58731d110042e'
           'cf663aef7ce1211335ac07020e0c75fe')


def load_key():
    if os.path.exists(KEYFILE):
        try:
            d = json.load(io.open(KEYFILE, encoding='utf-8'))
            return bytes.fromhex(d['hex'])
        except Exception:
            pass
    return bytes.fromhex(KEY_HEX)


def decrypt(cipher: bytes, encrypted_time: int, key: bytes) -> bytes:
    kl = len(key)
    k = (encrypted_time - 3) % kl
    out = bytearray(len(cipher))
    for i in range(len(cipher)):
        if k == kl:
            k = 0
        out[i] = cipher[i] ^ key[k]
        k += 1
    return bytes(out)


def enc_body_to_bytes(raw: str) -> bytes:
    raw = raw.strip()
    if raw.startswith('"'):
        raw = raw.strip('"')
    raw = raw.replace('\\', '').replace('\n', '').replace('\r', '')
    return base64.b64decode(raw + '=' * (-len(raw) % 4))


def iter_samples():
    for name in sorted(os.listdir(OFF)):
        d = os.path.join(OFF, name)
        if not os.path.isdir(d):
            continue
        mp = os.path.join(d, '_meta.json')
        if not os.path.exists(mp):
            continue
        try:
            meta = json.load(io.open(mp, encoding='utf-8'))
        except Exception:
            continue
        for s in meta.get('samples', []):
            yield name, s, d


def cmd_verify(key):
    print('=' * 68)
    print(' 密钥校验')
    print('=' * 68)
    ok = bad = 0
    bad_list = []
    for cmd, s, d in iter_samples():
        enc = s.get('resp_enc') or ''
        p = os.path.join(d, f'{s["index"]:03d}.resp.enc.txt')
        if not enc or not os.path.exists(p):
            continue
        try:
            plain = decrypt(enc_body_to_bytes(io.open(p, encoding='utf-8').read()), int(enc), key)
            obj = json.loads(plain.decode('utf-8'))
            if isinstance(obj, dict) and 'serverInfo' in obj:
                ok += 1
            else:
                bad += 1
                bad_list.append(cmd)
        except Exception as e:
            bad += 1
            bad_list.append(f'{cmd} ({e})')
    print(f'  成功 {ok} / 失败 {bad}')
    if bad_list[:5]:
        print('  失败样例:', bad_list[:5])
    return ok, bad


def cmd_all(key):
    n = 0
    for cmd, s, d in iter_samples():
        outdir = os.path.join(PLAIN, cmd)
        os.makedirs(outdir, exist_ok=True)
        idx = s['index']
        # 响应
        renc = s.get('resp_enc') or ''
        rp = os.path.join(d, f'{idx:03d}.resp.enc.txt')
        if renc and os.path.exists(rp):
            try:
                plain = decrypt(enc_body_to_bytes(io.open(rp, encoding='utf-8').read()), int(renc), key)
                txt = plain.decode('utf-8')
                obj = json.loads(txt)
                io.open(os.path.join(outdir, f'{idx:03d}.resp.json'), 'w',
                        encoding='utf-8', newline='\n').write(
                    json.dumps(obj, ensure_ascii=False, indent=1))
                n += 1
            except Exception:
                pass
        # 请求
        qenc = s.get('req_enc') or ''
        qp = os.path.join(d, f'{idx:03d}.req.enc.txt')
        if qenc and os.path.exists(qp):
            try:
                plain = decrypt(enc_body_to_bytes(io.open(qp, encoding='utf-8').read()), int(qenc), key)
                obj = json.loads(plain.decode('utf-8'))
                io.open(os.path.join(outdir, f'{idx:03d}.req.json'), 'w',
                        encoding='utf-8', newline='\n').write(
                    json.dumps(obj, ensure_ascii=False, indent=1))
            except Exception:
                pass
    print(f'  已解密写出 {n} 个响应到 {PLAIN}')


def describe(obj, prefix='', depth=0, maxdepth=3):
    lines = []
    pad = '  ' * depth
    if isinstance(obj, dict):
        for k, v in obj.items():
            if isinstance(v, dict):
                lines.append(f'{pad}{k}: dict({len(v)})')
                if depth < maxdepth:
                    lines.extend(describe(v, '', depth + 1, maxdepth))
            elif isinstance(v, list):
                t = type(v[0]).__name__ if v else 'empty'
                lines.append(f'{pad}{k}: list[{len(v)}] ({t})')
                if v and isinstance(v[0], dict) and depth < maxdepth:
                    lines.append(f'{pad}  keys: {list(v[0].keys())[:14]}')
            else:
                s = repr(v)
                lines.append(f'{pad}{k}: {s[:70]}')
    return lines


def cmd_dump(key, cmd, limit=3):
    d = os.path.join(OFF, cmd)
    mp = os.path.join(d, '_meta.json')
    if not os.path.exists(mp):
        print(f'  命令 {cmd} 无样本')
        return
    meta = json.load(io.open(mp, encoding='utf-8'))
    print(f'=== {cmd}  （{meta["flow_count"]} 个样本）===')
    for s in meta['samples'][:limit]:
        idx = s['index']
        for side, ek in (('请求', 'req_enc'), ('响应', 'resp_enc')):
            enc = s.get(ek) or ''
            p = os.path.join(d, f'{idx:03d}.{"req" if side=="请求" else "resp"}.enc.txt')
            if not enc or not os.path.exists(p):
                continue
            plain = decrypt(enc_body_to_bytes(io.open(p, encoding='utf-8').read()), int(enc), key)
            txt = plain.decode('utf-8', 'replace')
            print()
            print(f'--- 样本 #{idx} {side}（{len(plain)} 字节明文）---')
            try:
                obj = json.loads(txt)
                for line in describe(obj):
                    print('   ' + line)
            except Exception:
                print('   ' + txt[:400])


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--verify', action='store_true')
    ap.add_argument('--all', action='store_true')
    ap.add_argument('--cmd', default='')
    ap.add_argument('--dump', action='store_true')
    ap.add_argument('--limit', type=int, default=3)
    args = ap.parse_args()

    key = load_key()
    print(f'密钥（{len(key)} 字节）: {key.hex()[:32]}…')
    print()

    if args.cmd:
        cmd_dump(key, args.cmd, args.limit)
        return 0
    if args.verify:
        ok, bad = cmd_verify(key)
        return 0 if bad == 0 else 1
    if args.all:
        ok, bad = cmd_verify(key)
        if bad:
            print('  存在失败样本，先排查')
            return 1
        cmd_all(key)
        return 0
    # 默认：校验 + 写出
    ok, bad = cmd_verify(key)
    if bad == 0:
        cmd_all(key)
    return 0 if bad == 0 else 1


if __name__ == '__main__':
    sys.exit(main())
