# -*- coding: utf-8 -*-
"""wi_studio.py —— 战争原岛「建模工坊」三模式出图管线（WI Studio）。

一套机位/灯光/合成，出三种图：
  · icon           256×256  单位/建筑小图标（单位=半身英雄位；建筑=全景）
  · building_card  512×384  建筑卡面（4:3 卡窗，天空+远山+地平雾，无卡框）
  · diorama        512×384  战术小队合影（多 GLB 摆位，spec_json 驱动）

设计约束（和 SPEC WI_STAGE1_TOOLKIT_REV2 对齐）
------------------------------------------------------------
1) 渲染只出「原图」：透明底 + 三点光，构图交给 PIL 合成。
   为什么：图标要换帮派背景/描边/暗角，卡面要换天空/远山；渲在 3D 里等于锁死一种用法。
2) 灯光是「统一手办三点光」：暖主光压左前上、冷补光提暗部、帮派色轮廓光把形体从背景剥开。
3) 机位只负责「装得下」：按投影包围盒迭代求距离（`solve_frame`），不靠包围球半径猜。
   —— 这套工程的 glTF 导入会塞一个 `Icosphere` 探针，包围盒会被撑成 2m³，
      所以：先剔杂项，再按**真实顶点**算包围盒。
4) 朝向约定：Blender 里模型正面 = **+Y**（Godot 里 = -Z，导出时 Y-up→Z-up 转过去正好对上）。
   方位角 az 从 +Y 起算、向 +X 转：az=0 看正脸，az=+90 看左侧，az=-30 是英雄 3/4。

用法
------------------------------------------------------------
  # 单位小图标（自动挑 attack 动作的 30% 帧）
  blender -b --factory-startup --python Tools/建模/wi_studio.py -- \
      --mode icon --glb "Content/art/模型/方块人/方块人_联盟步兵.glb" --out _qa/图标/步兵.png

  # 建筑卡面
  blender -b --factory-startup --python Tools/建模/wi_studio.py -- \
      --mode building_card --glb "Content/art/模型/箭塔.glb" --out _qa/卡面/箭塔.png

  # 战术小队合影（征召卡：2 步兵 + 2 弩兵）
  blender -b --factory-startup --python Tools/建模/wi_studio.py -- \
      --mode diorama --spec_json _qa/spec_zhengzhao.json --out _qa/test_diorama_zhengzhao.png

  # 只看机位不动手（打印计划 + 参数，不出图）
  blender -b --python Tools/建模/wi_studio.py -- --mode icon --glb <path> --dry_run

依赖
------------------------------------------------------------
· Blender 自带 numpy（合成兜底用）；PIL 不在 Blender 的 Python 里 →
  合成默认交给**外部带 Pillow 的解释器**（自动找 python / py -3，可用 WI_PYTHON 指定）。
  找不到 Pillow 时退化为 numpy 纯色背板，并在 stdout 打 WARN（不会静默降级）。
"""

from __future__ import annotations

import json
import math
import os
import shutil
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

# ★ 朝向修正：SPEC 给的三个 Z 角是按「模型面朝 -Y」写的（Godot 里 -Z 是前，
#   但那是**导入后**的坐标；Blender 里 glTF 原始朝向是 +Y）。整组绕 Z 转 180°
#   才能得到同一套「暖主光压左前上 / 冷补光在右后 / 轮廓光在背后」的相对关系。
#   不转的后果：主光打在背上，正脸一片死灰 —— 第一版就是这么翻车的。
FACING_OFFSET_DEG = 180.0

#: 统一三点光（SPEC 硬参数 + FACING_OFFSET_DEG 修正）
LIGHT_KEY = {"name": "主光", "color": (1.00, 0.88, 0.74), "energy": 4.20,
             "rot": (52.0, 0.0, 35.0 + FACING_OFFSET_DEG), "angle": 4.0}
LIGHT_FILL = {"name": "补光", "color": (0.55, 0.72, 1.00), "energy": 0.85,
              "rot": (68.0, 0.0, -115.0 + FACING_OFFSET_DEG), "angle": 18.0}
LIGHT_RIM = {"name": "轮廓光", "energy": 6.50,
             "rot": (22.0, 0.0, 195.0 + FACING_OFFSET_DEG), "angle": 3.0}

