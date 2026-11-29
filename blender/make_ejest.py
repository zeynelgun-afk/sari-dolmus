"""
Builds the Karsan e-JEST class electric minibus WITH an interior and exports FBX for Unity (Resources/Models/EJest).
Data: Karsan e-JEST catalogue (docs: Zeynel's PDF e-jest-catalog-15-6-26-tr): 5.845 m long, 2.055 m wide,
2.85 m high with the roof A/C, wheelbase 3.75 m, overhangs 1.20 (front) / 0.895 (rear), 215/75 R16C tyres,
low floor (270 mm), raised rear platform over the axle, panoramic raked windscreen, blue body with grey skirts
and roof, black window band. No maker badges or logos.

    blender --background --factory-startup --python-exit-code 1 --python blender/make_ejest.py -- --out unity/SariDolmus/Assets/Resources/Models/EJest.fbx

Same contract as make_dolmus.py (JS space: x = vehicle LEFT, y up, z forward; Unity x = -JS x) and the same
helpers, which are loaded from make_dolmus.py itself (its args / materials / helpers / shell sections and the dial,
knob and button functions) so the two vans stay consistent. Unity positions that depend on this body are in
VehicleSpec.EJest (windscreen line, indicator lamps, headlights, door, route board, collision box): keep them in step.
Objects: Body, Door (sliding, curb side), SteeringWheel, Wheel_FL/FR/RL/RR, Needle_Speed, Needle_Rpm;
empties Seat_00..Seat_13, Seat_Driver, Eye_Driver, Eye_Passenger.
"""
import math
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
_src = open(os.path.join(HERE, "make_dolmus.py"), encoding="utf-8").read()
# args + materials + helpers + shell (profile_points / offset_polygon / shell / cut): everything before the windows
exec(compile(_src[:_src.index("# window openings (JS space)")], "make_dolmus_helpers", "exec"))
for _fn in ("dial", "dash_knob", "dash_button", "frame"):
    _m = re.search(r"^def " + _fn + r"\(.*?(?=^\S)", _src, re.S | re.M)
    exec(compile(_m.group(0), "make_dolmus_" + _fn, "exec"))

