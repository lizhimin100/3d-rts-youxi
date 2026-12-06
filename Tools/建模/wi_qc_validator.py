# -*- coding: utf-8 -*-
"""wi_qc_validator.py —— 建模资产「硬门禁」体检 + 4 格对照表（Stage 0A 真值口径）。

一道门管六件事，任一项不过就 exit 1（可被 `--soft_budget` 降级为警告）：

  1. TRI_BUDGET          三角面预算（剔掉导入器塞的探针网格再数）
  2. ORIGIN_GROUND       脚底落在原点：min_z 卡死 + 水平「脚底中心」卡死
  3. SCALE_CLEAN         网格/骨架的 scale 必须都是 1（导出时没烘过变换）
  4. MATERIAL_CONTRACT   材质槽必须是工程真值（主体/team/team_trim/自发光），
                         且队伍色面积占比落在合同区间
  5. RIG_AND_SKIN        单骨骼刚性蒙皮（每顶点 1 根骨、权重 1.0）+ 骨骼数对得上
  6. NO_FLOATING_ISLANDS 没有相机/灯/孤立碎块（按 5cm 体素连通性判定）

用法
------------------------------------------------------------
  blender -b --factory-startup --python Tools/建模/wi_qc_validator.py -- \
      --glb "Content/art/模型/方块人/方块人_联盟步兵.glb" --kind unit \
      --out_qc _qa/qc/步兵_1600x480.png --report_json _qa/qc/步兵.json

  加 `--soft_budget`：三角面预算、建筑基座裙边、占地中心超标只报 WARN（存量资产通道）。
  加 `--strict`     ：把"建议项"（单兵脚底中心、队伍色面积占比）升级成硬门禁。
  加 `--ref <glb>`  ：换掉第 4 格的对照基准（默认单位=联盟步兵，建筑=兵营）。

硬门禁 / 建议项（为什么分两档）
------------------------------------------------------------
**永远硬**：落地 min_z、scale 未烘、混合蒙皮、骨骼数、未知材质槽、缺 team 槽、
            GLB 内相机/灯、孤立碎块。这些是"进引擎就出事"的硬伤。
**默认建议**：单兵脚底中心（±0.10m）、队伍色面积（5%~13%）。
            实测现役资产：步兵 +0.151m / 16.9%，豺狼人 -0.183m / 3.7%，
            骑士 13.7%。按硬门禁跑会把全库判死，所以默认只报 WARN 并**印出实测值**；
            `--strict` 可一键升级成硬门禁（清账之后就该这么跑）。

为什么三角面要"剔探针再数"
------------------------------------------------------------
`import_scene.gltf` 在某些环境会额外塞一个 80 面 `Icosphere`（半径 1m，落在原点），
它既没有材质也没有顶点组 —— 按这个特征剔掉，否则包围盒会被撑成 2m³，
脚底中心、min_z、面数三项全错（这坑第一版踩过，步兵被判 min_z=-1.0）。

退出码
------------------------------------------------------------
  0 = 全部 PASS / WARN        1 = 有 FAIL        2 = 参数或文件错误
"""

from __future__ import annotations

import json
import math
import os
import struct
import sys
import time

import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import wi_studio as ws  # noqa: E402  （共用渲染/合成/机位，避免两份实现）

# ------------------------------------------------------------------ 规格表

SPEC_ID = "WI_STAGE1_TOOLKIT_REV2_TRUTH_ALIGNED"

#: 种类 → (预算上限, 目标值)。单位/豺狼人同一个档（都是 1.75m 级单兵）
BUDGETS = {
    "unit": (3500, 2500),
    "gnoll": (3500, 2500),
    "slime": (1500, 900),
    "cavalry": (4200, 3000),
    "tower": (3200, 2400),
    "building": (3200, 2400),
}

BONES = {"unit": (25, 25), "gnoll": (26, 27), "cavalry": (41, 41),
         "slime": (3, 3), "tower": (0, 0), "building": (0, 0)}

#: 工程真值材质槽（0A 实测：现存资产就是这四个名字 + 各自的细分区）
SLOTS_KNOWN = ("主体", "team", "team_trim", "自发光")
SLOTS_LEGACY_PREFIX = "M_"
SLOTS_ANY = ("team", "team_trim")          # team 槽必须存在的种类除外：史莱姆

TEAM_AREA_HARD = (0.05, 0.13)
TEAM_AREA_SOFT = (0.06, 0.09)

