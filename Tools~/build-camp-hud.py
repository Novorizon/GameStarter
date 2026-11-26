"""Bake the camp's nine-slice surfaces, capsule meters and small UI glyphs."""

from pathlib import Path
from math import cos, sin, tau
import runpy

from PIL import Image, ImageDraw


shared = runpy.run_path(str(Path(__file__).with_name("build-battle-hud.py")))
surface = shared["surface"]
pill = shared["pill"]
shared_glyph = shared["glyph"]
solid = shared["solid"]
CELL = shared["CELL"]
SCALE = shared["SUPERSAMPLE"]


def camp_glyph(name):
    mask = Image.new("L", (CELL * SCALE, CELL * SCALE))
    draw = ImageDraw.Draw(mask)

    def scaled(points):
        return [(x * SCALE, y * SCALE) for x, y in points]

    def line(points, width=7):
        points = scaled(points)
        draw.line(points, fill=255, width=width * SCALE, joint="curve")
        radius = width * SCALE / 2
        for x, y in (points[0], points[-1]):
            draw.ellipse((x - radius, y - radius, x + radius, y + radius), fill=255)

    def polygon(points):
        draw.polygon(scaled(points), fill=255)

    def box(bounds, radius=0, outline=0):
        rect = tuple(value * SCALE for value in bounds)
        draw.rounded_rectangle(rect, radius * SCALE, fill=None if outline else 255,
                               outline=255 if outline else None, width=outline * SCALE)

    if name == "wood":
        line([(28, 65), (68, 39), (94, 40), (103, 56), (96, 72), (59, 97)], 8)
        box((21, 58, 62, 99), 20, 7)
        box((34, 71, 49, 86), 7, 5)
        line([(61, 66), (83, 51)], 6)
        line([(66, 79), (92, 61)], 6)
    elif name == "stone":
        line([(21, 88), (28, 62), (54, 36), (79, 33), (103, 57), (108, 83), (88, 98), (40, 98), (21, 88)], 7)
        line([(28, 62), (51, 71), (73, 58), (79, 33)], 6)
        line([(73, 58), (99, 59)], 6)
        line([(51, 71), (57, 95)], 6)
    elif name == "journal":
        box((31, 24, 99, 104), 10, 7)
        line([(45, 27), (45, 101)], 6)
        line([(59, 48), (84, 48)], 6)
        line([(59, 65), (79, 65)], 6)
    elif name == "compass":
        box((24, 24, 104, 104), 40, 7)
        polygon([(80, 43), (70, 72), (47, 85), (57, 56)])
    elif name == "lock":
        line([(46, 56), (46, 41), (53, 31), (64, 27), (75, 31), (82, 41), (82, 56)], 7)
        box((33, 53, 95, 101), 9, 7)
        line([(64, 72), (64, 83)], 6)
    elif name == "arrow":
        line([(33, 64), (94, 64)], 7)
        line([(70, 41), (94, 64), (70, 87)], 7)
    elif name == "flag":
        line([(34, 101), (34, 29)], 7)
        polygon([(39, 29), (63, 25), (96, 36), (83, 54), (94, 70), (63, 58), (39, 64)])
    elif name == "coin":
        box((27, 27, 101, 101), 37, 7)
        line([(64, 44), (64, 84)], 6)
        line([(53, 55), (77, 55)], 5)
        line([(53, 73), (77, 73)], 5)
    elif name == "check":
        line([(30, 65), (53, 88), (99, 42)], 9)
    elif name == "waves":
        for y in (41, 65, 89):
            line([(23, y), (37, y - 6), (51, y), (64, y + 6), (77, y), (91, y - 6), (105, y)], 6)
    elif name == "user":
        box((47, 24, 81, 58), 17, 7)
        line([(30, 101), (33, 86), (46, 74), (64, 70), (82, 74), (95, 86), (98, 101)], 7)
    elif name == "edit":
        line([(32, 90), (38, 68), (82, 25), (101, 44), (57, 89), (32, 96), (32, 90)], 7)
        line([(69, 37), (89, 57)], 6)
    elif name == "backpack":
        line([(52, 37), (52, 30), (57, 25), (71, 25), (76, 30), (76, 37)])
        box((31, 36, 97, 102), 17, 7)
        box((44, 65, 84, 90), 7, 7)
        line([(53, 52), (75, 52)])
    elif name == "build":
        line([(34, 42), (47, 28), (66, 27), (100, 58), (88, 72), (69, 55), (61, 63), (44, 47), (34, 42)])
        line([(58, 60), (28, 90), (38, 100), (73, 59)])
    elif name == "research":
        line([(46, 26), (82, 26)])
        line([(53, 27), (53, 51), (30, 88), (30, 96), (36, 101), (92, 101), (98, 96), (98, 88), (75, 51), (75, 27)])
        line([(41, 74), (87, 74)])
    elif name == "friends":
        box((31, 32, 57, 58), 13, 7)
        box((71, 32, 97, 58), 13, 7)
        line([(25, 94), (25, 87), (29, 77), (37, 71), (51, 71), (59, 77), (63, 87), (63, 94)])
        line([(73, 72), (91, 71), (99, 77), (103, 87), (103, 94)])
    elif name == "mail":
        box((21, 33, 107, 95), 9, 8)
        line([(26, 39), (64, 69), (102, 39)], 7)
        line([(27, 89), (48, 67)], 6)
        line([(101, 89), (80, 67)], 6)
    elif name == "settings":
        points = []
        for tooth in range(8):
            for offset, radius in ((-.50, 33), (-.28, 45), (.28, 45), (.50, 33)):
                angle = (tooth + offset) * tau / 8
                points.append((64 + radius * cos(angle), 64 + radius * sin(angle)))
        polygon(points)
        draw.ellipse(tuple(value * SCALE for value in (48, 48, 80, 80)), fill=0)
    else:
        raise ValueError(name)

    return solid("EFFCF8", mask).resize((CELL, CELL), Image.Resampling.LANCZOS)