#: 帮派色板：背景径向渐变（内/外）+ 轮廓光色 + 描边色
FACTIONS = {
    "alliance": {
        "bg_top": "#1D3354", "bg_bottom": "#0F1A2B",
        "rim": (0.62, 0.80, 1.00), "accent": "#7FB0FF",
        "contour": "#221812", "glow": "#2F4E7A",
        "sky_top": "#080F1C", "sky_mid": "#1E3457", "sky_horizon": "#A8794B",
        "ground": "#14100D", "ground_haze": "#6B5038", "far": "#4C6180",
        "near": "#0B111A", "mist": "#E8AE72", "shadow": "#0A0705",
    },
    "gnoll": {
        "bg_top": "#4A2618", "bg_bottom": "#1F110B",
        "rim": (1.00, 0.55, 0.26), "accent": "#FFA45C",
        "contour": "#180C06", "glow": "#6B3A22",
        "sky_top": "#150D08", "sky_mid": "#4A2618", "sky_horizon": "#C4703A",
        "ground": "#140C08", "ground_haze": "#7A4A2E", "far": "#3A2418",
        "near": "#160D07", "mist": "#F0A05A", "shadow": "#0B0603",
    },
    "slime_water": {
        "bg_top": "#144259", "bg_bottom": "#0B202E",
        "rim": (0.35, 0.86, 1.00), "accent": "#5FD0F0",
        "contour": "#08161D", "glow": "#1D6A88",
        "sky_top": "#061220", "sky_mid": "#144259", "sky_horizon": "#4E93A8",
        "ground": "#08161D", "ground_haze": "#3E6A78", "far": "#17455C",
        "near": "#0A1B26", "mist": "#7FD4E8", "shadow": "#040A0E",
    },
    "slime_leaf": {
        "bg_top": "#1F4524", "bg_bottom": "#0D2111",
        "rim": (0.55, 1.00, 0.45), "accent": "#8FE07A",
        "contour": "#0A1809", "glow": "#2E6B33",
        "sky_top": "#081408", "sky_mid": "#1F4524", "sky_horizon": "#6E9A50",
        "ground": "#0A1809", "ground_haze": "#3C5F32", "far": "#224A28",
        "near": "#0C1F0F", "mist": "#A8D890", "shadow": "#040A04",
    },
    "slime_rock": {
        "bg_top": "#3B3936", "bg_bottom": "#1B1A18",
        "rim": (0.92, 0.86, 0.74), "accent": "#C8C0AE",
        "contour": "#141311", "glow": "#55514A",
        "sky_top": "#101010", "sky_mid": "#3B3936", "sky_horizon": "#8A8072",
        "ground": "#141312", "ground_haze": "#6B6459", "far": "#403E3A",
        "near": "#1A1917", "mist": "#CFC4AE", "shadow": "#080706",
    },
    "blackiron": {
        "bg_top": "#3D1C14", "bg_bottom": "#141214",
        "rim": (1.00, 0.44, 0.28), "accent": "#E0653C",
        "contour": "#120A08", "glow": "#5A2418",
        "sky_top": "#0E0A0A", "sky_mid": "#3D1C14", "sky_horizon": "#B5563A",
        "ground": "#131010", "ground_haze": "#6A3A2A", "far": "#3A1E16",
        "near": "#151112", "mist": "#E0784E", "shadow": "#090505",
    },
}
DEFAULT_FACTION = "alliance"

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

#: 动画优先级（SPEC：attack|guard_attack|dash|roar，取 30% 帧）
ACTION_PRIORITY = ("attack", "guard_attack", "dash", "roar", "roar_attack",
                   "shoot", "reload", "cast", "walk", "idle")

#: 动作别名：弩兵的射击叫 shoot、法师叫 cast —— 卡面统一写 attack，这里翻译
ACTION_ALIASES = {
    "attack": ("attack", "shoot", "cast", "strike", "slash"),
    "guard_attack": ("guard_attack", "attack", "shoot"),
    "roar": ("roar", "cast", "shout"),
    "dash": ("dash", "charge", "run"),
}

#: 探针/杂项网格：无材质且无顶点组的一律当垃圾（glTF 导入器会塞 Icosphere）
JUNK_MESH_NAMES = ("Icosphere", "Sphere", "Cube", "Plane", "Light Probe")


# ------------------------------------------------------------------ 小工具

def log(tag: str, msg: str) -> None:
    """统一日志：ASCII 标记 + flush（重定向时中文标记会被吞成 ?）。"""
    print("[%s] %s" % (tag, msg), flush=True)


def ensure_dir(path: str) -> None:
    d = os.path.dirname(os.path.abspath(path))
    if d:
        os.makedirs(d, exist_ok=True)


def hex_to_rgb(s: str):
    """'#RRGGBB' → (r, g, b) 0~255。"""
    s = s.lstrip("#")
    return (int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16))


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
    """无材质 + 无顶点组 = 导入器塞的探针，不是模型的一部分。"""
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
    """取骨架形变后的网格（取包围盒要按**摆好姿势**的算）。"""
    try:
        ev = obj.evaluated_get(dg)
        return ev.to_mesh()
    except Exception:
        return None


def world_bbox(objs, z_lo=None):
    """世界坐标包围盒；z_lo 给了就只取 z ≥ z_lo 的顶点（半身特写用）。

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


# ---------------------------------------------------------------- 灯光 / 世界 / 地面

def add_sun(spec: dict, color=None) -> None:
    li = bpy.data.lights.new(spec["name"], 'SUN')
    li.energy = spec["energy"]
    li.color = color if color else spec["color"]
    li.angle = math.radians(spec.get("angle", 6.0))
    ob = bpy.data.objects.new(spec["name"], li)
    bpy.context.collection.objects.link(ob)
    ob.rotation_euler = [math.radians(a) for a in spec["rot"]]


def build_light_rig(faction: str) -> None:
    """统一手办三点光：暖主 + 冷补 + 帮派色轮廓。"""
    pal = faction_palette(faction)
    add_sun(LIGHT_KEY)
    add_sun(LIGHT_FILL)
    add_sun(LIGHT_RIM, color=pal["rim"])


def build_world(dark=(0.030, 0.036, 0.048), strength=0.9) -> None:
    """暗底世界：只当环境光用，背板由 PIL 画（所以两张图能换背景）。"""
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

    冻结的原因：一张合影里四个兵要用四个不同帧，而 `frame_set` 是全场景的 ——
    不冻结的话，摆第 4 个兵会把前 3 个一起改掉。做法是设帧 → 让 F-Curve 求值
    写进属性 → 解绑 action，姿势就留在属性里了。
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

    axis='y'      只卡高度（半身像：兵器/披风出画是正常的）
    axis='yrange' 卡「投影高度的一半」（＝画面高度的占比 × 1）
    axis='max'    两轴取严（合影/全景，谁先满谁算）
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
    """迭代求距离，让内容占到画面的 fill（0.86 = 86%）。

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
"""PIL 合成工 — wi_studio.py 自动生成，勿手改。读 job.json，出 PNG。"""
import json
import math
import os
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter, ImageFont

