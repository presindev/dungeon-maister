#!/usr/bin/env python3
"""Writes the theme kit JSON files. Edit here and re-run (python3 -I make_themes.py), or edit the JSON directly
if you no longer want it generated. Field reference: game/scripts/World/ThemeKit.cs."""
import json, os
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")

def S(a, scale=4, **kw):
    d = {"a": a, "scale": scale}; d.update(kw); return d

# ---- surface palettes ---------------------------------------------------------------------------------------
INDOOR_COMMON = {
    "WoodPlanks": S("planks_dark", 3.2, macro=0.18),
    "Carpet": S("fabric", 1.6, tint="#7a2a2a", macro=0.1),
    "Dirt": S("dirt_dark", 4, b="gravel", blend=0.25),
    "Mud": S("mud", 4, wet=0.6),
    "Sand": S("sand", 4),
    "Gravel": S("gravel", 4),
    "Moss": S("moss", 3, tint="#8a9a66", b="forest_moss", b_scale=3, b_tint="#8f9870", blend=0.45, normal=1.5),
    "Rock": S("rock_dark", 5),
    "Ash": S("dirt_dark", 4, tint="#55504c"),
    "Snow": S("snow", 4), "Ice": S("snow", 5, tint="#a8d4ea", rough=0.25),
    "Grass": S("grass_wild", 4), "TallGrass": S("grass_wild", 4), "Leaves": S("leaves", 4),
    "Lava": S("rock_dark", 4, tint="#ff7a30", glow=3.0, glow_tint="#ff4a10"),
}
OUTDOOR = {
    "default": S("grass", 5),
    "Grass": S("grass", 5, macro=0.3), "TallGrass": S("grass", 5, macro=0.35, tint="#a4ac7c", rough=1.3),
    "Dirt": S("dirt", 4.5), "Mud": S("mud", 4, wet=0.55), "Sand": S("sand", 4), "Gravel": S("gravel", 4),
    "Cobble": S("cobble", 4), "Flagstone": S("flagstone", 4), "Stone": S("setts", 4),
    "Leaves": S("forest_floor", 5), "Moss": S("forest_moss", 4), "Rock": S("rock", 6),
    "Snow": S("snow", 5), "Ice": S("snow", 5, tint="#a8d4ea", rough=0.25), "Ash": S("dirt_dark", 4, tint="#5a5450"),
    "WoodPlanks": S("planks_old", 3.2), "Carpet": S("fabric", 1.6, tint="#7a2a2a"),
    "Lava": S("rock_dark", 4, tint="#ff7a30"), "Bridge": S("planks_old", 3),
}

GRASS = lambda d=5.0, tint="#a4b486", on=("Grass", "TallGrass"): {"scenes": ["nature/Grass_Common_Short", "nature/Grass_Common_Short", "nature/Grass_Common_Tall"], "on": list(on), "density": d, "scale_range": [0.28, 0.5], "where": "playable", "patchy": 0.35, **({"tint": tint} if tint else {})}
TALLGRASS = lambda d=3.0, tint="#8f9c70": {"scenes": ["nature/Grass_Common_Tall", "nature/Grass_Common_Tall", "nature/Grass_Wispy_Tall"], "on": ["TallGrass"], "density": d, "scale_range": [0.5, 0.75], "where": "playable", "patchy": 0.15, **({"tint": tint} if tint else {})}
MARGIN_GRASS = lambda d=1.6, tint="#9fae80": {"scenes": ["nature/Grass_Common_Tall", "nature/Grass_Common_Short"], "density": d * 0.7, "scale_range": [0.45, 0.8], "where": "margin", "patchy": 0.4, **({"tint": tint} if tint else {})}
FLOWERS = lambda d=0.22: {"scenes": ["nature/Flower_3_Group", "nature/Flower_4_Group", "nature/Flower_3_Single", "nature/Clover_1"], "on": ["Grass", "TallGrass"], "density": d, "scale_range": [0.28, 0.42], "where": "playable", "patchy": 0.8}
PEBBLES = lambda d=0.25, on=(): {"scenes": ["nature/Pebble_Round_1", "nature/Pebble_Round_3", "nature/Pebble_Square_2", "nature/Pebble_Square_5", "nature/Pebble_Round_5"], "on": list(on), "density": d, "scale_range": [0.6, 1.6], "where": "playable", "foliage": False, "patchy": 0.5}
def TREES(scenes, d=0.035, mind=0.0, scale=(0.9, 1.4), tint=None, where="margin"):
    return {"scenes": scenes, "density": d, "scale_range": list(scale), "where": where, "patchy": 0.1, "shadow": True, "min_distance": mind, **({"tint": tint} if tint else {})}
