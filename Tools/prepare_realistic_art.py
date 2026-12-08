"""
Prepares the realistic CC0 art in ArtSource/ (git-ignored raw downloads) for Unity.

    python Tools/prepare_realistic_art.py

Writes only the files the game uses to Assets/_Game/Art/Realistic/:
  Textures/<id>/<id>_albedo.jpg   base color (resized)
  Textures/<id>/<id>_normal.jpg   OpenGL normal map (Unity convention)
  Textures/<id>/<id>_mask.png     URP Lit metallic/smoothness map: R = metallic, G = ambient occlusion,
                                  A = smoothness (1 - roughness); assigned as metallic and occlusion map
  Textures/<id>/<id>_detail.jpg   grey detail albedo centered on 50 % (facade plaster/stone/brick only)
  Sky/<id>.hdr                    HDRI skies (imported as cubemaps)
  Vegetation/leaf_cluster_*.png   leaf-cluster cards composed from the scanned tree leaves (RGBA)
  Vegetation/bark_albedo.jpg      tree bark
  Models/<id>/<id>.fbx + maps     props: <material>_albedo/_normal/_mask per material; the glTF
                                  texture set (PNG/JPG) is downloaded from Poly Haven when missing

Files that already exist are kept unless --force is given, so a fresh clone (without ArtSource/)
never needs this script: the prepared files are committed.
"""
import argparse
import json
import math
import os
import random
import shutil
import sys
import urllib.request

from PIL import Image, ImageOps, ImageStat

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
SOURCE = os.path.join(ROOT, "ArtSource")
DEST = os.path.join(ROOT, "Assets", "_Game", "Art", "Realistic")

# id -> (output size, make a facade detail map)
TEXTURES = {
    "clean_asphalt": (1024, False),
    "concrete_pavers_02": (1024, False),
    "concrete_wall_009": (1024, False),
    "grass005": (1024, False),
    "dry_ground_rocks": (1024, False),
    "white_stucco": (1024, True),
    "sandstone_blocks_08": (1024, True),
    "red_brick": (1024, True),
    "bitumen": (1024, False),
    "interior_tiles": (2048, False),
    "beige_wall_001": (1024, False),
    "oak_veneer_01": (1024, False),
    "metal009": (1024, False),
    "cardboard004": (1024, False),
    "officeceiling001": (1024, False),
}

SKIES = [
    "kloofendal_48d_partly_cloudy_puresky",
    "qwantani_sunset_puresky",
    "kloppenheim_02_puresky",
]


def find_map(folder, suffixes):
    for name in sorted(os.listdir(folder)):
        lower = name.lower()
        for suffix in suffixes:
            if suffix in lower and lower.endswith((".jpg", ".png")):
                return os.path.join(folder, name)
    return None


def fit(image, size):
    return image if image.size == (size, size) else image.resize((size, size), Image.LANCZOS)


def prepare_texture(tex_id, size, detail, force):
    src = os.path.join(SOURCE, "Textures", tex_id)
    out = os.path.join(DEST, "Textures", tex_id)
    if not os.path.isdir(src):
        print(f"  skip {tex_id}: not in ArtSource")
        return
    os.makedirs(out, exist_ok=True)

    albedo_path = os.path.join(out, f"{tex_id}_albedo.jpg")
    normal_path = os.path.join(out, f"{tex_id}_normal.jpg")
    mask_path = os.path.join(out, f"{tex_id}_mask.png")
    detail_path = os.path.join(out, f"{tex_id}_detail.jpg")
    wanted = [albedo_path, normal_path, mask_path] + ([detail_path] if detail else [])
    if not force and all(os.path.exists(p) for p in wanted):
        print(f"  keep {tex_id}")
        return

    diff = Image.open(find_map(src, ["_diff", "_color"])).convert("RGB")
    albedo = fit(diff, size)
    albedo.save(albedo_path, quality=90, optimize=True)

    normal = fit(Image.open(find_map(src, ["_nor_gl", "_normalgl"])).convert("RGB"), size)
    normal.save(normal_path, quality=95, optimize=True)

    rough_file = find_map(src, ["_rough"])
    ao_file = find_map(src, ["_ao", "_ambientocclusion"])
    metal_file = find_map(src, ["_metal"])
    rough = fit(Image.open(rough_file).convert("L"), size) if rough_file else Image.new("L", (size, size), 180)
    smooth = ImageOps.invert(rough)
    ao = fit(Image.open(ao_file).convert("L"), size) if ao_file else Image.new("L", (size, size), 255)
    metal = fit(Image.open(metal_file).convert("L"), size) if metal_file else Image.new("L", (size, size), 0)
    blank = Image.new("L", (size, size), 0)
    Image.merge("RGBA", (metal, ao, blank, smooth)).save(mask_path, optimize=True)

    if detail:
        # Grey around 50 % so URP's x2 detail multiply keeps the facade color on average.
        grey = albedo.convert("L")
        mean = ImageStat.Stat(grey).mean[0]
        contrast = 1.35
        grey = grey.point(lambda v: max(0, min(255, int(round(128 + (v - mean) * contrast)))))
        grey.save(detail_path, quality=90, optimize=True)

    print(f"  made {tex_id} ({size}px)")


