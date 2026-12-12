"""Makes the items' inventory icons from the concept art: python3 tools/make-icons.py (needs Pillow).

Each concept-art/<name>-inventory.png (transparent background) is cropped to its picture and fitted, centred, into the item's inventory
footprint at 50 px a cell, then saved as Husbandry/items/icons/husbandry-<name>.png, where the game's Icons group finds it. Each OUTLINED
entry also saves husbandry-<name>-<suffix>.png: the same icon with a bright red outline round the picture (the filled Beast Capsule).
Each RECOLOURED entry saves husbandry-<name>.png from another icon's art with the red lacquer above the iron band turned to another hue
(the Blue and Gold Beast Capsules).
"""
from pathlib import Path

from PIL import Image, ImageFilter

PIXELS_PER_CELL = 50
MARGIN = 0.06

# concept-art name -> inventory footprint (cells wide, cells high), as in Capsules/CapsuleData.cs
ICONS = {
    "beastcapsule": (1, 1),
}

# concept-art name -> file suffix of its red-outlined copy
OUTLINED = {
    "beastcapsule": "filled",
}

# icon name -> (concept-art name it is made from, target hue 0-255, saturation scale, value scale)
RECOLOURED = {
    "bluecapsule": ("beastcapsule", 155, 1.0, 1.0),
    "goldcapsule": ("beastcapsule", 30, 1.1, 1.35),
}

# the lacquered top: the part of the art above this fraction of its height (above the iron band)
TOP = 0.5

OUTLINE_PIXELS = 3
OUTLINE_COLOUR = (255, 32, 32, 255)


def recoloured(art, hue, sat, val):
    """The art with its red pixels above TOP turned to another hue, saturation and value scaled; the rest unchanged."""
    h, s, v = art.convert("RGB").convert("HSV").split()
    top = int(art.height * TOP)
    hp, sp, vp = h.load(), s.load(), v.load()
    for y in range(top):
        for x in range(art.width):
            if (hp[x, y] < 18 or hp[x, y] > 240) and sp[x, y] > 70:
                hp[x, y] = hue
                sp[x, y] = min(255, round(sp[x, y] * sat))
                vp[x, y] = min(255, round(vp[x, y] * val))
    out = Image.merge("HSV", (h, s, v)).convert("RGBA")
    out.putalpha(art.getchannel("A"))
    return out


def fitted(art, cells_wide, cells_high):
    """The art cropped to its picture and fitted, centred, into the footprint."""
    art = art.crop(art.getchannel("A").getbbox())
    width, height = cells_wide * PIXELS_PER_CELL, cells_high * PIXELS_PER_CELL
    room = (width * (1 - 2 * MARGIN), height * (1 - 2 * MARGIN))
    scale = min(room[0] / art.width, room[1] / art.height)
    art = art.resize((max(1, round(art.width * scale)), max(1, round(art.height * scale))), Image.LANCZOS)
    icon = Image.new("RGBA", (width, height))
    icon.alpha_composite(art, ((width - art.width) // 2, (height - art.height) // 2))
    return icon


def outlined(icon):
    """The icon with a solid red band OUTLINE_PIXELS wide round its picture, under the picture."""
    alpha = icon.getchannel("A").point(lambda a: 255 if a > 40 else 0)
    band = alpha.filter(ImageFilter.MaxFilter(2 * OUTLINE_PIXELS + 1))
    out = Image.new("RGBA", icon.size)
    out.paste(Image.new("RGBA", icon.size, OUTLINE_COLOUR), (0, 0), band)
    out.alpha_composite(icon)
    return out


root = Path(__file__).resolve().parent.parent
out = root / "Husbandry" / "items" / "icons"
out.mkdir(parents=True, exist_ok=True)

for name, (cells_wide, cells_high) in ICONS.items():
    art = Image.open(root / "concept-art" / f"{name}-inventory.png").convert("RGBA")
    icon = fitted(art, cells_wide, cells_high)
    width, height = icon.size
    icon.save(out / f"husbandry-{name}.png", optimize=True)
    print(f"husbandry-{name}.png {width}x{height}")
    if name in OUTLINED:
        outlined(icon).save(out / f"husbandry-{name}-{OUTLINED[name]}.png", optimize=True)
        print(f"husbandry-{name}-{OUTLINED[name]}.png {width}x{height}")

for name, (source, hue, sat, val) in RECOLOURED.items():
    art = Image.open(root / "concept-art" / f"{source}-inventory.png").convert("RGBA")
    icon = fitted(recoloured(art, hue, sat, val), *ICONS[source])
    icon.save(out / f"husbandry-{name}.png", optimize=True)
    print(f"husbandry-{name}.png {icon.width}x{icon.height}")