ROCKS = lambda d=0.012: {"scenes": ["nature/Rock_Medium_1", "nature/Rock_Medium_2", "nature/Rock_Medium_3"], "density": d, "scale_range": [0.3, 0.9], "where": "margin", "foliage": False, "patchy": 0.3, "shadow": True}
BUSHES = lambda d=0.05, tint="#9aa878": {"scenes": ["nature/Bush_Common_Flowers", "nature/Plant_1_Big", "nature/Plant_7_Big"], "density": d, "scale_range": [0.6, 1.1], "where": "margin", "patchy": 0.35, "shadow": True, **({"tint": tint} if tint else {})}
FERNS = lambda d=0.12, where="margin": {"scenes": ["nature/Fern_1", "nature/Plant_1"], "density": d, "scale_range": [0.14, 0.24], "where": where, "patchy": 0.5}
COMMON = ["nature/CommonTree_1", "nature/CommonTree_2", "nature/CommonTree_3", "nature/CommonTree_4", "nature/CommonTree_5"]
PINES = ["nature/Pine_1", "nature/Pine_2", "nature/Pine_3", "nature/Pine_4", "nature/Pine_5"]
TWISTED = ["nature/TwistedTree_1", "nature/TwistedTree_2", "nature/TwistedTree_3", "nature/TwistedTree_4", "nature/TwistedTree_5"]
DEAD = ["nature/DeadTree_1", "nature/DeadTree_2", "nature/DeadTree_3", "nature/DeadTree_4"]

T = {}

T["stone_dungeon"] = {
    "aliases": ["brick_dungeon", "dwarven_halls", "flooded_dungeon", "brick_sewer", "ancient_aqueduct", "dwarven_mine"],
    "kinds": ["dungeon", "sewer"], "family": "built",
    "surfaces": {**INDOOR_COMMON,
        "default": S("blocks", 3.2, tint="#b9b4ae", b="mossy_blocks", b_scale=4, b_tint="#8f9484", blend=0.2, wet=0.22, macro=0.3),
        "Stone": S("setts", 3.5, tint="#a6a29c", b="mossy_blocks", b_scale=4, b_tint="#8f9484", blend=0.2, wet=0.25, macro=0.3),
        "Flagstone": S("blocks", 3.2, tint="#b9b4ae", b="mossy_blocks", b_scale=4, b_tint="#8f9484", blend=0.2, wet=0.22, macro=0.3),
        "Cobble": S("cobble", 4, b="mossy_cobble", blend=0.3, wet=0.3),
        "channel": S("mossy_blocks", 3.5, b="moss", blend=0.45, wet=0.9, tint="#9aa69a"),
    },
    "wall": S("rough_wall", 4.4, b="mossy_blocks", b_scale=4, b_tint="#7f8674", blend=0.22, blend_low=0.8, macro=0.3, height=3.4, jitter=0.04, bevel=0.14, trim=True, tint="#a8a49e"),
    "water": {"shallow": "#3f8a80", "deep": "#0b2a33", "clarity": 2.0, "murk": 0.3, "caustics": 1.1, "flow": [0.1, 0.03], "foam_amount": 0.12, "foam": "#8fa4a4"},
    "env": {"ambient": "#5c6676", "ambient_energy": 0.4, "fog_color": "#8a96ac", "fog_density": 1.4, "void": "#020304"},
}

