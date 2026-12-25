"""Prepares the people around the field from Microsoft Rocketbox avatars (MIT license).

    python art/people.py <folder with the downloaded avatars> unity/Assets/Art/People

The folder has one subfolder per avatar, such as Male_Adult_16, holding its .fbx and .tga files from
https://github.com/microsoft/Microsoft-Rocketbox (Assets/Avatars/Adults). Writes smaller textures for people
near the field, shirts in other colors, and one 4096 x 4096 texture shared by the whole audience.
"""
import glob, json, os, shutil, sys
from concurrent.futures import ThreadPoolExecutor

import numpy as np
from PIL import Image

BLUE, RED, YELLOW = (0.025, 0.12, 0.60), (0.66, 0.025, 0.035), (0.93, 0.70, 0.05)
MALE = [(0.29, 0.02, 0.71, 0.87)]

# Shirts that can change color: the part of the body texture they cover (left, top, right, bottom), and
# which colors count as shirt there. "any" takes everything but skin.
SHIRTS = {
    "Male_Adult_16": (MALE + [(0, 0.425, 0.32, 0.585), (0.68, 0.425, 1, 0.585)], "any"),
    "Male_Adult_06": ([(0, 0, 1, 1)], "red"),
    "Male_Adult_09": (MALE + [(0, 0.425, 0.32, 0.585), (0.68, 0.425, 1, 0.585)], "any"),
    "Male_Adult_20": (MALE + [(0, 0.425, 0.32, 0.70), (0.68, 0.425, 1, 0.70), (0.33, 0.84, 0.68, 0.98)], "any"),
    "Male_Adult_10": ([(0, 0, 1, 1)], "red"),
    "Male_Adult_17": ([(0, 0, 1, 1)], "blue"),
    "Female_Adult_01": ([(0, 0, 1, 1)], "pink"),
    "Female_Adult_08": ([(0.33, 0, 0.67, 0.80)], "any"),
    "Female_Adult_13": ([(0.29, 0, 0.71, 0.86)], "any"),
    "Female_Adult_17": ([(0, 0, 1, 1)], "green"),
}
TEAMS = {"blue": BLUE, "red": RED}
SKIP = {("Male_Adult_10", "red"), ("Male_Adult_17", "blue")}  # already wear it
STAFF = {"Male_Adult_16": "stripes", "Female_Adult_08": "stripes", "Male_Adult_20": "yellow", "Female_Adult_01": "yellow"}


def hsv(a):
    hi, lo = a.max(-1), a.min(-1)
    d = np.maximum(hi - lo, 1e-6)
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    h = np.where(hi == r, ((g - b) / d) % 6, np.where(hi == g, (b - r) / d + 2, (r - g) / d + 4)) * 60
    return h, d / np.maximum(hi, 1e-6), hi


