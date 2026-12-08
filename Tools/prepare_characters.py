"""
Prepares the Microsoft Rocketbox characters (MIT) from ArtSource/Characters (git-ignored) for Unity.

    python Tools/prepare_characters.py [--force]

Writes to Assets/_Game/Art/Characters/:
  <Avatar>/<Avatar>.fbx               the "_facial" export (same skeleton, plus 175 face blendshapes)
  <Avatar>/<code>_<part>_albedo.jpg   body / head color, 1024 px (from 2048 px TGA)
  <Avatar>/<code>_<part>_normal.jpg   normal maps
  <Avatar>/<code>_<part>_mask.png     URP mask: A = smoothness from the specular map
  <Avatar>/<code>_opacity_albedo.png  hair / eyelash card texture with alpha
  Animations/<clip>.fbx               the Rocketbox clips the NPCs use (in place; walks from the xy set)
Existing files are kept unless --force is given; a fresh clone uses the committed files.
"""
import argparse
import os
import shutil
import sys

from PIL import Image

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
SOURCE = os.path.join(ROOT, "ArtSource", "Characters")
DEST = os.path.join(ROOT, "Assets", "_Game", "Art", "Characters")
SIZE = 1024

AVATARS = [
    ("Adults", "Male_Adult_05"), ("Adults", "Male_Adult_12"), ("Adults", "Male_Adult_14"),
    ("Adults", "Male_Adult_17"), ("Adults", "Male_Adult_19"),
    ("Adults", "Female_Adult_02"), ("Adults", "Female_Adult_06"), ("Adults", "Female_Adult_10"),
    ("Adults", "Female_Adult_14"), ("Professions", "Business_Female_01"),
    ("Professions", "Business_Male_06"), ("Professions", "Chef_Female_01"), ("Professions", "Delivery_Male_01"),
]

# (clip file name without ".max.fbx", folder)
CLIPS = []
for g in ("m", "f"):
    CLIPS += [
        (f"{g}_idle_neutral_01", "static"), (f"{g}_idle_waiting_01", "static"), (f"{g}_idle_angry_01", "static"),
        (f"{g}_gestic_talk_neutral_01", "static"), (f"{g}_gestic_laugh_low", "static"),
        (f"{g}_gestic_shrug_01", "static"), (f"{g}_gestic_listen_accept_01", "static"),
        (f"{g}_documents_take", "static"), (f"{g}_walk_neutral_01", "xy"),
    ]


def save_texture(src, dst, kind, force):
    if os.path.exists(dst) and not force:
        return
    image = Image.open(src)
    if kind == "alpha":
        image.convert("RGBA").resize((SIZE, SIZE), Image.LANCZOS).save(dst, optimize=True)
    elif kind == "mask":
        spec = image.convert("L").resize((SIZE, SIZE), Image.LANCZOS)
        # Skin and cloth are mostly rough: specular -> smoothness 0..0.55.
        smooth = spec.point(lambda v: int(v * 0.55))
        black = Image.new("L", (SIZE, SIZE), 0)
        white = Image.new("L", (SIZE, SIZE), 255)
        Image.merge("RGBA", (black, white, black, smooth)).save(dst, optimize=True)
    else:
        image.convert("RGB").resize((SIZE, SIZE), Image.LANCZOS).save(dst, quality=90 if kind == "color" else 95)


def prepare_avatar(group, name, force):
    src = os.path.join(SOURCE, "Rocketbox", "Avatars", group, name)
    if not os.path.isdir(src):
        print(f"  skip {name}: not in ArtSource")
        return
    out = os.path.join(DEST, name)
    os.makedirs(out, exist_ok=True)
    fbx = os.path.join(src, "Export", f"{name}_facial.fbx")
    if not os.path.exists(fbx):
        fbx = os.path.join(src, "Export", f"{name}.fbx")
    target = os.path.join(out, f"{name}.fbx")
    if force or not os.path.exists(target):
        shutil.copyfile(fbx, target)
    textures = os.path.join(src, "Textures")
    for file in sorted(os.listdir(textures)):
        stem, ext = os.path.splitext(file)
        if ext.lower() != ".tga":
            continue
        code, _, rest = stem.partition("_")
        if rest == "opacity_color":
            save_texture(os.path.join(textures, file), os.path.join(out, f"{code}_opacity_albedo.png"), "alpha", force)
            continue
        part, _, kind = rest.partition("_")
        path = os.path.join(textures, file)
        if kind == "color":
            save_texture(path, os.path.join(out, f"{code}_{part}_albedo.jpg"), "color", force)
        elif kind == "normal":
            save_texture(path, os.path.join(out, f"{code}_{part}_normal.jpg"), "normal", force)
        elif kind == "specular":
            save_texture(path, os.path.join(out, f"{code}_{part}_mask.png"), "mask", force)
    print(f"  {name}")


def prepare_clips(force):
    out = os.path.join(DEST, "Animations")
    os.makedirs(out, exist_ok=True)
    base = os.path.join(SOURCE, "Animations", "Rocketbox")
    for clip, folder in CLIPS:
        src = os.path.join(base, f"all_animations_max_motextr_{folder}", f"{clip}.max.fbx")
        dst = os.path.join(out, f"{clip}.fbx")
        if not os.path.exists(src):
            print(f"  missing clip {clip}")
            continue
        if force or not os.path.exists(dst):
            shutil.copyfile(src, dst)
    print(f"  {len(CLIPS)} clips")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--force", action="store_true")
    args = parser.parse_args()
    if not os.path.isdir(SOURCE):
        print("ArtSource/Characters not found: nothing to prepare.")
        return 0
    print("Avatars:")
    for group, name in AVATARS:
        prepare_avatar(group, name, args.force)
    print("Animations:")
    prepare_clips(args.force)
    lic = os.path.join(SOURCE, "Animations", "Rocketbox", "LICENSE.md")
    if os.path.exists(lic):
        shutil.copyfile(lic, os.path.join(DEST, "LICENSE-Rocketbox.md"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