try:
    R = Image.Resampling
except AttributeError:          # Pillow < 9
    R = Image
LANCZOS = getattr(R, "LANCZOS", 1)
BICUBIC = getattr(R, "BICUBIC", 3)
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


def ridge(w, h, base_y, amp, waves, seed, color, blur=0.0, ss=2, bottom=1.0):
    """一层远山剪影：几条正弦叠出山脊，2× 超采样后降采样拿软边。

    bottom：剪影画到哪一行（默认画面底）。画卡面时给地平线，
    否则山体会一路糊到画面底部，把"地面"整块吃掉。
    """
    rnd = random.Random(seed)
    W, H = w * ss, h * ss
    mask = Image.new("L", (W, H), 0)
    draw = ImageDraw.Draw(mask)
    comps = [(rnd.uniform(0.5, 1.7), rnd.uniform(0, 6.283), rnd.uniform(0.25, 1.0))
             for _ in range(waves)]
    pts = []
    for x in range(0, W + 2, 2):
        u = x / float(W)
        v = 0.0
        for f, p, a in comps:
            v += a * math.sin(u * math.pi * 2.0 * f + p)
        v /= max(len(comps), 1)
        y = base_y * H - (v * amp * H * 0.5) - amp * H * 0.45
        pts.append((x, y))
    pts += [(W, bottom * H), (0, bottom * H)]
    draw.polygon(pts, fill=255)
    mask = mask.resize((w, h), LANCZOS)
    if blur > 0:
        mask = mask.filter(ImageFilter.GaussianBlur(blur))
    layer = Image.new("RGBA", (w, h), rgb(color) + (0,))
    layer.putalpha(mask)
    return layer


def mist(w, h, cy, spread, color, peak):
    """一条横向雾带（地平线暖光的体积感）。"""
    m = Image.new("L", (1, h))
    vals = []
    for y in range(h):
        d = abs(y / float(max(h - 1, 1)) - cy) / max(spread, 1e-4)
        a = max(0.0, 1.0 - d * d)
        vals.append(int(255 * peak * a))
    m.putdata(vals)
    m = m.resize((w, h), NEAREST)
    layer = Image.new("RGBA", (w, h), rgb(color) + (0,))
    layer.putalpha(m)
    return layer


def contour_layer(alpha, px, color):
    """外描边：膨胀 alpha - 原 alpha = 一圈边。px 支持小数（用两次膨胀叠透明度）。"""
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


def rim_layer(alpha, color, opacity):
    """内圈 1px 提亮（把形体从深背板里剥出来的那道光）。"""
    if opacity <= 0:
        return None
    er = alpha.filter(ImageFilter.MinFilter(3))
    ring = ImageChops.subtract(alpha, er)
    ring = ring.point(lambda v: int(v * opacity))
    layer = Image.new("RGBA", alpha.size, rgb(color) + (0,))
    layer.putalpha(ring)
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


def punch(im, contrast=1.0, saturation=1.0, warmth=0.0):
    """收尾调色：对比/饱和/暖调。图标缩到 64px 后，原渲的对比会被插值抹平。"""
    if contrast != 1.0:
        im = ImageEnhance.Contrast(im).enhance(contrast)
    if saturation != 1.0:
        im = ImageEnhance.Color(im).enhance(saturation)
    if warmth:
        r, g, b, a = im.split()
        r = r.point(lambda v: min(255, int(v * (1.0 + warmth))))
        b = b.point(lambda v: int(v * (1.0 - warmth)))
        im = Image.merge("RGBA", (r, g, b, a))
    return im


def edge_mask(w, h, y0, y1):
    """竖向软边遮罩：y0 以上全透明，y1 以下全实，中间 smoothstep。"""
    m = Image.new("L", (1, h))
    vals = []
    for y in range(h):
        t = y / float(max(h - 1, 1))
        if t <= y0:
            vals.append(0)
        elif t >= y1:
            vals.append(255)
        else:
            k = (t - y0) / max(y1 - y0, 1e-6)
            k = k * k * (3 - 2 * k)
            vals.append(int(255 * k))
    m.putdata(vals)
    return m.resize((w, h), NEAREST)


def paste_masked(dst, img, mask):
    layer = img.convert("RGBA")
    layer.putalpha(mask)
    return Image.alpha_composite(dst, layer)


def soft_shadow(w, h, cx, cy, rx, ry, color, alpha, blur=0.0):
    """PIL 画的接地软影：跟机位无关，永远不会糊掉背景。"""
    ss = 4
    m = Image.new("L", (w * ss, h * ss), 0)
    d = ImageDraw.Draw(m)
    d.ellipse([(cx - rx) * w * ss, (cy - ry) * h * ss,
               (cx + rx) * w * ss, (cy + ry) * h * ss], fill=255)
    m = m.resize((w, h), LANCZOS)
    if blur > 0:
        m = m.filter(ImageFilter.GaussianBlur(blur))
    m = m.point(lambda v: int(v * alpha))
    layer = Image.new("RGBA", (w, h), rgb(color) + (0,))
    layer.putalpha(m)
    return layer


