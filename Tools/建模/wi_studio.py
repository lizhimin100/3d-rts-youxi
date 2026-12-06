# -*- coding: utf-8 -*-
"""wi_studio.py —— 战争原岛「建模工坊」透明图标管线（WI Studio · Stage 1B）。

一条管线只出一张图：**透明底 256×256 RGBA 图标**。

  · 512×512 EEVEE 64 TAA 渲「原片」（film_transparent=True，主体之外 alpha=0）
  · PIL 合成：4px 描边（512 基准，降到 256 正好 2px）→ 贴地软影（alpha≤0.28 / blur 10）
  · LANCZOS 降到 256×256 RGBA —— 主体与投影之外 alpha 恒为 0，可直接叠在任何 UI 上

用法
------------------------------------------------------------
  blender -b --factory-startup --python Tools/建模/wi_studio.py -- \\
      --glb "Content/art/模型/方块人/方块人_联盟步兵.glb" \\
      --kind unit --faction alliance --out _qa/wi_studio/icon_步兵.png

  --bg spotlight   换成纯径向聚光背板（仍然没有山、没有地面、没有云、没有地平线）
  --dry_run        只算机位、不出图
  --keep_raw       保留 512 原片（调合成参数时用）
  --size 256       输出边长（默认 256，内部按 2 倍超采样渲染）

设计约束（SPEC WI_STAGE1B_TRANSPARENT_ICON_AND_QC_CALIBRATION_V3）
------------------------------------------------------------
1) 渲染只出「原片」：透明底 + 三点光，构图/描边/投影全部交给 PIL。
   渲在 3D 里等于锁死一种用法（换帮派背板、换描边粗细都得重渲）。
2) 灯光是统一手办三点光：暖主光压左前上、冷补光提暗部、帮派色轮廓光把形体从背景剥开。
3) 机位只负责「装得下」：按**真实顶点云**的投影迭代求距离（`solve_frame`），
   不靠包围球半径猜 —— 这批 GLB 导入会塞一个 80 面 `Icosphere` 探针（无材质、无顶点组），
   包围盒会被撑成 2m³，所以先剔杂项，再按真顶点量。
4) 朝向约定：Blender 里模型正面 = **+Y**（Godot 里 = -Z，导出时 Y-up→Z-up 转过去正好对上）。
   方位角 az 从 +Y 起算、向 +X 转：az=0 看正脸，az=+90 看左侧，az=-30 是英雄 3/4。
5) 底部必须留 `BOTTOM_MARGIN` 给接地影 —— 影子被画框裁掉就等于没接地。
6) 只认 `#1E1612` 深暖褐描边：这是把深色模型从深色 UI 上剥开的那圈轮廓，不做帮派化。

依赖
------------------------------------------------------------
· Blender 自带 numpy（兜底用）；PIL 不在 Blender 的 Python 里 →
  合成默认交给**外部带 Pillow 的解释器**（自动找 python / py -3，可用 WI_PYTHON 指定）。
  找不到 Pillow 时退化为「原片直缩」的 RGBA，并在 stdout 打 WARN（不会静默降级）。
"""

from __future__ import annotations

import json
import math
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import time

import bpy
from mathutils import Vector

# ------------------------------------------------------------------ 路径与常量

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
GAME_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
ART_ROOT = os.path.join(GAME_ROOT, "Content", "art", "模型")
QA_ROOT = os.path.join(GAME_ROOT, "_qa")

# ★ 朝向修正：SPEC 给的三点光 Z 角是按「模型面朝 -Y」写的（Godot 里 -Z 是前，
#   但那是**导入后**的坐标；Blender 里 glTF 原始朝向是 +Y）。整组绕 Z 转 180°
#   才能得到同一套「暖主光压左前上 / 冷补光在右后 / 轮廓光在背后」的相对关系。
#   不转的后果：主光打在背上，正脸一片死灰 —— 第一版就是这么翻车的。
FACING_OFFSET_DEG = 180.0

#: 统一三点光（暖主 / 冷补 / 帮派色轮廓）
LIGHT_KEY = {"name": "主光", "color": (1.00, 0.88, 0.74), "energy": 4.20,
             "rot": (52.0, 0.0, 35.0 + FACING_OFFSET_DEG), "angle": 4.0}
LIGHT_FILL = {"name": "补光", "color": (0.55, 0.72, 1.00), "energy": 0.85,
              "rot": (68.0, 0.0, -115.0 + FACING_OFFSET_DEG), "angle": 18.0}
LIGHT_RIM = {"name": "轮廓光", "energy": 6.50,
             "rot": (22.0, 0.0, 195.0 + FACING_OFFSET_DEG), "angle": 3.0}

#: 帮派色板：只有「轮廓光色 / 强调色 / 聚光背板内-外色」三件事
FACTIONS = {
    "alliance": {"rim": (0.62, 0.80, 1.00), "accent": "#7FB0FF",
                 "bg_top": "#1D3354", "bg_bottom": "#0B1220"},
    "gnoll": {"rim": (1.00, 0.55, 0.26), "accent": "#FFA45C",
              "bg_top": "#4A2618", "bg_bottom": "#180D07"},
    "slime_water": {"rim": (0.35, 0.86, 1.00), "accent": "#5FD0F0",
                    "bg_top": "#144259", "bg_bottom": "#08161D"},
    "slime_leaf": {"rim": (0.55, 1.00, 0.45), "accent": "#8FE07A",
                    "bg_top": "#1F4524", "bg_bottom": "#0A1809"},
    "slime_rock": {"rim": (0.92, 0.86, 0.74), "accent": "#C8C0AE",
                    "bg_top": "#3B3936", "bg_bottom": "#141311"},
    "blackiron": {"rim": (1.00, 0.44, 0.28), "accent": "#E0653C",
                  "bg_top": "#3D1C14", "bg_bottom": "#120D0C"},
}
DEFAULT_FACTION = "alliance"

#: 合成口径（全部按 512 基准给值，worker 内部按实际渲染边长缩放）
CONTOUR_COLOR = "#1E1612"     # 深暖褐描边：唯一允许的轮廓色
CONTOUR_PX = 4.0              # 512 基准 4px → 256 输出正好 2px
SHADOW_ALPHA = 0.28           # 贴地软影峰值（绝不画成硬黑盘）
SHADOW_BLUR = 10.0            # 512 基准高斯半径
BOTTOM_MARGIN = 0.085         # 画面底部留给接地影的 NDC 比例（≈8.5% 画高）
TOP_MARGIN = 0.035            # 顶部留白（兵器/塔尖别贴着画框）
SIDE_MARGIN = 0.035           # 左右留白