T["crypt"] = {
    "aliases": ["bone_crypt", "royal_tomb", "catacombs", "dark_temple"], "kinds": ["crypt"], "family": "built",
    "surfaces": {**INDOOR_COMMON,
        "default": S("setts", 4.5, b="dirt_dark", blend=0.18, tint="#8a8f98", macro=0.3, wet=0.15),
        "Stone": S("setts", 4.5, b="dirt_dark", blend=0.18, tint="#8a8f98", macro=0.3, wet=0.15),
        "Flagstone": S("sandstone_tiles", 4, tint="#8f949c", b="dirt_dark", blend=0.15),
        "Cobble": S("setts", 4, tint="#8a8f98"),
        "channel": S("mossy_blocks", 3.5, wet=0.9, tint="#7f8a90"),
    },
    "wall": S("blocks", 4.0, b="rock_dark", blend=0.2, blend_low=0.6, tint="#8d929c", height=3.6, jitter=0.03, bevel=0.16, trim=True),
    "water": {"shallow": "#2f6a78", "deep": "#06171f", "clarity": 1.6, "murk": 0.4, "caustics": 0.9, "caustic_color": "#8fb8ff", "foam_amount": 0.1, "foam": "#8fa4b4"},
    "env": {"ambient": "#5a6480", "ambient_energy": 0.36, "fog_color": "#7f90b4", "fog_density": 1.6, "void": "#010203"},
}

T["temple"] = {
    "aliases": ["marble_temple", "sun_temple", "sunken_temple"], "kinds": ["temple"], "family": "built",
    "surfaces": {**INDOOR_COMMON,
        "default": S("sandstone_tiles", 4, tint="#d8d0c0", macro=0.15, rough=0.75),
        "Stone": S("sandstone_tiles", 4, tint="#d8d0c0", macro=0.15, rough=0.75),
        "Flagstone": S("slab_tiles", 4, tint="#cfc8ba", rough=0.8),
        "Carpet": S("fabric", 1.6, tint="#8a2430", macro=0.1),
        "channel": S("sandstone_tiles", 3.5, wet=0.9, tint="#a8b4b0"),
    },
    "wall": S("blocks", 4.2, tint="#d4ccbc", height=3.9, jitter=0.02, bevel=0.16, trim=True, macro=0.15),
    "water": {"shallow": "#4fa8a8", "deep": "#0e3a48", "clarity": 3.0, "murk": 0.08, "caustics": 1.3, "foam_amount": 0.1, "foam": "#a8b8b8"},
    "env": {"ambient": "#7a7f96", "ambient_energy": 0.5, "fog_color": "#b4b09c", "fog_density": 0.8, "void": "#030304"},
    "objects": {"pillar": {"proc": "pillar", "tint": "#e8e0d0"}},
}

T["cave"] = {
    "aliases": ["limestone_cave", "crystal_cave", "fungal_cave", "ice_cave", "lava_cave"], "kinds": ["cave"], "family": "cave",
    "surfaces": {**INDOOR_COMMON,
        "default": S("rock", 5, tint="#b4b0aa", b="rock_strata", b_scale=6, blend=0.3, wet=0.3), "Rock": S("rock", 5, tint="#b4b0aa", b="rock_strata", b_scale=6, blend=0.3, wet=0.3), "Stone": S("rock_strata", 5, wet=0.2),
        "Dirt": S("dirt_dark", 4, wet=0.2), "Gravel": S("gravel", 4, tint="#8a8680"), "Mud": S("mud", 4, wet=0.7),
        "Moss": S("moss", 3, tint="#8fa890"), "Sand": S("sand", 4, tint="#b0a890"),
    },
    "wall": S("rock_face", 6, b="rock_strata", b_scale=5, blend=0.35, tint="#8f8a86", height=4.2, macro=0.35),
    "water": {"shallow": "#2f9a94", "deep": "#06262e", "clarity": 3.2, "murk": 0.05, "caustics": 0.8, "caustic_color": "#8fe8e0", "wave": 0.5, "flow": [0.03, 0.02], "foam_amount": 0.08, "foam": "#7fb0b0"},
    "terrain": {"margin": 3, "relief": 0, "margin_surface": "Rock", "scatter": [
        {"scenes": ["nature/Pebble_Round_1", "nature/Pebble_Square_2", "nature/Pebble_Square_5", "nature/Pebble_Round_4"], "density": 0.09, "scale_range": [0.6, 1.5], "where": "playable", "foliage": False, "patchy": 0.6, "tint": "#6a6866"},
        {"scenes": ["nature/Mushroom_Common"], "on": ["Moss", "Dirt", "Mud"], "density": 0.2, "scale_range": [0.5, 1.0], "where": "playable", "foliage": False, "patchy": 0.7},
    ]},
    "env": {"ambient": "#7c7a78", "ambient_energy": 1.0, "fog_color": "#56707e", "fog_density": 0.7, "void": "#010203", "exposure": 1.18},
}

