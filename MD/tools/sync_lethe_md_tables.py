# -*- coding: utf-8 -*-
"""把 Lethe 原版 dumpedData/limbus_data 的镜牢表同步到 PortableLethe static-data。

PortableLethe 的 OpenLethe 静态表是“资源路径式”平铺命名（如 mirrordungeon-08-extreme.json、
mirrordungeon-battle8-0.json），而 OpenLethe 服务器按 Lethe 的表名/目录读取
（static-data/battle-mirrordungeon/、static-data/abnormality-event/、
 static-data/mirrordungeon/mirrordungeon-07-extreme.json 等），导致镜牢事件、商店读空。

本脚本只复制 Lethe 原版镜牢相关目录，并补两个 OpenLethe 硬编码的兼容文件名。
不删除、不覆盖 PortableLethe 原有平铺文件（目录优先级更高，等价于“目录覆盖”）。
"""
import os
import shutil
import sys
import time

sys.stdout.reconfigure(encoding='utf-8', errors='replace')

SRC = r'D:\LetheLauncher-Distribution-7\BepInEx\plugins\Lethe\dumpedData\limbus_data'
DST = r'D:\Steam\steamapps\common\Limbus Company\PortableLethe\static\StaticData\static-data'

TABLES = [
    'abnormality-event',
    'battle-mirrordungeon',
    'mirrordungeon',
    'mirrordungeon-acquire-cost-in-battle',
    'mirrordungeon-battle-reward-case-group',
    'mirrordungeon-constraint',
    'mirrordungeon-egogift-droppool',
    'mirrordungeon-encounterinfo',
    'mirrordungeon-generatenodepool',
    'mirrordungeon-global-encounterinfo',
    'mirrordungeon-start-buffs',
    'mirrordungeon-theme-floor',
    'mirror-dungeon-common-data',
    'mirror-dungeon-egogift-observation-data',
    'mirror-dungeon-rental-formation',
    'event',
    'dungeonEvent',
    'ego-gift-mirrordungeon',
]

stamp = time.strftime('%Y%m%d-%H%M%S')
backup = os.path.join(DST, '_backup-md-sync-' + stamp)
os.makedirs(backup, exist_ok=True)
copied = []
for table in TABLES:
    src = os.path.join(SRC, table)
    dst = os.path.join(DST, table)
    if not os.path.isdir(src):
        print('[skip] 源缺失', table)
        continue
    if os.path.isdir(dst):
        shutil.copytree(dst, os.path.join(backup, table))
        shutil.rmtree(dst)
    shutil.copytree(src, dst)
    n = len([f for f in os.listdir(dst) if f.endswith('.json')])
    copied.append((table, n))
    print(f'[copy] {table:42s} {n:3d} 文件')

# OpenLethe 硬编码的两个文件名
def compat(src_rel, dst_rel):
    src = os.path.join(SRC, src_rel)
    dst = os.path.join(DST, dst_rel)
    if not os.path.exists(src):
        print('[skip] 兼容源缺失', src_rel)
        return
    if os.path.exists(dst):
        shutil.copy2(dst, os.path.join(backup, dst_rel.replace('\\', '_')))
    shutil.copy2(src, dst)
    print('[compat]', src_rel, '->', dst_rel)

compat(os.path.join('mirrordungeon', '3.json'),
       os.path.join('mirrordungeon', 'mirrordungeon-07-extreme.json'))
compat(os.path.join('mirrordungeon-constraint', '0.json'),
       os.path.join('mirrordungeon-constraint', 'mirrordungeon-constraint-07.json'))

print('\n完成：', len(copied), '个目录；备份', backup)
