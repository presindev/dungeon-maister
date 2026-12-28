#!/usr/bin/env python3
"""Copies the CC0 assets the renderer uses from game/assets/third_party into game/assets/kits.

Run:  python3 -I game/assets/kits/_tools/build_kits.py
Needs ffmpeg and sips (macOS). Idempotent: existing outputs are skipped unless --force.
PBR sets are normalised to 1K: albedo.jpg, normal.jpg (OpenGL), orm.jpg (R = AO, G = roughness, B = height).
A .import sidecar is written next to each texture so Godot VRAM-compresses it with mipmaps.
"""
import os, shutil, subprocess, sys, glob

HERE = os.path.dirname(os.path.abspath(__file__))
KITS = os.path.dirname(HERE)
SRC = os.path.join(os.path.dirname(KITS), "third_party")
FORCE = "--force" in sys.argv

# key -> (library, asset id)
PBR = {
    "flagstone": ("ambientcg", "PavingStones128"),
    "setts": ("ambientcg", "PavingStones046"),
    "mossy_blocks": ("ambientcg", "PavingStones138"),
    "cobble": ("polyhaven", "cobblestone_floor_04"),
    "mossy_cobble": ("polyhaven", "mossy_cobblestone"),
    "sandstone_tiles": ("ambientcg", "Tiles143"),
    "slab_tiles": ("polyhaven", "slab_tiles"),
    "blocks": ("polyhaven", "medieval_blocks_03"),
    "brick_wall": ("polyhaven", "stone_brick_wall_001"),
    "castle_wall": ("polyhaven", "castle_wall_slates"),
    "rough_wall": ("polyhaven", "rough_block_wall"),
    "rustic_wall": ("polyhaven", "rustic_stone_wall_02"),
    "red_brick": ("ambientcg", "Bricks097"),
    "rock": ("ambientcg", "Rock030"),
    "rock_dark": ("ambientcg", "Rock035"),
    "rock_strata": ("ambientcg", "Rock051"),
    "rock_face": ("polyhaven", "rock_face_03"),
    "rock_blue": ("ambientcg", "Rock058"),
    "grass": ("ambientcg", "Grass004"),
    "grass_wild": ("polyhaven", "leafy_grass"),
    "forest_floor": ("polyhaven", "forrest_ground_01"),
    "forest_moss": ("ambientcg", "Ground068"),
    "ground_grass": ("ambientcg", "Ground037"),
    "dirt": ("ambientcg", "Ground054"),
    "dirt_dark": ("ambientcg", "Ground106"),
    "gravel": ("ambientcg", "Ground109"),
    "mud": ("polyhaven", "brown_mud_03"),
    "mud_leaves": ("polyhaven", "brown_mud_leaves_01"),
    "leaves": ("ambientcg", "Ground078"),
    "sand": ("ambientcg", "Ground080"),
    "snow": ("ambientcg", "Snow006"),
    "moss": ("ambientcg", "Moss002"),
    "planks": ("ambientcg", "WoodFloor043"),
    "planks_dark": ("ambientcg", "Planks037A"),
    "planks_old": ("polyhaven", "weathered_brown_planks"),
    "wood": ("polyhaven", "medieval_wood"),
    "bark": ("ambientcg", "Bark012"),
    "plaster": ("ambientcg", "Plaster001"),
    "fabric": ("ambientcg", "Fabric061"),
    "metal": ("ambientcg", "Metal063"),
    "roof_slate": ("polyhaven", "roof_slates_03"),
    "thatch": ("polyhaven", "thatch_roof_angled"),
}
HDRIS = ["kloofendal_48d_partly_cloudy_puresky", "kloppenheim_06_puresky", "belfast_sunset_puresky",
         "overcast_soil_puresky", "rogland_clear_night"]
SPRITES = ["fire_01", "fire_02", "flame_01", "flame_02", "flame_03", "flame_04", "flame_05", "flame_06", "smoke_01", "smoke_04",
           "smoke_07", "spark_01", "spark_05", "star_01", "star_06", "magic_01", "magic_03", "magic_05", "light_01",
           "circle_05", "twirl_01", "twirl_02", "trace_01", "dirt_01", "flare_01", "symbol_01", "symbol_02"]