def open_fg(path, w, h):
    im = Image.open(path)
    im.load()
    return im.convert("RGBA").resize((w, h), LANCZOS)


# ------------------------------------------------------------------ 三种合成

def do_icon(job):
    w, h = job["w"], job["h"]
    fg = open_fg(job["src"], w, h)
    alpha = fg.getchannel("A")
    out = radial(w, h, job["bg_top"], job["bg_bottom"], power=1.12).convert("RGBA")
    # 脚下一点暖光，让半身像"站"在背板上而不是飘着
    out = Image.alpha_composite(out, mist(w, h, 0.90, 0.26, job.get("glow", job["bg_top"]), 0.30))
    cl = contour_layer(alpha, job.get("contour_px", 2), job["contour"])
    if cl:
        out = Image.alpha_composite(out, cl)
    p = job.get("punch") or {}
    fg = punch(fg, p.get("contrast", 1.0), p.get("saturation", 1.0), p.get("warmth", 0.0))
    out = Image.alpha_composite(out, fg)
    rl = rim_layer(alpha, job.get("rim", job["bg_top"]), job.get("rim_opacity", 0.32))
    if rl:
        out = Image.alpha_composite(out, rl)
    out = vignette(out, job.get("vignette", 0.16))
    out.convert("RGB").save(job["dst"], "PNG", optimize=True)
    return "icon"


def do_card(job):
    w, h = job["w"], job["h"]
    hz = job.get("horizon", 0.72)
    # 1) 天：三段（天顶 / 中段 / 地平线暖光）
    out = vgrad(w, h, [(0.0, job["sky_top"]), (hz * 0.55, job["sky_mid"]),
                       (hz, job["sky_horizon"])]).convert("RGBA")
    # 2) 两层远山：只画到地平线，别把地面吃掉
    out = Image.alpha_composite(out, ridge(w, h, hz + 0.004, 0.26, 3,
                                           job.get("seed", 1) + 11, job["far"],
                                           blur=1.9, bottom=hz))
    out = Image.alpha_composite(out, ridge(w, h, hz + 0.006, 0.155, 5,
                                           job.get("seed", 1) + 27, job["near"],
                                           blur=0.7, bottom=hz))
    # 3) 地平线暖雾（泡山脚，别把山整个糊掉）
    out = Image.alpha_composite(out, mist(w, h, hz + 0.012, 0.035, job["mist"], 0.38))
    # 4) 地面：地平线附近被雾照亮，越近越暗
    ground = vgrad(w, h, [(0.0, job["ground_haze"]), (0.30, job["ground_haze"]),
                          (1.0, job["ground"])])
    gm = edge_mask(w, h, hz - 0.012, hz + 0.030)
    out = paste_masked(out, ground, gm)
    # 5) 接地影：椭圆软影压在底座下方（不是靠 3D 黑盘子）
    sh = job.get("shadow") or {}
    if sh:
        out = Image.alpha_composite(out, soft_shadow(
            w, h, sh.get("x", 0.5), sh.get("y", hz + 0.14), sh.get("rx", 0.34),
            sh.get("ry", 0.055), sh.get("color", "#0A0705"),
            sh.get("alpha", 0.55), blur=sh.get("blur", 9.0)))
    # 6) 建筑 + 描边
    fg = open_fg(job["src"], w, h)
    alpha = fg.getchannel("A")
    cl = contour_layer(alpha, job.get("contour_px", 1.5), job["contour"])
    if cl:
        out = Image.alpha_composite(out, cl)
    out = Image.alpha_composite(out, fg)
    out = vignette(out, job.get("vignette", 0.32))
    out.convert("RGB").save(job["dst"], "PNG", optimize=True)
    return "card"


def do_diorama(job):
    w, h = job["w"], job["h"]
    hz = job.get("horizon", 0.70)
    out = vgrad(w, h, [(0.0, job["sky_top"]), (hz * 0.52, job["sky_mid"]),
                       (hz, job["sky_horizon"])]).convert("RGBA")
    out = Image.alpha_composite(out, ridge(w, h, hz + 0.004, 0.12, 3,
                                           job.get("seed", 7) + 5, job["far"],
                                           blur=1.9, bottom=hz))
    out = Image.alpha_composite(out, ridge(w, h, hz + 0.006, 0.10, 4,
                                           job.get("seed", 7) + 9, job["near"],
                                           blur=0.7, bottom=hz))
    out = Image.alpha_composite(out, mist(w, h, hz + 0.012, 0.035, job["mist"], 0.42))
    ground = vgrad(w, h, [(0.0, job["ground_haze"]), (0.62, job["ground_haze"]),
                          (1.0, job["ground"])])
    gm = edge_mask(w, h, hz - 0.01, hz + 0.035)
    out = paste_masked(out, ground, gm)
    for sh in job.get("shadows") or []:
        # 脚下先垫一圈暖光（"被打亮的地"），比纯黑影更能把人钉在地上
        out = Image.alpha_composite(out, soft_shadow(
            w, h, sh["x"], sh["y"] - sh["ry"] * 0.5, sh["rx"] * 1.30, sh["ry"] * 2.0,
            job["mist"], 0.20, blur=13.0))
        out = Image.alpha_composite(out, soft_shadow(
            w, h, sh["x"], sh["y"], sh["rx"], sh["ry"],
            job.get("shadow_color", "#0A0705"),
            job.get("shadow_alpha", 0.55), blur=job.get("shadow_blur", 4.0)))
    fg = open_fg(job["src"], w, h)
    alpha = fg.getchannel("A")
    cl = contour_layer(alpha, job.get("contour_px", 1.5), job["contour"])
    if cl:
        out = Image.alpha_composite(out, cl)
    out = Image.alpha_composite(out, fg)
    # 近地面扬尘：让小队"踩"在土里
    out = Image.alpha_composite(out, mist(w, h, 0.92, 0.12, job["mist"], 0.22))
    out = vignette(out, job.get("vignette", 0.26))
    out.convert("RGB").save(job["dst"], "PNG", optimize=True)
    return "diorama"


