# Gacha / 抽卡修复

本目录存放 PortableLethe / OpenLethe 的官方协议抽卡修复源码、抓包工具和说明。
**不发布 GitHub Release，仅作为源码与工具归档。**

## 内容

```text
src/Gacha.cs                    四个官方抽卡端点的实现
docs/抽卡实现.md                实现说明
docs/官服抽卡抓包分析.md        官服抓包分析
tools/start-capture-tls.ps1     官方 TLS 抓包启动
tools/stop-capture-tls.ps1      停止抓包
tools/mitm_capture.py           MITM 捕获
tools/extract_official_capture.py 从抓包归档提取官方 JSON
tools/decrypt_official.py       解密官方响应
```

## 端点

| 方法 | 端点 | 作用 |
|---|---|---|
POST | `/api/PlayGacha` | 单抽/十连 |
POST | `/api/UseGachaPityPoint` | 使用保底点数自选 |
POST | `/api/ClaimClosedGachaRewards` | 关闭卡池的保底点数 |
POST | `/log/GetGachaLogAll` | 抽卡历史 |

这些端点原先由 `StaticRoutes` 返回空结果；现在由 `Gacha.cs` 读取
`static-data/gacha` 实现。

## 行为

- 支付：按 `payments` 扣除 `requiredItemId × requiredNum`，不足返回 `NotEnoughItem`。
- 抽卡：按 `contents[].occupancyCaseList` 的 `DEFAULT` / `TENTH` /
  `COMPLETE_EGO_*` 权重抽取；十连的最后一抽使用 `TENTH`。
- 重复转换：
  - 1★/2★ 重复按官方碎片公式 `(id / 100) * 100 + 8`，数量 3/15；
  - 3★ 重复给 50 碎片；
  - EGO 重复为私服偏差：允许重复、给 50 碎片；
  - 1★/2★ 重复返回 `ex` 但不播放动画，3★/EGO 保留动画。
- 保底：
  - 每次抽取给该卡池 +1 pity；
  - 使用 `/api/UseGachaPityPoint` 按 catalog 的 `requiredPityPoint` 扣除并发放。
- 日志/保底持久化：
  `PortableLethe/server/data/limto-gacha-state.json`（单账号，最多 500 条）。

## 集成

1. 把 `src/Gacha.cs` 放入 `OpenLethe.Server/`；
2. 在 `Program.cs` 的 `MapStaticPackets()` 之前加入：
   ```csharp
   app.MapGacha();
   ```
3. 删除 `StaticRoutes.cs` 中四个 gacha 静态路由（避免重复映射）；
4. 重新构建 `OpenLethe.Server.dll`。

静态表要求：

```text
PortableLethe/static/StaticData/static-data/gacha/
  gacha-*.json
```

## 抓包

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\start-capture-tls.ps1 -Target official
python .\tools\extract_official_capture.py --archive
python .\tools\decrypt_official.py --all
```

抓包日志可能包含账号认证字段，**不要提交原始抓包归档、日志或 token**；本目录只保留脱敏文档和脚本。