T["mine"] = {
    "aliases": ["timber_mine", "abandoned_mine"], "kinds": ["mine"], "family": "cave",
    "surfaces": {**INDOOR_COMMON, "default": S("dirt_dark", 4, b="gravel", blend=0.35), "Rock": S("rock_strata", 5), "Stone": S("rock_strata", 5),
                 "Dirt": S("dirt_dark", 4, b="gravel", blend=0.35), "Gravel": S("gravel", 4), "WoodPlanks": S("planks_old", 3.2)},
    "wall": S("rock_strata", 6, b="rock", blend=0.3, tint="#9a8e80", height=3.6, macro=0.35),
    "water": {"shallow": "#4f7a6a", "deep": "#10261f", "clarity": 1.4, "murk": 0.5, "caustics": 0.6},
    "terrain": {"margin": 3, "relief": 0, "margin_surface": "Rock", "scatter": [
        {"scenes": ["nature/Pebble_Square_1", "nature/Pebble_Square_2", "nature/Pebble_Square_5", "nature/Pebble_Square_6"], "density": 0.12, "scale_range": [0.6, 1.5], "where": "playable", "foliage": False, "patchy": 0.5, "tint": "#6a645e"}]},
    "env": {"ambient": "#5f5a58", "ambient_energy": 0.32, "fog_color": "#8f8478", "fog_density": 1.0, "void": "#020202"},
}

T["wild_forest"] = {
    "aliases": ["pine_forest", "autumn_forest", "dark_forest", "birch_grove", "country_road", "mountain_pass", "coast_road", "forest_road", "war_camp", "bandit_camp", "caravan_camp", "hunter_camp"],
    "kinds": ["forest", "road", "camp"], "family": "outdoor",
    "surfaces": {**OUTDOOR, "default": S("grass", 5), "Grass": S("grass", 5, macro=0.35), "TallGrass": S("ground_grass", 5, tint="#b8c890", macro=0.35)},
    "wall": S("rustic_wall", 4, b="moss", blend=0.3, blend_up=0.7, height=2.6, jitter=0.08, ruin=0.6),
    "water": {"shallow": "#3f9a8a", "deep": "#0c3038", "clarity": 2.2, "murk": 0.18, "caustics": 1.0, "flow": [0.25, 0.08], "foam_amount": 0.32},
    "terrain": {"margin": 13, "relief": 2.6, "margin_surface": "Leaves", "cliff": S("rock", 6, tint="#a09a90"), "scatter": [
        GRASS(5.5), TALLGRASS(3.5), FLOWERS(0.25), PEBBLES(0.12, ("Dirt", "Gravel", "Leaves")),
        FERNS(0.18, "playable") | {"on": ["Leaves", "Moss"]},
        TREES(COMMON + PINES[:2], 0.045, 1.0, (1.0, 1.6)), TREES(COMMON, 0.035, 0, (0.9, 1.3), where="thicket"),
        BUSHES(0.07), FERNS(0.2), MARGIN_GRASS(1.2), ROCKS(0.01),
    ]},
    "env": {"fog_color": "#b8c4b0", "fog_density": 1.0},
}