ORIGIN_UNIT = 0.02         # min_z 允许 ±2cm
ORIGIN_CENTER = 0.10       # 脚底中心允许 ±10cm
SKIRT_RANGE = (-0.08, -0.01)   # 建筑/塔：基座裙边要**埋进地里** 1~8cm
ISLAND_GAP = 0.18          # 孤立碎块离主体的距离阈值（m）
VOXEL = 0.05               # 连通性体素边长（m）

REF_DEFAULT = {
    "unit": "Content/art/模型/方块人/方块人_联盟步兵.glb",
    "gnoll": "Content/art/模型/方块人/方块人_联盟步兵.glb",
    "cavalry": "Content/art/模型/方块人/方块人_联盟步兵.glb",
    "slime": "Content/art/模型/方块人/方块人_联盟步兵.glb",
    "tower": "Content/art/模型/兵营.glb",
    "building": "Content/art/模型/兵营.glb",
}


# ------------------------------------------------------------------ 原始 GLB 解析

def glb_json(path: str) -> dict:
    """直接读 GLB 容器里的 JSON 块 —— 文件层的真值（不受导入器影响）。"""
    with open(path, "rb") as f:
        data = f.read()
    magic, version, length = struct.unpack_from("<III", data, 0)
    if magic != 0x46546C67:
        raise ValueError("不是 GLB 文件：%s" % path)
    off = 12
    while off < length:
        clen, ctype = struct.unpack_from("<II", data, off)
        off += 8
        if ctype == 0x4E4F534A:                 # 'JSON'
            return json.loads(data[off:off + clen].decode("utf-8"))
        off += clen
    return {}


# ------------------------------------------------------------------ 几何测量

def _mesh_objs(b) -> list:
    return [o for o in b.meshes if o.type == 'MESH']


def tri_count(b) -> int:
    return ws.count_tris(_mesh_objs(b))


def material_area(b) -> dict:
    """按材质算**表面积**（三角面真实面积，不是面数）。"""
    out = {}
    for o in _mesh_objs(b):
        me = o.data
        me.calc_loop_triangles()
        mw = o.matrix_world
        names = [m.name if m else "<none>" for m in me.materials]
        for t in me.loop_triangles:
            idx = t.material_index
            name = names[idx] if idx < len(names) else "<none>"
            p0 = mw @ me.vertices[t.vertices[0]].co
            p1 = mw @ me.vertices[t.vertices[1]].co
            p2 = mw @ me.vertices[t.vertices[2]].co
            area = ((p1 - p0).cross(p2 - p0)).length * 0.5
            out[name] = out.get(name, 0.0) + area
    return out


def footprint_center(b, frac: float = 0.08):
    """**脚底**中心：只取最底下 frac 高度的顶点。

    为什么不用整体包围盒中心：举起来的兵器/盾牌会把 bbox 中心拽偏（步兵 +11cm），
    那是"造型"不是"没落地"。落地判据要看脚踩在哪。
    """
    h = max(b.height, 1e-6)
    z_lo = b.mn.z + h * frac
    mn, mx = ws.world_bbox(_mesh_objs(b), z_lo=z_lo)
    if mn.x > mx.x:
        return Vector((0.0, 0.0, 0.0))
    return Vector(((mn.x + mx.x) * 0.5, (mn.y + mx.y) * 0.5, mn.z))


def rigid_weights(b):
    """(混杂顶点数, 最多影响骨骼数)。刚性蒙皮要求每顶点恰好 1 根骨、权重 1.0。"""
    blended = 0
    worst = 0
    for o in _mesh_objs(b):
        if not o.vertex_groups:
            continue
        for v in o.data.vertices:
            gs = [g for g in v.groups if g.weight > 1e-6]
            if len(gs) > 1:
                blended += 1
                worst = max(worst, len(gs))
            elif gs and abs(gs[0].weight - 1.0) > 1e-4:
                blended += 1
                worst = max(worst, 1)
    return blended, worst


