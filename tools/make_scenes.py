"""Generates the two scenes. Kept in the repo so the dev arena can be regenerated/tweaked."""
import json, uuid, random, copy, sys

random.seed(7)
src = json.load(open(sys.argv[1]))  # sweeper minimal.scene, for lighting/sky/camera blocks
out_dir = sys.argv[2]

def g(): return str(uuid.uuid4())

def reguid(o):
    if isinstance(o, dict):
        if "__guid" in o: o["__guid"] = g()
        for v in o.values(): reguid(v)
    elif isinstance(o, list):
        for v in o: reguid(v)
    return o

def comp(t, **kw):
    d = {"__type": t, "__guid": g()}; d.update(kw); return d

def go(name, pos=(0,0,0), scale=None, tags=None, comps=(), children=(), rot=None):
    d = {"__guid": g(), "Flags": 0, "Name": name, "Position": ",".join(str(round(x,3)) for x in pos), "Enabled": True}
    if rot: d["Rotation"] = rot
    if scale is not None:
        s = scale if isinstance(scale, (list, tuple)) else (scale, scale, scale)
        d["Scale"] = ",".join(str(round(x,3)) for x in s)
    if tags: d["Tags"] = tags
    d["Components"] = list(comps)
    if children: d["Children"] = list(children)
    return d

def renderer(model, tint="1,1,1,1", material=None):
    return comp("Sandbox.ModelRenderer", Model=model, Tint=tint, MaterialOverride=material, RenderType="On",
                BodyGroups=18446744073709551615, CreateAttachments=False, MaterialGroup=None)

sun, sky, probe = [reguid(copy.deepcopy(x)) for x in src["GameObjects"][:3]]
probe["Components"][0]["Bounds"] = {"Mins": "-2500,-2500,-200", "Maxs": "2500,2500,800"}

cam_comp = None
for o in src["GameObjects"]:
    for c in o.get("Children", []):
        for cc in c.get("Components", []):
            if cc["__type"] == "Sandbox.CameraComponent": cam_comp = copy.deepcopy(cc)
cam_comp = reguid(cam_comp)
cam_comp["FieldOfView"] = 90
cam_comp["ZFar"] = 20000
camera = go("Camera", (-600, 0, 300), comps=[cam_comp], rot="0,0.2588,0,0.9659")

def scene(objs, title):
    d = copy.deepcopy({k: v for k, v in src.items() if k != "GameObjects"})
    d["__guid"] = g(); d["Title"] = title; d["GameObjects"] = objs
    return d

# ---------------- Dev arena ----------------
objs = [sun, sky, probe, camera]

floor = go("Floor", scale=(60, 60, 1), comps=[
    renderer("models/dev/plane.vmdl", "0.42,0.45,0.40,1", "materials/default.vmat"),
    comp("Sandbox.PlaneCollider", Scale="100,100", Center="0,0,0", Normal="0,0,1", Static=True, IsTrigger=False),
])
objs.append(floor)

# Walls & cover (static, not disguisable)
static = []
def wall(name, pos, size, tint="0.55,0.55,0.58,1"):
    static.append(go(name, (pos[0], pos[1], pos[2] + size[2] * 25), scale=size, comps=[
        renderer("models/dev/box.vmdl", tint, "materials/default.vmat"),
        comp("Sandbox.BoxCollider", Scale="50,50,50", Center="0,0,0", Static=True, IsTrigger=False),
    ]))

L = 1400
wall("Wall N", (0, L, 0), (56, 1, 6)); wall("Wall S", (0, -L, 0), (56, 1, 6))
wall("Wall E", (L, 0, 0), (1, 56, 6)); wall("Wall W", (-L, 0, 0), (1, 56, 6))
for i in range(14):
    x, y = random.uniform(-1100, 1100), random.uniform(-1100, 1100)
    if abs(x) < 300 and abs(y) < 300: continue
    sx, sy = random.choice([(8, 1), (1, 8), (4, 4), (6, 2)])
    wall(f"Cover {i}", (x, y, 0), (sx, sy, random.choice([2, 3, 4])), "0.62,0.6,0.55,1")
objs.append(go("Level", children=static))

# Disguisable physics props: boxes and spheres in assorted sizes/colours
palette = ["0.8,0.55,0.3,1", "0.35,0.55,0.8,1", "0.85,0.8,0.35,1", "0.4,0.7,0.4,1", "0.7,0.35,0.6,1", "0.9,0.9,0.9,1", "0.3,0.3,0.32,1"]
props = []
for i in range(70):
    # Boxes only: models/dev/box.vmdl is a known 50-unit cube, so a 50-unit BoxCollider matches it
    # exactly. (ModelCollider on the dev models gave no collision.)
    model = "models/dev/box.vmdl"
    s = random.choice([0.25, 0.35, 0.5, 0.6, 0.8, 1.0, 1.3])
    if random.random() < 0.35:
        scale = (s, s * random.choice([0.5, 1.5, 2]), s * random.choice([0.5, 1, 1.5]))
    else:
        scale = (s, s, s)
    x, y = random.uniform(-1250, 1250), random.uniform(-1250, 1250)
    props.append(go(f"Prop {i}", (x, y, 2 + scale[2] * 26), scale=scale, tags="prop", comps=[
        renderer(model, random.choice(palette), "materials/default.vmat"),
        comp("Sandbox.BoxCollider", Scale="50,50,50", Center="0,0,0", Static=False, IsTrigger=False),
        comp("Sandbox.Rigidbody", Gravity=True, MotionEnabled=True, StartAsleep=False, MassOverride=0,
             LinearDamping=0, AngularDamping=0, RigidbodyFlags=0, OverrideMassCenter=False, MassCenterOverride="0,0,0",
             Locking={"X": False, "Y": False, "Z": False, "Pitch": False, "Yaw": False, "Roll": False}),
    ]))
# Physics props must be network objects, otherwise every client simulates its own copy and
# props end up in different places for different players (and the host's disguise check fails).
for p in props:
    p["NetworkMode"] = 1      # NetworkMode.Object
    p["OwnerTransfer"] = 0    # OwnerTransfer.Fixed - host simulates
objs.append(go("Props", children=props))

spawns = []
for i in range(8):
    spawns.append(go(f"Hunter Spawn {i}", (-1150 + (i % 4) * 60, -60 + (i // 4) * 120, 8), tags="hunters",
                     comps=[comp("Sandbox.SpawnPoint", Color="0.59,0.8,1,1", Priority=0)]))
    spawns.append(go(f"Prop Spawn {i}", (1150 - (i % 4) * 60, -60 + (i // 4) * 120, 8), tags="props",
                     comps=[comp("Sandbox.SpawnPoint", Color="1,0.24,0.24,1", Priority=0)],
                     rot="0,0,1,0"))
objs.append(go("Spawn Points", children=spawns))

json.dump(scene(objs, "Prop Hunt - Dev Arena"), open(f"{out_dir}/prophunt_arena.scene", "w"), indent=2)

# ---------------- Map scene ----------------
camera2 = reguid(copy.deepcopy(camera))
map_go = go("Map", comps=[comp("Sandbox.MapInstance", MapName="", UseMapFromLaunch=True, EnableCollision=True, NoOrigin=False)])
json.dump(scene([camera2, map_go], "Prop Hunt - Map"), open(f"{out_dir}/prophunt_map.scene", "w"), indent=2)
print("ok", len(props), "props")