def prepare_sky(sky_id, force):
    folder = os.path.join(SOURCE, "HDRI", sky_id)
    out_dir = os.path.join(DEST, "Sky")
    os.makedirs(out_dir, exist_ok=True)
    out = os.path.join(out_dir, f"{sky_id}.hdr")
    if os.path.exists(out) and not force:
        print(f"  keep sky {sky_id}")
        return
    if not os.path.isdir(folder):
        print(f"  skip sky {sky_id}: not in ArtSource")
        return
    hdr = [f for f in os.listdir(folder) if f.endswith(".hdr")]
    if not hdr:
        print(f"  skip sky {sky_id}: no .hdr")
        return
    shutil.copyfile(os.path.join(folder, hdr[0]), out)
    print(f"  copied sky {sky_id}")


MODELS = [
    "metal_trash_can", "planter_box_01", "utility_box_01", "CashRegister_01", "WetFloorSign_01",
    "plastic_crate_01", "hand_truck", "trashbag", "plastic_monobloc_chair_01", "cardboard_box_01",
]


def fetch(url, path):
    request = urllib.request.Request(url, headers={"User-Agent": "asset-fetch/1.0"})
    with urllib.request.urlopen(request, timeout=60) as response, open(path, "wb") as out:
        out.write(response.read())