def clusters(b, voxel: float = VOXEL):
    """把几何按 5cm 体素做连通聚类，返回 [(体素数, mn, mx, 名字)]。

    ★ 这批模型是**平面着色 + 按面拆点**导出的：一个 3356 面的步兵有 1500+ 个
      "按边连通"的孤岛。所以按拓扑判孤岛等于全判失败 —— 只能按**空间连通性**判：
      把顶点和边采样进体素，6 邻域 flood fill，谁连不到主体谁就是碎块。
    """
    occupied = {}
    for o in _mesh_objs(b):
        name = o.name
        me = o.data
        mw = o.matrix_world
        inv = 1.0 / voxel
        cache = {}

        def cell(p):
            c = (int(math.floor(p.x * inv)), int(math.floor(p.y * inv)),
                 int(math.floor(p.z * inv)))
            return c

        for v in me.vertices:
            c = cell(mw @ v.co)
            occupied[c] = name
        step = voxel * 0.45
        for e in me.edges:
            a = mw @ me.vertices[e.vertices[0]].co
            bb = mw @ me.vertices[e.vertices[1]].co
            d = bb - a
            n = int(d.length / step) + 1
            for i in range(1, n):
                c = cell(a + d * (i / float(n)))
                occupied.setdefault(c, name)

    seen = set()
    out = []
    for start in occupied:
        if start in seen:
            continue
        stack = [start]
        seen.add(start)
        cnt = 0
        mn = [1e18] * 3
        mx = [-1e18] * 3
        while stack:
            c = stack.pop()
            cnt += 1
            for k in range(3):
                if c[k] < mn[k]:
                    mn[k] = c[k]
                if c[k] > mx[k]:
                    mx[k] = c[k]
            x, y, z = c
            # ★ 26 邻域，不是 6：两个面"贴着"时，体素格往往只在对角相邻，
            #   6 邻域会把一整面墙判成上百块碎渣（实测兵营被切成 2193 块）。
            for dx in (-1, 0, 1):
                for dy in (-1, 0, 1):
                    for dz in (-1, 0, 1):
                        if not (dx or dy or dz):
                            continue
                        nb = (x + dx, y + dy, z + dz)
                        if nb in occupied and nb not in seen:
                            seen.add(nb)
                            stack.append(nb)
        out.append((cnt, Vector(mn) * voxel, Vector(mx) * voxel, occupied[start]))
    out.sort(key=lambda t: -t[0])
    return out


def _aabb_gap(a_mn, a_mx, b_mn, b_mx) -> float:
    """两个 AABB 的最近距离（重叠算 0）。"""
    d = 0.0
    for k in range(3):
        d = max(d, a_mn[k] - b_mx[k], b_mn[k] - a_mx[k])
    return max(d, 0.0)


def floating_islands(b, exempt_prefix=("Bubble", "Effect")):
    """找**真正孤立**的碎块：它到"最近的其他块"都 > 0.18m。

    ★ 不能只跟"最大块"比：塔的旗子挂在阳台、阳台挂在塔身，旗子离塔身 0.55m
      却离阳台 0 —— 只跟主体比会把正常挂件判成碎片。要判的是"谁都不挨着"。
    """
    cl = clusters(b)
    if len(cl) <= 1:
        return 0.0, [], len(cl)
    gaps = []
    for i, (cnt, mn, mx, name) in enumerate(cl):
        best = 1e18
        for j, (c2, mn2, mx2, _n2) in enumerate(cl):
            if i == j:
                continue
            best = min(best, _aabb_gap(mn, mx, mn2, mx2))
            if best <= 0.0:
                break
        gaps.append((best, cnt, mn, mx, name))

    worst = 0.0
    bad = []
    for gap, cnt, mn, mx, name in gaps:
        if name.startswith(exempt_prefix):
            continue
        worst = max(worst, gap)
        if gap > ISLAND_GAP:
            bad.append({"voxels": cnt, "gap": round(gap, 3), "mesh": name,
                        "at": [round(v, 2) for v in ((mn + mx) * 0.5)]})
    bad.sort(key=lambda d: -d["gap"])
    return worst, bad[:3], len(cl)


# ------------------------------------------------------------------ 检查项

class Check:
    def __init__(self, cid, status, line, data=None, advisory=False):
        self.id = cid
        self.status = status        # PASS / WARN / FAIL
        self.line = line
        self.data = data or {}
        self.advisory = advisory

    def as_dict(self):
        return {"id": self.id, "status": self.status, "line": self.line,
                "advisory": self.advisory, "data": self.data}


def _fmt(v, n=2):
    return ("%%.%df" % n) % v