def shirt(a, where, kind):
    """How much each pixel belongs to the shirt, 0 to 1."""
    h, s, v = hsv(a)
    n = a.shape[0]
    region = np.zeros(a.shape[:2], bool)
    for x0, y0, x1, y1 in where:
        region[int(y0 * n):int(y1 * n), int(x0 * n):int(x1 * n)] = True
    skin = (h > 8) & (h < 42) & (s > 0.22) & (s < 0.72) & (v > 0.45)
    near = lambda c, w: np.abs((h - c + 180) % 360 - 180) < w
    if kind == "any": m = region & ~skin
    elif kind == "red": m = region & near(358, 13) & (s > 0.55)
    elif kind == "blue": m = region & near(217, 16) & (s > 0.72)
    elif kind == "pink": m = region & near(345, 17) & (s > 0.28) & (a[..., 2] > a[..., 1] * 1.02)
    elif kind == "green": m = region & near(145, 30) & (s > 0.18)
    soft = Image.fromarray((m * 255).astype(np.uint8)).resize((n // 2, n // 2), Image.BOX).resize((n, n), Image.BILINEAR)
    return np.asarray(soft).astype(np.float32) / 255


def dye(a, mask, color):
    light = a @ np.array([0.30, 0.59, 0.11], np.float32)
    level = np.median(light[mask > 0.5])
    shade = np.clip(light / max(level, 0.02), 0, 3) ** (0.8 if level > 0.25 else 0.5)
    if isinstance(color, str):  # referee stripes run down the shirt
        n = a.shape[0]
        stripe = ((np.arange(n) / n * 34) % 1 < 0.5)[None, :, None]
        color = np.where(stripe, 0.86, 0.035) * np.ones(3)
    new = np.clip(np.asarray(color, np.float32) * np.clip(shade, 0.35, 1.45)[..., None] ** 1.1, 0, 1)
    # Colors above are how bright the cloth is; the texture stores them for a screen.
    return a * (1 - mask[..., None]) + new ** (1 / 2.2) * mask[..., None]


def main(source, out):
    os.makedirs(out + "/Textures", exist_ok=True)
    cells, looks = [], []

    def one(person):
        folder = f"{source}/{person}"
        find = lambda end: next(iter(glob.glob(f"{folder}/*_{end}.tga")), None)
        load = lambda f, size, mode="RGB": Image.open(f).convert(mode).resize((size, size), Image.LANCZOS)
        shutil.copy(f"{folder}/{person}.fbx", f"{out}/{person}.fbx")
        crew = person in SHIRTS  # everyone else only sits in the audience
        head = load(find("head_color"), 1024)
        if crew:
            for part in ("body", "head"):
                load(find(part + "_normal"), 1024).save(f"{out}/Textures/{person} {part}_Normal.jpg", quality=88)
            head.save(f"{out}/Textures/{person} head_Color.jpg", quality=90)
        hair = find("opacity_color")
        if hair:
            hair = load(hair, 1024, "RGBA")
            if crew: hair.resize((512, 512), Image.LANCZOS).save(f"{out}/Textures/{person} hair_Color.png")
        body = load(find("body_color"), 1024)
        if person == "Male_Adult_10":  # this one photo is much more yellow than the others
            calm = lambda im: Image.blend(im, Image.merge("RGB", [im.convert("L")] * 3), 0.28)
            head, body = calm(head), calm(body)
            if crew: head.save(f"{out}/Textures/{person} head_Color.jpg", quality=90)
        bodies = {"own": body}
        if person in SHIRTS:
            a = np.asarray(body).astype(np.float32) / 255
            mask = shirt(a, *SHIRTS[person])
            colors = {k: c for k, c in TEAMS.items() if (person, k) not in SKIP}
            if person in STAFF: colors[STAFF[person]] = "stripes" if STAFF[person] == "stripes" else YELLOW
            for name, color in colors.items(): bodies[name] = Image.fromarray((dye(a, mask, color) * 255).astype(np.uint8))
        for name, image in bodies.items() if crew else (): image.save(f"{out}/Textures/{person} body {name}_Color.jpg", quality=90)
        return person, head, hair, bodies

    with ThreadPoolExecutor(6) as pool: people = list(pool.map(one, sorted(os.listdir(source))))

    # The audience shares one texture: 8 x 8 squares of 512 pixels.
    sheet = Image.new("RGBA", (4096, 4096), (0, 0, 0, 255))
    def place(image):
        i = len(cells)
        assert i < 64, "the audience texture is full"
        cells.append(1)
        sheet.paste(image.convert("RGBA").resize((512, 512), Image.LANCZOS), (i % 8 * 512, i // 8 * 512))
        return i
    for person, head, hair, bodies in people:
        h, o = place(head), place(hair) if hair else -1
        for name, image in bodies.items():
            if name in ("stripes", "yellow"): continue
            looks.append(dict(person=person, shirt=name, head=h, hair=o, body=place(image)))
    sheet.save(f"{out}/Textures/Audience_Color.png", optimize=False)
    json.dump(dict(looks=looks), open(f"{out}/people.json", "w"), indent=1)
    print(f"{len(people)} people, {len(looks)} audience looks, {len(cells)} of 64 squares")


main(sys.argv[1], sys.argv[2])