T["swamp"] = {
    "aliases": ["mire", "mangrove", "dead_marsh"], "kinds": ["swamp"], "family": "outdoor",
    "surfaces": {**OUTDOOR, "default": S("mud_leaves", 4.5, wet=0.5), "Grass": S("grass_wild", 5, tint="#8a9468"), "TallGrass": S("grass_wild", 5, tint="#7f8a5a"),
                 "Mud": S("mud", 4, wet=0.75), "Dirt": S("mud_leaves", 4.5, wet=0.4), "Moss": S("forest_moss", 4, tint="#8f9a70", wet=0.3), "Leaves": S("mud_leaves", 4.5, wet=0.3)},
    "wall": S("rustic_wall", 4, b="moss", blend=0.5, blend_up=0.7, height=2.4, jitter=0.08, ruin=0.7),
    "water": {"shallow": "#5a6a3a", "deep": "#141c10", "clarity": 0.8, "murk": 0.85, "caustics": 0.15, "flow": [0.015, 0.01], "wave": 0.35, "foam_amount": 0.15, "foam": "#9aa878"},
    "terrain": {"margin": 13, "relief": 1.0, "margin_surface": "Mud", "cliff": S("rock_dark", 6, tint="#8a8a78"), "scatter": [
        GRASS(3.5, "#9aa070"), TALLGRASS(3.0, "#8f9868"), PEBBLES(0.1, ("Mud", "Dirt")),
        {"scenes": ["nature/Grass_Wispy_Tall", "nature/Grass_Common_Tall"], "on": ["Mud", "Moss", "Dirt", "Leaves"], "density": 0.8, "scale_range": [0.5, 0.9], "where": "playable", "patchy": 0.6, "tint": "#8a9060"},
        TREES(TWISTED, 0.012, 2.0, (0.45, 0.7), "#7f8a60"), TREES(DEAD, 0.02, 0.5, (0.5, 0.9)), TREES(DEAD[:2] + TWISTED[:2], 0.02, 0, (0.4, 0.6), "#7f8a60", where="thicket"),
        BUSHES(0.04, "#8a8f5a"), MARGIN_GRASS(1.4, "#8a9060"), FERNS(0.15),
    ]},
    "env": {"fog_color": "#6a7562", "fog_density": 1.5},
}

T["timber_village"] = {
    "aliases": ["stone_hamlet", "fishing_village", "frontier_town"], "kinds": ["village"], "family": "outdoor",
    "surfaces": {**OUTDOOR, "Cobble": S("cobble", 4, b="dirt", blend=0.12, tint="#aaa298"), "Dirt": S("dirt", 4.5, b="gravel", blend=0.2, tint="#b8ac9c"),
                 "WoodPlanks": S("planks", 3.2), "Stone": S("flagstone", 4), "Flagstone": S("flagstone", 4)},
    "wall": S("rustic_wall", 4, height=2.8, jitter=0.05),
    "water": {"shallow": "#3f9a9a", "deep": "#0c3040", "clarity": 2.4, "murk": 0.15, "caustics": 1.0, "flow": [0.18, 0.06]},
    "terrain": {"margin": 13, "relief": 2.0, "margin_surface": "Grass", "cliff": S("rock", 6), "scatter": [
        GRASS(4.0), TALLGRASS(3.0), FLOWERS(0.3), PEBBLES(0.05, ("Dirt",)),
        TREES(COMMON, 0.03, 3.0, (1.0, 1.5)), TREES(COMMON, 0.03, 0, (0.9, 1.2), where="thicket"), BUSHES(0.05), MARGIN_GRASS(1.5), ROCKS(0.006),
    ]},
    "building": {"facade": "plaster", "roofs": True, "inner": S("plaster", 3, tint="#cfc3ac")},
    "env": {"fog_color": "#c4ccd0", "fog_density": 0.8},
}

INTERIOR_OBJECTS = {}
T["interior_tavern"] = {
    "aliases": ["timber_interior", "rowdy_tavern", "hovel", "arcane_shop"], "kinds": ["interior", "tavern", "house", "shop"], "family": "built",
    "surfaces": {**INDOOR_COMMON, "default": S("planks_old", 3.0, macro=0.3, rough=1.6, tint="#94908a"), "WoodPlanks": S("planks_old", 3.0, macro=0.3, rough=1.6, tint="#94908a"), "Stone": S("setts", 4, tint="#b0a290"),
                 "Flagstone": S("blocks", 3.4, tint="#b4a694"), "Cobble": S("cobble", 4), "Dirt": S("dirt_dark", 4), "Carpet": S("fabric", 1.6, tint="#7a2a2a", macro=0.1)},
    "wall": S("plaster", 3.5, tint="#c8b898", b="wood", b_scale=2.5, b_tint="#6a4a34", blend=0.0, height=3.1, jitter=0.015, bevel=0.08, trim=True, macro=0.2, thickness=0.5, timber=True),
    "water": {"shallow": "#3f8a8a", "deep": "#0c3038"},
    "env": {"ambient": "#7a84a0", "ambient_energy": 0.62, "fog_color": "#b09a80", "fog_density": 0.55, "void": "#030202", "prop_tint": "#a4b0c4"},
    "objects": {"door": {"proc": "door", "arg": "wood", "mount": "door"}},
}