def run(*args):
    subprocess.run(args, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

def write_import(path, normal=False, srgb_hint=False):
    imp = path + ".import"
    if os.path.exists(imp) and not FORCE: return
    rel = "res://" + os.path.relpath(path, os.path.dirname(os.path.dirname(KITS))).replace(os.sep, "/")
    with open(imp, "w") as f:
        f.write('[remap]\n\nimporter="texture"\ntype="CompressedTexture2D"\n\n[deps]\n\nsource_file="%s"\n\n[params]\n\n' % rel)
        f.write('compress/mode=2\ncompress/high_quality=false\ncompress/normal_map=%d\nmipmaps/generate=true\ndetect_3d/compress_to=0\n' % (1 if normal else 2))

def find(lib, asset, *tags):
    d = os.path.join(SRC, lib, asset) if lib == "ambientcg" else os.path.join(SRC, lib, "textures", asset)
    for t in tags:
        m = [p for p in glob.glob(os.path.join(d, "*")) if t in os.path.basename(p)]
        if m: return m[0]
    return None

def pbr():
    for key, (lib, asset) in PBR.items():
        out = os.path.join(KITS, "pbr", key)
        os.makedirs(out, exist_ok=True)
        col = find(lib, asset, "_Color", "_diff_")
        nor = find(lib, asset, "_NormalGL", "_nor_gl_")
        rough = find(lib, asset, "_Roughness", "_rough_")
        ao = find(lib, asset, "_AmbientOcclusion", "_ao_")
        disp = find(lib, asset, "_Displacement", "_disp_")
        if not (col and nor and rough): raise SystemExit("missing maps for " + key)
        a, n, o = (os.path.join(out, x) for x in ("albedo.jpg", "normal.jpg", "orm.jpg"))
        if FORCE or not os.path.exists(a):
            run("ffmpeg", "-y", "-i", col, "-vf", "scale=1024:1024:flags=lanczos", "-q:v", "3", a)
        if FORCE or not os.path.exists(n):
            run("ffmpeg", "-y", "-i", nor, "-vf", "scale=1024:1024:flags=lanczos", "-pix_fmt", "yuvj444p", "-q:v", "2", n)
        if FORCE or not os.path.exists(o):
            ins, graph, idx = [], [], 0
            def src(path, fallback):
                nonlocal idx
                if path:
                    ins.extend(["-i", path]); graph.append("[%d:v]scale=1024:1024:flags=lanczos,format=gray,setsar=1[c%d]" % (idx, idx))
                    idx += 1
                    return "[c%d]" % (idx - 1)
                name = "f" + fallback
                graph.append("color=c=%s:s=1024x1024,format=gray,setsar=1,trim=end_frame=1[%s]" % (fallback, name))
                return "[%s]" % name
            g, b, r = src(rough, "gray"), src(disp, "gray"), src(ao, "white")
            graph.append("%s%s%smergeplanes=0x001020:gbrp[o]" % (g, b, r))
            run("ffmpeg", "-y", *ins, "-filter_complex", ";".join(graph), "-map", "[o]", "-frames:v", "1",
                "-pix_fmt", "yuvj444p", "-q:v", "3", o)
        write_import(a); write_import(n, normal=True); write_import(o)
        with open(os.path.join(out, "SOURCE.txt"), "w") as f:
            url = "https://ambientcg.com/view?id=" + asset if lib == "ambientcg" else "https://polyhaven.com/a/" + asset
            f.write("%s — %s — CC0 1.0 — %s\nResized to 1K; orm.jpg packs R=AO, G=roughness, B=displacement.\n" % (asset, lib, url))
    shutil.copy(os.path.join(SRC, "ambientcg", "LICENSE.txt"), os.path.join(KITS, "pbr", "LICENSE-ambientcg.txt"))
    shutil.copy(os.path.join(SRC, "polyhaven", "LICENSE.txt"), os.path.join(KITS, "pbr", "LICENSE-polyhaven.txt"))

def megakit(src_rel, dst_rel, lic):
    src, dst = os.path.join(SRC, src_rel), os.path.join(KITS, dst_rel)
    os.makedirs(dst, exist_ok=True)
    for p in sorted(glob.glob(os.path.join(src, "*"))):
        q = os.path.join(dst, os.path.basename(p))
        if os.path.exists(q) and not FORCE: continue
        shutil.copy(p, q)
        if q.endswith(".png") and ("Normal" in q or "ORM" in q or "Roughness" in q):
            w = subprocess.run(["sips", "-g", "pixelWidth", q], capture_output=True, text=True).stdout
            if "2048" in w: run("sips", "-Z", "1024", q)
    shutil.copy(os.path.join(SRC, lic), os.path.join(dst, "License.txt"))

def misc():
    sky = os.path.join(KITS, "sky"); os.makedirs(sky, exist_ok=True)
    for h in HDRIS:
        q = os.path.join(sky, h + ".hdr")
        if not os.path.exists(q): shutil.copy(os.path.join(SRC, "polyhaven", "hdris", h + "_2k.hdr"), q)
    shutil.copy(os.path.join(SRC, "polyhaven", "LICENSE.txt"), os.path.join(sky, "LICENSE-polyhaven.txt"))
    fx = os.path.join(KITS, "fx"); os.makedirs(fx, exist_ok=True)
    for s in SPRITES:
        q = os.path.join(fx, s + ".png")
        if not os.path.exists(q):
            shutil.copy(os.path.join(SRC, "kenney", "particle-pack", "PNG_Transparent", s + ".png"), q)
            run("sips", "-Z", "256", q)
    shutil.copy(os.path.join(SRC, "kenney", "particle-pack", "License.txt"), os.path.join(fx, "License-kenney-particle-pack.txt"))

pbr()
megakit("quaternius/fantasy-props-megakit/Exports/glTF", "quaternius/props", "quaternius/fantasy-props-megakit/License_Standard.txt")
megakit("quaternius/medieval-village-megakit/glTF", "quaternius/village", "quaternius/medieval-village-megakit/License_Standard.txt")
megakit("quaternius/stylized-nature-megakit/glTF", "quaternius/nature", "quaternius/stylized-nature-megakit/License_Standard.txt")
misc()
print("kits built")