OUT = os.path.abspath(arg("--out", os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models/EJest.fbx")))
BLEND = arg("--blend")

# ---------------------------------------------------------------- materials (e-JEST look)
M.update({
    "paint": mat("Paint", 0x2F6FC4, 0.25, 0.05, coat=1.0),            # Unity repaints it (VehicleSpec.FactoryPaint)
    "skirt": mat("TrimGrey", 0xB4B9BF, 0.45, 0.1),                     # bumpers, skirts, roof
    "dashdark": mat("DashDark", 0x2A2C30, 0.6),
    "seatblue": mat("SeatBlue", 0x2E6FC9, 0.6),
    "seatback": mat("SeatShell", 0x1F4F95, 0.4),
    "pole": mat("PoleYellow", 0xE8B416, 0.35, 0.3),
    "polegrey": mat("PoleGrey", 0x9EA4AA, 0.3, 0.7),
    "stepedge": mat("StepYellow", 0xF2C21A, 0.5),
    "floor": mat("FloorRubber", 0x3A3F46, 0.95),
    "screen": mat("Gauges", 0x0C1218, 0.15, emit=0x6FB6FF, emit_strength=0.25),   # Unity: "Gauges" glows
    "drl": mat("WhiteLight", 0xF2F2F2, 0.1, emit=0xFFFFFF, emit_strength=0.4),
})

# ---------------------------------------------------------------- body
HALF_W = 1.0275                       # 2.055 m over the body (catalogue; shell() reads this global)
FA, RA, WR = 1.725, -2.025, 0.365     # front / rear axle z, wheel radius (215/75 R16)
ZF, ZR = 2.925, -2.92                 # bumper faces
ROOF = 2.62
WS_Y0, WS_Y1, WS_LEAN = 1.30, 2.42, math.radians(17.5)
def ws_outer_z(y):
    return 2.862 - (y - WS_Y0) * math.tan(WS_LEAN)

def outline():
    """Final side outline (z forward, y up) before the 0.1 m bevel growth; shell() grows profile_points() by 0.1."""
    pts = []
    def arc(cz, cy, r, a0, a1, n=18):
        for i in range(n + 1):
            a = a0 + (a1 - a0) * i / n
            pts.append((cz + r * math.cos(a), cy + r * math.sin(a)))
    def quad(p0, c, p1, n=8):
        for i in range(1, n + 1):
            t = i / n
            pts.append(((1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * c[0] + t * t * p1[0],
                        (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * c[1] + t * t * p1[1]))
    # sill line above the wheel centre: with it below (0.30) the arches became >180° arcs and the shrunk profile
    # folded into itself, which made every EXACT boolean wipe the shell; the grey skirts dress the lower edge
    BOT, AR = 0.40, 0.48
    A = math.asin((BOT - WR) / AR)                      # arch meets the sill line
    pts.append((ZR, BOT))                               # sharp rear-bottom corner: a small rounded one looped when shrunk
    pts.append((RA - AR * math.cos(A), BOT)); arc(RA, WR, AR, math.pi - A, A)
    pts.append((FA - AR * math.cos(A), BOT)); arc(FA, WR, AR, math.pi - A, A)
    pts.append((ZF - 0.2, BOT)); quad((ZF - 0.2, BOT), (ZF, BOT), (ZF + 0.005, BOT + 0.2))
    pts.append((ZF + 0.01, 0.95)); quad((ZF + 0.01, 0.95), (ZF + 0.005, 1.15), (ws_outer_z(WS_Y0) + 0.01, WS_Y0))
    pts.append((ws_outer_z(WS_Y1), WS_Y1)); quad((ws_outer_z(WS_Y1), WS_Y1), (ws_outer_z(WS_Y1) - 0.08, ROOF), (ws_outer_z(WS_Y1) - 0.4, ROOF))
    pts.append((ZR + 0.2, ROOF)); quad((ZR + 0.2, ROOF), (ZR, ROOF), (ZR, ROOF - 0.2))
    pts.append((ZR, BOT + 0.15))
    out = []
    for p in pts:
        if not out or abs(out[-1][0] - p[0]) > 1e-4 or abs(out[-1][1] - p[1]) > 1e-4:
            out.append(p)
    if abs(out[0][0] - out[-1][0]) < 1e-4 and abs(out[0][1] - out[-1][1]) < 1e-4:
        out.pop()
    return out

def profile_points():                 # read by shell()
    return offset_polygon(outline(), -0.1)

body = shell()

# window and door openings
n_ws = WS_LEAN
WS_UP = (0, math.cos(n_ws), -math.sin(n_ws))
WS_N = (0, math.sin(n_ws), math.cos(n_ws))
WS_MID = ((ws_outer_z(WS_Y0) + ws_outer_z(WS_Y1)) / 2, (WS_Y0 + WS_Y1) / 2)
WS_C = (0, WS_MID[1] - 0.025 * WS_N[1], WS_MID[0] - 0.025 * WS_N[2])
WS_LEN = (WS_Y1 - WS_Y0) / math.cos(n_ws)
WIN_Y, WIN_H = 1.76, 1.06                      # side window band 1.23 .. 2.29
SIDE_WINS = {                                  # side -> (z centre, length); curb side (-1) leaves the door free
    1: [(-2.25, 1.0), (-1.05, 1.12), (0.18, 1.12)],
    -1: [(-2.25, 1.0), (0.55, 1.0)],
}
DOOR = (-0.76, 1.36, 1.32, 1.98)               # z centre, length, y centre, height (curb side, JS -x)
FRONT_WIN = [(1.20, 1.23), (ws_outer_z(1.23) - 0.13, 1.23), (ws_outer_z(2.29) - 0.13, 2.29), (1.20, 2.29)]

def cutters():
    cs = [obox("CutWS", WS_C, (1.86, WS_LEN, 0.5), M["black"], ay=WS_UP),
          box("CutRear", (1.62, 0.86, 0.5), (0, 1.88, ZR), M["black"])]
    for s, wins in SIDE_WINS.items():
        for z, L in wins:
            cs.append(box("CutSide", (0.4, WIN_H, L), (s * HALF_W, WIN_Y, z), M["black"]))
        cs.append(prism("CutFront", s * HALF_W, 0.24, FRONT_WIN, M["black"]))
    # the door cut runs out under the sill: stopping 2 cm above the body's lower edge made the EXACT boolean
    # collapse the whole shell
    cs.append(box("CutDoor", (0.4, DOOR[2] + DOOR[3] / 2 - 0.15, DOOR[1]), (-HALF_W, (DOOR[2] + DOOR[3] / 2 + 0.15) / 2, DOOR[0]), M["black"]))
    return cs

# black window band (the e-JEST's glazing reads as one dark strip with black pillars), cut like the body
bands = []
for s in (-1, 1):
    bands.append(box("WindowBand", (0.012, WIN_H + 0.1, 5.2), (s * (HALF_W + 0.004), WIN_Y, -0.25), M["black"]))
cut(body, cutters())
for b in bands:
    cut(b, cutters())

parts = [body] + bands
parts.append(obox("WSGlass", WS_C, (1.88, WS_LEN + 0.02, 0.012), M["glass"], ay=WS_UP))
parts.append(box("RearGlass", (1.64, 0.88, 0.012), (0, 1.88, ZR + WALL / 2), M["glass"]))
for s, wins in SIDE_WINS.items():
    for z, L in wins:
        parts.append(box("SideGlass", (0.012, WIN_H + 0.02, L + 0.02), (s * (HALF_W - WALL / 2), WIN_Y, z), M["glass"]))
    parts.append(prism("FrontSideGlass", s * (HALF_W - WALL / 2), 0.012, FRONT_WIN, M["glass"]))

# ---------------------------------------------------------------- exterior details
# grey skirts and bumpers, grey roof cap with the A/C pod (2.85 m overall)
for s in (-1, 1):
    parts.append(box("SkirtRear", (0.03, 0.42, 0.72), (s * (HALF_W + 0.006), 0.55, -2.55), M["skirt"], bevel=0.01))
    parts.append(box("SkirtMid", (0.03, 0.32, 2.06), (s * (HALF_W + 0.006), 0.50, -0.3 if s > 0 else 0.45), M["skirt"], bevel=0.01))
parts.append(box("FrontBumper", (2.04, 0.56, 0.16), (0, 0.60, ZF - 0.03), M["skirt"], bevel=0.05))
parts.append(box("RearBumper", (2.04, 0.40, 0.14), (0, 0.52, ZR + 0.02), M["skirt"], bevel=0.04))
parts.append(box("RoofCap", (1.9, 0.03, 5.3), (0, ROOF + 0.012, -0.25), M["skirt"], bevel=0.01))
parts.append(box("AC", (1.34, 0.21, 1.5), (0, ROOF + 0.13, -0.35), M["skirt"], bevel=0.07))
for fx in (-0.3, 0.3):
    parts.append(tube("Fan", (fx, ROOF + 0.245, -0.35), (0, 1, 0), 0.24, 0.02, M["black"], segs=28))
# front: black grille band, headlamp housings with lamps and an LED daytime strip, fog lamps, plate
parts.append(box("Grille", (1.30, 0.20, 0.03), (0, 1.07, ZF + 0.012), M["black"], bevel=0.01))
for k in range(4):
    parts.append(box("GrilleSlat", (1.24, 0.012, 0.01), (0, 1.0 + k * 0.045, ZF + 0.03), M["polegrey"]))
for s in (-1, 1):
    parts.append(obox("HeadHousing", (s * 0.72, 1.03, ZF + 0.0), (0.40, 0.17, 0.05), M["black"], bevel=0.02))
    for dx in (-0.08, 0.08):
        parts.append(tube("HeadLamp", (s * 0.72 + dx, 1.03, ZF + 0.028), (0, 0, 1), 0.045, 0.012, M["head"], segs=20))
    for k in range(7):
        parts.append(box("DRL", (0.025, 0.018, 0.008), (s * (0.56 + k * 0.045), 0.905, ZF + 0.02), M["drl"]))
    parts.append(tube("FogLamp", (s * 0.66, 0.50, ZF + 0.06), (0, 0, 1), 0.05, 0.02, M["head"], segs=18))
    parts.append(box("Marker", (0.05, 0.05, 0.1), (s * HALF_W, 0.80, 2.35), M["amber"], bevel=0.01))
    # rear: tall tail-light clusters (red), the indicator sits in their upper part (TurnSignals adds the lamp)
    parts.append(box("TailLight", (0.14, 0.42, 0.04), (s * 0.86, 0.88, ZR - 0.01), M["tail"], bevel=0.015))
    parts.append(box("Indicator", (0.14, 0.17, 0.04), (s * 0.86, 1.18, ZR - 0.01), M["amber"], bevel=0.015))
    # bus mirrors on arms off the A-pillar
    parts.append(tube("MirrorArm", (s * 1.12, 2.15, 2.55), (s, 0.4, 0.6), 0.012, 0.36, M["black"]))
    parts.append(box("Mirror", (0.06, 0.34, 0.2), (s * 1.27, 1.95, 2.66), M["black"], bevel=0.02))
parts.append(box("Plate", (0.52, 0.12, 0.01), (0, 0.66, ZF + 0.055), M["plate"]))
parts.append(box("PlateRear", (0.52, 0.12, 0.01), (0, 0.62, ZR - 0.06), M["plate"]))
parts.append(box("RearFog", (0.10, 0.05, 0.02), (0.45, 0.42, ZR - 0.06), M["tail"]))
for x in (-0.3, 0, 0.3):
    parts.append(box("RoofMarker", (0.1, 0.035, 0.04), (x, ROOF - 0.02, ws_outer_z(2.55) - 0.12), M["amber"], bevel=0.01))

# ---------------------------------------------------------------- interior
FLOOR_Y = 0.42                                   # low floor, just above the shell's bottom panel (0.35–0.40)
PLAT_Y, PLAT_Z = 0.78, -1.60                     # raised rear platform over the rear axle
parts.append(box("Floor", (1.95, 0.05, PLAT_Z - (-0.0) + 4.3), (0, FLOOR_Y - 0.025, (PLAT_Z + 2.70) / 2), M["floor"]))
parts.append(box("Platform", (1.95, PLAT_Y - FLOOR_Y, -PLAT_Z + ZR + 0.06), (0, (PLAT_Y + FLOOR_Y) / 2 - 0.02, (PLAT_Z + ZR + 0.06) / 2), M["floor"]))
parts.append(box("Step", (1.2, (PLAT_Y - FLOOR_Y) / 2, 0.3), (0, FLOOR_Y + (PLAT_Y - FLOOR_Y) / 4, PLAT_Z + 0.15), M["floor"]))
parts.append(box("StepEdge", (1.2, 0.012, 0.04), (0, FLOOR_Y + (PLAT_Y - FLOOR_Y) / 2 + 0.004, PLAT_Z + 0.28), M["stepedge"]))
parts.append(box("PlatEdge", (1.95, 0.012, 0.04), (0, PLAT_Y + 0.004, PLAT_Z - 0.02), M["stepedge"]))
for s in (-1, 1):                                # front wheel arches inside
    parts.append(box("FrontArchHump", (0.32, 0.5, 1.0), (s * 0.84, FLOOR_Y + 0.25, FA), M["inner"], bevel=0.05))
parts.append(box("Headliner", (1.92, 0.02, 5.2), (0, ROOF - 0.07, -0.3), M["ceiling"]))
for s in (-1, 1):
    parts.append(box("LightStrip", (0.08, 0.015, 4.8), (s * 0.5, ROOF - 0.085, -0.3), M["ilight"]))
    parts.append(tube("GrabRail", (s * 0.66, 2.30, -0.6), (0, 0, 1), 0.017, 4.2, M["pole"]))
    for z in (-2.4, -0.9, 0.8):
        parts.append(tube("RailPost", (s * 0.66, 2.44, z), (0, 1, 0), 0.012, 0.26, M["pole"]))
for z in (DOOR[0] - DOOR[1] / 2 - 0.06, DOOR[0] + DOOR[1] / 2 + 0.06):      # vertical poles at the door
    parts.append(tube("DoorPole", (-0.78, (FLOOR_Y + 2.5) / 2, z), (0, 1, 0), 0.018, 2.5 - FLOOR_Y, M["pole"]))
parts.append(tube("CentrePole", (0.0, (PLAT_Y + 2.5) / 2, PLAT_Z - 0.05), (0, 1, 0), 0.018, 2.5 - PLAT_Y, M["pole"]))
parts.append(box("RearWall", (1.95, 1.0, 0.02), (0, PLAT_Y + 0.4, ZR + 0.08), M["inner"]))
# driver's half cabin: a low partition behind the driver seat
parts.append(box("CabPartition", (0.06, 0.9, 0.7), (0.15, FLOOR_Y + 0.7, 1.05), M["inner"], bevel=0.01))
parts.append(box("CabPartitionGlass", (0.012, 0.6, 0.66), (0.15, FLOOR_Y + 1.45, 1.05), M["glass"]))

# ---- cockpit: dark dash, digital cluster with two virtual round dials behind the wheel, big touch screen on the
# driver's right above a switch panel with the R-N-D drive selector (no gear lever on the e-JEST)
DASH_Z = 2.25                                     # dash rear face
parts.append(box("Dash", (1.95, 0.40, 0.62), (0, 1.12, DASH_Z + 0.31), M["dashdark"], bevel=0.04))
parts.append(obox("DashTop", (0, 1.335, DASH_Z + 0.32), (1.95, 0.03, 0.66), M["dashdark"], ay=(0, 1, 0.12), bevel=0.01))
parts.append(box("Toeboard", (1.9, 0.35, 0.05), (0, FLOOR_Y + 0.17, DASH_Z + 0.5), M["floor"]))
movers = []
CL_N = Vector((0, 0.423, -0.906)).normalized()   # same column axis as the J10 (Unity BusModel.DialAxis)
CL_UP = Vector((0, 0.906, 0.423)).normalized()
CL_RIGHT = Vector((-1, 0, 0))
CL_C = Vector((0.5, 1.37, DASH_Z - 0.05))
parts.append(obox("ClusterScreen", tuple(CL_C), (0.50, 0.19, 0.02), M["screen"], ay=tuple(CL_UP)))
parts.append(obox("ClusterHood", (0.5, 1.49, DASH_Z - 0.02), (0.58, 0.025, 0.12), M["dashdark"], bevel=0.008))
dial("Speed", -0.11, 11, labels=("0", "20", "40", "60", "80", "100"), unit="km/h", lcd="EV")   # VehicleSpec: 100 km/h
dial("Rpm", 0.11, 9, red_from=8, labels=("0", "2", "4", "6", "8"), unit="x1000", lcd="D")      # motor rpm, 8000
SHROUD = CL_C + CL_N * 0.06 - CL_UP * 0.09
parts.append(obox("ColumnShroud", tuple(SHROUD), (0.11, 0.07, 0.05), M["black"], ay=tuple(CL_UP), bevel=0.012))
for s in (-1, 1):
    sd = Vector((s, -0.1, -0.05)).normalized()
    base = SHROUD + Vector((s * 0.055, 0, 0))
    parts.append(tube("Stalk", tuple(base + sd * 0.085), tuple(sd), 0.007, 0.17, M["black"], segs=10))
# touch screen (tilted to the driver) with a clock/temperature line, and the switch panel below it
SCR_C = (0.0, 1.42, DASH_Z - 0.05)
parts.append(obox("TouchBezel", SCR_C, (0.36, 0.24, 0.03), M["black"], ay=(0, 1, -0.25), bevel=0.01))
parts.append(obox("TouchScreen", (SCR_C[0], SCR_C[1], SCR_C[2] - 0.016), (0.32, 0.2, 0.004), M["screen"], ay=(0, 1, -0.25)))
parts.append(text("TouchClock", "13:45   22 C", (SCR_C[0], SCR_C[1] + 0.06, SCR_C[2] - 0.033), DASH_R, (0, 1, -0.25), 0.016, M["dtext"]))
parts.append(text("TouchLine", "ITIMAT 4  >  HUZUREVI", (SCR_C[0], SCR_C[1] - 0.02, SCR_C[2] - 0.022), DASH_R, (0, 1, -0.25), 0.012, M["dtext"]))
PZ = DASH_Z - 0.003
parts.append(box("SwitchPanel", (0.34, 0.2, 0.006), (0.0, 1.17, PZ), M["black"], bevel=0.004))
dash_knob("DriveSelector", 0.10, 1.215, PZ - 0.003, 0.026, 0.02, ridges=18)
for k, lab in enumerate(("R", "N", "D")):
    parts.append(dash_text("DriveLabel", lab, 0.10 + (k - 1) * 0.035, 1.255, PZ - 0.004, 0.012, M["label"]))
for k in range(6):
    dash_button("PanelButton", -0.02 - (k % 3) * 0.045, 1.215 - (k // 3) * 0.035, PZ - 0.003, 0.036, 0.026)
parts.append(box("HazardHousing", (0.03, 0.03, 0.006), (0.10, 1.12, PZ - 0.005), M["black"], bevel=0.003))
parts.append(box("Hazard", (0.022, 0.022, 0.008), (0.10, 1.12, PZ - 0.009), M["lampr"], bevel=0.003))
parts.append(box("RadioLCD", (0.12, 0.022, 0.002), (-0.06, 1.12, PZ - 0.004), M["lcd"]))
parts.append(dash_text("RadioStation", "FM 98.4", -0.06, 1.12, PZ - 0.006, 0.011, M["dtext"]))
for s in (-1, 1):
    parts.append(tube("Vent", (s * 0.82, 1.22, DASH_Z - 0.01), (0, 0, 1), 0.045, 0.02, M["black"], segs=24))
# passenger side of the dash: a flat shelf with the ticket box, a small fan aimed at the driver is not fitted
parts.append(box("TicketBox", (0.22, 0.1, 0.16), (-0.55, 1.40, DASH_Z + 0.12), M["black"], bevel=0.01))
parts.append(obox("RearViewMirror", (0, 2.40, ws_outer_z(2.4) - 0.2), (0.3, 0.08, 0.02), M["black"], bevel=0.01))
for s in (-1, 1):
    parts.append(obox("Visor", (s * 0.5, 2.48, ws_outer_z(2.48) - 0.25), (0.62, 0.02, 0.22), M["ceiling"], ay=(0, 1, 0.6)))
parts.append(tube("Column", (0.5, 1.16, DASH_Z - 0.18), (0, -0.42, 0.9), 0.04, 0.34, M["black"]))
# pedals (accelerator + brake)
parts.append(obox("BrakePedal", (0.42, FLOOR_Y + 0.25, DASH_Z + 0.1), (0.1, 0.12, 0.02), M["floor"], ay=(0, 1, 0.4), bevel=0.005))
parts.append(obox("GasPedal", (0.62, FLOOR_Y + 0.17, DASH_Z + 0.18), (0.07, 0.18, 0.015), M["floor"], ay=(0, 1, 0.6), bevel=0.004))

# ---- seats: blue upholstered seats on grey frames; driver seat on a pedestal
seats = []
def seat_at(name, x, z, w, floor_y, blue=True):
    h = floor_y + 0.45
    parts.append(box(name + "_Cushion", (w, 0.11, 0.46), (x, h - 0.055, z), M["seatblue"], bevel=0.04))
    parts.append(obox(name + "_Back", (x, h + 0.33, z - 0.25), (w, 0.62, 0.08), M["seatblue"], ay=(0, 1, -0.15), bevel=0.035))
    parts.append(obox(name + "_Shell", (x, h + 0.31, z - 0.30), (w * 0.96, 0.6, 0.03), M["seatback"], ay=(0, 1, -0.15), bevel=0.012))
    parts.append(tube(name + "_Leg", (x, (floor_y + h - 0.11) / 2, z), (0, 1, 0), 0.025, h - 0.11 - floor_y, M["steel"]))
    parts.append(tube(name + "_Grip", (x, h + 0.64, z - 0.31), (1, 0, 0), 0.015, w * 0.6, M["polegrey"]))
    return h

DRIVER_Z = 1.55
dh = seat_at("Driver", 0.5, DRIVER_Z, 0.52, FLOOR_Y + 0.12)
parts.append(box("DriverPedestal", (0.5, 0.12, 0.5), (0.5, FLOOR_Y + 0.06, DRIVER_Z), M["floor"]))
rows = [(0.95, [-0.62, -0.17], FLOOR_Y), (0.20, [0.62, 0.17], FLOOR_Y), (-0.60, [0.62, 0.17], FLOOR_Y),
        (-2.00, [0.64, 0.21, -0.21, -0.64], PLAT_Y), (-2.58, [0.64, 0.21, -0.21, -0.64], PLAT_Y)]
for z, xs, fy in rows:
    for x in xs:
        nm = "Seat_%02d" % len(seats)
        h = seat_at(nm, x, z, 0.42, fy)
        seats.append((nm, (x, h, z)))
assert len(seats) == 14, len(seats)

body = join("Body", parts)

# steering wheel: black rim, two side spokes + lower spoke in satin grey (the e-JEST's flat, modern wheel)
SW_C = (0.5, 1.24, DASH_Z - 0.27)
SW_AX = Vector((0, 0.42, -0.9)).normalized()
def spoke_dir(s):
    return (Vector((s, 0, 0)) * math.cos(math.radians(15)) - CL_UP * math.sin(math.radians(15))).normalized()
sw = [torus("SWRing", SW_C, SW_AX, 0.19, 0.019, M["black"], seg=40, ring=10),
      tube("SWHub", SW_C, SW_AX, 0.065, 0.05, M["black"]),
      tube("SWBadge", tuple(Vector(SW_C) + SW_AX * 0.026), SW_AX, 0.025, 0.003, M["polegrey"]),
      *[obox("SWSpoke", tuple(Vector(SW_C) + spoke_dir(s) * 0.11), (0.17, 0.035, 0.02), M["polegrey"], ax=tuple(spoke_dir(s)), ay=tuple(SW_AX.cross(spoke_dir(s)))) for s in (-1, 1)],
      obox("SWSpoke2", (0.5, SW_C[1] - 0.1 * 0.9, SW_C[2] - 0.1 * 0.42), (0.05, 0.14, 0.02), M["polegrey"], ax=(1, 0, 0), ay=tuple(SW_AX.cross(Vector((1, 0, 0)))))]
steering = join("SteeringWheel", sw)
set_origin(steering, SW_C)

# sliding passenger door (curb side): black frame, two tall glass leaves with a centre stile
dz, dl, dy, dh_ = DOOR
door_frame = box("DoorFrame", (0.045, dh_ + 0.03, dl + 0.02), (-HALF_W + 0.02, dy, dz), M["black"], bevel=0.01)
cut(door_frame, [box("CutDoorWinA", (0.3, dh_ - 0.22, dl / 2 - 0.1), (-HALF_W, dy + 0.05, dz - dl / 4), M["black"]),
                 box("CutDoorWinB", (0.3, dh_ - 0.22, dl / 2 - 0.1), (-HALF_W, dy + 0.05, dz + dl / 4), M["black"])])
door = join("Door", [
    door_frame,
    box("DoorGlass", (0.012, dh_ - 0.2, dl - 0.06), (-HALF_W + 0.02, dy + 0.05, dz), M["glass"]),
    box("DoorKick", (0.05, 0.2, dl), (-HALF_W + 0.02, FLOOR_Y + 0.08, dz), M["skirt"]),
    tube("DoorHandle", (-HALF_W - 0.03, 1.2, dz), (0, 1, 0), 0.012, 0.5, M["polegrey"]),
])

def wheel(name, x, z):
    c = (x, WR, z)
    w = join(name, [torus(name, c, (1, 0, 0), 0.255, 0.11, M["tyre"], seg=40, ring=16, squash=0.85),
                    tube(name + "_Rim", c, (1, 0, 0), 0.2, 0.19, M["rim"], segs=28),
                    tube(name + "_Hub", c, (1, 0, 0), 0.07, 0.21, M["chrome"])])
    set_origin(w, c)
    return w

TR = 0.87
wheels = [wheel("Wheel_FL", TR, FA), wheel("Wheel_FR", -TR, FA), wheel("Wheel_RL", TR, RA), wheel("Wheel_RR", -TR, RA)]

root = bpy.data.objects.new("EJest", None)
scene.collection.objects.link(root)
for o in [body, door, steering] + wheels + movers:
    o.parent = root
for nm, (x, h, z) in seats:
    empty(nm, (x, h, z), root)
empty("Seat_Driver", (0.5, dh, DRIVER_Z), root)
empty("Eye_Driver", (0.5, dh + 0.86, DRIVER_Z - 0.08), root)
empty("Eye_Passenger", (-0.21, PLAT_Y + 0.45 + 0.74, -2.58), root)

os.makedirs(os.path.dirname(OUT), exist_ok=True)
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=False, object_types={"MESH", "EMPTY"}, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
                         use_mesh_modifiers=True, mesh_smooth_type="FACE", add_leaf_bones=False, path_mode="AUTO")
print("[make_ejest] exported", OUT)
if BLEND:
    os.makedirs(os.path.dirname(os.path.abspath(BLEND)), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(BLEND))
    print("[make_ejest] saved", BLEND)