# A vessel's hold: chosen by ThemeKit.ForMap when a timber interior's name/description puts it aboard (never by the map).
DECK = S("planks_old", 3.0, macro=0.3, rough=1.35, tint="#b9b2a6")
T["ship_hold"] = {
    "aliases": ["ship_interior", "barge_hold"], "kinds": [], "family": "built",
    "surfaces": {**INDOOR_COMMON, "default": DECK, "WoodPlanks": DECK, "Stone": S("planks_old", 3.4, tint="#77695a", macro=0.25), "Flagstone": S("planks_old", 2.8, tint="#8a7862", macro=0.25),
                 "Cobble": S("planks_old", 3.4, tint="#6e6052"), "Dirt": S("planks_old", 3.4, tint="#665a4e"), "Carpet": S("fabric", 1.6, tint="#6a2a26", macro=0.1)},
    "wall": S("planks_old", 2.4, tint="#a89a8a", height=2.7, jitter=0.01, bevel=0.06, trim=True, macro=0.25, rough=1.1, thickness=0.4, timber=True, timber_tint="#8a7462", style="hull"),
    "water": {"shallow": "#3f6a6a", "deep": "#0c2830"},
    "env": {"ambient": "#7f8ca6", "ambient_energy": 0.8, "fog_color": "#a09888", "fog_density": 0.6, "void": "#020202", "prop_tint": "#b4bcc8", "exposure": 1.12},
    "objects": {
        "door": {"proc": "door", "arg": "wood", "mount": "door"},
        "window": {"proc": "none", "mount": "in_wall", "shadow": False},
        "pillar": {"proc": "stanchion"}, "broken_pillar": {"proc": "stanchion"}, "statue": {"proc": "stanchion"},
        "oven": {"proc": "stove"}, "fireplace": {"proc": "stove"},
        "bed": {"proc": "bed", "arg": "berth"}, "bunk_bed": {"proc": "bed", "arg": "berth"},
        "chandelier": {"proc": "ship_lantern", "fx": "glow"},
        "torch_wall": {"scene": "props/Lantern_Wall", "mount": "wall", "ground": False, "scale": 1.0, "offset": [0, 1.3, 0.0], "fire": [0, 1.75, 0.95, 0.3], "fx": "candle"},
    },
}

T["interior_stone"] = {
    "aliases": ["stone_interior", "noble_interior", "haunted_manor", "wizard_tower", "watch_tower"], "kinds": ["manor", "tower"], "family": "built",
    "surfaces": {**INDOOR_COMMON, "default": S("flagstone", 4, tint="#b0a898"), "Stone": S("flagstone", 4, tint="#b0a898"), "Flagstone": S("slab_tiles", 4),
                 "WoodPlanks": S("planks_dark", 3.2), "Carpet": S("fabric", 1.6, tint="#5a2038", macro=0.1), "Cobble": S("cobble", 4)},
    "wall": S("brick_wall", 4, tint="#b4aca0", height=3.4, jitter=0.03, bevel=0.12, trim=True, thickness=0.6),
    "water": {"shallow": "#3f8a8a", "deep": "#0c3038"},
    "env": {"ambient": "#5f6480", "ambient_energy": 0.4, "fog_color": "#9a94a0", "fog_density": 0.7, "void": "#020203"},
}

