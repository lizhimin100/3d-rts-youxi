# -*- coding: utf-8 -*-
"""wi_qc_validator.py —— 建模资产「硬门禁」体检 + 4 格对照表（v3.0 实测真值口径）。

六道门，**默认与 `--strict` 都是硬门禁**（v3 起不再有"默认只报建议"的宽松档）：

  1. TRI_BUDGET          三角面上限（剔掉导入器塞的探针网格再数）
  2. ORIGIN_GROUND       脚底落在原点：min_z 卡死 + 水平「脚底中心」卡死
  3. SCALE_CLEAN         网格/骨架的 scale 必须都是 1（导出时没烘过变换）
  4. MATERIAL_CONTRACT   材质槽必须是工程真值（主体/team/team_trim/自发光），
                         且队伍色面积占比落在 [5%, 22%]
  5. RIG_AND_SKIN        单骨骼刚性蒙皮（每顶点 1 根骨、权重 1.0）+ 骨骼数对得上
  6. NO_FLOATING_ISLANDS 没有相机/灯/孤立碎块（按 5cm 体素连通性判定）

用法
------------------------------------------------------------
  blender -b --factory-startup --python Tools/建模/wi_qc_validator.py -- \
      --glb "Content/art/模型/方块人/方块人_联盟步兵.glb" --kind unit \
      --out_qc _qa/qc/步兵_1600x480.png --report_json _qa/qc/步兵.json

  加 `--soft_budget`：**只**给 tower/building 的三角面开存量资产宽限（报 WARN 不判死）。
  加 `--strict`     ：把剩余的"建议项"（队伍色舒适区、骨骼命名约定）升级成硬门禁。
  加 `--ref <glb>`  ：换掉第 4 格的对照基准（默认单位=联盟步兵，建筑=兵营）。
  加 `--no_sheet`   ：只跑门禁、不渲 4 格对照表（反向验证/批量体检时用）。
  加 `--inject k=v` ：**测试注入**：把量到的 min_z / center_x / center_y / team_area /
                      tris 换成给定值再过门禁 —— 用来反着验"门禁真的会 FAIL"。
  加 `--self_test`  ：纯函数自检（不加载任何 GLB），把阈值两头的正反例各跑一遍。

阈值口径（v3.0 实测）
------------------------------------------------------------
三角面：unit/gnoll ≤ 3800 · slime ≤ 1500 · cavalry ≤ 4500 · tower/building ≤ 4500。
落地：单兵族 min_z ∈ [-0.02, +0.02]、脚底中心 max(|x|,|y|) ≤ 0.25m；
      塔/建筑 min_z ∈ [-0.06, +0.01]（齐平 0.000 与埋 5cm 裙边都算过，飘起 >1cm 判死）。
队伍色：硬区间 [5%, 22%]；落在 [10%, 18%] 之外只印一行提示（史莱姆豁免）。
        实测 步兵 16.9% / 兵营 5.1%；单兵族脚底中心实测 步兵 +0.151m，故按 0.25m 卡。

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

SPEC_ID = "WI_STAGE1B_TRANSPARENT_ICON_AND_QC_CALIBRATION_V3"

#: 种类 → 三角面**硬上限**（v3 实测：步兵 3356 / 兵营 17440）。
#: 兵营这类存量资产只在 `--soft_budget` 下宽限，单兵族永远不宽限。
BUDGETS = {
    "unit": 3800,
    "gnoll": 3800,
    "slime": 1500,
    "cavalry": 4500,
    "tower": 4500,
    "building": 4500,
}

#: 只有这两种能在 --soft_budget 下豁免面数（存量资产通道）
BUDGET_SOFT_KINDS = ("tower", "building")

BONES = {"unit": (25, 25), "gnoll": (26, 27), "cavalry": (41, 41),
         "slime": (3, 3), "tower": (0, 0), "building": (0, 0)}

#: 工程真值材质槽（严格子集：多一个都判死，v3 取消 M_ 前缀宽限）
SLOTS_KNOWN = ("主体", "team", "team_trim", "自发光")
SLOTS_REQUIRE_TEAM = ("team",)             # team 槽必须存在的种类除外：史莱姆

TEAM_AREA_HARD = (0.05, 0.22)              # 硬区间
TEAM_AREA_SWEET = (0.10, 0.18)             # 舒适区（越界只印提示）
TEAM_AREA_EXEMPT = ("slime",)

ORIGIN_UNIT = 0.02         # 单兵族 min_z 允许 ±2cm
ORIGIN_CENTER = 0.25       # 单兵族脚底中心允许 ±25cm（实测 步兵 0.151 / 豺狼人 0.183）
SKIRT_RANGE = (-0.06, 0.01)    # 塔/建筑：齐平 0.000 到埋进地里 6cm 都算过
ISLAND_GAP = 0.18          # 孤立碎块离最近邻块的距离阈值（m）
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


# ---- 纯阈值判定：门禁与自检共用同一份实现，杜绝"两套口径" ----

def eval_tri(tris: int, kind: str, soft: bool):
    """三角面判定 → (ok, status, msg)。`soft` 只给 tower/building 开宽限。"""
    cap = BUDGETS.get(kind, BUDGETS["unit"])
    if tris <= cap:
        return True, "PASS", ("tris %d / 上限 %d · %d%%"
                              % (tris, cap, round(100.0 * tris / cap)))
    if soft and kind in BUDGET_SOFT_KINDS:
        return True, "WARN", ("tris %d 超上限 %d（存量资产宽限）· %.1f 倍"
                              % (tris, cap, tris / float(cap)))
    return False, "FAIL", ("tris %d 超上限 %d（%.1f 倍）→ 减面或拆件"
                           % (tris, cap, tris / float(cap)))


def eval_origin(min_z: float, cx: float, cy: float, kind: str):
    """落地判定 → (ok, problems)。塔/建筑只看 min_z；单兵族还要看脚底中心。"""
    static = kind in ("tower", "building")
    problems = []
    if static:
        if not (SKIRT_RANGE[0] <= min_z <= SKIRT_RANGE[1]):
            problems.append(
                "min_z=%s 不在 %.2f~%.2f：飘起或陷太深（齐平 0.000 与埋 5cm 裙边都算过）"
                % (_fmt(min_z, 3), SKIRT_RANGE[0], SKIRT_RANGE[1]))
    else:
        if abs(min_z) > ORIGIN_UNIT:
            problems.append("min_z=%s 超出 ±%.2fm：脚没踩在原点平面"
                            % (_fmt(min_z, 3), ORIGIN_UNIT))
        if max(abs(cx), abs(cy)) > ORIGIN_CENTER:
            problems.append("脚底中心 (%.3f, %.3f) 偏离原点 >%.2fm"
                            % (cx, cy, ORIGIN_CENTER))
    return (not problems), problems


def eval_team_area(ratio: float, kind: str):
    """队伍色面积 → (ok, note)。史莱姆豁免；舒适区外只提示、不判死。"""
    if kind in TEAM_AREA_EXEMPT:
        return True, ""
    lo, hi = TEAM_AREA_HARD
    if not (lo <= ratio <= hi):
        return False, ("队伍色面积 %.1f%% 不在硬区间 %.0f~%.0f%%"
                       % (ratio * 100, lo * 100, hi * 100))
    slo, shi = TEAM_AREA_SWEET
    if not (slo <= ratio <= shi):
        return True, ("队伍色面积 %.1f%% 在硬区间内但不舒服（舒适区 %.0f~%.0f%%）"
                      % (ratio * 100, slo * 100, shi * 100))
    return True, ""


def eval_slots(slots, kind: str):
    """材质槽判定 → (ok, problems)。严格子集 + team 必填（史莱姆除外）。"""
    problems = []
    unknown = sorted(s for s in slots if s not in SLOTS_KNOWN)
    if unknown:
        problems.append("未知材质槽 %s（只认 %s）"
                        % (unknown, "/".join(SLOTS_KNOWN)))
    if kind not in TEAM_AREA_EXEMPT and not any(s in slots for s in SLOTS_REQUIRE_TEAM):
        problems.append("缺 team 槽（队伍色必须走 team，不能画死在贴图里）")
    return (not problems), problems


def check_tri(b, kind, soft, strict=False, inj=None):
    cap = BUDGETS.get(kind, BUDGETS["unit"])
    n = int((inj or {}).get("tris", tri_count(b)))
    ok, status, msg = eval_tri(n, kind, soft)
    data = {"tris": n, "budget": cap, "ratio": round(n / float(cap), 3),
            "junk": b.junk, "soft": bool(soft),
            "injected": "tris" in (inj or {})}
    return Check("TRI_BUDGET", status, msg, data, advisory=(status != "PASS"))


def check_origin(b, kind, soft, strict=False, inj=None):
    """落地判据（v3 全是硬门禁）：

    · 单兵族：min_z ∈ [-0.02,+0.02] 且脚底中心 max(|x|,|y|) ≤ 0.25m。
      中心用**脚底**（最低 8% 高度的顶点）而不是整体包围盒 —— 举起的兵器/拖地披风
      会把 bbox 中心拽偏，那是造型不是没落地（实测步兵 0.151m / 豺狼人 0.183m）。
    · 塔/建筑：只看 min_z ∈ [-0.06,+0.01]，**不卡水平中心**（占地形状本来就偏心）。
    """
    inj = inj or {}
    static = kind in ("tower", "building")
    min_z = float(inj.get("min_z", b.mn.z))
    fc = footprint_center(b, 1.0 if static else 0.08)
    cx = float(inj.get("center_x", fc.x))
    cy = float(inj.get("center_y", fc.y))
    data = {"min_z": round(min_z, 4),
            "center_bbox": [round((b.mn.x + b.mx.x) * 0.5, 4),
                            round((b.mn.y + b.mx.y) * 0.5, 4)],
            "center_foot": [round(cx, 4), round(cy, 4)],
            "limit": {"min_z": list(SKIRT_RANGE) if static else [-ORIGIN_UNIT, ORIGIN_UNIT],
                      "center": None if static else ORIGIN_CENTER},
            "injected": bool(inj)}

    ok, problems = eval_origin(min_z, cx, cy, kind)
    if ok:
        return Check("ORIGIN_GROUND", "PASS",
                     "min_z=%s · %s中心 (%.3f, %.3f)"
                     % (_fmt(min_z, 3), "占地" if static else "脚底", cx, cy), data)
    return Check("ORIGIN_GROUND", "FAIL", "；".join(problems), data)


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


def check_material(b, kind, soft, strict=False, inj=None):
    """材质契约（v3 全硬）：槽严格子集 {主体/team/team_trim/自发光}、team 必填（史莱姆除外）、
    队伍色面积 ∈ [5%, 22%]（舒适区 [10%, 18%] 之外只印提示）。
    """
    inj = inj or {}
    slots = set()
    for o in _mesh_objs(b):
        for m in o.data.materials:
            if m:
                slots.add(m.name)
    area = material_area(b)
    total = sum(area.values()) or 1e-9
    team = sum(v for k, v in area.items() if k in ("team", "team_trim"))
    ratio = float(inj.get("team_area", team / total))
    ok_slots, slot_problems = eval_slots(slots, kind)
    ok_area, area_note = eval_team_area(ratio, kind)
    data = {"slots": sorted(slots), "team_area": round(ratio, 4),
            "team_area_pct": round(ratio * 100, 1),
            "team_only_pct": round(100 * area.get("team", 0.0) / total, 1),
            "trim_pct": round(100 * area.get("team_trim", 0.0) / total, 1),
            "hard_band": [TEAM_AREA_HARD[0] * 100, TEAM_AREA_HARD[1] * 100],
            "sweet_band": [TEAM_AREA_SWEET[0] * 100, TEAM_AREA_SWEET[1] * 100],
            "exempt": kind in TEAM_AREA_EXEMPT,
            "injected": "team_area" in inj}

    if slot_problems:
        return Check("MATERIAL_CONTRACT", "FAIL", "；".join(slot_problems), data)
    if not ok_area:
        return Check("MATERIAL_CONTRACT", "FAIL", area_note, data)
    if area_note:                                     # 只在舒适区外：提示，不判死
        return Check("MATERIAL_CONTRACT", "WARN", area_note, data, advisory=True)
    tail = " · 面积豁免" if kind in TEAM_AREA_EXEMPT else ""
    return Check("MATERIAL_CONTRACT", "PASS",
                 "槽 %s · 队伍色 %.1f%%（team %.1f%% + trim %.1f%%）%s"
                 % ("/".join(sorted(slots)), ratio * 100,
                    data["team_only_pct"], data["trim_pct"], tail), data)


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
        return Check("RIG_AND_SKIN", "FAIL", "；".join(problems), data)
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

def run(glb, kind, out_qc, report_json, soft=False, ref=None, strict=False,
        inject=None, no_sheet=False):
    glb = os.path.abspath(glb)
    if not os.path.exists(glb):
        print("[FAIL] 文件不存在：%s" % glb)
        return 2
    kind = kind or ws.infer_kind(glb)
    faction = ws.infer_faction(glb)
    inject = inject or {}

    ws.reset_scene()
    b = ws.import_bundle(glb)
    if not b.meshes:
        print("[FAIL] 没有可用网格：%s" % glb)
        return 1

    if inject:
        print("[INJECT] %s（测试注入：过门禁的是给定值，不是实测值）"
              % json.dumps(inject, ensure_ascii=False), flush=True)

    checks = [
        check_tri(b, kind, soft, strict, inject),
        check_origin(b, kind, soft, strict, inject),
        check_scale(b),
        check_material(b, kind, soft, strict, inject),
        check_rig(b, kind, soft),
        check_junk(b, glb),
    ]
    # --strict：把剩余的"建议项"（舒适区提示、骨骼命名约定）一并升级成硬门禁
    if strict:
        for c in checks:
            if c.status == "WARN" and c.advisory:
                c.status = "FAIL"
                c.line = c.line + "（--strict 升级为硬门禁）"
                c.advisory = False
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
        "tris": tri_count(b), "budget": BUDGETS.get(kind, BUDGETS["unit"]),
        "size": [round(size.x, 3), round(size.y, 3), round(size.z, 3)],
        "min_z": round(b.mn.z, 4),
        "center_foot": [round(fc.x, 3), round(fc.y, 3)],
        "bones": len(b.armature.data.bones) if b.armature else 0,
        "anims": len(b.actions), "team_pct": checks[3].data.get("team_area_pct", 0.0),
        "blended": checks[4].data.get("blended", 0),
        "islands": checks[5].data.get("clusters", 0),
        "max_island_gap": checks[5].data.get("max_gap", 0.0),
        "injected": inject or None,
    }

    sheet_ok = False
    if no_sheet:
        print("[SKIP] 不渲 4 格对照表（--no_sheet）", flush=True)
    else:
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
            "tool": "wi_qc_validator", "version": 2, "spec": SPEC_ID,
            "blender": bpy.app.version_string,
            "at": time.strftime("%Y-%m-%dT%H:%M:%S"),
            "glb": glb, "kind": kind, "faction": faction,
            "soft_budget": soft, "strict": strict, "inject": inject or None,
            "result": result, "metrics": metrics,
            "checks": [c.as_dict() for c in checks],
            "sheet": out_qc if sheet_ok else None,
        }
        with open(report_json, "w", encoding="utf-8") as f:
            json.dump(rep, f, ensure_ascii=False, indent=2)
        print("[REPORT] %s" % report_json, flush=True)

    return 0 if result == "PASS" else 1


# ------------------------------------------------------------------ 自检（反着验）

def self_test() -> int:
    """把阈值两头的正反例跑一遍：**故意用错的一组**必须判负，用对的一组必须判正。

    这就是"反着验"落到代码里的样子 —— 门禁改坏了，这里立刻红。
    """
    cases = [
        # (说明, 实际值, 期望 ok, 判定函数)
        ("tri 3356/unit 过", eval_tri(3356, "unit", False)[0], True),
        ("tri 17440/building 默认判死", eval_tri(17440, "building", False)[0], False),
        ("tri 17440/building --soft 宽限", eval_tri(17440, "building", True)[0], True),
        ("tri 17440/unit --soft 不宽限", eval_tri(17440, "unit", True)[0], False),
        ("tri 17440/slime 判死", eval_tri(17440, "slime", False)[0], False),

        ("落地 0.0014/unit 过", eval_origin(0.0014, 0.024, 0.151, "unit")[0], True),
        ("落地 +0.05/unit 飘 → 判死", eval_origin(0.05, 0.0, 0.0, "unit")[0], False),
        ("落地 -0.05/unit 陷 → 判死", eval_origin(-0.05, 0.0, 0.0, "unit")[0], False),
        ("脚底中心 0.30/unit → 判死", eval_origin(0.0, 0.0, 0.30, "unit")[0], False),
        ("脚底中心 0.25/unit 边界过", eval_origin(0.0, 0.0, 0.25, "unit")[0], True),
        ("落地 0.000/building 齐平过", eval_origin(0.0, -3.7, 4.8, "building")[0], True),
        ("落地 -0.05/building 裙边过", eval_origin(-0.05, 0.0, 0.0, "building")[0], True),
        ("落地 +0.05/building 飘 → 判死", eval_origin(0.05, 0.0, 0.0, "building")[0], False),

        ("队伍色 0.02/unit → 判死", eval_team_area(0.02, "unit")[0], False),
        ("队伍色 0.169/unit 过", eval_team_area(0.169, "unit")[0], True),
        ("队伍色 0.24/unit → 判死", eval_team_area(0.24, "unit")[0], False),
        ("队伍色 0.02/slime 豁免", eval_team_area(0.02, "slime")[0], True),

        ("槽 主体+team/unit 过", eval_slots({"主体", "team"}, "unit")[0], True),
        ("槽 M_team/unit → 判死", eval_slots({"主体", "M_team"}, "unit")[0], False),
        ("槽缺 team/unit → 判死", eval_slots({"主体"}, "unit")[0], False),
    ]
    bad = 0
    for label, got, want in cases:
        ok = (got == want)
        if not ok:
            bad += 1
        print("[%s] self_test  %-34s 期望 %s 实得 %s"
              % ("OK" if ok else "FAIL", label, want, got), flush=True)
    print("SELF_TEST %s %d 通过 / %d 失败"
          % ("PASS" if not bad else "FAIL", len(cases) - bad, bad), flush=True)
    return 0 if not bad else 1


def _parse():
    argv = sys.argv
    argv = argv[argv.index("--") + 1:] if "--" in argv else []
    opt = {"glb": None, "kind": None, "out_qc": None, "report_json": None,
           "soft": False, "ref": None, "strict": False, "inject": {},
           "no_sheet": False, "self_test": False}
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
        elif a == "--inject":
            k, _, v = argv[i + 1].partition("=")
            opt["inject"][k.strip()] = float(v)
            i += 2
        elif a == "--soft_budget":
            opt["soft"] = True; i += 1
        elif a == "--strict":
            opt["strict"] = True; i += 1
        elif a == "--no_sheet":
            opt["no_sheet"] = True; i += 1
        elif a == "--self_test":
            opt["self_test"] = True; i += 1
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
    if opt["self_test"]:
        return self_test()
    if not opt["glb"]:
        print("[FAIL] 需要 --glb <path>", flush=True)
        return 2
    out_qc = opt["out_qc"] or os.path.join(
        ws.QA_ROOT, "qc", os.path.splitext(os.path.basename(opt["glb"]))[0] + "_1600x480.png")
    return run(opt["glb"], opt["kind"], os.path.abspath(out_qc),
               os.path.abspath(opt["report_json"]) if opt["report_json"] else None,
               opt["soft"], opt["ref"], opt["strict"], opt["inject"], opt["no_sheet"])


if __name__ == "__main__":
    sys.exit(main())
