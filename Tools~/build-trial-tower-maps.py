"""Author grid and placement data, with an aligned 55-degree art layout preview."""
import argparse
import heapq
import json
import math
from pathlib import Path
import random

ROOT = Path(__file__).resolve().parents[1]
MAPS = ROOT / "Assets/GameAssets/TowerDefense/Maps"
ART_SOURCE = Path(__file__).with_name("TrialMapArt")
OUTPUT = ROOT / "Artifacts/TowerDefenseMaps/TrialMaps"
WIDTH, HEIGHT, CELL = 44, 30, 500
ORIGIN = -11000, -7500
SCALE = 0.063
PITCH = math.sin(math.radians(55))
IMAGE_WIDTH, IMAGE_HEIGHT = 1536, 960
RADIUS = 1000
NEIGHBORS = ((1, 0), (-1, 0), (0, 1), (0, -1))

LAYOUTS = [
    dict(id=9, key="Mossford", name="苔溪渡口", target="渡口营地", goal=(38, 20),
         routes=[[(15, 26), (23, 26), (23, 22), (34, 22), (34, 20), (38, 20)],
                 [(4, 4), (10, 4), (10, 7), (23, 7), (23, 13), (34, 13), (34, 20), (38, 20)]],
         terrain=[("~", 29, 24, 34, 29), ("~", 30, 20, 31, 23), ("~", 25, 17, 30, 19),
                  ("~", 21, 15, 28, 16), ("~", 17, 11, 21, 14), ("~", 15, 10, 18, 10), ("~", 15, 7, 16, 9),
                  ("~", 15, 5, 16, 6), ("~", 11, 4, 16, 4), ("~", 9, 0, 13, 3),
                  ("^", 3, 16, 10, 23), ("^", 6, 14, 12, 20), ("*", 13, 18, 18, 21),
                  ("*", 18, 23, 20, 24), ("*", 36, 24, 41, 27), ("~", 27, 5, 35, 8),
                  ("~", 31, 4, 38, 6), ("^", 37, 10, 41, 14), ("*", 27, 10, 30, 11)],
         bridges=[(30, 31, 22), (15, 16, 7)], pads=[(16, 24), (24, 27), (25, 24), (23, 20), (41, 22),
             (6, 6), (8, 9), (12, 9), (22, 5), (25, 11), (30, 15), (32, 16), (36, 16), (40, 16)],
         waves=[[(1, 1, 8, 0, 32)], [(2, 2, 9, 0, 29)], [(1, 3, 7, 0, 24), (2, 2, 11, 64, 24)],
                [(2, 4, 2, 0, 24), (1, 2, 12, 52, 24)], [(1, 1, 18, 0, 24), (2, 1, 18, 15, 24)],
                [(1, 4, 4, 0, 24), (2, 4, 4, 12, 24), (2, 2, 15, 120, 24)]]),
    dict(id=10, key="RedstoneQuarry", name="赤岩采场", target="采场工棚", goal=(38, 16),
         routes=[[(4, 27), (20, 27), (20, 23), (32, 23), (32, 19), (35, 19), (35, 16), (38, 16)],
                 [(2, 17), (2, 7), (7, 7), (7, 3), (24, 3), (24, 9), (30, 9), (30, 12), (35, 12), (35, 16), (38, 16)]],
         terrain=[("^", 10, 12, 26, 21), ("^", 14, 9, 21, 21), ("^", 5, 19, 15, 24), ("^", 7, 23, 12, 25),
                  ("^", 24, 13, 29, 17), ("^", 10, 5, 16, 7), ("*", 4, 12, 6, 17), ("*", 18, 5, 21, 6),
                  ("~", 32, 3, 37, 8), ("~", 31, 5, 33, 7), ("*", 25, 26, 30, 27),
                  ("*", 36, 23, 41, 25), ("*", 39, 21, 42, 23), ("^", 30, 14, 32, 16),
                  ("^", 5, 25, 6, 25), ("^", 4, 24, 4, 24), ("^", 4, 21, 4, 22),
                  ("^", 5, 18, 6, 18), ("^", 8, 18, 8, 18), ("^", 9, 17, 9, 18),
                  ("^", 9, 14, 9, 14), ("^", 9, 12, 9, 12), ("^", 11, 11, 13, 11),
                  ("^", 13, 10, 13, 10), ("^", 22, 11, 23, 11), ("^", 27, 12, 28, 12),
                  ("^", 33, 14, 33, 14), ("^", 27, 18, 29, 18), ("^", 30, 17, 32, 17),
                  ("^", 10, 8, 18, 8), ("^", 9, 6, 9, 6), ("^", 10, 4, 10, 4), ("*", 18, 7, 18, 7)],
         pads=[(2, 25), (17, 25), (18, 24), (23, 25), (30, 21), (30, 20), (4, 9), (8, 9), (8, 8),
             (26, 2), (27, 7), (26, 7), (32, 10), (34, 21), (36, 11), (37, 20)],
         waves=[[(1, 1, 9, 0, 30)], [(2, 1, 11, 0, 30)], [(1, 3, 9, 0, 24), (2, 2, 9, 75, 24)],
                [(2, 4, 2, 0, 24), (1, 2, 12, 100, 24)], [(1, 2, 16, 0, 24), (2, 1, 20, 45, 24)],
                [(1, 4, 4, 0, 24), (2, 4, 4, 20, 24), (1, 2, 20, 150, 24)]]),
]