def do_sheet(job):
    """4 格对照表：顶栏 HUD + 4 张图 + 每格角标。"""
    W, H = job["w"], job["h"]
    hud = int(job.get("hud", 80))
    out = Image.new("RGB", (W, H), rgb(job["bg"]))
    draw = ImageDraw.Draw(out)
    draw.rectangle([0, 0, W, hud - 1], fill=rgb(job["bar"]))
    draw.rectangle([0, hud - 1, W, hud], fill=rgb(job["accent"]))

    # 状态徽章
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

    # 四格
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
            draw.rectangle([x + 8, hud + 8, x + 8 + tw, hud + 26], fill=(8, 10, 14, 180)
                           if False else (10, 13, 18))
            draw.text((x + 14, hud + 17), tag, font=f_tag, fill=rgb(job["accent"]), anchor="lm")
    out.save(job["dst"], "PNG", optimize=True)
    return "sheet"


def main():
    with open(sys.argv[1], "r", encoding="utf-8") as f:
        job = json.load(f)
    mode = job.get("mode")
    fn = {"icon": do_icon, "card": do_card, "diorama": do_diorama, "sheet": do_sheet}.get(mode)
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

_PIL_PY = None          # 缓存：带 Pillow 的解释器（None=还没找，""=没找到）
_PIL_WORKER = None      # 缓存：worker 临时文件路径


def _probe_python(argv):
    try:
        r = subprocess.run(argv + ["-c", "import PIL;print(PIL.__version__)"],
                           capture_output=True, timeout=20)
        return r.returncode == 0 and r.stdout.strip() != b""
    except Exception:
        return False


def find_pil_python() -> str:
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
    log("WARN", "找不到带 Pillow 的 Python（可设 WI_PYTHON 指定），改用 numpy 兜底合成")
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
    return _numpy_composite(job)


def _numpy_composite(job: dict) -> bool:
    """兜底：numpy 直接叠在纯色/渐变背板上（没有远山/描边，只保证不空图）。"""
    import numpy as np
    src = job.get("src")
    dst = job["dst"]
    if not src or not os.path.exists(src):
        return False
    img = bpy.data.images.load(src)
    try:
        w, h = int(job.get("w", img.size[0])), int(job.get("h", img.size[1]))
        img.scale(w, h)
        px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    finally:
        pass

    def srgb_to_lin(c):
        c = c / 255.0
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4

    top = rgb_lin = tuple(srgb_to_lin(v) for v in hex_to_rgb(job.get("bg_top", "#1D3354")))
    bot = tuple(srgb_to_lin(v) for v in hex_to_rgb(job.get("bg_bottom", "#0F1A2B")))
    # 注意：Blender 图像像素是**自下而上**存的，第 0 行是画面底部
    t = np.linspace(0.0, 1.0, h, dtype=np.float32)[:, None]
    bg = np.zeros((h, w, 4), dtype=np.float32)
    for i in range(3):
        bg[..., i] = bot[i] + (top[i] - bot[i]) * t
    bg[..., 3] = 1.0
    a = px[..., 3:4]
    out = px * a + bg * (1.0 - a)
    out[..., 3] = 1.0
    img.pixels.foreach_set(out.ravel())
    img.filepath_raw = os.path.abspath(dst)
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)
    log("WARN", "numpy 兜底合成 → %s（无远山/描边/暗角）" % os.path.basename(dst))
    return os.path.exists(dst)


# ---------------------------------------------------------------- 三模式

ICON_BUST_Z = 0.42          # 半身特写取 z ≥ 全高 42% 的顶点


def _icon_shot(b: Bundle, kind: str, faction: str, res: int) -> dict:
    """按种类给机位参数（SPEC 表）。"""
    h = b.height
    if kind in ("unit", "gnoll", "cavalry"):
        if kind == "cavalry":
            return dict(focal=65.0, az=-32.0, pitch=8.0, z_lo=0.30,
                        target_z=0.62, fill=0.80, bust=True)
        return dict(focal=65.0, az=-30.0, pitch=6.0, z_lo=ICON_BUST_Z,
                    target_z=0.72, fill=0.80, bust=True)
    if kind == "slime":
        return dict(focal=55.0, az=-28.0, pitch=15.0, z_lo=0.0,
                    target_z=0.48, fill=0.76, bust=False)
    return dict(focal=48.0, az=38.0, pitch=26.0, z_lo=0.0,
                target_z=0.50, fill=0.86, bust=False)