def leaf_sprites(tree_id):
    folder = os.path.join(SOURCE, "Models", tree_id, "textures")
    diff = Image.open(os.path.join(folder, f"{tree_id}_leaves_diff_1k.png")).convert("RGB")
    alpha = Image.open(os.path.join(folder, f"{tree_id}_leaves_alpha_1k.png")).convert("L")
    rgba = diff.copy()
    rgba.putalpha(alpha)
    sprites = []
    w, h = rgba.size
    for top, bottom in ((0, h // 2), (h // 2, h)):
        # Columns that hold leaf pixels split the row into single leaves.
        band = alpha.crop((0, top, w, bottom))
        cols = [max(band.crop((x, 0, x + 1, band.size[1])).getdata()) > 128 for x in range(w)]
        x = 0
        while x < w:
            if cols[x]:
                start = x
                while x < w and cols[x]:
                    x += 1
                if x - start > 20:
                    leaf = rgba.crop((start, top, x, bottom))
                    box = leaf.getchannel("A").getbbox()
                    if box:
                        sprites.append(leaf.crop(box))
            x += 1
    return sprites


def make_leaf_cluster(out_path, sprites, seed, tint):
    size = 512
    rng = random.Random(seed)
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    center = size / 2
    for i in range(520):
        # Denser in the middle, leaves further out are a bit lighter (sun side) or darker (inside).
        r = (rng.random() ** 0.6) * size * 0.43
        a = rng.random() * math.tau
        x, y = center + math.cos(a) * r, center + math.sin(a) * r
        leaf = rng.choice(sprites)
        length = rng.uniform(46, 78)
        scale = length / max(leaf.size)
        leaf = leaf.resize((max(2, int(leaf.size[0] * scale)), max(2, int(leaf.size[1] * scale))), Image.LANCZOS)
        leaf = leaf.rotate(rng.uniform(0, 360), resample=Image.BICUBIC, expand=True)
        shade = 0.62 + 0.38 * (1 - r / (size * 0.43)) * rng.uniform(0.75, 1.1)
        rgb = leaf.convert("RGB").point(lambda v, s=shade: int(min(255, v * s)))
        r_, g_, b_ = rgb.split()
        r_ = r_.point(lambda v: int(min(255, v * tint[0])))
        g_ = g_.point(lambda v: int(min(255, v * tint[1])))
        b_ = b_.point(lambda v: int(min(255, v * tint[2])))
        shaded = Image.merge("RGBA", (r_, g_, b_, leaf.getchannel("A")))
        canvas.alpha_composite(shaded, (int(x - leaf.size[0] / 2), int(y - leaf.size[1] / 2)))
    canvas.save(out_path, optimize=True)


def prepare_vegetation(force):
    out = os.path.join(DEST, "Vegetation")
    os.makedirs(out, exist_ok=True)
    jobs = [
        ("leaf_cluster_a.png", "island_tree_01", 11, (1.0, 1.0, 1.0)),
        ("leaf_cluster_b.png", "island_tree_02", 23, (0.92, 1.02, 0.86)),
        ("leaf_cluster_c.png", "island_tree_01", 37, (1.05, 1.0, 0.8)),
    ]
    for name, tree, seed, tint in jobs:
        path = os.path.join(out, name)
        if os.path.exists(path) and not force:
            print(f"  keep {name}")
            continue
        make_leaf_cluster(path, leaf_sprites(tree), seed, tint)
        print(f"  made {name}")
    bark = os.path.join(out, "bark_albedo.jpg")
    if force or not os.path.exists(bark):
        src = os.path.join(SOURCE, "Models", "island_tree_01", "textures", "island_tree_01_diff_1k.jpg")
        fit(Image.open(src).convert("RGB"), 512).save(bark, quality=90)
        print("  made bark_albedo.jpg")


def prepare_model(model_id, force):
    src = os.path.join(SOURCE, "Models", model_id)
    out = os.path.join(DEST, "Models", model_id)
    fbx = os.path.join(src, f"{model_id}_1k.fbx")
    if not os.path.exists(fbx):
        print(f"  skip {model_id}: no FBX in ArtSource")
        return
    os.makedirs(out, exist_ok=True)
    target_fbx = os.path.join(out, f"{model_id}.fbx")
    if os.path.exists(target_fbx) and not force:
        print(f"  keep {model_id}")
        return

    # The glTF texture set is PNG/JPG (the FBX set has EXR maps that PIL cannot read).
    tex_dir = os.path.join(src, "gltf_textures")
    os.makedirs(tex_dir, exist_ok=True)
    request = urllib.request.Request(f"https://api.polyhaven.com/files/{model_id}", headers={"User-Agent": "asset-fetch/1.0"})
    files = json.load(urllib.request.urlopen(request, timeout=60))
    include = files["gltf"]["1k"]["gltf"]["include"]
    for rel, info in include.items():
        name = os.path.basename(rel)
        if not name.lower().endswith((".jpg", ".png")):
            continue
        path = os.path.join(tex_dir, name)
        if not os.path.exists(path):
            fetch(info["url"], path)

    # Group maps by material prefix: <prefix>_<map>_1k.<ext>.
    sets = {}
    for name in os.listdir(tex_dir):
        stem = os.path.splitext(name)[0]
        if not stem.endswith("_1k"):
            continue
        stem = stem[:-3]
        for key in ("diff", "nor_gl", "arm", "opacity", "alpha"):
            if stem.endswith("_" + key):
                sets.setdefault(stem[: -len(key) - 1], {})[key] = os.path.join(tex_dir, name)
    for prefix, maps in sets.items():
        if "diff" not in maps:
            continue
        diff = Image.open(maps["diff"]).convert("RGB")
        size = diff.size[0]
        opacity = maps.get("opacity") or maps.get("alpha")
        if opacity:
            rgba = diff.copy()
            rgba.putalpha(Image.open(opacity).convert("L").resize(diff.size))
            rgba.save(os.path.join(out, f"{prefix}_albedo.png"), optimize=True)
        else:
            diff.save(os.path.join(out, f"{prefix}_albedo.jpg"), quality=90)
        if "nor_gl" in maps:
            Image.open(maps["nor_gl"]).convert("RGB").save(os.path.join(out, f"{prefix}_normal.jpg"), quality=95)
        if "arm" in maps:
            ao, rough, metal = Image.open(maps["arm"]).convert("RGB").resize((size, size)).split()
            blank = Image.new("L", (size, size), 0)
            Image.merge("RGBA", (metal, ao, blank, ImageOps.invert(rough))).save(
                os.path.join(out, f"{prefix}_mask.png"), optimize=True)
    shutil.copyfile(fbx, target_fbx)
    print(f"  made {model_id} ({len(sets)} material(s))")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--force", action="store_true", help="rebuild files that already exist")
    args = parser.parse_args()
    if not os.path.isdir(SOURCE):
        print("ArtSource/ not found: nothing to prepare (the prepared files in Assets are used as they are).")
        return 0
    print("Textures:")
    for tex_id, (size, detail) in TEXTURES.items():
        prepare_texture(tex_id, size, detail, args.force)
    print("Skies:")
    for sky_id in SKIES:
        prepare_sky(sky_id, args.force)
    print("Vegetation:")
    prepare_vegetation(args.force)
    print("Models:")
    for model_id in MODELS:
        prepare_model(model_id, args.force)
    return 0


if __name__ == "__main__":
    sys.exit(main())