def world(cell):
    return tuple(base + (index * CELL) + CELL // 2 for base, index in zip(ORIGIN, cell))


def fill(grid, tile, left, bottom, right, top):
    for y in range(bottom, top + 1):
        for x in range(left, right + 1):
            grid[y][x] = tile


def layout(spec):
    roads = set()
    for route in spec["routes"]:
        for (ax, ay), (bx, by) in zip(route, route[1:]):
            assert ax == bx or ay == by
            roads.update((x, y) for x in range(min(ax, bx), max(ax, bx) + 1) for y in range(min(ay, by), max(ay, by) + 1))
    grid = [["#" if x in (0, WIDTH - 1) or y in (0, HEIGHT - 1) else "g" for x in range(WIDTH)] for y in range(HEIGHT)]
    for terrain in spec["terrain"]:
        fill(grid, *terrain)
    starts = {route[0] for route in spec["routes"]}
    for x, y in roads:
        if grid[y][x] != "g":
            assert (grid[y][x] == "~" and (x, y) in bridge_cells(spec)) or ((x, y) in starts and grid[y][x] == "#")
        grid[y][x] = "."
    for route in spec["routes"]:
        x, y = route[0]
        grid[y][x] = "S"
    gx, gy = spec["goal"]
    fill(grid, "B", gx - 1, gy - 1, gx + 1, gy + 1)
    return grid, roads


def bridge_cells(spec):
    return {(x, y) for left, right, y in spec.get("bridges", ()) for x in range(left, right + 1)}


def verify_river(spec, grid):
    bridges = bridge_cells(spec)
    if not bridges:
        return
    water = {(x, y) for y, row in enumerate(grid) for x, tile in enumerate(row) if tile == "~"}
    channel = water | bridges
    north = {p for p in water if p[1] == HEIGHT - 1}
    south = {p for p in water if p[1] == 0}
    assert north and south, "The river must open at both map edges"
    visited = set(north)
    pending = list(north)
    while pending:
        x, y = pending.pop()
        for dx, dy in NEIGHBORS:
            cell = x + dx, y + dy
            if cell in channel and cell not in visited:
                visited.add(cell)
                pending.append(cell)
    assert (south | bridges) <= visited, "A river outlet or bridge is disconnected"
    for left, right, y in spec["bridges"]:
        for bank_row in (y - 1, y + 1):
            assert all((x, bank_row) in water for x in range(left, right + 1))
            assert all((x, bank_row) not in water for x in (left - 1, right + 1))
    print(f'{spec["key"]}: continuous river, {len(north)} north and {len(south)} south outlet cells')


def target_cells(spec):
    gx, gy = spec["goal"]
    return {(x, y) for y in range(HEIGHT) for x in range(WIDTH)
            if (max(0, abs(x - gx) * CELL - CELL // 2)**2 +
                max(0, abs(y - gy) * CELL - CELL // 2)**2) < RADIUS**2}


def verify_routes(spec, grid):
    target = target_cells(spec)
    costs = {(x, y): 3 if tile == "g" else 1 for y, row in enumerate(grid)
             for x, tile in enumerate(row) if tile in "g.S" and (x, y) not in target}
    boundary = {p for p in costs if any((p[0] + dx, p[1] + dy) in target for dx, dy in NEIGHBORS)}
    for route in spec["routes"]:
        start = route[0]
        dist, queue, previous = {start: 0}, [(0, start)], {}
        while queue:
            distance, cell = heapq.heappop(queue)
            if distance != dist[cell]:
                continue
            if cell in boundary:
                break
            for dx, dy in NEIGHBORS:
                next_cell = cell[0] + dx, cell[1] + dy
                if next_cell in costs and distance + costs[next_cell] < dist.get(next_cell, math.inf):
                    dist[next_cell] = distance + costs[next_cell]
                    previous[next_cell] = cell
                    heapq.heappush(queue, (dist[next_cell], next_cell))
        assert cell in boundary
        route_cells = []
        while cell != start:
            route_cells.append(cell)
            cell = previous[cell]
        assert all(costs[p] == 1 for p in route_cells), (spec["key"], start, "grass shortcut")
        print(f'{spec["key"]}: {start} reaches the base in {len(route_cells)} road steps')


def write_logic(output):
    output.mkdir(parents=True, exist_ok=True)
    tables = {name: [] for name in ("tdstage", "tdwave", "tdspawn", "tdroutepoint", "tdbuildslot")}
    for spec in LAYOUTS:
        stage, key = spec["id"], spec["key"]
        grid, roads = layout(spec)
        verify_river(spec, grid)
        verify_routes(spec, grid)
        gx, gy = world(spec["goal"])
        rows = "\n".join("".join(row) for row in reversed(grid))
        (MAPS / f"{key}Grid.bytes").write_text(
            f"NAVGRID 1\nsize {WIDTH} {HEIGHT}\ncell {CELL}\norigin {ORIGIN[0]} {ORIGIN[1]}\ntarget {gx} {gy} {RADIUS}\nrows north-to-south\n{rows}\n",
            encoding="utf-8", newline="\n")
        rules = dict(objectiveType="DefendBase", targetName=spec["target"], baseAttackIntervalTicks=30, baseAttackWindupTicks=5,
                     navigationGrid=key + "Grid", minSpawnIntervalTicks=24, minSpawnDistance=1500, enemyMoveSpeedPercent=80,
                     artFrame=dict(width=IMAGE_WIDTH / SCALE / 1000, originX=IMAGE_WIDTH / 2, originY=IMAGE_HEIGHT / 2))
        (MAPS / f"{key}.json").write_text(json.dumps(rules, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
        tables["tdstage"].append([stage, spec["name"], "grid-maps-1", 260 if stage == 9 else 300, 28, f"TowerDefense/Art/{key}"])
        for route_id, route in enumerate(spec["routes"], 1):
            for i, cell in enumerate(route):
                tables["tdroutepoint"].append([stage * 1000 + route_id * 100 + i, stage, route_id, i, *world(cell)])
        for wave, groups in enumerate(spec["waves"], 1):
            wave_id = stage * 100 + wave
            tables["tdwave"].append([wave_id, stage, wave, 20 + wave * 6, wave < len(spec["waves"])])
            for group, (route_id, kind, count, delay, interval) in enumerate(groups, 1):
                tables["tdspawn"].append([wave_id * 10 + group, wave_id, kind, route_id, count, delay, interval])
        obstacles = target_cells(spec) | {(x, y) for y, row in enumerate(grid) for x, tile in enumerate(row) if tile != "g"}
        for slot_id, cell in enumerate(spec["pads"], 1):
            x, y = (round(v / 350) * 350 for v in world(cell))
            assert all(max(0, abs(x - world(c)[0]) - 250)**2 + max(0, abs(y - world(c)[1]) - 250)**2 > 420**2
                       for c in obstacles), (key, cell)
            tables["tdbuildslot"].append([stage * 1000 + slot_id, stage, x, y])
        print(f'{key}: {len(spec["pads"])} clear tower slots')
    (output / "table-rows.json").write_text(json.dumps(tables, ensure_ascii=False), encoding="utf-8")


def draw_art(spec, output):
    from PIL import Image, ImageDraw, ImageFilter

    grid, roads = layout(spec)
    rng = random.Random(spec["id"])
    zoom = 2
    size = IMAGE_WIDTH * zoom, IMAGE_HEIGHT * zoom
    image = Image.new("RGBA", size)
    draw = ImageDraw.Draw(image)
    ford = spec["id"] == 9
    materials = Image.open(ART_SOURCE / "materials.png").convert("RGB")

    def point(x, y, lift=0):
        return (round((IMAGE_WIDTH / 2 + (ORIGIN[0] + x * CELL) * SCALE) * zoom),
                round((IMAGE_HEIGHT / 2 - (ORIGIN[1] + y * CELL) * SCALE * PITCH - lift) * zoom))

    def box(x, y, w=1, h=1, lift=0):
        left, top = point(x, y + h, lift)
        right, bottom = point(x + w, y, lift)
        return left, top, right, bottom

    def shade(rgb, delta):
        return tuple(max(0, min(255, v + delta)) for v in rgb)

    def ellipse(x, y, rx, ry, color, lift=0):
        draw.ellipse(box(x-rx, y-ry, 2*rx, 2*ry, lift), fill=color)

    def polygon(vertices, color):
        draw.polygon([point(*p) for p in vertices], fill=color)

    def stroke(vertices, color, width=1):
        draw.line([point(*p) for p in vertices], fill=color, width=round(width*zoom))

    def tile_mask(cells, lift=0):
        mask = Image.new("L", size)
        pen = ImageDraw.Draw(mask)
        for x, y in cells:
            pen.rectangle(box(x, y, lift=lift), fill=255)
        return mask

    def texture(index, base, mask, strength, repeat):
        w, h = materials.size
        col, row = index % 3, index // 3
        swatch = materials.crop((round(w*(col+.07)/3), round(h*(row+.07)/2),
                             round(w*(col+.93)/3), round(h*(row+.93)/2))).convert("L")
        mid = swatch.resize((1, 1), Image.Resampling.BOX).getpixel((0, 0))
        stamp = swatch.resize(repeat, Image.Resampling.LANCZOS)
        mirror = stamp.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        field = Image.new("L", size)
        for y in range(0, size[1], repeat[1]):
            for x in range(0, size[0], repeat[0]):
                patch = (stamp, mirror)[(x//repeat[0]) % 2]
                if (y//repeat[1]) % 2:
                    patch = patch.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
                field.paste(patch, (x, y))
        channels = [field.point([max(0, min(255, round(v+(i-mid)*strength))) for i in range(256)]) for v in base]
        image.paste(Image.merge("RGB", channels), (0, 0), mask)

    def tile_relief(cells, height, face, top, material):
        shadow = Image.new("RGBA", size)
        pen = ImageDraw.Draw(shadow)
        for x, y in cells:
            pen.rectangle(box(x+.1, y-.28, 1.16, 1.13), fill=(52, 42, 25, 70))
        image.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(4*zoom)))
        for x, y in sorted(cells, key=lambda cell: (-cell[1], cell[0])):
            if (x+1, y) not in cells:
                stroke([(x+1, y, height), (x+1, y+1, height)], shade(face, -32), 2)
            if (x, y-1) not in cells:
                polygon([(x,y,0), (x+1,y,0), (x+1,y,height), (x,y,height)], shade(face, rng.randint(-8, 8)))
                polygon([(x,y,1), (x+1,y,1), (x+1,y,4), (x,y,6)], shade(face, -22))
                stroke([(x+.05,y,height*.58), (x+.53,y,height*.42), (x+.93,y,height*.51)], shade(face, -16))
        texture(material, top, tile_mask(cells, height), .65, (430, 275))
        for x, y in cells:
            if (x, y-1) not in cells:
                stroke([(x,y,height), (x+1,y,height)], shade(top, -21), 3)
            if (x, y+1) not in cells:
                stroke([(x,y+1,height), (x+1,y+1,height)], shade(top, 18), 2)

    soil = (116, 77, 38) if ford else (129, 78, 41)
    grass = (131, 157, 48) if ford else (145, 155, 59)
    path = (225, 193, 130) if ford else (229, 190, 126)
    water = (39, 148, 184) if ford else (53, 143, 158)
    wet = {(x, y) for y, row in enumerate(grid) for x, tile in enumerate(row) if tile == "~"}
    cliffs = {(x, y) for y, row in enumerate(grid) for x, tile in enumerate(row) if tile == "^"}
    bridge = bridge_cells(spec)
    wet |= bridge

    board = {(x,y) for y in range(HEIGHT) for x in range(WIDTH)}
    ground_shadow = Image.new("RGBA", size)
    ImageDraw.Draw(ground_shadow).rounded_rectangle(box(-.19, -.35, WIDTH+.46, HEIGHT+.21, -34),
                                                    17*zoom, fill=(37, 28, 16, 132))
    image.alpha_composite(ground_shadow.filter(ImageFilter.GaussianBlur(6*zoom)))
    draw.rectangle(box(0, 0, WIDTH, HEIGHT, -34), fill=shade(soil, -33))
    texture(3, soil, tile_mask({(x,0) for x in range(WIDTH)}, -34), .7, (420, 180))
    for x in range(WIDTH):
        if (x, 0) in wet:
            continue
        delta = rng.randint(-14, 14)
        polygon([(x,0,-34), (x+1,0,-34), (x+1,0,-18), (x+.65,0,-23), (x,0,-20)], shade(soil, delta-23))
        stroke([(x,0,-31), (x+.03,0,-4)], shade(soil, delta-24))
    texture(0, grass, tile_mask(board), 1.15, (925, 628))
    tiles = Image.new("RGBA", size)
    tiles_pen = ImageDraw.Draw(tiles)
    for x, y in sorted(board):
        if (x, y) in wet:
            continue
        delta = rng.randint(-15, 15) + round(7*math.sin(x*.26+y*.17))
        tint = (39, 55, 18) if delta < 0 else (222, 215, 105)
        tiles_pen.rounded_rectangle(box(x+.012,y+.02,.972,.958), 4*zoom, fill=(*tint, 2*abs(delta)))
        tiles_pen.line([point(x+.06,y+.045), point(x+.93,y+.045)], fill=(53, 72, 20, 64), width=zoom)
        tiles_pen.line([point(x+.07,y+.955), point(x+.91,y+.955)], fill=(218, 220, 114, 50), width=zoom)
    image.alpha_composite(tiles)

    texture(2, water, tile_mask(wet), .9, (510, 420))
    shores = []
    for x, y in sorted(wet):
        for dx, dy in NEIGHBORS:
            if not (0 <= x+dx < WIDTH and 0 <= y+dy < HEIGHT):
                continue
            if (x+dx,y+dy) in wet:
                continue
            if dy:
                edge = [(x,y+(dy==1)), (x+1,y+(dy==1))]
            else:
                edge = [(x+(dx==1),y), (x+(dx==1),y+1)]
            a, b = edge
            if dy == 1:
                polygon([a, b, (*b,-6), (*a,-6)], shade(soil, -8))
                stroke([a, b], shade(grass, 13), 2)
            inner = [(px-dx*.075,py-dy*.075, -4 if dy==1 else 0) for px,py in edge]
            stroke(inner, shade(water, 42), 1.4)
            if (x+dx,y+dy) not in roads and grid[y+dy][x+dx] == "g":
                shores.append(((a[0]+b[0])/2-dx*.10, (a[1]+b[1])/2-dy*.10))
        if (x,y) in bridge:
            continue
        for _ in range(rng.randrange(4)):
            cx, cy = x+rng.uniform(.12,.76), y+rng.uniform(.15,.87)
            length = rng.uniform(.08,.25)
            stroke([(cx,cy),(cx+length,cy),(cx+length*1.4,cy+.04)], shade(water,rng.randint(16,42)), .85)
        if ford and rng.random() < .085:
            ellipse(x+.54,y+.52,.18,.15,(45,114,75))
            polygon([(x+.53,y+.52),(x+.68,y+.58),(x+.63,y+.68),(x+.45,y+.65),(x+.43,y+.50)], (119,167,62))

    courtyard = {(x, y) for y, row in enumerate(grid) for x, tile in enumerate(row) if tile == "B"}
    paved = roads | courtyard
    pavement = tile_mask(paved)
    outline = pavement.filter(ImageFilter.MinFilter(5)).filter(ImageFilter.GaussianBlur(1.2*zoom))
    paving = pavement.filter(ImageFilter.MinFilter(11)).filter(ImageFilter.GaussianBlur(.5*zoom))
    image.paste(shade(soil, 4), (0, 0, *size), outline)
    texture(1, path, paving, .71, (490, 292))
    for x, y in sorted(paved):
        if (x,y) in bridge:
            continue
        stroke([(x+.12,y+.18),(x+.52,y+.17),(x+.87,y+.21)], shade(path, -27), .75)
        if rng.random() < .68:
            stroke([(x+.45,y+.20),(x+.42,y+.48),(x+.48,y+.62)], shade(path, -17), .75)
        for _ in range(rng.randint(1,4)):
            cx, cy = x+rng.uniform(.19,.81), y+rng.uniform(.22,.78)
            ellipse(cx,cy,rng.uniform(.018,.052),.027,shade(path,rng.choice((-20,-13,12,18))))

    for lo, hi, row in spec.get("bridges", ()):
        bottom, top = row+.02, row+.98
        polygon([(lo,bottom,-6),(hi+1,bottom,-6),(hi+1,bottom,1),(lo,bottom,1)], (91,53,26))
        draw.rectangle(box(lo, bottom, hi-lo+1, top-bottom, 2), fill=(119,74,35))
        for i in range((hi-lo+1)*4):
            x = lo+i/4
            tint = shade((171,117,60), rng.randint(-10,17))
            draw.rectangle(box(x+.015,bottom+.055,.222,.83,3), fill=tint)
            stroke([(x+.03,bottom+.10,3),(x+.03,top-.10,3)], shade(tint, 18))
        for y in (top-.06, bottom+.06):
            stroke([(lo+.05,y,8),(hi+.95,y,8)], (109,67,33), 4)
            stroke([(lo+.05,y,9.5),(hi+.95,y,9.5)], (194,137,72), 1.3)
            span = hi - lo + 1
            for i in range(span + 1):
                x = lo + .09 + i * (span - .18) / span
                stroke([(x,y,1),(x,y,11)], (116,70,35), 4)
                ellipse(x,y,.085,.055,(225,167,97),11)

    top_color = (135, 152, 66) if ford else (174, 103, 63)
    cliff_face = (121, 88, 52) if ford else (136, 77, 49)
    cliff_lift, terrace_lift = 25, 47
    tile_relief(cliffs, cliff_lift, cliff_face, top_color, 0 if ford else 4)
    if not ford:
        upper = {(x,y) for x,y in cliffs if all((x+dx,y+dy) in cliffs for dx in (-2,2) for dy in (-2,2))}
        # Upper terrace faces start at the first terrace top.
        for x,y in sorted(upper):
            if (x,y-1) not in upper:
                face = shade(cliff_face,rng.randint(-20,-6))
                polygon([(x,y,cliff_lift),(x+1,y,cliff_lift),(x+1,y,terrace_lift),(x,y,terrace_lift)], face)
                polygon([(x,y,cliff_lift),(x+.94,y,cliff_lift),(x+.91,y,cliff_lift+7),(x+.13,y,cliff_lift+11)], shade(face,-15))
        texture(4, (190, 126, 81), tile_mask(upper, terrace_lift), 1.06, (460, 320))

    atlas = Image.open(ART_SOURCE / "props.png").convert("RGBA")
    props = []
    for row in range(2):
        for col in range(3):
            region = atlas.crop((round(col*atlas.width/3), round(row*atlas.height/2),
                                 round((col+1)*atlas.width/3), round((row+1)*atlas.height/2)))
            bounds = region.getchannel("A").point(lambda a: 255 if a > 28 else 0).getbbox()
            if not bounds:
                raise ValueError(f"Empty prop sprite at {col}, {row}")
            props.append(region.crop(bounds))

    def prop(index, x, y, width, lift=0, shadow=True):
        sprite = props[index]
        w = round(width*zoom)
        sprite = sprite.resize((w, round(w*sprite.height/sprite.width)), Image.Resampling.LANCZOS)
        px, py = point(x,y,lift)
        if shadow:
            tint = shade(grass if lift == 0 else top_color, -38)
            ellipse(x+.08,y-.10,width/85,width/130,tint,lift)
        image.alpha_composite(sprite, (px-sprite.width//2,py-round(sprite.height*.92)))

    for i, (x,y) in enumerate(shores):
        if i % 5 == 2:
            prop(2, x, y, rng.uniform(11,19), shadow=False)
    target = target_cells(spec)
    for y in range(2,HEIGHT-2):
        for x in range(2,WIDTH-2):
            if grid[y][x] == "g" and (x,y) not in target and rng.random() < .055:
                prop(5,x+rng.uniform(.23,.76),y+rng.uniform(.24,.71),rng.uniform(10,21),shadow=False)

    for x, y in sorted(cliffs, key=lambda cell: (-cell[1], cell[0])):
        if (x+y) % 4 == 0 and rng.random() < .35:
            upper_lift = terrace_lift if not ford and (x,y) in upper else cliff_lift
            prop(rng.choice((0,3,1)) if ford else 4,x+.51,y+.46,rng.uniform(16,30),upper_lift)
    for y in range(HEIGHT-2, 0, -1):
        for x in range(1,WIDTH-1):
            if grid[y][x] != "*":
                continue
            index = rng.choices((0,3,1) if ford else (4,1,3), weights=(5,3,2))[0]
            near_road = (x,y+1) in paved
            width = rng.uniform(20,32) if not near_road else rng.uniform(15,20)
            prop(index,x+rng.uniform(.35,.66),y+rng.uniform(.33,.67),width)

    image.resize((IMAGE_WIDTH, IMAGE_HEIGHT), Image.Resampling.LANCZOS).save(output / f'{spec["key"]}.png')


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("phase", choices=("logic", "art"))
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    if args.phase == "logic":
        write_logic(args.output or OUTPUT)
    else:
        art_output = args.output or OUTPUT / "layout-preview"
        art_output.mkdir(parents=True, exist_ok=True)
        for map_spec in LAYOUTS:
            draw_art(map_spec, art_output)