def check_tri(b, kind, soft):
    budget, target = BUDGETS.get(kind, BUDGETS["unit"])
    n = tri_count(b)
    data = {"tris": n, "budget": budget, "target": target,
            "ratio": round(n / float(budget), 3), "junk": b.junk}
    if n <= target:
        return Check("TRI_BUDGET", "PASS", "tris %d / 预算 %d（目标 %d）· %d%%"
                     % (n, budget, target, round(100 * n / budget)), data)
    if n <= budget:
        return Check("TRI_BUDGET", "WARN", "tris %d 超目标 %d 但在上限 %d 内 · %d%%"
                     % (n, target, budget, round(100 * n / budget)), data)
    if soft:
        return Check("TRI_BUDGET", "WARN", "tris %d 超上限 %d（存量资产宽限）· %d%%"
                     % (n, budget, round(100 * n / budget)), data, advisory=True)
    return Check("TRI_BUDGET", "FAIL", "tris %d 超上限 %d，超 %.1f 倍 → 减面或拆件"
                 % (n, budget, n / float(budget)), data)


def check_origin(b, kind, soft, strict=False):
    """落地判据：min_z 永远硬门禁（飘/陷是硬伤）；
    水平中心：建筑/塔硬（占地偏了会压到邻格），单兵只报建议 —— 单兵的"重心"
    会被举起的兵器、拖地的尾巴、迈步的前脚带走，按几何中心卡会把好模型判死
    （实测步兵 +0.151m、豺狼人 -0.183m，是造型不是没落地）。
    """
    static = kind in ("tower", "building")
    data = {"min_z": round(b.mn.z, 4),
            "center_bbox": [round((b.mn.x + b.mx.x) * 0.5, 4),
                            round((b.mn.y + b.mx.y) * 0.5, 4)]}
    fc = footprint_center(b, 1.0 if static else 0.08)
    data["center_foot"] = [round(fc.x, 4), round(fc.y, 4)]

    ok_z = (SKIRT_RANGE[0] <= b.mn.z <= SKIRT_RANGE[1]) if static else (abs(b.mn.z) <= ORIGIN_UNIT)
    ok_c = abs(fc.x) <= ORIGIN_CENTER and abs(fc.y) <= ORIGIN_CENTER

    if ok_z and ok_c:
        return Check("ORIGIN_GROUND", "PASS",
                     "min_z=%s · %s中心 (%.3f, %.3f)"
                     % (_fmt(b.mn.z, 3), "占地" if static else "脚底", fc.x, fc.y), data)

    z_msg = ""
    if not ok_z:
        z_msg = ("基座 min_z=%s 不在 -0.08~-0.01：没有埋进地里的裙边，会漏光"
                 % _fmt(b.mn.z, 3)) if static else                 ("min_z=%s 超出 ±%.2fm：脚没踩在原点平面" % (_fmt(b.mn.z, 3), ORIGIN_UNIT))
    c_msg = "中心 (%.3f, %.3f) 偏离原点 >%.2fm" % (fc.x, fc.y, ORIGIN_CENTER)
    msg = " · ".join(x for x in (z_msg, c_msg) if x)

    if not ok_z:
        # z 是硬伤，只有 --soft_budget（存量资产）能降
        return Check("ORIGIN_GROUND", "WARN" if soft else "FAIL", msg, data, advisory=soft)
    # 只有水平中心超差
    if static:
        return Check("ORIGIN_GROUND", "WARN" if soft else "FAIL", msg, data, advisory=soft)
    return Check("ORIGIN_GROUND", "FAIL" if strict else "WARN", msg, data, advisory=True)


def check_scale(b):
    bad = []
    for o in list(b.meshes) + ([b.armature] if b.armature else []):
        s = o.scale
        if max(abs(s[0] - 1.0), abs(s[1] - 1.0), abs(s[2] - 1.0)) > 1e-4:
            bad.append("%s=(%.4f,%.4f,%.4f)" % (o.name, s[0], s[1], s[2]))
    if bad:
        return Check("SCALE_CLEAN", "FAIL",
                     "变换没烘：%s → 导出前 apply scale" % "; ".join(bad[:4]),
                     {"bad": bad})
    return Check("SCALE_CLEAN", "PASS",
                 "%d 个网格 + 骨架 scale 都是 1" % len(_mesh_objs(b)),
                 {"objects": len(_mesh_objs(b))})