#: 建模物种类 → 判定词（路径/文件名包含即命中）与相机分支
KIND_WORDS = (
    ("slime", ("史莱姆", "slime", "软泥")),
    ("gnoll", ("豺狼", "gnoll", "野怪")),
    ("cavalry", ("骑士", "cavalry", "horse", "战马")),
    ("tower", ("箭塔", "哨塔", "tower", "watchtower")),
    ("building", ("兵营", "农场", "铁匠铺", "大本营", "主堡", "神秘圣地", "蒸汽车坊",
                  "伐木场", "金矿", "barracks", "farm", "blacksmith", "townhall",
                  "sanctum", "workshop", "lumbercamp", "building")),
)

#: 动作优先级（SPEC：attack|guard_attack|dash|roar，取 30% 帧）
ACTION_PRIORITY = ("attack", "guard_attack", "dash", "roar", "roar_attack",
                   "shoot", "reload", "cast", "walk", "idle")

#: 动作别名：弩兵的射击叫 shoot、法师叫 cast —— 卡面统一写 attack，这里翻译
ACTION_ALIASES = {
    "attack": ("attack", "shoot", "cast", "strike", "slash"),
    "guard_attack": ("guard_attack", "attack", "shoot"),
    "roar": ("roar", "cast", "shout"),
    "dash": ("dash", "charge", "run"),
}


# ------------------------------------------------------------------ 小工具

def log(tag: str, msg: str) -> None:
    """统一日志：ASCII 标记 + flush（重定向时中文标记会被吞成 ?）。"""
    print("[%s] %s" % (tag, msg), flush=True)


def ensure_dir(path: str) -> None:
    d = os.path.dirname(os.path.abspath(path))
    if d:
        os.makedirs(d, exist_ok=True)


def infer_kind(path: str) -> str:
    """按路径猜种类；猜不到按单兵处理。"""
    low = path.replace("\\", "/").lower()
    for kind, words in KIND_WORDS:
        for w in words:
            if w.lower() in low:
                return kind
    return "unit"


def infer_faction(path: str) -> str:
    """按路径猜帮派；猜不到给联盟。"""
    low = path.replace("\\", "/").lower()
    if any(w in low for w in ("豺狼", "gnoll")):
        return "gnoll"
    if any(w in low for w in ("史莱姆", "slime", "软泥")):
        if "水" in low or "water" in low:
            return "slime_water"
        if "叶" in low or "leaf" in low:
            return "slime_leaf"
        return "slime_rock"
    if any(w in low for w in ("黑铁", "blackiron", "魔金")):
        return "blackiron"
    return "alliance"


def faction_palette(name: str) -> dict:
    return FACTIONS.get(name, FACTIONS[DEFAULT_FACTION])


def png_info(path: str) -> dict:
    """不装 Pillow 也能读 PNG 真值：宽/高/位深/颜色类型（6 = RGBA）。

    ★ 这就是"出图成功"的硬证据 —— 只看"文件存在"会把 24 位 RGB 也当成功。
    """
    out = {"w": 0, "h": 0, "depth": 0, "color_type": -1, "rgba": False, "bytes": 0}
    try:
        out["bytes"] = os.path.getsize(path)
        with open(path, "rb") as f:
            head = f.read(33)
    except Exception:
        return out
    if len(head) < 33 or head[:8] != b"\x89PNG\r\n\x1a\n" or head[12:16] != b"IHDR":
        return out
    out["w"], out["h"] = struct.unpack(">II", head[16:24])
    out["depth"] = head[24]
    out["color_type"] = head[25]
    out["rgba"] = (head[25] == 6 and head[24] == 8)
    return out


# ------------------------------------------------------------------ Blender 场景层

class Bundle:
    """一次导入的产物：真实网格 + 骨架 + 包围盒（已剔探针）。"""

    def __init__(self):
        self.meshes = []
        self.armature = None
        self.source = ""
        self.mn = Vector((0.0, 0.0, 0.0))
        self.mx = Vector((0.0, 0.0, 0.0))
        self.junk = []
        self.actions = []

    @property
    def size(self):
        return self.mx - self.mn

    @property
    def height(self):
        return max(self.size.z, 1e-4)


def reset_scene() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)


def _is_junk(obj) -> bool:
    """无材质 + 无顶点组 = 导入器塞的探针（80 面 Icosphere），不是模型的一部分。"""
    if obj.type != 'MESH':
        return False
    if len(obj.data.materials) > 0 or len(obj.vertex_groups) > 0:
        return False
    return True


def import_bundle(path: str) -> Bundle:
    """导入 GLB，剔掉探针/相机/灯，按真实顶点算包围盒。"""
    path = os.path.abspath(path)
    if not os.path.exists(path):
        raise FileNotFoundError(path)
    bpy.ops.import_scene.gltf(filepath=path)

    b = Bundle()
    b.source = path
    for obj in list(bpy.context.scene.objects):
        if obj.type in {'CAMERA', 'LIGHT'}:
            bpy.data.objects.remove(obj, do_unlink=True)
            continue
        if _is_junk(obj):
            b.junk.append(obj.name)
            bpy.data.objects.remove(obj, do_unlink=True)

    b.meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    arms = [o for o in bpy.context.scene.objects if o.type == 'ARMATURE']
    b.armature = arms[0] if arms else None
    b.actions = sorted(a.name for a in bpy.data.actions)

    mn, mx = world_bbox(b.meshes)
    b.mn, b.mx = mn, mx

    log("GLB", "%s  mesh=%d  tris=%d  bones=%d  bbox=%.2f×%.2f×%.2f  junk=%s"
        % (os.path.basename(path), len(b.meshes), count_tris(b.meshes),
           len(b.armature.data.bones) if b.armature else 0,
           b.size.x, b.size.y, b.size.z, b.junk or "-"))
    return b


def count_tris(objs) -> int:
    total = 0
    for o in objs:
        if o.type != 'MESH':
            continue
        me = o.data
        me.calc_loop_triangles()
        total += len(me.loop_triangles)
    return total


def _eval_mesh(obj, dg):
    """取骨架形变后的网格（量包围盒要按**摆好姿势**的算）。"""
    try:
        ev = obj.evaluated_get(dg)
        return ev.to_mesh()
    except Exception:
        return None


def world_bbox(objs, z_lo=None):
    """世界坐标包围盒；z_lo 给了就只取 z ≥ z_lo 的顶点。

    ★ 不能用 obj.bound_box：glTF 导入的包围盒会带上空壳，也不含骨架形变。
    """
    dg = bpy.context.evaluated_depsgraph_get()
    mn = Vector((1e18, 1e18, 1e18))
    mx = Vector((-1e18, -1e18, -1e18))
    any_v = False
    for o in objs:
        if o.type != 'MESH':
            continue
        me = _eval_mesh(o, dg)
        tmp = me is not None
        if me is None:
            me = o.data
        mw = o.matrix_world
        for v in me.vertices:
            w = mw @ v.co
            if z_lo is not None and w.z < z_lo:
                continue
            any_v = True
            if w.x < mn.x:
                mn.x = w.x
            if w.y < mn.y:
                mn.y = w.y
            if w.z < mn.z:
                mn.z = w.z
            if w.x > mx.x:
                mx.x = w.x
            if w.y > mx.y:
                mx.y = w.y
            if w.z > mx.z:
                mx.z = w.z
        if tmp:
            o.evaluated_get(dg).to_mesh_clear()
    if not any_v:
        return Vector((0.0, 0.0, 0.0)), Vector((0.0, 0.0, 0.0))
    return mn, mx