def render_icon(glb: str, out: str, kind=None, faction=None, action=None,
                frame_pct=0.30, res=256, ss=2, exposure=-0.10, dry=False) -> dict:
    kind = kind or infer_kind(glb)
    faction = faction or infer_faction(glb)
    out = os.path.abspath(out)
    reset_scene()
    b = import_bundle(glb)
    if not b.meshes:
        raise RuntimeError("没有可用网格：%s" % glb)

    act, frame = apply_pose(b, frame_pct, [action] if action else None)
    if act:
        log("POSE", "%s @ f%.1f" % (act, frame or 0.0))

    shot = _icon_shot(b, kind, faction, res)
    h = b.height
    z_lo = b.mn.z + h * shot["z_lo"] if shot["bust"] else None
    mn, mx = world_bbox(b.meshes, z_lo=z_lo)
    # 半身像：横向锁**模型原点**（QC 保证脚底在原点），不锁包围盒中心 ——
    # 否则举起来的兵器会把整个身子顶到画面另一侧，脸偏出去。
    if shot["bust"]:
        target = Vector((0.0, 0.0, b.mn.z + h * shot["target_z"]))
    else:
        target = Vector(((mn.x + mx.x) * 0.5, (mn.y + mx.y) * 0.5, b.mn.z + h * shot["target_z"]))
    pts = sample_points(b.meshes, 1400, z_lo=z_lo) or bbox_corners(mn, mx)

    build_world()
    build_light_rig(faction)
    cam = make_camera("图标机位", shot["focal"], res * ss, res * ss)
    dist = solve_frame(cam, pts, target, shot["az"], shot["pitch"],
                       shot["fill"], res * ss, res * ss,
                       axis="yrange" if shot["bust"] else "max")
    center_vertical(cam, pts, res * ss, res * ss)

    info = dict(kind=kind, faction=faction, action=act, frame=frame,
                cam_dist=round(dist, 3), focal=shot["focal"], az=shot["az"],
                pitch=shot["pitch"], bbox=[round(v, 3) for v in (mx - mn)],
                height=round(h, 3))
    if dry:
        log("DRY", json.dumps(info, ensure_ascii=False))
        return info

    engine = setup_render(res * ss, res * ss, 64, exposure)
    log("ENGINE", engine)
    tmp = out + ".raw.png"
    render_to(tmp)
    pal = faction_palette(faction)
    ok = composite({
        "mode": "icon", "src": tmp, "dst": out, "w": res, "h": res,
        "bg_top": pal["bg_top"], "bg_bottom": pal["bg_bottom"],
        "rim": pal["rim"], "accent": pal["accent"], "glow": pal["glow"],
        "contour": hex_to_rgb(pal["contour"]), "contour_px": 2.0,
        "rim_opacity": 0.34, "vignette": 0.20,
        "punch": {"contrast": 1.07, "saturation": 1.12, "warmth": 0.012},
    })
    try:
        os.remove(tmp)
    except Exception:
        pass
    info["out"] = out
    info["ok"] = ok
    return info


def render_building_card(glb: str, out: str, faction=None, res=(512, 384), ss=2,
                         exposure=-0.05, dry=False) -> dict:
    faction = faction or infer_faction(glb)
    out = os.path.abspath(out)
    reset_scene()
    b = import_bundle(glb)
    if not b.meshes:
        raise RuntimeError("没有可用网格：%s" % glb)
    w, h = res
    pal = faction_palette(faction)
    build_world()
    build_light_rig(faction)
    # 卡面：底座压在画面下方约 8%，顶边接近 94%（SPEC：底座落在下三分之一、顶边近 90%）
    V_BOTTOM, V_TOP = 0.075, 0.935
    band = V_TOP - V_BOTTOM
    cam = make_camera("卡面机位", 35.0, w * ss, h * ss)
    mn, mx = b.mn, b.mx
    target = Vector(((mn.x + mx.x) * 0.5, (mn.y + mx.y) * 0.5, mn.z + b.height * 0.45))
    pts = sample_points(b.meshes, 1600) or bbox_corners(mn, mx)
    dist = solve_frame(cam, pts, target, 36.0, 14.0, band * 0.90, w * ss, h * ss,
                       axis="yrange")
    # NDC：画面下沿 = -1，上沿 = +1 → V_BOTTOM=0.075 ⇒ -0.85
    shift_vertical(cam, pts, w * ss, h * ss, want_lo=V_BOTTOM * 2.0 - 1.0)
    need = _need_ratio(cam, pts, w * ss, h * ss)
    if need > 0.995:                     # 顶边压住就退一点
        dist *= need / 0.96
        cam.location = target + cam_dir(36.0, 14.0) * dist
        aim(cam, target)
        shift_vertical(cam, pts, w * ss, h * ss, want_lo=V_BOTTOM * 2.0 - 1.0)

    info = dict(kind=infer_kind(glb), faction=faction, cam_dist=round(dist, 3),
                focal=35.0, az=36.0, pitch=14.0,
                size=[round(v, 3) for v in b.size])
    if dry:
        log("DRY", json.dumps(info, ensure_ascii=False))
        return info

    engine = setup_render(w * ss, h * ss, 64, exposure)
    log("ENGINE", engine)
    tmp = out + ".raw.png"
    render_to(tmp)
    ok = composite({
        "mode": "card", "src": tmp, "dst": out, "w": w, "h": h,
        "sky_top": pal["sky_top"], "sky_mid": pal["sky_mid"],
        "sky_horizon": pal["sky_horizon"], "ground": pal["ground"],
        "ground_haze": pal["ground_haze"],
        "far": pal["far"], "near": pal["near"], "mist": pal["mist"],
        "contour": hex_to_rgb(pal["contour"]), "contour_px": 1.5,
        "horizon": 0.70, "vignette": 0.32, "seed": 3,
        "shadow": {"x": 0.5, "y": 2.0 - V_BOTTOM - 0.005,
                   "rx": 0.44, "ry": 0.048, "color": pal["shadow"],
                   "alpha": 0.55, "blur": 8.0},
    })
    try:
        os.remove(tmp)
    except Exception:
        pass
    info["out"] = out
    info["ok"] = ok
    return info


