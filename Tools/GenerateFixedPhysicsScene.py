from decimal import Decimal
from pathlib import Path
import math
import re
import struct

ROOT = Path(__file__).resolve().parents[1]
BASE = ROOT / "Assets/Scenes/SampleScene.unity"
OUTPUT = ROOT / "Assets/Scenes/FixedPhysicsExample.unity"
SHAPE_GUID = "40a37289aa0468942ba43bf92c3c2dd6"
MOTOR_GUID = "b7f66e33e26b4d13b8bd34ddc97b11f0"
RUNNER_GUID = "d4f4043ff7f64d6a9f4122f1545dd901"
SCENE_GUID = "e15a81fd62c74d49a2cc6b3c540a2801"
URP_LIT_GUID = "31321ba15b8f8eb4c954353edc038b1d"
ONE = Decimal(4294967296)


def normalized_quaternion(x, y, z, w):
    length = math.sqrt(x * x + y * y + z * z + w * w)
    if length <= 0:
        raise ValueError("A zero-length quaternion cannot be normalized.")
    return x / length, y / length, z / length, w / length


def quaternion_from_euler(pitch, yaw):
    half_pitch = math.radians(pitch) * 0.5
    half_yaw = math.radians(yaw) * 0.5
    sin_pitch, cos_pitch = math.sin(half_pitch), math.cos(half_pitch)
    sin_yaw, cos_yaw = math.sin(half_yaw), math.cos(half_yaw)
    return normalized_quaternion(
        sin_pitch * cos_yaw,
        cos_pitch * sin_yaw,
        -sin_pitch * sin_yaw,
        cos_pitch * cos_yaw,
    )


camera_quaternion = quaternion_from_euler(17.9, -34.65)
camera_rotation = ", ".join(
    f"{axis}: {format(value, '.17g')}"
    for axis, value in zip(("x", "y", "z", "w"), camera_quaternion)
)

text = BASE.read_text(encoding="utf-8")
text = text.replace(
    "  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}\n"
    "  m_LocalPosition: {x: 0, y: 1, z: -10}",
    f"  m_LocalRotation: {{{camera_rotation}}}\n"
    "  m_LocalPosition: {x: 9, y: 7, z: -13}",
    1,
)
text = text.replace("  m_ClearFlags: 1", "  m_ClearFlags: 2", 1)
text = text.replace(
    "  m_BackGroundColor: {r: 0.19215687, g: 0.3019608, b: 0.4745098, a: 0}",
    "  m_BackGroundColor: {r: 0.08, g: 0.11, b: 0.17, a: 1}",
    1,
)
text = text.replace(
    "  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}",
    "  m_LocalEulerAnglesHint: {x: 17.9, y: -34.65, z: 0}",
    1,
)

next_id = 2000000000
objects = []


def new_id():
    global next_id
    next_id += 1
    return next_id


def raw(value):
    return int(Decimal(str(value)) * ONE)


def vector(x=0, y=0, z=0):
    return f"{{x: {x}, y: {y}, z: {z}}}"


def fixed_vector(x=0, y=0, z=0):
    return f"{{XRaw: {raw(x)}, YRaw: {raw(y)}, ZRaw: {raw(z)}}}"


def create_object(name, parent=None, root_order=-1, position=(0, 0, 0), scale=(1, 1, 1)):
    obj = {
        "id": new_id(),
        "name": name,
        "components": [],
        "blocks": [],
        "children": [],
        "parent": parent,
        "root_order": root_order,
        "position": position,
        "scale": scale,
    }
    if parent is not None:
        parent["children"].append(obj)
    objects.append(obj)
    return obj


def add_component(obj, body):
    component_id = new_id()
    obj["components"].append(component_id)
    obj["blocks"].append(body.replace("{id}", str(component_id)).replace("{go}", str(obj["id"])))
    return component_id


def add_shape(obj, shape, environment):
    add_component(obj, f"""--- !u!114 &{{id}}
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {{go}}}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {SHAPE_GUID}, type: 3}}
  m_Name:
  m_EditorClassIdentifier:
  shape:
    Shapes:
    - {shape}
  isEnvironment: {1 if environment else 0}
""")


def add_motor(obj):
    add_component(obj, f"""--- !u!114 &{{id}}
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {{go}}}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {MOTOR_GUID}, type: 3}}
  m_Name:
  m_EditorClassIdentifier:
  moveForce: 35
  jumpImpulse: 7
  maxHorizontalSpeed: 5
  groundFriction: 25
  ropeRange: 12
  ropeSpeed: 18
  ropeRestLength: 2
  springStrength: 35
  ropeDamping: 4
""")


def box_shape(center, size):
    return f"""Type: 0
      Center: {fixed_vector(*center)}
      Size: {fixed_vector(*size)}
      Axis: {fixed_vector(0, 1, 0)}
      RadiusRaw: 0
      HeightRaw: 0"""