T["ruin"] = {
    "aliases": ["overgrown_ruin", "desert_ruin", "burnt_ruin", "elven_ruin"], "kinds": ["ruin"], "family": "outdoor",
    "surfaces": {**OUTDOOR, "default": S("ground_grass", 5), "Grass": S("ground_grass", 5), "Stone": S("mossy_blocks", 4, b="grass_wild", blend=0.25),
                 "Flagstone": S("flagstone", 4, b="moss", blend=0.35), "Cobble": S("mossy_cobble", 4), "Moss": S("moss", 3.5)},
    "wall": S("rough_wall", 4.2, b="moss", b_scale=3, blend=0.4, blend_up=0.8, blend_low=0.4, height=3.3, jitter=0.07, bevel=0.14, trim=True, ruin=0.85, macro=0.3),
    "water": {"shallow": "#4f8a7a", "deep": "#0f2a28", "clarity": 1.6, "murk": 0.4, "caustics": 0.6, "flow": [0.03, 0.01]},
    "terrain": {"margin": 13, "relief": 2.2, "margin_surface": "Grass", "cliff": S("rock", 6, tint="#a8a498"), "wall_as": "ruin", "scatter": [
        GRASS(4.5, on=("Grass", "TallGrass", "Moss")), TALLGRASS(3.0), FLOWERS(0.12), PEBBLES(0.3, ("Stone", "Flagstone", "Cobble", "Dirt", "Gravel")),
        {"scenes": ["nature/Grass_Wispy_Short", "nature/Clover_1", "nature/Plant_7"], "on": ["Stone", "Flagstone", "Cobble"], "density": 0.7, "scale_range": [0.3, 0.5], "where": "playable", "patchy": 0.75},
        TREES(COMMON + DEAD[:1], 0.03, 2.0, (1.0, 1.5)), TREES(COMMON, 0.03, 0, (0.9, 1.2), where="thicket"), BUSHES(0.06), MARGIN_GRASS(1.5), ROCKS(0.012), FERNS(0.12),
    ]},
    "env": {"fog_color": "#aab4b4", "fog_density": 1.0},
}

# ---- winter: deep-merged over the theme when ThemeKit asks for season "winter" (arrays replace, dicts merge) ------
DEADGRASS = lambda d=0.5, on=(): {"scenes": ["nature/Grass_Wispy_Tall", "nature/Grass_Wispy_Short", "nature/Grass_Common_Tall"], "on": list(on), "density": d, "scale_range": [0.35, 0.7], "where": "playable", "patchy": 0.72, "tint": "#8f7a4e"}
SNOWPINES = lambda d, mind=0.0, scale=(1.0, 1.6), where="margin": TREES(PINES, d, mind, scale, "#aebfb4", where)
BARE = lambda d, mind=0.0, scale=(0.9, 1.4), where="margin": TREES(DEAD, d, mind, scale, "#8d8378", where)
WINTER_TREES = {
    "tree_oak": {"variants": [{"scene": "nature/DeadTree_1", "scale": 1.0}, {"scene": "nature/DeadTree_2", "scale": 0.9}, {"scene": "nature/DeadTree_3", "scale": 0.8}, {"scene": "nature/DeadTree_4", "scale": 0.8}], "random_rot": "any", "scale_range": [0.9, 1.25], "tint": "#8d8378", "jitter": 0.3},
    "tree_birch": {"variants": [{"scene": "nature/DeadTree_2", "scale": 0.8}, {"scene": "nature/DeadTree_4", "scale": 0.75}], "random_rot": "any", "scale_range": [0.85, 1.1], "tint": "#b8b0a4", "jitter": 0.3},
    "tree_fruit": {"variants": [{"scene": "nature/DeadTree_3", "scale": 0.6}, {"scene": "nature/DeadTree_1", "scale": 0.6}], "random_rot": "any", "scale_range": [0.85, 1.1], "tint": "#8d8378"},
    "tree_willow": {"variants": [{"scene": "nature/DeadTree_5", "scale": 0.8}, {"scene": "nature/DeadTree_3", "scale": 0.8}], "random_rot": "any", "scale_range": [0.9, 1.1], "tint": "#7f786e"},
    "tree_swamp": {"variants": [{"scene": "nature/DeadTree_5", "scale": 0.7}, {"scene": "nature/DeadTree_1", "scale": 0.7}, {"scene": "nature/DeadTree_4", "scale": 0.65}], "random_rot": "any", "scale_range": [0.85, 1.1], "tint": "#6f6a62"},
    "tree_pine": {"variants": [{"scene": "nature/Pine_1"}, {"scene": "nature/Pine_2"}, {"scene": "nature/Pine_3"}, {"scene": "nature/Pine_4"}, {"scene": "nature/Pine_5"}], "foliage": True, "random_rot": "any", "scale_range": [0.95, 1.3], "tint": "#aebfb4", "jitter": 0.3},
    "bush": {"scene": "nature/Bush_Common", "tint": "#6b6a4a", "foliage": True, "random_rot": "any", "scale_range": [0.5, 0.8]},
    "boat": {"proc": "barge", "mount": "water"}, "lily_pads": {"proc": "snow_patch", "mount": "water"}, "flowers": {"variants": [], "proc": "snow_patch", "foliage": False},
    "cart": {"proc": "sledge"}, "wagon": {"proc": "sledge", "arg": "big"}, "supply_pile": {"proc": "sledge", "arg": "loaded"},
    "tent": {"proc": "tent", "arg": "snow"}, "pavilion": {"proc": "tent", "arg": "pavilion_snow"},
}
ICE = {"frozen": True, "shallow": "#aab9c0", "deep": "#1c2b33", "caustics": 0.0, "foam_amount": 0.0}
WINTER_ENV = {"fog_color": "#c4d0dc", "fog_density": 1.25}
PATHS = ("Dirt", "Gravel", "Cobble", "Mud", "Leaves")