def _resolve_rel(path: str) -> str:
    if not path:
        return ""
    if os.path.isabs(path):
        return path
    for base in (GAME_ROOT, ART_ROOT, SCRIPT_DIR):
        p = os.path.join(base, path)
        if os.path.exists(p):
            return p
    return os.path.join(ART_ROOT, path)


def render_diorama(spec_json: str, out: str, res=(512, 384), ss=2,
                   exposure=-0.05, dry=False) -> dict:
    """多 GLB 摆一个阵：所有演员一起算包围盒，84% 填充。"""
    with open(_resolve_rel(spec_json), "r", encoding="utf-8") as f:
        spec = json.load(f)
    faction = spec.get("faction", DEFAULT_FACTION)
    pal = faction_palette(faction)
    out = os.path.abspath(out)
    reset_scene()

    actors = []
    all_meshes = []
    before = set(bpy.context.scene.objects)
    for a in spec.get("actors", []):
        glb = _resolve_rel(a["glb"])
        bpy.ops.import_scene.gltf(filepath=glb)
        fresh = [o for o in bpy.context.scene.objects if o not in before]
        before = set(bpy.context.scene.objects)

        # 只清本轮新增的探针/相机/灯 —— 别误伤上一位演员
        junk = [o for o in fresh if o.type in {'CAMERA', 'LIGHT'} or _is_junk(o)]
        keep = [o for o in fresh if o not in junk]
        for o in junk:
            bpy.data.objects.remove(o, do_unlink=True)

        meshes = [o for o in keep if o.type == 'MESH']
        arm = next((o for o in keep if o.type == 'ARMATURE'), None)
        if not meshes:
            log("WARN", "空演员：%s" % a.get("glb"))
            continue

        # 摆姿势（必须在量包围盒之前：动作会改变体态）
        act = None
        if arm and a.get("action"):
            act, fr = pose_armature(arm, [str(a["action"])], float(a.get("frame_pct", 0.30)))
            if act:
                log("POSE", "%s → %s @ f%.1f" % (os.path.basename(glb), act, fr or 0.0))

        mn, mx = world_bbox(meshes)
        center = Vector(((mn.x + mx.x) * 0.5, (mn.y + mx.y) * 0.5, mn.z))

        # ★ 只动**根**：网格多半挂在骨架/空节点下，逐个改 location 会叠两遍位移。
        roots = [o for o in keep if o.parent is None or o.parent not in keep]
        pos = Vector(a.get("pos", (0, 0, 0)))
        rz = math.radians(float(a.get("rot_z", 0.0)))
        scl = float(a.get("scale", 1.0))
        for r in roots:
            r.location = Vector(r.location) + pos - center
            r.rotation_euler = (r.rotation_euler[0], r.rotation_euler[1],
                                r.rotation_euler[2] + rz)
            r.scale = (r.scale[0] * scl, r.scale[1] * scl, r.scale[2] * scl)

        actors.append((glb, a, meshes, arm, roots))
        all_meshes.extend(meshes)

    bpy.context.view_layer.update()

    mn, mx = world_bbox(all_meshes)
    ground = mn.z
    build_world()
    build_light_rig(faction)

    w, h = res
    cam = make_camera("合影机位", float(spec.get("cam_focal", 35)), w * ss, h * ss)
    az = float(spec.get("cam_az", -34))
    pitch = float(spec.get("cam_pitch", 12))
    target = Vector(((mn.x + mx.x) * 0.5, (mn.y + mx.y) * 0.5, ground + (mx.z - ground) * 0.52))
    pts = sample_points(all_meshes, 1600) or bbox_corners(mn, mx)
    dist = solve_frame(cam, pts, target, az, pitch, 0.86, w * ss, h * ss)
    shift_vertical(cam, pts, w * ss, h * ss, want_lo=-0.80)

    # 逐人接地影：把每名演员的脚底中心投到画面，画一个扁椭圆软影。
    # 比 3D 黑盘子准（盘子只能有一个、还会糊地面），也不依赖 EEVEE 的 shadow catcher。
    shadows = []
    for glb, a, meshes, arm, roots in actors:
        amn, amx = world_bbox(meshes)
        foot = Vector(((amn.x + amx.x) * 0.5, (amn.y + amx.y) * 0.5, ground + 0.005))
        l = Vector((amn.x, foot.y, foot.z))
        r = Vector((amx.x, foot.y, foot.z))
        c = project_ndc(cam, [foot], w * ss, h * ss)[0]
        lo = project_ndc(cam, [l], w * ss, h * ss)[0][0]
        hi = project_ndc(cam, [r], w * ss, h * ss)[0][0]
        rx = max(abs(hi - lo) * 0.5 * 0.92, 0.02)
        shadows.append({"x": 0.5 + 0.5 * c[0], "y": 0.5 - 0.5 * c[1],
                        "rx": min(rx, 0.35), "ry": max(rx * 0.30, 0.014)})

    info = dict(kind="diorama", faction=faction, actors=len(actors),
                cam_dist=round(dist, 3), az=az, pitch=pitch,
                bbox=[round(v, 3) for v in (mx - mn)])
    if dry:
        log("DRY", json.dumps(info, ensure_ascii=False))
        return info

    engine = setup_render(w * ss, h * ss, 64, exposure)
    log("ENGINE", engine)
    tmp = out + ".raw.png"
    render_to(tmp)
    backdrop = spec.get("backdrop", "charge_warm")
    pal2 = dict(pal)
    if backdrop == "ambush_dusk":
        pal2.update({"sky_top": "#0A0D18", "sky_mid": "#2A2340", "sky_horizon": "#C07A48",
                     "mist": "#D89A6A", "far": "#2C2740", "near": "#141523"})
    elif backdrop == "fortify_stone":
        pal2.update({"sky_top": "#0E1418", "sky_mid": "#2E3C44", "sky_horizon": "#9A8B72",
                     "mist": "#C9B896", "far": "#37464E", "near": "#182026"})
    ok = composite({
        "mode": "diorama", "src": tmp, "dst": out, "w": w, "h": h,
        "sky_top": pal2["sky_top"], "sky_mid": pal2["sky_mid"],
        "sky_horizon": pal2["sky_horizon"], "ground": pal2["ground"],
        "ground_haze": pal2["ground_haze"],
        "far": pal2["far"], "near": pal2["near"], "mist": pal2["mist"],
        "contour": hex_to_rgb(pal2["contour"]), "contour_px": 1.5,
        "horizon": 0.58, "vignette": 0.26, "seed": 7,
        "shadows": shadows, "shadow_color": pal2["shadow"],
        "shadow_alpha": 0.66, "shadow_blur": 4.0,
    })
    try:
        os.remove(tmp)
    except Exception:
        pass
    info["out"] = out
    info["ok"] = ok
    return info