def sphere_shape(center, radius):
    return f"""Type: 1
      Center: {fixed_vector(*center)}
      Size: {fixed_vector(1, 1, 1)}
      Axis: {fixed_vector(0, 1, 0)}
      RadiusRaw: {raw(radius)}
      HeightRaw: 0"""


def capsule_shape(center, radius, height):
    return f"""Type: 2
      Center: {fixed_vector(*center)}
      Size: {fixed_vector(1, 1, 1)}
      Axis: {fixed_vector(0, 1, 0)}
      RadiusRaw: {raw(radius)}
      HeightRaw: {raw(height)}"""


def add_renderer(obj, mesh_id):
    add_component(obj, f"""--- !u!33 &{{id}}
MeshFilter:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {{go}}}}
  m_Mesh: {{fileID: {mesh_id}, guid: 0000000000000000e000000000000000, type: 0}}
""")
    add_component(obj, f"""--- !u!23 &{{id}}
MeshRenderer:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {{go}}}}
  m_Enabled: 1
  m_CastShadows: 1
  m_ReceiveShadows: 1
  m_DynamicOccludee: 1
  m_StaticShadowCaster: 0
  m_MotionVectors: 1
  m_LightProbeUsage: 1
  m_ReflectionProbeUsage: 1
  m_RayTracingMode: 2
  m_RayTraceProcedural: 0
  m_RenderingLayerMask: 1
  m_RendererPriority: 0
  m_Materials:
  - {{fileID: 2100000, guid: {URP_LIT_GUID}, type: 2}}
  m_StaticBatchInfo:
    firstSubMesh: 0
    subMeshCount: 0
  m_StaticBatchRoot: {{fileID: 0}}
  m_ProbeAnchor: {{fileID: 0}}
  m_LightProbeVolumeOverride: {{fileID: 0}}
  m_ScaleInLightmap: 1
  m_ReceiveGI: 1
  m_PreserveUVs: 0
  m_IgnoreNormalsForChartDetection: 0
  m_ImportantGI: 0
  m_StitchLightmapSeams: 1
  m_SelectedEditorRenderState: 3
  m_MinimumChartSize: 4
  m_AutoUVMaxDistance: 0.5
  m_AutoUVMaxAngle: 89
  m_LightmapParameters: {{fileID: 0}}
  m_SortingLayerID: 0
  m_SortingLayer: 0
  m_SortingOrder: 0
  m_AdditionalVertexStreams: {{fileID: 0}}
""")


def add_box_collider(obj):
    add_component(obj, """--- !u!65 &{id}
BoxCollider:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_GameObject: {fileID: {go}}
  m_Material: {fileID: 0}
  m_IncludeLayers:
    serializedVersion: 2
    m_Bits: 0
  m_ExcludeLayers:
    serializedVersion: 2
    m_Bits: 0
  m_IsTrigger: 0
  m_Enabled: 1
  serializedVersion: 3
  m_Size: {x: 1, y: 1, z: 1}
  m_Center: {x: 0, y: 0, z: 0}
""")


def add_sphere_collider(obj):
    add_component(obj, """--- !u!135 &{id}
SphereCollider:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_GameObject: {fileID: {go}}
  m_Material: {fileID: 0}
  m_IncludeLayers:
    serializedVersion: 2
    m_Bits: 0
  m_ExcludeLayers:
    serializedVersion: 2
    m_Bits: 0
  m_IsTrigger: 0
  m_Enabled: 1
  serializedVersion: 3
  m_Radius: 0.5
  m_Center: {x: 0, y: 0, z: 0}
""")


def add_capsule_collider(obj):
    add_component(obj, """--- !u!136 &{id}
CapsuleCollider:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_GameObject: {fileID: {go}}
  m_Material: {fileID: 0}
  m_IncludeLayers:
    serializedVersion: 2
    m_Bits: 0
  m_ExcludeLayers:
    serializedVersion: 2
    m_Bits: 0
  m_IsTrigger: 0
  m_Enabled: 1
  serializedVersion: 2
  m_Radius: 0.5
  m_Height: 2
  m_Direction: 1
  m_Center: {x: 0, y: 0, z: 0}
""")


runner = create_object("Fixed Physics Example", root_order=3)
add_component(runner, f"""--- !u!114 &{{id}}
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {{go}}}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {RUNNER_GUID}, type: 3}}
  m_Name:
  m_EditorClassIdentifier:
  gravity: {fixed_vector(0, '-9.81', 0)}
  lockstepConfiguration: {{fileID: 0}}
  localPlayerId: 0
""")

environment = create_object("Environment", root_order=4)
add_shape(environment, box_shape((0, '-0.5', 0), (12, 1, 12)), True)
ground = create_object("Ground", parent=environment, position=(0, '-0.5', 0), scale=(12, 1, 12))
add_renderer(ground, 10202)
add_box_collider(ground)

