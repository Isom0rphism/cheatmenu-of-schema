"""
mitmproxy 插件：把每个请求/响应写成可读文件 + 汇总表。

用途：
  A-3 抓官服真实契约（/api/* 的请求与响应）

与旧版（A-2 抓私服）的差异：
  旧版用【域名白名单】（lethelc.site），官服域名是 limbuscompany.com / projmoon.com，
  白名单会导致全部漏抓。现改为【噪音黑名单】——除已知无关域名外全部记录，
  并额外输出 summary.tsv，便于快速看出到底出现了哪些主机。

输出目录由环境变量 MITM_OUT 指定（默认 ./logs/mitm）。

产物：
  <序号>_<方法>_<路径>.log   每个 flow 一份可读文件
  summary.tsv               全部 flow 的一行摘要（主机/路径/状态/大小）
  hosts.txt                 出现过的所有主机（去重计数）
"""

import json
import os
import re

from mitmproxy import http

OUT = os.environ.get("MITM_OUT", os.path.join(os.getcwd(), "logs", "mitm"))

# ── 噪音域名：明确无关，不记录 ────────────────────────────────
# 只排除与游戏无关的系统/统计/更新类域名。
# 注意：不要排除 cloudflare / akamai / amazonaws 等 CDN，
#       游戏的静态资源可能挂在上面。
NOISE = re.compile(
    r"("
    r"unity3d\.com|unity\.com|"
    r"google-analytics\.com|googletagmanager\.com|gstatic\.com|googleapis\.com|"
    r"google\.com|gvt1\.com|"
    r"microsoft\.com|msn\.cn|msn\.com|bing\.net|bing\.com|"
    r"edge\.microsoft|substrate\.office|office\.com|"
    r"windowsupdate\.com|windows\.com|live\.com|"
    r"mozilla\.(com|net|org)|"
    r"apple\.com|icloud\.com|"
    r"steamstatic\.com|steamcommunity\.com|steampowered\.com|"
    r"akamaihd\.net|adobe\.com|"
    r"jsdelivr\.net|cloudflareinsights\.com|"
    r"avast\.com|eset\.com|kaspersky|"
    r"dropbox\.com|slack\.com|discord\.com|discordapp\.(com|net)"
    r")",
    re.I,
)

# 允许用环境变量覆盖（逗号分隔额外的噪音域名）
_extra = os.environ.get("MITM_NOISE", "").strip()
if _extra:
    NOISE = re.compile(NOISE.pattern.rstrip(")") + "|" + "|".join(
        re.escape(x.strip()) for x in _extra.split(",") if x.strip()) + ")", re.I)

# 只记录这些扩展名/长度上限内还算"文档"的响应；二进制仍记录但只存长度
MAX_TEXT = 2 * 1024 * 1024  # 2 MB，超过只记长度不存正文

Counter = {"n": 0}
HostCount = {}


def _safe(s: str) -> str:
    s = re.sub(r"[^A-Za-z0-9_.\-]+", "_", s)
    return s[:80] or "root"


def _pretty(text: str) -> str:
    t = text.strip()
    if not t:
        return ""
    if t[0] in "{[":
        try:
            return json.dumps(json.loads(t), ensure_ascii=False, indent=2)
        except Exception:
            return text
    return text


def response(flow: http.HTTPFlow) -> None:
    host = flow.request.host or ""
    if NOISE.search(host):
        return

    Counter["n"] += 1
    HostCount[host] = HostCount.get(host, 0) + 1
    os.makedirs(OUT, exist_ok=True)

    # ── 请求体 ──
    req_len = len(flow.request.content or b"")
    req_text = ""
    if req_len and req_len <= MAX_TEXT:
        try:
            req_text = (flow.request.content or b"").decode("utf-8", "replace")
        except Exception:
            req_text = f"<{req_len} bytes>"
    elif req_len:
        req_text = f"<{req_len} bytes，超过 {MAX_TEXT} 未存正文>"

    # ── 响应体 ──
    status = flow.response.status_code if flow.response else -1
    resp_len = 0
    resp_text = ""
    if flow.response is not None and flow.response.content:
        resp_len = len(flow.response.content)
        if resp_len <= MAX_TEXT:
            try:
                resp_text = flow.response.content.decode("utf-8", "replace")
            except Exception:
                resp_text = f"<{resp_len} bytes>"
        else:
            resp_text = f"<{resp_len} bytes，超过 {MAX_TEXT} 未存正文>"

    path = flow.request.path.split("?")[0]
    query = flow.request.path[len(path):]
    name = f"{Counter['n']:04d}_{_safe(flow.request.method)}_{_safe(host)}_{_safe(path)}.log"
    full = os.path.join(OUT, name)

    # ── 加密元信息（官服关键）──
    # 官服 enablePacketCrypt=true，包体是 base64 密文，
    # 解密需要各自的 encryptedTime（毫秒时间戳），它放在 content-encrypted 头里。
    req_enc = flow.request.headers.get("content-encrypted", "")
    resp_enc = ""
    if flow.response is not None:
        resp_enc = flow.response.headers.get("content-encrypted", "")

    lines = [
        f"序号: {Counter['n']}",
        f"主机: {host}",
        f"方法: {flow.request.method}",
        f"URL: {flow.request.pretty_url}",
        f"状态: {status}",
        f"请求体长度: {req_len}",
        f"响应体长度: {resp_len}",
        f"请求加密时间: {req_enc}",
        f"响应加密时间: {resp_enc}",
        "--- 请求头 ---",
        "\n".join(f"{k}: {v}" for k, v in flow.request.headers.items()),
        "--- 响应头 ---",
        "\n".join(f"{k}: {v}" for k, v in flow.response.headers.items()) if flow.response is not None else "",
        "--- 请求体 ---",
        _pretty(req_text),
        "--- 响应体 ---",
        _pretty(resp_text),
    ]
    with open(full, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")

    # ── 汇总表 ──
    with open(os.path.join(OUT, "summary.tsv"), "a", encoding="utf-8") as f:
        f.write("\t".join([
            str(Counter["n"]), host, flow.request.method, path + query,
            str(status), str(req_len), str(resp_len), req_enc, resp_enc, name,
        ]) + "\n")

    # ── 主机清单 ──
    with open(os.path.join(OUT, "hosts.txt"), "w", encoding="utf-8") as f:
        for h, c in sorted(HostCount.items(), key=lambda x: -x[1]):
            f.write(f"{c:6d}  {h}\n")

    print(f"[capture] {flow.request.method} {host}{path} -> {status}  "
          f"req={req_len}B resp={resp_len}B")