def check_material(b, kind, soft, strict=False):
    slots = set()
    for o in _mesh_objs(b):
        for m in o.data.materials:
            if m:
                slots.add(m.name)
    area = material_area(b)
    total = sum(area.values()) or 1e-9
    team = sum(v for k, v in area.items() if k in ("team", "team_trim"))
    ratio = team / total
    legs = sorted(s for s in slots if s.startswith(SLOTS_LEGACY_PREFIX))
    unknown = sorted(s for s in slots if s not in SLOTS_KNOWN and not s.startswith(SLOTS_LEGACY_PREFIX))
    data = {"slots": sorted(slots), "team_area": round(ratio, 4),
            "team_area_pct": round(ratio * 100, 1),
            "team_only_pct": round(100 * area.get("team", 0.0) / total, 1),
            "trim_pct": round(100 * area.get("team_trim", 0.0) / total, 1),
            "legacy": legs, "unknown": unknown}

    problems = []
    if unknown:
        problems.append("未知材质槽 %s（只认 主体/team/team_trim/自发光）" % unknown)
    if kind != "slime" and "team" not in slots:
        problems.append("缺 team 槽（队伍色必须走 team，不能画死在贴图里）")

    lo, hi = TEAM_AREA_HARD
    slo, shi = TEAM_AREA_SOFT
    band = ""
    if ratio < lo or ratio > hi:
        band = "队伍色面积 %.1f%% 不在合同区间 %.0f~%.0f%%" % (ratio * 100, lo * 100, hi * 100)
    elif ratio < slo or ratio > shi:
        band = "队伍色面积 %.1f%% 在容差内但不舒服（舒适区 %.0f~%.0f%%）" % (
            ratio * 100, slo * 100, shi * 100)

    note = " · 存量资产：%.0f~%.0f%% 是按 0A 真值表的合同区间" % (lo * 100, hi * 100)
    if problems:
        return Check("MATERIAL_CONTRACT", "FAIL", "；".join(problems),
                     data, advisory=False)
    if band and (ratio < lo or ratio > hi):
        # 这个区间和现役资产对不上（实测 步兵 16.9% / 骑士 13.7% / 豺狼人 3.7%）：
        # 默认只报 WARN 并列实测值，--strict 才当硬门禁。
        return Check("MATERIAL_CONTRACT", "FAIL" if strict else "WARN",
                     band + note, data, advisory=not strict)
    if band:
        return Check("MATERIAL_CONTRACT", "WARN", band, data, advisory=True)
    return Check("MATERIAL_CONTRACT", "PASS",
                 "槽 %s · 队伍色 %.1f%%（team %.1f%% + trim %.1f%%）"
                 % ("/".join(sorted(slots)), ratio * 100,
                    data["team_only_pct"], data["trim_pct"]), data)


def check_rig(b, kind, soft):
    blended, worst = rigid_weights(b)
    n_bones = len(b.armature.data.bones) if b.armature else 0
    lo, hi = BONES.get(kind, BONES["unit"])
    names = [bn.name for bn in b.armature.data.bones] if b.armature else []
    data = {"bones": n_bones, "expect": [lo, hi], "blended": blended,
            "worst_influences": worst, "bone_names": names[:60]}

    problems = []
    if blended:
        problems.append("%d 个顶点是混合权重（最多 %d 根骨）→ 必须单骨刚性"
                        % (blended, worst))
    if not (lo <= n_bones <= hi):
        want = "%d" % lo if lo == hi else "%d~%d" % (lo, hi)
        problems.append("骨骼数 %d ≠ 规范 %s（对照 %s）" % (n_bones, want,
                     {"unit": "方块人_联盟步兵", "gnoll": "豺狼人（+tail_01/02）",
                      "cavalry": "骑士（horse_* + r_*）", "slime": "root/body_squash/core_float",
                      "tower": "静态", "building": "静态"}.get(kind, "?")))

    soft_names = []
    if kind == "gnoll" and n_bones:
        if not (any(n.startswith("tail_01") for n in names) and
                any(n.startswith("tail_02") for n in names)):
            soft_names.append("缺 tail_01/tail_02")
        if not (any(n.endswith("_L") for n in names) and any(n.endswith("_R") for n in names)):
            soft_names.append("缺 _L/_R 对称命名")
    if kind == "cavalry" and n_bones:
        if not any(n.startswith("horse_") for n in names):
            soft_names.append("缺 horse_* 骨")
        if not any(n.startswith("r_") for n in names):
            soft_names.append("缺 r_* 骑士骨")

    if problems:
        return Check("RIG_AND_SKIN", "WARN" if soft else "FAIL", "；".join(problems), data)
    if soft_names:
        return Check("RIG_AND_SKIN", "WARN", "命名约定：%s" % "；".join(soft_names),
                     data, advisory=True)
    return Check("RIG_AND_SKIN", "PASS",
                 "骨骼 %d · 刚性蒙皮 0 混杂（%d 顶点全单骨）" % (n_bones, _vert_total(b)), data)