def bbox_corners(mn: Vector, mx: Vector):
    return [Vector((x, y, z)) for x in (mn.x, mx.x) for y in (mn.y, mx.y) for z in (mn.z, mx.z)]


def sample_points(objs, limit: int = 1400, z_lo=None):
    """取「剪影点云」：真实顶点的抽样 + 六个轴极值点。

    ★ 构图不能用包围盒 8 角点：俯角一拉开，盒子的上后角在头顶上方的**空气**里，
      按它卡 fill 会把人物缩到画面一半（实测 42° 机位差 0.71 倍）。
      用顶点云卡，量到的就是真剪影。
    """
    dg = bpy.context.evaluated_depsgraph_get()
    allpts = []
    for o in objs:
        if o.type != 'MESH':
            continue
        me = _eval_mesh(o, dg)
        tmp = me is not None
        if me is None:
            me = o.data
        mw = o.matrix_world
        for v in me.vertices:
            w = mw @ v.co
            if z_lo is not None and w.z < z_lo:
                continue
            allpts.append(w)
        if tmp:
            o.evaluated_get(dg).to_mesh_clear()
    if not allpts:
        return []
    # 抽样（保留首尾），再补 6 个轴极值，保证剪影边界不丢
    step = max(1, len(allpts) // max(limit, 1))
    pts = allpts[::step]
    for axis in range(3):
        pts.append(min(allpts, key=lambda p: p[axis]))
        pts.append(max(allpts, key=lambda p: p[axis]))
    return pts


# ---------------------------------------------------------------- 灯光 / 世界 / 地板

def add_sun(spec: dict, color=None) -> None:
    li = bpy.data.lights.new(spec["name"], 'SUN')
    li.energy = spec["energy"]
    li.color = color if color else spec["color"]
    li.angle = math.radians(spec.get("angle", 6.0))
    ob = bpy.data.objects.new(spec["name"], li)
    bpy.context.collection.objects.link(ob)
    ob.rotation_euler = [math.radians(a) for a in spec["rot"]]


def build_light_rig(faction: str) -> None:
    """统一手办三点光：暖主 + 冷补 + 帮派色轮廓（轮廓光要强，负责把形体剥开）。"""
    pal = faction_palette(faction)
    add_sun(LIGHT_KEY)
    add_sun(LIGHT_FILL)
    add_sun(LIGHT_RIM, color=pal["rim"])


def build_world(dark=(0.030, 0.036, 0.048), strength=0.9) -> None:
    """暗底世界：只当环境光用（背板由 PIL 画，所以透明/聚光两种用法共用同一次渲染）。"""
    w = bpy.data.worlds.new("工作室")
    bpy.context.scene.world = w
    try:
        w.use_nodes = True
    except Exception:
        pass
    nt = w.node_tree
    bg = nt.nodes.get("Background")
    if bg is None:
        bg = nt.nodes.new("ShaderNodeBackground")
        out = nt.nodes.new("ShaderNodeOutputWorld")
        nt.links.new(bg.outputs[0], out.inputs[0])
    bg.inputs[0].default_value = (dark[0], dark[1], dark[2], 1.0)
    bg.inputs[1].default_value = strength


def add_grid_floor(center: Vector, span: float, step: float = 1.0) -> None:
    """1m 格地板（QC 第 4 格用）：Brick 纹理画线，UV 比例 = 1 格 1 米。"""
    bpy.ops.mesh.primitive_plane_add(size=span, location=(center.x, center.y, center.z))
    pl = bpy.context.object
    pl.name = "1m格地板"
    mat = bpy.data.materials.new("格地板材质")
    try:
        mat.use_nodes = True
    except Exception:
        pass
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    bsdf.inputs["Roughness"].default_value = 0.92
    tc = nt.nodes.new("ShaderNodeTexCoord")
    brick = nt.nodes.new("ShaderNodeTexBrick")
    brick.offset = 0.0
    brick.squash = 0.0
    brick.inputs["Scale"].default_value = span / step
    brick.inputs["Mortar Size"].default_value = 0.012
    brick.inputs["Mortar Smooth"].default_value = 0.0
    brick.inputs["Brick Width"].default_value = 1.0
    brick.inputs["Row Height"].default_value = 1.0
    brick.inputs["Color1"].default_value = (0.21, 0.23, 0.26, 1.0)
    brick.inputs["Color2"].default_value = (0.18, 0.20, 0.23, 1.0)
    brick.inputs["Mortar"].default_value = (0.07, 0.08, 0.10, 1.0)
    nt.links.new(tc.outputs["UV"], brick.inputs["Vector"])
    nt.links.new(brick.outputs["Color"], bsdf.inputs["Base Color"])
    pl.data.materials.append(mat)


# ---------------------------------------------------------------- 动作 / 姿势

def actions_of(arm) -> dict:
    """骨架自己带的那批动作。

    ★ 不能直接 `bpy.data.actions.get("attack")`：同一个 GLB 导入两次，
      贡献库会变成 attack / attack.001 / attack.002，取到的是**别人**的动作，
      槽位对不上，摆出来是 rest pose。只有 NLA 条能分清谁是谁的。
    """
    out = {}
    ad = arm.animation_data if arm else None
    if not ad:
        return out
    for track in ad.nla_tracks:
        for strip in track.strips:
            if strip.action:
                out.setdefault(strip.action.name, strip.action)
    if ad.action:
        out.setdefault(ad.action.name, ad.action)
    return out


def _action_base(name: str) -> str:
    """去掉 Blender 的重名后缀：`shoot.001` → `shoot`。"""
    return name.split(".")[0].lower()


def pick_action(arm, names):
    acts = actions_of(arm)
    wanted = []
    for n in names:
        if n not in wanted:
            wanted.append(n)
        for alias in ACTION_ALIASES.get(n, ()):
            if alias not in wanted:
                wanted.append(alias)
    for w in wanted:                       # 1) 去后缀精确匹配
        for name, a in acts.items():
            if _action_base(name) == w.lower():
                return a
    for w in wanted:                       # 2) 前缀匹配（attack_fwd 之类）
        for name, a in acts.items():
            if _action_base(name).startswith(w.lower()):
                return a
    for a in acts.values():                # 3) 兜底：第一个有帧的
        if a.frame_range[1] > a.frame_range[0]:
            return a
    return None


def pose_armature(arm, names, pct: float):
    """把骨架摆到某个动作的 pct 帧，并**冻结**成静态姿势。

    冻结的原因：一次出图只摆一个姿势，但 `frame_set` 是全场景的；
    做法是设帧 → 让 F-Curve 求值写进属性 → 解绑 action，姿势就留在属性里了。
    """
    if arm is None or arm.animation_data is None:
        return None, None
    ad = arm.animation_data
    for track in ad.nla_tracks:
        track.mute = True
    act = pick_action(arm, names)
    if act is None:
        return None, None
    ad.action = act
    if hasattr(ad, "action_slot") and getattr(act, "slots", None):
        try:
            ad.action_slot = act.slots[0]
        except Exception:
            pass
    f0, f1 = act.frame_range
    frame = f0 + (f1 - f0) * max(0.0, min(1.0, pct))
    sc = bpy.context.scene
    sc.frame_set(int(frame), subframe=float(frame - int(frame)))
    bpy.context.view_layer.update()
    ad.action = None                       # 解绑：姿势留在 pose bone 属性里
    bpy.context.view_layer.update()
    return act.name, frame


def apply_pose(b: Bundle, pct: float = 0.30, want=None):
    """挑一个动作摆到 pct 帧。返回 (动作名, 帧号)。

    ★ NLA 轨道必须先全静音：glTF 导入把每个动作都塞成一条 NLA，
      不静音的话 action 被 NLA 覆盖，摆出来的永远是 idle。
    """
    return pose_armature(b.armature, want or ACTION_PRIORITY, pct)


# ---------------------------------------------------------------- 相机

def cam_dir(az_deg: float, pitch_deg: float) -> Vector:
    """从「注视点」指向「相机」的单位向量。

    az=0 → 相机在 +Y（正对模型脸）；az=+90 → 相机在 +X（看模型左侧）。
    """
    az = math.radians(az_deg)
    el = math.radians(pitch_deg)
    return Vector((math.cos(el) * math.sin(az), math.cos(el) * math.cos(az), math.sin(el)))


def _proj(cam, res_w: int, res_h: int):
    """相机投影矩阵（含 lens shift）。

    ★ 必须走 `calc_matrix_camera`：自己用 tan 算 NDC 的话，`shift_y` 根本不参与，
      平移镜头 = 空操作（第 3 版就栽在这，卡面永远压不到下边缘）。
    """
    dg = bpy.context.evaluated_depsgraph_get()
    try:
        return cam.calc_matrix_camera(dg, x=res_w, y=res_h)
    except TypeError:                     # 老版本多两个参数
        return cam.calc_matrix_camera(dg, x=res_w, y=res_h, scale_x=1.0, scale_y=1.0)


def project_ndc(cam, points, res_w: int, res_h: int):
    """世界点 → NDC（x/y ∈ [-1,1]，1 = 画面边缘）。"""
    bpy.context.view_layer.update()
    P = _proj(cam, res_w, res_h)
    V = cam.matrix_world.inverted()
    out = []
    for p in points:
        q = V @ p
        c = P @ Vector((q.x, q.y, q.z, 1.0))
        w = c.w if abs(c.w) > 1e-9 else 1e-9
        out.append((c.x / w, c.y / w))
    return out


def make_camera(name: str, focal: float, res_w: int, res_h: int):
    cam_d = bpy.data.cameras.new(name)
    cam_d.lens = focal
    cam_d.sensor_width = 36.0
    cam_d.sensor_fit = 'AUTO'
    cam = bpy.data.objects.new(name, cam_d)
    bpy.context.collection.objects.link(cam)
    bpy.context.scene.camera = cam
    return cam


def aim(cam, target: Vector) -> None:
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()


def _need_ratio(cam, points, res_w: int, res_h: int, axis="max") -> float:
    """内容在画面里占的「半幅比例」（1.0 = 刚好贴边）。

    axis='y'      只卡高度
    axis='yrange' 卡「投影高度的一半」（＝画面高度的占比 × 1）
    axis='max'    两轴取严（全景，谁先满谁算）
    """
    vals = project_ndc(cam, points, res_w, res_h)
    ys = [v[1] for v in vals]
    if axis == "y":
        return max(abs(y) for y in ys)
    if axis == "yrange":
        return (max(ys) - min(ys)) * 0.5
    return max(max(abs(v[0]) for v in vals), max(abs(y) for y in ys))


def solve_frame(cam, points, target: Vector, az: float, pitch: float,
                fill: float, res_w: int, res_h: int, seed_dist=None,
                axis: str = "max") -> float:
    """迭代求距离，让内容占到画面的 fill（0.88 = 88%）。

    收敛依据：投影尺寸 ∝ 1/距离，所以 dist *= need/fill 两三步就到位。
    """
    d = cam_dir(az, pitch)
    dist = seed_dist
    if not dist:
        extent = 0.0
        for p in points:
            extent = max(extent, (p - target).length)
        dist = max(extent * 2.4, 0.6)
    for _ in range(12):
        cam.location = target + d * dist
        aim(cam, target)
        need = _need_ratio(cam, points, res_w, res_h, axis)
        if need < 1e-6:
            dist *= 0.5
            continue
        ratio = need / max(fill, 1e-4)
        dist *= ratio
        if abs(ratio - 1.0) < 0.003:
            break
    cam.location = target + d * dist
    aim(cam, target)
    return dist


def ndc_y_range(cam, points, res_w: int, res_h: int):
    """投影后的竖向 NDC 范围（-1 底 / +1 顶）。"""
    vals = project_ndc(cam, points, res_w, res_h)
    ys = [v[1] for v in vals]
    return min(ys), max(ys)


def shift_vertical(cam, points, res_w: int, res_h: int, want_lo: float) -> None:
    """平移镜头，让内容下沿落在画面 want_lo（NDC，-1=底, +1=顶）。

    Blender 的 shift_y 单位在不同版本有出入，这里用**数值导数**解，
    不依赖文档口径：测一次 d(ndc)/d(shift)，一步解方程。
    """
    def lo(shift):
        cam.data.shift_y = shift
        return ndc_y_range(cam, points, res_w, res_h)[0]

    base = lo(cam.data.shift_y)
    h = 1e-3
    slope = (lo(cam.data.shift_y + h) - base) / h
    if abs(slope) < 1e-9:
        return
    cam.data.shift_y = cam.data.shift_y + (want_lo - base) / slope
    bpy.context.view_layer.update()


def center_vertical(cam, points, res_w: int, res_h: int) -> None:
    """把内容的**投影**范围摆正居中。

    ★ 3D 包围盒居中 ≠ 画面居中：透视下靠近相机的下沿投影得更低，
      直接按 3D 中心对焦会得到「头上 26% 空白、脚下顶到边」的怪构图。
    """
    lo, hi = ndc_y_range(cam, points, res_w, res_h)
    shift_vertical(cam, points, res_w, res_h, want_lo=-(hi - lo) * 0.5)


def center_horizontal(cam, points, res_w: int, res_h: int) -> None:
    """水平方向居中（同样走 lens shift 的数值导数，不碰几何）。

    35° 方位角的建筑投影天然左重右轻（实测兵营 左 21px / 右 12px），
    只压竖向会把这点不对称放大成"歪着摆"的观感。
    """
    def mid(shift):
        cam.data.shift_x = shift
        xs = [v[0] for v in project_ndc(cam, points, res_w, res_h)]
        return (max(xs) + min(xs)) * 0.5

    base = mid(cam.data.shift_x)
    h = 1e-3
    slope = (mid(cam.data.shift_x + h) - base) / h
    if abs(slope) < 1e-9:
        return
    cam.data.shift_x = cam.data.shift_x - base / slope
    bpy.context.view_layer.update()


def fit_grounded(cam, points, target: Vector, az: float, pitch: float, res: int,
                 side=SIDE_MARGIN, top=TOP_MARGIN, bottom=BOTTOM_MARGIN) -> float:
    """让内容「填满可用画幅带、且底边留出接地影的位置」。

    ★ 不能只用 solve_frame(fill, axis='max')：`max|x|` 只有在内容居中时才等于半跨，
      透视下建筑顶面离相机更近、投影整体上偏，(0.90 目标) 实际只吃到 72%（实测兵营）。
      这里改成对**真实投影跨度**做不动点：span_x/span_y 直接跟可用带宽比，
      超了就推远、空了就拉近，再重新居中 + 重新压底边。
    """
    d = cam_dir(az, pitch)
    dist = solve_frame(cam, points, target, az, pitch, 0.86, res, res, axis="max")
    allow_x = 2.0 - 4.0 * side
    allow_y = (1.0 - 2.0 * top) - (-1.0 + 2.0 * bottom)
    for _ in range(6):
        center_horizontal(cam, points, res, res)
        center_vertical(cam, points, res, res)
        shift_vertical(cam, points, res, res, want_lo=-1.0 + 2.0 * bottom)
        vals = project_ndc(cam, points, res, res)
        xs = [v[0] for v in vals]
        ys = [v[1] for v in vals]
        k = max((max(xs) - min(xs)) / allow_x, (max(ys) - min(ys)) / allow_y)
        if abs(k - 1.0) < 0.004:
            break
        dist *= k
        cam.location = target + d * dist
        aim(cam, target)
    center_horizontal(cam, points, res, res)
    center_vertical(cam, points, res, res)
    shift_vertical(cam, points, res, res, want_lo=-1.0 + 2.0 * bottom)
    return dist


# ---------------------------------------------------------------- 渲染

def setup_render(res_w: int, res_h: int, samples: int = 64,
                 exposure: float = 0.0, transparent: bool = True) -> str:
    sc = bpy.context.scene
    engine = ""
    for name in ('BLENDER_EEVEE_NEXT', 'BLENDER_EEVEE', 'BLENDER_WORKBENCH'):
        try:
            sc.render.engine = name
            engine = name
            break
        except Exception:
            continue
    sc.render.resolution_x = res_w
    sc.render.resolution_y = res_h
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = bool(transparent)
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.render.image_settings.color_depth = '8'
    for attr in ("taa_render_samples", "taa_samples"):
        try:
            setattr(sc.eevee, attr, samples)
            break
        except Exception:
            continue
    try:
        sc.view_settings.view_transform = 'Standard'
    except Exception:
        pass
    try:
        sc.view_settings.look = 'None'
    except Exception:
        pass
    sc.view_settings.exposure = exposure
    return engine


def render_to(path: str) -> None:
    path = os.path.abspath(path)
    ensure_dir(path)
    bpy.context.scene.render.filepath = path
    t0 = time.time()
    bpy.ops.render.render(write_still=True)
    log("RENDER", "%s  (%.2fs)" % (os.path.basename(path), time.time() - t0))


# ---------------------------------------------------------------- 成像层（PIL 委派）

_PIL_WORKER_SRC = r'''# -*- coding: utf-8 -*-
"""PIL 合成工 — wi_studio.py 自动生成，勿手改。读 job.json，出 PNG。

三种 job：
  icon  透明底图标：4px 描边（主体之后）+ 贴地软影 + LANCZOS 降到 256
  spot  聚光背板图标：径向渐变背板（没有山/地面/云/地平线）+ 同一套描边/软影
  sheet QC 四格对照表（只有 wi_qc_validator 用）
"""
import json
import math
import os
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

try:
    R = Image.Resampling
except AttributeError:          # Pillow < 9
    R = Image
LANCZOS = getattr(R, "LANCZOS", 1)
BILINEAR = getattr(R, "BILINEAR", 2)
NEAREST = getattr(R, "NEAREST", 0)


def rgb(t):
    if isinstance(t, str):
        t = t.lstrip("#")
        return (int(t[0:2], 16), int(t[2:4], 16), int(t[4:6], 16))
    return tuple(int(max(0, min(255, c))) for c in t[:3])


def vgrad(w, h, stops):
    """竖向渐变：stops=[(位置0~1, 颜色)]。1 像素宽再横向拉满，零插值噪点。"""
    stops = sorted([(float(p), rgb(c)) for p, c in stops], key=lambda s: s[0])
    col = Image.new("RGB", (1, h))
    data = []
    for y in range(h):
        t = y / float(max(h - 1, 1))
        if t <= stops[0][0]:
            data.append(stops[0][1])
            continue
        if t >= stops[-1][0]:
            data.append(stops[-1][1])
            continue
        for i in range(len(stops) - 1):
            p0, c0 = stops[i]
            p1, c1 = stops[i + 1]
            if p0 <= t <= p1:
                k = (t - p0) / max(p1 - p0, 1e-6)
                k = k * k * (3 - 2 * k)          # smoothstep：过渡不生硬
                data.append(tuple(int(c0[j] + (c1[j] - c0[j]) * k) for j in range(3)))
                break
    col.putdata(data)
    return col.resize((w, h), NEAREST)


def radial(w, h, inner, outer, power=1.0):
    """径向渐变：中心=inner，四角=outer。"""
    m = Image.radial_gradient("L").resize((w, h), BILINEAR)
    if power != 1.0:
        m = m.point(lambda v: int(255 * ((v / 255.0) ** power)))
    return Image.composite(Image.new("RGB", (w, h), rgb(outer)),
                           Image.new("RGB", (w, h), rgb(inner)), m)


def clean_alpha(alpha, floor=6):
    """把 EEVEE 透明片的 8bit 毛边收干净：<=floor 归 0，其余保留（不硬切，保抗锯齿）。"""
    return alpha.point(lambda v: 0 if v <= floor else v)


def contour_layer(alpha, px, color):
    """外描边：膨胀 alpha - 原 alpha = 一圈边。px 支持小数（两次膨胀叠透明度）。"""
    px = float(px)
    if px <= 0:
        return None
    k = int(math.ceil(px))
    size = 2 * k + 1
    dil = alpha.filter(ImageFilter.MaxFilter(size))
    if px < k:                              # 小数：按比例混一次小一号的膨胀
        inner = alpha.filter(ImageFilter.MaxFilter(2 * (k - 1) + 1)) if k > 1 else alpha
        dil = Image.blend(inner, dil, px - (k - 1))
    ring = ImageChops.subtract(dil, alpha)
    layer = Image.new("RGBA", alpha.size, rgb(color) + (0,))
    layer.putalpha(ring)
    return layer


def ellipse_shadow(w, h, cx, cy, rx, ry, color, alpha, blur):
    """贴地软影：4× 超采样画椭圆，再模糊 —— 永远不是硬黑盘。"""
    ss = 4
    m = Image.new("L", (w * ss, h * ss), 0)
    ImageDraw.Draw(m).ellipse([(cx - rx) * ss, (cy - ry) * ss,
                              (cx + rx) * ss, (cy + ry) * ss], fill=255)
    m = m.resize((w, h), LANCZOS)
    if blur > 0:
        m = m.filter(ImageFilter.GaussianBlur(blur))
    m = m.point(lambda v: int(v * alpha))
    layer = Image.new("RGBA", (w, h), rgb(color) + (0,))
    layer.putalpha(m)
    return layer


def vignette(im, strength):
    if strength <= 0:
        return im
    w, h = im.size
    m = Image.radial_gradient("L").resize((w, h), BILINEAR)
    a = m.point(lambda v: int(255 * (1.0 - strength * (v / 255.0) ** 1.4)))
    mult = Image.merge("RGB", (a, a, a))
    rgbim = ImageChops.multiply(im.convert("RGB"), mult)
    out = im.copy()
    out.paste(rgbim, (0, 0))
    return out


def load_font(size, bold=False):
    cands = []
    if os.name == "nt":
        base = os.environ.get("WINDIR", r"C:\Windows") + r"\Fonts"
        cands += [os.path.join(base, "msyhbd.ttc" if bold else "msyh.ttc"),
                  os.path.join(base, "segoeuib.ttf" if bold else "segoeui.ttf"),
                  os.path.join(base, "arialbd.ttf" if bold else "arial.ttf")]
    cands += ["/System/Library/Fonts/PingFang.ttc",
              "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
              "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"]
    for p in cands:
        try:
            if os.path.exists(p):
                return ImageFont.truetype(p, size)
        except Exception:
            continue
    try:
        return ImageFont.load_default(size)
    except Exception:
        return ImageFont.load_default()


def fit_text(draw, text, font, max_w):
    """超宽就截断加省略号。"""
    if draw.textlength(text, font=font) <= max_w:
        return text
    while text and draw.textlength(text + "…", font=font) > max_w:
        text = text[:-1]
    return text + "…"


def open_fg(path, w, h):
    im = Image.open(path)
    im.load()
    return im.convert("RGBA").resize((w, h), LANCZOS)


# ------------------------------------------------------------------ 主体：描边 + 软影

def subject_layer(job):
    """原片 → (干净主体, 干净剪影)。alpha 门槛统一在这里，三条出口共用。"""
    src = Image.open(job["src"])
    src.load()
    src = src.convert("RGBA")
    W, H = src.size
    a = clean_alpha(src.getchannel("A"))
    src = src.copy()
    src.putalpha(a)
    solid = a.point(lambda v: 255 if v >= 128 else 0)
    return src, solid, W, H


def grounded(job, src, solid, W, H):
    """透明画布：贴地软影（最底）→ 4px 描边 → 主体。"""
    k = W / 512.0                                   # 512 基准 → 实际边长
    box = solid.getbbox()
    if box is None:
        raise SystemExit("EMPTY_SILHOUETTE")
    l, t, r, b = box
    sw = max(r - l, 1)
    blur = float(job.get("shadow_blur", 10.0)) * k
    rx = max(sw * 0.30, 6.0 * k)
    ry = max(sw * 0.060, 5.0 * k)
    cy = b - ry * 0.20                              # 压在脚跟线上：一半盖住脚、一半拖在外面
    cy = min(cy, H - ry - blur * 1.25)              # ★ 影子不许被画框裁掉（裁掉=没接地）
    out = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    out = Image.alpha_composite(out, ellipse_shadow(
        W, H, (l + r) * 0.5, cy, rx, ry,
        job.get("shadow_color", "#0B0806"),
        float(job.get("shadow_alpha", 0.28)), blur))
    cl = contour_layer(solid, float(job.get("contour_px", 4.0)) * k,
                       job.get("contour", "#1E1612"))
    if cl is not None:
        out = Image.alpha_composite(out, cl)
    return Image.alpha_composite(out, src)


def do_icon(job):
    """透明 RGBA：主体与投影之外 alpha 恒为 0。"""
    src, solid, W, H = subject_layer(job)
    out = grounded(job, src, solid, W, H)
    n = int(job.get("out_size", 256))
    out = out.resize((n, n), LANCZOS)
    out.save(job["dst"], "PNG", optimize=True)
    return "icon"


def do_spot(job):
    """纯径向聚光背板（不是风景）：没有山、没有地面、没有云、没有地平线。"""
    src, solid, W, H = subject_layer(job)
    box = solid.getbbox() or (0, 0, W, H)
    l, t, r, b = box
    # 光心对准人物胸口（纵向 42% 处），比死板的画布中心更像"打光"
    glow = radial(W, H, job["bg_top"], job["bg_bottom"],
                  power=float(job.get("spot_power", 1.15))).convert("RGBA")
    dx = int(round((l + r) * 0.5 - W * 0.5))
    dy = int(round((t + (b - t) * 0.42) - H * 0.5))
    glow = ImageChops.offset(glow, dx, dy)
    glow = vignette(glow, float(job.get("vignette", 0.18)))
    out = Image.alpha_composite(glow, grounded(job, src, solid, W, H))
    n = int(job.get("out_size", 256))
    out = out.resize((n, n), LANCZOS)
    out.save(job["dst"], "PNG", optimize=True)
    return "spot"


def do_sheet(job):
    """4 格对照表：顶栏 HUD + 4 张图 + 每格角标（QC 专用）。"""
    W, H = job["w"], job["h"]
    hud = int(job.get("hud", 80))
    out = Image.new("RGB", (W, H), rgb(job["bg"]))
    draw = ImageDraw.Draw(out)
    draw.rectangle([0, 0, W, hud - 1], fill=rgb(job["bar"]))
    draw.rectangle([0, hud - 1, W, hud], fill=rgb(job["accent"]))

    ok = bool(job.get("pass", False))
    badge = "PASS" if ok else "FAIL"
    f_badge = load_font(18, bold=True)
    f_hud = load_font(19)
    bw = int(draw.textlength(badge, font=f_badge)) + 22
    col = rgb(job["ok_color"] if ok else job["fail_color"])
    draw.rounded_rectangle([14, 16, 14 + bw, hud - 20], radius=7, fill=col)
    draw.text((14 + 11, hud // 2), badge, font=f_badge, fill=(12, 14, 18), anchor="lm")

    text = job.get("hud_text", "")
    text = fit_text(draw, text, f_hud, W - (14 + bw) - 40)
    draw.text((14 + bw + 14, hud // 2), text, font=f_hud, fill=rgb(job["fg"]), anchor="lm")

    pw = W // 4
    ph = H - hud
    f_tag = load_font(14, bold=True)
    for i, src in enumerate(job["panels"]):
        x = i * pw
        tile = vgrad(pw, ph, [(0.0, job["panel_top"]), (1.0, job["panel_bottom"])]).convert("RGBA")
        im = open_fg(src, pw, ph)
        tile = Image.alpha_composite(tile, im)
        tile = vignette(tile, 0.22).convert("RGB")
        out.paste(tile, (x, hud))
        if i:
            draw.rectangle([x, hud, x, H], fill=rgb(job["divider"]))
        tag = job.get("tags", [""] * 4)[i]
        if tag:
            tw = int(draw.textlength(tag, font=f_tag)) + 12
            draw.rectangle([x + 8, hud + 8, x + 8 + tw, hud + 26], fill=(10, 13, 18))
            draw.text((x + 14, hud + 17), tag, font=f_tag, fill=rgb(job["accent"]), anchor="lm")
    out.save(job["dst"], "PNG", optimize=True)
    return "sheet"


def main():
    with open(sys.argv[1], "r", encoding="utf-8") as f:
        job = json.load(f)
    mode = job.get("mode")
    fn = {"icon": do_icon, "spot": do_spot, "sheet": do_sheet}.get(mode)
    if fn is None:
        print("BAD_MODE %s" % mode)
        return 2
    kind = fn(job)
    # ★ 只打 ASCII：Windows 上 stdout 被重定向时是 cp936，中文路径会让 worker 崩掉
    print("OK %s" % kind)
    return 0


if __name__ == "__main__":
    sys.exit(main())
'''

_PIL_PY = None          # 缓存：带 Pillow 的解释器（None=还没找，[]=没找到）
_PIL_WORKER = None      # 缓存：worker 临时文件路径


def _probe_python(argv):
    try:
        r = subprocess.run(argv + ["-c", "import PIL;print(PIL.__version__)"],
                           capture_output=True, timeout=20)
        return r.returncode == 0 and r.stdout.strip() != b""
    except Exception:
        return False


def find_pil_python():
    """找一个能 `import PIL` 的解释器。优先 WI_PYTHON，其次 PATH 上的 python。"""
    global _PIL_PY
    if _PIL_PY is not None:
        return _PIL_PY
    cands = []
    env = os.environ.get("WI_PYTHON")
    if env:
        cands.append([env])
    for name in ("python", "python3"):
        p = shutil.which(name)
        if p:
            cands.append([p])
    p = shutil.which("py")
    if p:
        cands += [[p, "-3"], [p]]
    cands.append([sys.executable])          # Blender 自带（通常没 Pillow，兜底）
    for argv in cands:
        if _probe_python(argv):
            _PIL_PY = argv
            log("PIL", "合成解释器 = %s" % " ".join(argv))
            return _PIL_PY
    _PIL_PY = []
    log("WARN", "找不到带 Pillow 的 Python（可设 WI_PYTHON 指定），改用原片直缩兜底")
    return _PIL_PY


def _worker_path() -> str:
    global _PIL_WORKER
    if _PIL_WORKER and os.path.exists(_PIL_WORKER):
        return _PIL_WORKER
    d = os.path.join(tempfile.gettempdir(), "wi_studio_pil")
    os.makedirs(d, exist_ok=True)
    p = os.path.join(d, "wi_pil_worker.py")
    with open(p, "w", encoding="utf-8", newline="\n") as f:
        f.write(_PIL_WORKER_SRC)
    _PIL_WORKER = p
    return p


def composite(job: dict) -> bool:
    """把 job 交给 PIL 工合成。返回 True=成功。

    ★ 路径必须转绝对：Blender 在 Windows 上跑 `-b` 时自己的 CWD 可能是 C:\\，
      相对路径会在 C 盘根下凭空造目录（踩过一次）。
    """
    job = dict(job)
    for k in ("src", "dst"):
        if job.get(k):
            job[k] = os.path.abspath(job[k])
    ensure_dir(job["dst"])
    py = find_pil_python()
    if py:
        d = os.path.join(tempfile.gettempdir(), "wi_studio_pil")
        os.makedirs(d, exist_ok=True)
        jp = os.path.join(d, "job_%d.json" % int(time.time() * 1000))
        with open(jp, "w", encoding="utf-8") as f:
            json.dump(job, f, ensure_ascii=False)
        try:
            r = subprocess.run(py + [_worker_path(), jp], capture_output=True, timeout=300)
            out = (r.stdout or b"").decode("utf-8", "replace").strip()
            err = (r.stderr or b"").decode("utf-8", "replace").strip()
            if r.returncode == 0 and os.path.exists(job["dst"]):
                log("COMPOSE", out or "ok")
                return True
            log("FAIL", "PIL 合成失败 rc=%d %s %s" % (r.returncode, out, err[-400:]))
        except Exception as exc:
            log("FAIL", "PIL 合成异常：%s" % exc)
        finally:
            try:
                os.remove(jp)
            except Exception:
                pass
    return _plain_rgba_resize(job)


def _plain_rgba_resize(job: dict) -> bool:
    """兜底：不装 Pillow 时把 512 原片直接缩到出图尺寸（无描边/无软影，仍是真 RGBA）。"""
    src = job.get("src")
    dst = job["dst"]
    if not src or not os.path.exists(src):
        return False
    img = bpy.data.images.load(src)
    try:
        n = int(job.get("out_size", 256))
        img.scale(n, n)
        img.filepath_raw = os.path.abspath(dst)
        img.file_format = 'PNG'
        img.save()
    finally:
        bpy.data.images.remove(img)
    log("WARN", "Pillow 缺失 → 原片直缩 %s（无描边/无接地影）" % os.path.basename(dst))
    return os.path.exists(dst)


# ---------------------------------------------------------------- 图标机位

def _icon_shot(kind: str) -> dict:
    """按种类给机位参数（全身手办位：脚下要留出接地影的位置）。

    ★ 不再做半身裁切：透明图标要"站在影子上"，半身的底边是画框裁切线，
      接地影无处可落、落上去像脏点。四个兵种统一全身，角度/焦距按体型微调。
    填充率不在这里给：`fit_grounded` 会按真实投影跨度吃满可用画幅带。
    """
    if kind == "cavalry":
        return dict(focal=60.0, az=-32.0, pitch=8.0, target_z=0.50)
    if kind in ("unit", "gnoll"):
        return dict(focal=62.0, az=-30.0, pitch=9.0, target_z=0.50)
    if kind == "slime":
        return dict(focal=55.0, az=-28.0, pitch=16.0, target_z=0.45)
    return dict(focal=48.0, az=38.0, pitch=24.0, target_z=0.50)


def render_icon(glb: str, out: str, kind=None, faction=None, action=None,
                frame_pct=0.30, size=256, bg="transparent", exposure=-0.10,
                supersample=2, dry=False, keep_raw=False) -> dict:
    kind = kind or infer_kind(glb)
    faction = faction or infer_faction(glb)
    out = os.path.abspath(out)
    res = size * supersample
    reset_scene()
    b = import_bundle(glb)
    if not b.meshes:
        raise RuntimeError("没有可用网格：%s" % glb)

    act, frame = apply_pose(b, frame_pct, [action] if action else None)
    if act:
        log("POSE", "%s @ f%.1f" % (act, frame or 0.0))

    shot = _icon_shot(kind)
    h = b.height
    mn, mx = world_bbox(b.meshes)
    target = Vector(((mn.x + mx.x) * 0.5, (mn.y + mx.y) * 0.5,
                     b.mn.z + h * shot["target_z"]))
    pts = sample_points(b.meshes, 1400) or bbox_corners(mn, mx)

    build_world()
    build_light_rig(faction)
    cam = make_camera("图标机位", shot["focal"], res, res)
    # 填满可用画幅带 + 底边留出接地影（fit_grounded 自己会居中/压底边）
    dist = fit_grounded(cam, pts, target, shot["az"], shot["pitch"], res)

    info = dict(kind=kind, faction=faction, bg=bg, action=act, frame=frame,
                cam_dist=round(dist, 3), focal=shot["focal"], az=shot["az"],
                pitch=shot["pitch"], bbox=[round(v, 3) for v in (mx - mn)],
                height=round(h, 3), size=size)
    if dry:
        log("DRY", json.dumps(info, ensure_ascii=False))
        return info

    engine = setup_render(res, res, 64, exposure, True)
    log("ENGINE", engine)
    tmp = out + ".raw.png"
    render_to(tmp)
    pal = faction_palette(faction)
    job = {
        "mode": "icon" if bg == "transparent" else "spot",
        "src": tmp, "dst": out, "out_size": size,
        "contour": CONTOUR_COLOR, "contour_px": CONTOUR_PX,
        "shadow_color": "#0B0806", "shadow_alpha": SHADOW_ALPHA,
        "shadow_blur": SHADOW_BLUR,
        "bg_top": pal["bg_top"], "bg_bottom": pal["bg_bottom"],
    }
    ok = composite(job)
    if not keep_raw:
        try:
            os.remove(tmp)
        except Exception:
            pass
    info["out"] = out
    info["ok"] = ok
    info["png"] = png_info(out)
    return info


# ---------------------------------------------------------------- CLI

def _parse():
    argv = sys.argv
    argv = argv[argv.index("--") + 1:] if "--" in argv else []
    opt = {"mode": None, "glb": [], "out": None, "kind": None, "faction": None,
           "action": None, "frame_pct": 0.30, "size": 256, "bg": "transparent",
           "dry": False, "keep_raw": False}
    i = 0
    while i < len(argv):
        a = argv[i]
        if a in ("--mode", "-m"):
            opt["mode"] = argv[i + 1]; i += 2
        elif a == "--glb":
            i += 1
            while i < len(argv) and not argv[i].startswith("--"):
                opt["glb"].append(argv[i]); i += 1
        elif a == "--out":
            opt["out"] = argv[i + 1]; i += 2
        elif a == "--kind":
            opt["kind"] = argv[i + 1]; i += 2
        elif a == "--faction":
            opt["faction"] = argv[i + 1]; i += 2
        elif a == "--action":
            opt["action"] = argv[i + 1]; i += 2
        elif a == "--frame_pct":
            opt["frame_pct"] = float(argv[i + 1]); i += 2
        elif a == "--size":
            opt["size"] = int(argv[i + 1]); i += 2
        elif a == "--bg":
            opt["bg"] = argv[i + 1]; i += 2
        elif a == "--dry_run":
            opt["dry"] = True; i += 1
        elif a == "--keep_raw":
            opt["keep_raw"] = True; i += 1
        elif a in ("-h", "--help"):
            print(__doc__)
            return None
        else:
            log("WARN", "未知参数 %s" % a)
            i += 1
    return opt


def main() -> int:
    opt = _parse()
    if opt is None:
        return 0
    # --mode 只为兼容旧命令保留；只认 icon（卡面/合影已移出 3D 管线）
    if opt["mode"] and opt["mode"].lower() not in ("icon", "bust"):
        log("FAIL", "只支持 --mode icon（building_card / diorama 已下线）")
        return 2
    if not opt["glb"]:
        log("FAIL", "需要 --glb <path>")
        return 2
    if opt["bg"] not in ("transparent", "spotlight"):
        log("FAIL", "--bg 只能是 transparent | spotlight")
        return 2

    bad = 0
    for g in opt["glb"]:
        dst = opt["out"]
        if dst is None or len(opt["glb"]) > 1 or os.path.isdir(dst or ""):
            d = dst or os.path.join(QA_ROOT, "wi_studio")
            os.makedirs(d, exist_ok=True)
            dst = os.path.join(d, "icon_" + os.path.splitext(os.path.basename(g))[0] + ".png")
        info = render_icon(g, dst, opt["kind"], opt["faction"], opt["action"],
                           opt["frame_pct"], opt["size"], opt["bg"], -0.10, 2,
                           opt["dry"], opt["keep_raw"])
        if opt["dry"]:
            continue
        png = info.get("png") or {}
        good = (info.get("ok") and png.get("w") == opt["size"]
                and png.get("h") == opt["size"] and png.get("rgba"))
        if good:
            log("OK", "%s → %s  %dx%d RGBA"
                % (os.path.basename(g), dst, png["w"], png["h"]))
        else:
            bad += 1
            log("FAIL", "%s → %s  期望 %dx%d RGBA，实得 %s"
                % (os.path.basename(g), dst, opt["size"], opt["size"], png))
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