def building_icon(name):
    image = Image.new("RGBA", (CELL * SCALE, CELL * SCALE))
    draw = ImageDraw.Draw(image)

    def polygon(color, *points):
        draw.polygon([(x * SCALE, y * SCALE) for x, y in points], fill="#" + color)

    def oval(color, x, y, right, bottom):
        draw.ellipse(tuple(v * SCALE for v in (x, y, right, bottom)), fill="#" + color)

    def line(color, width, *points):
        draw.line([(x * SCALE, y * SCALE) for x, y in points], fill="#" + color, width=width * SCALE, joint="curve")

    wood, light, shade = "A66B3F", "E1A667", "68462F"
    if name == "tent":
        polygon("A76B46", (21, 91), (54, 32), (83, 29), (111, 82), (78, 99))
        polygon("E7B779", (21, 91), (54, 32), (78, 99))
        polygon("F5D39A", (54, 32), (83, 29), (111, 82), (78, 99))
        polygon(shade, (39, 94), (54, 59), (67, 97))
        line("FFF0BD", 4, (23, 89), (54, 32), (78, 99))
    elif name in ("cabin", "chicken"):
        polygon(wood, (30, 57), (68, 52), (68, 102), (30, 92))
        polygon(light, (68, 52), (102, 43), (102, 88), (68, 102))
        roof = "5C89A3" if name == "cabin" else "BC624A"
        polygon(roof, (22, 61), (44, 30), (82, 21), (109, 49), (66, 65), (44, 38))
        line("E9B078", 4, (23, 60), (44, 32), (66, 63))
        polygon(shade, (41, 67), (55, 70), (55, 96), (41, 92))
        if name == "cabin":
            polygon("F7D38D", (76, 63), (92, 58), (92, 73), (76, 78))
        else:
            oval("FFF0CB", 77, 79, 107, 103)
            oval("FFF0CB", 94, 69, 108, 87)
            polygon("E3A848", (106, 75), (112, 79), (106, 82))
    elif name == "fire":
        oval("544A42", 25, 80, 103, 104)
        for x, y in ((28, 83), (43, 91), (60, 93), (77, 91), (90, 83)):
            oval("ADA49A", x, y, x + 14, y + 11)
        polygon("EE7D45", (62, 26), (73, 47), (73, 56), (83, 48), (91, 75), (79, 91), (48, 91), (38, 76), (46, 55), (53, 62))
        polygon("FFD071", (65, 49), (78, 71), (78, 82), (66, 90), (53, 85), (50, 76))
    elif name in ("paving", "farm"):
        polygon("594739", (19, 77), (65, 42), (109, 65), (109, 79), (65, 106), (19, 90))
        polygon("B4ABA0" if name == "paving" else "95603F", (19, 77), (65, 42), (109, 65), (65, 94))
        for x, y in ((46, 71), (64, 58), (83, 66), (65, 80)):
            if name == "paving":
                polygon("DDD2B9", (x - 10, y), (x, y - 7), (x + 11, y - 1), (x, y + 6))
            else:
                oval("4A723D", x - 9, y - 10, x + 9, y + 1)
                oval("93BC56", x - 7, y - 15, x + 7, y - 4)
                oval("E59256", x - 4, y - 10, x + 4, y - 3)
    elif name in ("fence", "sheep"):
        line(wood, 8, (25, 76), (63, 88), (101, 68))
        line(light, 7, (25, 65), (63, 77), (101, 57))
        for x, y in ((25, 61), (63, 73), (101, 53)):
            line(shade, 8, (x, y), (x, y + 29))
            line(light, 4, (x - 2, y), (x - 2, y + 25))
        if name == "sheep":
            for x, y in ((45, 44), (54, 39), (65, 42), (72, 48)):
                oval("EFE5CD", x, y, x + 21, y + 20)
            oval(shade, 78, 48, 96, 66)
    elif name == "hammock":
        line(shade, 10, (25, 34), (25, 98))
        line(wood, 10, (102, 33), (102, 96))
        line("F4D5A3", 3, (26, 53), (43, 65), (63, 71), (83, 62), (101, 50))
        polygon("C5674E", (37, 62), (62, 70), (90, 58), (80, 82), (64, 89), (48, 80))
        line("FFE0A8", 4, (39, 66), (62, 77), (88, 63))
    elif name == "chest":
        polygon(shade, (26, 64), (64, 68), (104, 55), (104, 85), (65, 102), (26, 88))
        polygon(light, (26, 64), (26, 51), (44, 38), (87, 40), (104, 55), (64, 68))
        line(wood, 7, (64, 68), (64, 100))
        line("F5CE78", 7, (58, 66), (58, 78))
        line(wood, 3, (30, 79), (57, 89))
    elif name in ("bench", "woodshed"):
        line(shade, 9, (32, 58), (32, 101))
        line(shade, 9, (97, 52), (97, 94))
        if name == "bench":
            polygon(light, (22, 65), (63, 47), (108, 60), (66, 81))
            polygon(wood, (22, 65), (66, 81), (108, 60), (108, 68), (66, 90), (22, 73))
            line("737F80", 7, (53, 64), (72, 53), (81, 58))
        else:
            polygon(wood, (23, 52), (57, 29), (109, 50), (104, 62), (57, 44), (26, 64))
            for x, y in ((42, 78), (58, 83), (74, 85), (49, 67), (65, 71), (82, 73)):
                oval("C68A51", x, y, x + 14, y + 14)
                oval("F2BF78", x + 3, y + 3, x + 11, y + 11)
    elif name == "well":
        polygon("8F8D7F", (33, 67), (94, 67), (94, 91), (64, 104), (33, 91))
        oval("CEC3AA", 32, 52, 95, 86)
        oval("508E9F", 43, 59, 84, 77)
        line(wood, 6, (40, 62), (40, 36), (64, 24), (87, 34), (87, 63))
        line("E8C18B", 3, (65, 32), (65, 67))
    else:
        raise ValueError(name)
    return image.resize((CELL, CELL), Image.Resampling.LANCZOS)