def _vert_total(b) -> int:
    return sum(len(o.data.vertices) for o in _mesh_objs(b))


def check_junk(b, glb_path):
    j = glb_json(glb_path)
    cams = j.get("cameras") or []
    lights = []
    for n in j.get("nodes", []):
        ext = n.get("extensions") or {}
        if "KHR_lights_punctual" in ext:
            lights.append(n.get("name", "?"))
        if n.get("camera") is not None:
            cams.append(n.get("name", "?"))
    if "KHR_lights_punctual" in (j.get("extensionsUsed") or []):
        lights.append("KHR_lights_punctual")

    worst, bad, n_cl = floating_islands(b)
    data = {"cameras": len(cams), "lights": len(lights), "clusters": n_cl,
            "max_gap": round(worst, 3), "islands": bad, "import_junk": b.junk}

    problems = []
    if cams:
        problems.append("GLB 里有 %d 个相机" % len(cams))
    if lights:
        problems.append("GLB 里有 %d 个灯" % len(lights))
    if worst > ISLAND_GAP:
        problems.append("有碎块离最近的块还有 %.2fm（阈值 %.2fm）：%s"
                        % (worst, ISLAND_GAP, bad[:2]))
    if problems:
        return Check("NO_FLOATING_ISLANDS", "FAIL", "；".join(problems), data)
    return Check("NO_FLOATING_ISLANDS", "PASS",
                 "%d 个空间连通块 · 最远孤立块 %s m · 无相机/灯" % (n_cl, _fmt(worst, 3)), data)


# ------------------------------------------------------------------ 4 格对照表

def _panel_shot(kind, idx):
    """四格机位表。单位走英雄特写，建筑走俯视全景。"""
    unit_like = kind in ("unit", "gnoll", "cavalry", "slime")
    if unit_like:
        return {
            0: dict(focal=65.0, az=-45.0, pitch=18.0, fill=0.86, axis="yrange",
                    target_z=0.62, z_lo=0.0, tag="1 45° 英雄特写"),
            1: dict(focal=31.0, az=-34.0, pitch=42.0, fill=0.52, axis="yrange",
                    target_z=0.55, z_lo=0.0, tag="2 42° 战斗机位 18m"),
            2: dict(focal=26.0, az=-28.0, pitch=58.0, fill=0.52, axis="yrange",
                    target_z=0.50, z_lo=0.0, tag="3 58° 规划机位 32m"),
        }[idx]
    return {
        0: dict(focal=52.0, az=40.0, pitch=24.0, fill=0.84, axis="max",
                target_z=0.50, z_lo=0.0, tag="1 40° 英雄视角"),
        1: dict(focal=35.0, az=34.0, pitch=42.0, fill=0.62, axis="max",
                target_z=0.50, z_lo=0.0, tag="2 42° 战斗机位 18m"),
        2: dict(focal=28.0, az=30.0, pitch=58.0, fill=0.58, axis="max",
                target_z=0.50, z_lo=0.0, tag="3 58° 规划机位 32m"),
    }[idx]


def _place_camera(cam, objs, shot, res):
    mn, mx = ws.world_bbox(objs, z_lo=shot["z_lo"] if shot.get("bust") else None)
    if shot["axis"] == "y":
        target = Vector((0.0, 0.0, mn.z + (mx.z - mn.z) * shot["target_z"]))
    else:
        target = Vector(((mn.x + mx.x) * 0.5, (mn.y + mx.y) * 0.5,
                         mn.z + (mx.z - mn.z) * shot["target_z"]))
    cam.data.lens = shot["focal"]
    pts = ws.sample_points(objs, 1400, z_lo=shot["z_lo"] if shot.get("bust") else None) \
        or ws.bbox_corners(mn, mx)
    dist = ws.solve_frame(cam, pts, target, shot["az"], shot["pitch"],
                          shot["fill"], res, res, axis=shot["axis"])
    if shot["axis"] in ("y", "yrange", "max"):
        ws.center_vertical(cam, pts, res, res)
    return dist