T["wild_forest"]["seasons"] = {"winter": {
    "water": ICE, "env": WINTER_ENV, "objects": WINTER_TREES,
    "terrain": {"snow": 1.0, "scatter": [
        DEADGRASS(0.55, ("Grass", "TallGrass")), DEADGRASS(1.2, ("TallGrass",)), PEBBLES(0.05, PATHS),
        SNOWPINES(0.03, 4.0), BARE(0.03, 1.0), BARE(0.04, 0, (0.8, 1.2), "thicket"), ROCKS(0.012),
    ]},
}}
T["timber_village"]["seasons"] = {"winter": {
    "water": ICE, "env": WINTER_ENV, "objects": WINTER_TREES,
    "building": {"facade": "brick", "snow": 1.0},
    "terrain": {"snow": 1.0, "scatter": [
        DEADGRASS(0.4, ("Grass", "TallGrass")), PEBBLES(0.04, PATHS),
        BARE(0.03, 3.0, (1.0, 1.5)), SNOWPINES(0.012, 4.0), BARE(0.03, 0, (0.9, 1.2), "thicket"), ROCKS(0.006),
    ]},
}}
T["swamp"]["seasons"] = {"winter": {
    "water": {**ICE, "shallow": "#9fb0b4", "deep": "#10191d"}, "env": {"fog_color": "#aebac4", "fog_density": 1.3}, "objects": WINTER_TREES,
    "terrain": {"snow": 0.85, "scatter": [
        {"scenes": ["nature/Grass_Wispy_Tall", "nature/Grass_Common_Tall"], "on": ["Mud", "Moss", "Dirt", "Leaves", "Grass", "TallGrass"], "density": 1.6, "scale_range": [0.55, 1.0], "where": "playable", "patchy": 0.55, "tint": "#b49f72"},
        {"scenes": ["nature/Grass_Wispy_Tall", "nature/Grass_Common_Tall"], "density": 1.0, "scale_range": [0.6, 1.1], "where": "margin", "patchy": 0.45, "tint": "#a8946a"},
        BARE(0.03, 0.5, (0.5, 0.9)), BARE(0.03, 0, (0.4, 0.7), "thicket"),
    ]},
}}
T["ruin"]["seasons"] = {"winter": {
    "water": ICE, "env": WINTER_ENV, "objects": WINTER_TREES,
    "wall": {"b": "snow", "b_tint": "#e8eef6", "blend": 0.55, "blend_up": 1.0, "blend_low": 0.0},
    "terrain": {"snow": 0.95, "scatter": [
        DEADGRASS(0.6, ("Grass", "TallGrass", "Moss")), PEBBLES(0.25, ("Stone", "Flagstone", "Cobble", "Dirt", "Gravel")),
        BARE(0.03, 2.0, (1.0, 1.5)), SNOWPINES(0.01, 3.0), BARE(0.03, 0, (0.9, 1.2), "thicket"), ROCKS(0.012),
    ]},
}}

for name, t in T.items():
    with open(os.path.join(OUT, name + ".json"), "w") as f:
        json.dump(t, f, indent=1)
print("themes:", ", ".join(T))