def main():
    # Cell order is CampPiece in CampUI.cs.
    plates = [
        surface("244C4B", "112C32", "C3E5D7", "639A99", 28, halo=78, gloss=132),
        surface("214341", "132F33", "87ADA2", "466F6F", 18, halo=28, gloss=44),
        surface("315A55", "1B3B41", "B1D6C5", "659286", 17, halo=60, gloss=94),
        surface("F2CB86", "C99551", "FFF3C8", "E8BA73", 17, halo=74, gloss=146),
        pill("315A53", "1D403F", "96C5AC", "6A9A86", rim_width=1.8),
        pill("132E31", "0E252C", "638981", "426662"),
        pill("BBE6BA", "6BBB9F", "E2F6CB", "A6DDB4"),
        surface("326158", "1C4143", "F0FFEA", "C0E8B5", 18, halo=167, gloss=139, selected=True),
    ]
    icons = [shared_glyph("camp"), camp_glyph("wood"), camp_glyph("stone"), camp_glyph("journal"),
             camp_glyph("compass"), camp_glyph("lock"), camp_glyph("arrow"), shared_glyph("close"),
             camp_glyph("flag"), shared_glyph("wave"), camp_glyph("coin"), shared_glyph("insight"),
             camp_glyph("check"), camp_glyph("waves"), camp_glyph("user"), camp_glyph("edit"),
             camp_glyph("backpack"), camp_glyph("build"), camp_glyph("research"), camp_glyph("friends"),
             camp_glyph("mail"), camp_glyph("settings")]
    atlas = Image.new("RGBA", (8 * CELL, 6 * CELL))
    tabs = [
        surface("254442", "193536", "6B9188", "547A74", 12, halo=0, gloss=0),
        surface("35635A", "254E48", "B3D7BD", "84B39E", 12, halo=0, gloss=0),
    ]
    buildings = [building_icon(name) for name in ("tent", "cabin", "fire", "paving", "fence", "hammock", "chest",
                                                 "bench", "farm", "well", "chicken", "sheep", "woodshed")]
    for index, sprite in enumerate(plates + icons + tabs + buildings):
        atlas.paste(sprite, ((index % 8) * CELL, (index // 8) * CELL))
    atlas.save(shared["ROOT"] / "Assets/GameAssets/Common/UI/CampHud.png", optimize=True)


if __name__ == "__main__":
    main()