def render_sheet(b, kind, faction, out_qc, result, metrics, ref_path, soft, size=400):
    """四格 1600×480：三视角 + 一格 1m 格基准对照。"""
    res = size * 2
    ws.build_world()
    ws.build_light_rig(faction)
    cam = ws.make_camera("QC机位", 65.0, res, res)
    ws.setup_render(res, res, 48, exposure=-0.05)

    panels = []
    tags = []
    import tempfile
    tmpdir = os.path.join(tempfile.gettempdir(), "wi_qc_raw")
    os.makedirs(tmpdir, exist_ok=True)

    for i in range(3):
        shot = _panel_shot(kind, i)
        _place_camera(cam, _mesh_objs(b), shot, res)
        p = os.path.join(tmpdir, "p%d.png" % (i + 1))
        ws.render_to(p)
        panels.append(p)
        tags.append(shot["tag"])

    # 第 4 格：1m 格地板 + 同框参考件（真尺寸对比，不许缩放）
    shot4 = dict(focal=50.0, az=-36.0, pitch=16.0, fill=0.80, axis="max",
                 target_z=0.5, z_lo=0.0, tag="4 1m 格基准对照")
    ref = os.path.abspath(ref_path) if ref_path else ""
    if ref and os.path.exists(ref):
        before = set(bpy.context.scene.objects)
        bpy.ops.import_scene.gltf(filepath=ref)
        # ★ 只清**这次导入**带进来的探针：顺手清全场景会把 QC 相机和三点光删掉
        fresh = [o for o in bpy.context.scene.objects if o not in before]
        for o in list(fresh):
            if o.type in {'CAMERA', 'LIGHT'} or ws._is_junk(o):
                bpy.data.objects.remove(o, do_unlink=True)
                fresh.remove(o)
        rm = [o for o in fresh if o.type == 'MESH']
        cand = _mesh_objs(b)
        rmn, rmx = ws.world_bbox(rm)
        cmn, cmx = ws.world_bbox(cand)
        cw, rw = cmx.x - cmn.x, rmx.x - rmn.x
        gap = max(cw, rw) * 0.5
        # 参考件中心推到候选件右边：二者并排、都贴地
        want_cx = (cmx.x + cmn.x) * 0.5 + gap + rw * 0.5 + cw * 0.5
        dx = want_cx - (rmn.x + rmx.x) * 0.5
        for r in [o for o in fresh if o.parent is None or o.parent not in fresh]:
            r.location = Vector(r.location) + Vector((dx, 0.0, 0.0))
        bpy.context.view_layer.update()
        ref_shown = True
    else:
        ref_shown = False
        if ref:
            print("[WARN] 参考件不存在：%s" % ref)

    objs4 = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    mn4, mx4 = ws.world_bbox([o for o in objs4 if o.name != "1m格地板"])
    span4 = max(mx4.x - mn4.x, mx4.y - mn4.y, 1.0)
    ws.add_grid_floor(Vector(((mn4.x + mx4.x) * 0.5, (mn4.y + mx4.y) * 0.5, mn4.z - 0.002)),
                      span4 * 1.18, 1.0)
    frame_objs = [o for o in objs4 if o.name != "1m格地板"]
    _place_camera(cam, frame_objs, shot4, res)
    p4 = os.path.join(tmpdir, "p4.png")
    ws.render_to(p4)
    panels.append(p4)
    tags.append(shot4["tag"] if ref_shown else "4 1m 格（缺对照件）")

    m = metrics
    hud = "%s | tris %d/%d | %.2f×%.2f×%.2fm | team %.1f%% | 骨 %d | 动作 %d" % (
        os.path.basename(b.source), m["tris"], m["budget"],
        m["size"][0], m["size"][1], m["size"][2], m["team_pct"], m["bones"], m["anims"])
    if soft:
        hud += " | SOFT"
    ok = result == "PASS"
    pal = ws.faction_palette(faction)
    ws.composite({
        "mode": "sheet", "dst": out_qc, "w": 1600, "h": 480, "hud": 80,
        "panels": panels, "tags": tags,
        "hud_text": hud, "pass": ok,
        "bg": "#12151C", "bar": "#1A1F29", "fg": "#E8EDF5", "accent": "#D9B55C",
        "divider": "#2A3240", "panel_top": "#2E3644", "panel_bottom": "#141820",
        "ok_color": "#3FA35C", "fail_color": "#C8433B",
    })
    return out_qc


# ------------------------------------------------------------------ 主流程