bodies = [
    ("Falling Sphere A", (-4, 5, 0), (1.2, 1.2, 1.2), 10207, sphere_shape((-4, 5, 0), '0.6'), "sphere"),
    ("Falling Cube B", (-2, 7, '0.5'), (1.2, 1.2, 1.2), 10202, box_shape((-2, 7, '0.5'), (1.2, 1.2, 1.2)), "box"),
    ("Falling Capsule C", (0, 6, '-0.5'), (1.1, 1.1, 1.1), 10208, capsule_shape((0, 6, '-0.5'), '0.55', '2.2'), "capsule"),
    ("Falling Sphere D", (2, 8, '0.75'), ('0.9', '0.9', '0.9'), 10207, sphere_shape((2, 8, '0.75'), '0.45'), "sphere"),
    ("Falling Cube E", (4, '4.5', '-0.75'), (1, 1, 1), 10202, box_shape((4, '4.5', '-0.75'), (1, 1, 1)), "box"),
]

for root_order, (name, position, scale, mesh, shape, collider) in enumerate(bodies, start=5):
    body = create_object(name, root_order=root_order, position=position, scale=scale)
    add_renderer(body, mesh)
    if collider == "box":
        add_box_collider(body)
    elif collider == "sphere":
        add_sphere_collider(body)
    else:
        add_capsule_collider(body)
    add_shape(body, shape, False)

player = create_object(
    "Player",
    root_order=10,
    position=(-4, 3, 2),
    scale=('0.9', '0.9', '0.9'),
)
add_renderer(player, 10208)
add_capsule_collider(player)
add_shape(player, capsule_shape((-4, 3, 2), '0.45', '1.8'), False)
add_motor(player)

anchor = create_object("Rope Anchor", root_order=11, position=(1, 1, 2))
add_renderer(anchor, 10202)
add_box_collider(anchor)
add_shape(anchor, box_shape((1, 1, 2), (1, 1, 1)), True)

for obj in objects:
    components = "\n".join(f"  - component: {{fileID: {component}}}" for component in obj["components"])
    transform_id = new_id()
    components += f"\n  - component: {{fileID: {transform_id}}}"
    children = "[]" if not obj["children"] else "\n" + "\n".join(
        # Child transforms are emitted immediately after their GameObject; resolved below.
        f"  - {{fileID: CHILD_TRANSFORM_{child['id']}}}" for child in obj["children"]
    )
    text += f"""--- !u!1 &{obj['id']}
GameObject:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  serializedVersion: 6
  m_Component:
{components}
  m_Layer: 0
  m_Name: {obj['name']}
  m_TagString: Untagged
  m_Icon: {{fileID: 0}}
  m_NavMeshLayer: 0
  m_StaticEditorFlags: 0
  m_IsActive: 1
"""
    for block in obj["blocks"]:
        text += block
    parent_id = 0 if obj["parent"] is None else f"PARENT_TRANSFORM_{obj['parent']['id']}"
    text += f"""--- !u!4 &{transform_id}
Transform:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {obj['id']}}}
  m_LocalRotation: {{x: 0, y: 0, z: 0, w: 1}}
  m_LocalPosition: {vector(*obj['position'])}
  m_LocalScale: {vector(*obj['scale'])}
  m_ConstrainProportionsScale: 0
  m_Children: {children}
  m_Father: {{fileID: {parent_id}}}
  m_RootOrder: {obj['root_order']}
  m_LocalEulerAnglesHint: {{x: 0, y: 0, z: 0}}
"""
    text = text.replace(f"CHILD_TRANSFORM_{obj['id']}", str(transform_id))
    obj["transform_id"] = transform_id

for obj in objects:
    text = text.replace(f"PARENT_TRANSFORM_{obj['id']}", str(obj["transform_id"]))

# Validate the actual float32 values Unity will read, before writing any files.
rotations = re.findall(
    r"m_LocalRotation: \{x: ([^,]+), y: ([^,]+), z: ([^,]+), w: ([^}]+)\}",
    text,
)
if not rotations:
    raise ValueError("No scene rotations were found; quaternion validation cannot run.")

worst_quaternion_error = 0.0
for index, rotation in enumerate(rotations, start=1):
    quaternion = [struct.unpack("f", struct.pack("f", float(value)))[0] for value in rotation]
    length = math.sqrt(sum(value * value for value in quaternion))
    error = abs(length - 1.0)
    if not math.isfinite(length) or error > 1e-6:
        raise ValueError(
            f"Scene quaternion {index} is not normalized at Unity float32 precision: "
            f"length={length}, values={quaternion}"
        )
    worst_quaternion_error = max(worst_quaternion_error, error)

OUTPUT.write_text(text, encoding="utf-8")
OUTPUT.with_suffix(".unity.meta").write_text(f"""fileFormatVersion: 2
guid: {SCENE_GUID}
DefaultImporter:
  externalObjects: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
""", encoding="utf-8")
print(f"Generated {OUTPUT} with {len(bodies) + 1} dynamic bodies, a controllable player, a rope anchor, and one environment ground.")
print(f"Quaternion validation passed for {len(rotations)} rotations; worst float32 error: {worst_quaternion_error:.3g}.")