# ---------------------------------------------------------------- CLI

def _parse():
    argv = sys.argv
    argv = argv[argv.index("--") + 1:] if "--" in argv else []
    mode = None
    glb = []
    out = None
    spec = None
    kind = None
    faction = None
    action = None
    frame_pct = 0.30
    dry = False
    res = None
    i = 0
    while i < len(argv):
        a = argv[i]
        if a in ("--mode", "-m"):
            mode = argv[i + 1]
            i += 2
        elif a == "--glb":
            i += 1
            while i < len(argv) and not argv[i].startswith("--"):
                glb.append(argv[i])
                i += 1
        elif a == "--out":
            out = argv[i + 1]
            i += 2
        elif a == "--spec_json":
            spec = argv[i + 1]
            i += 2
        elif a == "--kind":
            kind = argv[i + 1]
            i += 2
        elif a == "--faction":
            faction = argv[i + 1]
            i += 2
        elif a == "--action":
            action = argv[i + 1]
            i += 2
        elif a == "--frame_pct":
            frame_pct = float(argv[i + 1])
            i += 2
        elif a == "--res":
            res = [int(x) for x in argv[i + 1].lower().split("x")]
            i += 2
        elif a == "--dry_run":
            dry = True
            i += 1
        elif a in ("-h", "--help"):
            print(__doc__)
            return None
        else:
            log("WARN", "未知参数 %s" % a)
            i += 1
    return dict(mode=mode, glb=glb, out=out, spec=spec, kind=kind, faction=faction,
                action=action, frame_pct=frame_pct, dry=dry, res=res)


def main() -> int:
    opt = _parse()
    if opt is None:
        return 0
    if not opt["mode"]:
        log("FAIL", "必须给 --mode icon|building_card|diorama")
        return 2

    mode = opt["mode"].lower()
    if mode in ("icon", "bust"):
        if not opt["glb"]:
            log("FAIL", "icon 模式需要 --glb <path>")
            return 2
        outs = []
        for g in opt["glb"]:
            dst = opt["out"]
            if dst is None or len(opt["glb"]) > 1 or os.path.isdir(dst or ""):
                d = dst or os.path.join(QA_ROOT, "图标")
                os.makedirs(d, exist_ok=True)
                dst = os.path.join(d, os.path.splitext(os.path.basename(g))[0] + ".png")
            info = render_icon(g, dst, opt["kind"], opt["faction"], opt["action"],
                               opt["frame_pct"], 256, 2, -0.10, opt["dry"])
            outs.append(info)
            if not opt["dry"]:
                log("OK", "%s → %s" % (os.path.basename(g), dst))
        return 0

    if mode in ("building_card", "card"):
        if not opt["glb"]:
            log("FAIL", "building_card 模式需要 --glb <path>")
            return 2
        g = opt["glb"][0]
        dst = opt["out"] or os.path.join(QA_ROOT, "卡面", os.path.splitext(os.path.basename(g))[0] + ".png")
        info = render_building_card(g, dst, opt["faction"], (512, 384), 2, -0.05, opt["dry"])
        if not opt["dry"]:
            log("OK", "%s → %s" % (os.path.basename(g), dst))
        return 0

    if mode in ("diorama", "squad"):
        if not opt["spec"]:
            log("FAIL", "diorama 模式需要 --spec_json <path>")
            return 2
        dst = opt["out"] or os.path.join(QA_ROOT, "diarama.png")
        info = render_diorama(opt["spec"], dst, (512, 384), 2, -0.05, opt["dry"])
        if not opt["dry"]:
            log("OK", "diorama → %s" % dst)
        return 0

    log("FAIL", "未知模式 %s" % mode)
    return 2


if __name__ == "__main__":
    sys.exit(main())