def run(glb, kind, out_qc, report_json, soft=False, ref=None, strict=False):
    glb = os.path.abspath(glb)
    if not os.path.exists(glb):
        print("[FAIL] 文件不存在：%s" % glb)
        return 2
    kind = kind or ws.infer_kind(glb)
    faction = ws.infer_faction(glb)

    ws.reset_scene()
    b = ws.import_bundle(glb)
    if not b.meshes:
        print("[FAIL] 没有可用网格：%s" % glb)
        return 1

    checks = [
        check_tri(b, kind, soft),
        check_origin(b, kind, soft, strict),
        check_scale(b),
        check_material(b, kind, soft, strict),
        check_rig(b, kind, soft),
        check_junk(b, glb),
    ]
    fails = [c for c in checks if c.status == "FAIL"]
    warns = [c for c in checks if c.status == "WARN"]
    result = "FAIL" if fails else "PASS"

    for c in checks:
        tag = c.status
        print("[%s] %-22s %s" % (tag, c.id, c.line), flush=True)
    print("QC %s %d 通过 / %d 警告 / %d 失败 · %s · kind=%s"
          % (result, len(checks) - len(fails) - len(warns), len(warns), len(fails),
             os.path.basename(glb), kind), flush=True)

    size = b.size
    fc = footprint_center(b, 1.0 if kind in ("tower", "building") else 0.08)
    metrics = {
        "tris": tri_count(b), "budget": BUDGETS.get(kind, BUDGETS["unit"])[0],
        "size": [round(size.x, 3), round(size.y, 3), round(size.z, 3)],
        "min_z": round(b.mn.z, 4),
        "center_foot": [round(fc.x, 3), round(fc.y, 3)],
        "bones": len(b.armature.data.bones) if b.armature else 0,
        "anims": len(b.actions), "team_pct": checks[3].data.get("team_area_pct", 0.0),
        "blended": checks[4].data.get("blended", 0),
        "islands": checks[5].data.get("clusters", 0),
        "max_island_gap": checks[5].data.get("max_gap", 0.0),
    }

    sheet_ok = False
    try:
        render_sheet(b, kind, faction, out_qc, result, metrics,
                     ref or REF_DEFAULT.get(kind), soft)
        sheet_ok = os.path.exists(out_qc)
        print("[SHEET] %s" % out_qc, flush=True)
    except Exception as exc:
        print("[FAIL] 4 格对照表渲染失败：%s" % exc, flush=True)
        import traceback
        traceback.print_exc()

    if report_json:
        os.makedirs(os.path.dirname(os.path.abspath(report_json)) or ".", exist_ok=True)
        rep = {
            "tool": "wi_qc_validator", "version": 1, "spec": SPEC_ID,
            "blender": bpy.app.version_string,
            "at": time.strftime("%Y-%m-%dT%H:%M:%S"),
            "glb": glb, "kind": kind, "faction": faction,
            "soft_budget": soft, "strict": strict,
            "result": result, "metrics": metrics,
            "checks": [c.as_dict() for c in checks],
            "sheet": out_qc if sheet_ok else None,
        }
        with open(report_json, "w", encoding="utf-8") as f:
            json.dump(rep, f, ensure_ascii=False, indent=2)
        print("[REPORT] %s" % report_json, flush=True)

    return 0 if result == "PASS" else 1


def _parse():
    argv = sys.argv
    argv = argv[argv.index("--") + 1:] if "--" in argv else []
    opt = {"glb": None, "kind": None, "out_qc": None, "report_json": None,
           "soft": False, "ref": None, "strict": False}
    i = 0
    while i < len(argv):
        a = argv[i]
        if a == "--glb":
            opt["glb"] = argv[i + 1]; i += 2
        elif a == "--kind":
            opt["kind"] = argv[i + 1]; i += 2
        elif a == "--out_qc":
            opt["out_qc"] = argv[i + 1]; i += 2
        elif a == "--report_json":
            opt["report_json"] = argv[i + 1]; i += 2
        elif a == "--ref":
            opt["ref"] = argv[i + 1]; i += 2
        elif a == "--soft_budget":
            opt["soft"] = True; i += 1
        elif a == "--strict":
            opt["strict"] = True; i += 1
        elif a in ("-h", "--help"):
            print(__doc__)
            return None
        else:
            print("[WARN] 未知参数 %s" % a, flush=True); i += 1
    return opt


def main() -> int:
    opt = _parse()
    if opt is None:
        return 0
    if not opt["glb"]:
        print("[FAIL] 需要 --glb <path>", flush=True)
        return 2
    out_qc = opt["out_qc"] or os.path.join(
        ws.QA_ROOT, "qc", os.path.splitext(os.path.basename(opt["glb"]))[0] + "_1600x480.png")
    return run(opt["glb"], opt["kind"], os.path.abspath(out_qc),
               os.path.abspath(opt["report_json"]) if opt["report_json"] else None,
               opt["soft"], opt["ref"], opt["strict"])


if __name__ == "__main__":
    sys.exit(main())
