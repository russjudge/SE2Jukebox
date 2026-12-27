"""Writes the Jukebox's definition files into Content/Jukebox, shaped like the stock powered blocks'.
Usage: make_definitions.py <Content/Jukebox folder>
Run again after changing a name, the recipe or the construction stages. The GUIDs are part of saved games: never change them."""
import json, math, os, sys

OUT, STEM, NAME, TITLE = sys.argv[1], "7b3e91d4-5c2a-4f18-9a6d-3e84c1f7", "Jukebox250", "Jukebox"
DESCRIPTION = ("Plays music: the game's own, the soundtrack of Space Engineers 1, and your own files, in random order. "
               "Choose the tracks, the volume and how far it carries on its Control page. It needs 1 kW. "
               "It stands at the back of its cell and attaches by its underside and its back.")
KILOWATTS, PCU = 1, 10
V23 = {"Game2": "2.3.0.1331", "System.Runtime": "1.0.0.0", "VRage": "2.3.0.1331"}
V40 = {"Game2": "4.0.0.2306", "System.Runtime": "1.0.0.0", "VRage": "4.0.0.2306"}
VMAT = {"System.Runtime": "1.0.0.0", "VRage": "2.0.1.2878"}
BLOCKS, MENU = "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.", "Game2:Keen.Game2.Simulation.StreamedUI.Categories."
MATERIALS = "VRage:Keen.VRage.Core.Render.Materials.Templates."
PREFAB, COMPOSITE = "VRage:Keen.VRage.Core.Game.Definitions.PrefabDefinitionObjectBuilder", "VRage:Keen.VRage.DCS.Definitions.EntityCompositeDefinitionObjectBuilder"

# stock definitions
ELECTRICITY, EFFICIENCY = "bcded093-f5c0-4997-af3a-a6fbd853ad66", "30e09afc-4437-49fe-aff5-54553d05d3c4"
EFFECTS_OF_CONTROL_PANEL, SOUND = "ea688c5e-3d20-4a08-a688-0d726a3554e4", "0ac940e3-e03d-4f7b-9bb0-073fd28053d5"     # Decor > Sound, where the Sound Block is
STANDS_ON_ITS_BASE = "8ce22345-33c1-4eaf-98bf-4d0d687e2b83"      # the O2/H2 generator's way of turning itself when placed: underside down
DUMMY_TERMINAL, DUMMY_PARTICLES = "b15d441f-88d0-4722-a377-7adfd75579e7", "e9f28118-a0cf-4c6c-b6ad-2e0719e6cf5a"
SCAFFOLD, RAW = "4050183d-1340-4643-b8b9-124981f2121d", "03a61f23-40d5-48bf-9fed-f9df6540fdf3"
STILL, SKINNED = "28b46a4e-18ee-459f-a3b1-f268e7a20801", "4e212478-f98f-4486-9c0f-2dbed6dd6cb4"     # material states: not definitions, so not in "needs"
PLATE, CONSTRUCTION, ELECTRONICS, GLASS, MOTOR = (("292eba9e-e5f8-4951-8038-e476a677b584", 35), ("824e331b-a798-479e-9276-5d35dc02df35", 5),
    ("3df97616-e714-4ddc-baa6-d8fa2df800ce", 5), ("f882a509-434f-4d05-ad2d-41491f6591b5", 20), ("13fe6b89-4d27-4291-88c0-d0ba06065fa0", 25))    # item, kg each
# In the order they are welded in.
CRITICAL, OPTIONAL = [(PLATE, 10), (CONSTRUCTION, 10), (MOTOR, 1), (ELECTRONICS, 4), (GLASS, 4)], []
LCD_BASE, LCD_ON = "57977bda-206b-4eb7-942b-6f4006ce8d81", "8a35c12c-0fb9-45fa-be7b-6d97cb624c75"       # the stock LCD's screen settings, and a lit screen
LCD, LCD_RENDER = "e4622cd6-89cd-4258-bfcf-e760638697b1", "dbcee27f-284a-4388-9606-5ae12fe34cf4"           # component keys of the stock LCDs
LCD_TYPE = "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.Lcd.LcdMultiPanel"
LCD_RENDER_TYPE = "Game2:Keen.Game2.Client.WorldObjects.CubeBlocks.Render.Lcd.LcdPanelSurfaceRenderComponent"
SCREEN = ("JukeboxScreen", "Now playing", 512, 128)      # mesh part (Art/build_jukebox.py), name in the game's own LCD settings, pixels
needs = {LCD_BASE, LCD_ON, ELECTRICITY, EFFICIENCY, EFFECTS_OF_CONTROL_PANEL, SOUND, STANDS_ON_ITS_BASE, DUMMY_TERMINAL, DUMMY_PARTICLES, SCAFFOLD, RAW} | {i for (i, _), _ in CRITICAL + OPTIONAL}

# component keys of the stock "powerable block" templates
OWNER, CHILD, RENDER, MODEL, BREAKABLE, POWERABLE, EFFECTS, AUDIO, DECALS = (
    "b7bf405c-71aa-46a1-a5ec-4c690f2ab7e3", "e58b8f69-45da-40d4-82b0-f1a82564a53a", "a1687822-b4c2-4bcb-961e-3e44fae3221d",
    "d358358e-30b3-484a-b8b8-2e5568c7298b", "bc5652a0-1296-4040-adc3-a2b9c35d5afc", "4f2bc5f9-6a6d-4347-a1eb-5937cbce6727",
    "72e2ef60-d699-48a2-9959-4e246eecdacc", "24f8dfe2-6b3f-4764-a9db-6e4383dcae5d", "30a7eb7b-1873-479a-b7d8-fe5db6a0567e")
SERVER_KEYS = [OWNER, CHILD, MODEL, POWERABLE]
CLIENT_KEYS = [OWNER, CHILD, RENDER, MODEL, POWERABLE, EFFECTS, AUDIO, DECALS]
BREAKABLE_TAGS = ["IBlockPhysicsColliderProvider", "PhysicsColliderProvider", "IMountPointModifier", "IIntegrityModifier", "BreakableBlockComponent"]

manifest = []
ours = lambda n: "%s%04x" % (STEM, n)
key = lambda n: "%s%04x" % (STEM, 0x8000 + n)   # list entry keys
ref = lambda g: "{G}" + g
delta = lambda keys, changed, removed: {"$DeltaEncoded": True, "Keys": keys, "Changed": changed, "Removed": removed}
update = lambda i, v: {"Kind": "Update", "Index": i, "Value": v}
insert = lambda i, v: {"Kind": "Insert", "Index": i, "Value": v}
xyz = lambda x, y, z: {"X": x, "Y": y, "Z": z}


def write(guid, file, type_, value, origin, bundles=V23):
    with open(os.path.join(OUT, file), "w", encoding="utf-8", newline="\n") as f:
        json.dump({"$Bundles": bundles, "$Type": type_, "$Value": {"Guid": guid, **value}}, f, indent=2)
    manifest.append((guid, file, origin))


os.makedirs(OUT, exist_ok=True)
KIND, GROUP = ours(1), ours(2)
binding, server, client, server_comp, client_comp, block, model, recipe, density = (ours(i) for i in range(3, 12))
BODY, LIFE_ON, LIFE_OFF = ours(0x20), ours(0x21), ours(0x22)      # the first is also in Art/ModelBuilder/Builder.cs, the others in Art/build.ps1
whole, fractured, bent, icon, life_on, life_off = (ours(i) for i in range(0x40, 0x46))
cm, nr, on_add, off_add = (ours(i) for i in range(0x50, 0x54))

write(binding, f"{NAME}.def", "VRage:Keen.VRage.Multiplayer.Data.PrefabBindingDefinitionObjectBuilder", {"ServerComposite": server_comp, "ClientPrefab": client}, "e90997d9-6c5d-4493-ba8b-8bda08151bed")
# The model has no separate fracture pieces, so the "breakable" part goes, as in the stock 25 cm Sensor.
write(server, f"{NAME}_Server.def", PREFAB, {"_entity": {"Definition": server_comp, "ObjectBuilders": delta(SERVER_KEYS + [LCD], [insert(4, {"$Type": LCD_TYPE + "ObjectBuilder", "SurfaceStates": []})], [BREAKABLE])}}, "1fa87190-7256-4125-9fda-29ce92b98f86")
write(client, f"{NAME}_Client.def", PREFAB, {"_entity": {"Definition": client_comp, "ObjectBuilders": delta(CLIENT_KEYS + [LCD, LCD_RENDER], [insert(8, {"$Type": LCD_TYPE + "ObjectBuilder", "SurfaceStates": []}), insert(9, None)], [BREAKABLE])}}, "57ffe0a6-678c-4090-afc8-b344b970f474")
# The display that says what is playing is one of the game's own LCD screens, as in the stock LCD panels.
tags = lambda more: {"$DeltaEncoded": True, "RemovedKeys": BREAKABLE_TAGS, "ModifiedKeys": [{"$Key": "IBoundsProvider", "$Value": POWERABLE}] + [{"$Key": k, "$Value": v} for k, v in more]}
lcd, screen = ours(0xc), {"Definition": ours(0xc), "Type": LCD_TYPE + "Component"}
write(lcd, f"{NAME}_LcdMultiPanelDefinition.def", LCD_TYPE + "DefinitionObjectBuilder", {"Surfaces": delta([key(0x60)], [insert(0, {
    "MeshPartName": SCREEN[0], "Resolution": {"X": SCREEN[2], "Y": SCREEN[3]}, "DefaultScreenMaterial": LCD_ON, "AspectRatio": round(SCREEN[2] / SCREEN[3], 4),
    "UseOnlineTexture": True, "DefaultDisplayName": SCREEN[1]})], [])}, LCD_BASE, V40)
write(server_comp, f"{NAME}_ServerComposition.def", COMPOSITE, {"TagSlots": tags([("LcdMultiPanelComponent", LCD)]),
    "Components": delta(SERVER_KEYS + [LCD], [update(2, {"Definition": model}), update(3, {"Definition": block}), insert(4, screen)], [BREAKABLE])}, "d6b1a072-ef93-47fe-836d-165b00dac2dc")
write(client_comp, f"{NAME}_ClientComposition.def", COMPOSITE, {"TagSlots": tags([("LcdMultiPanelComponent", LCD), ("LcdPanelSurfaceRenderComponent", LCD_RENDER)]),
    "Components": delta(CLIENT_KEYS + [LCD, LCD_RENDER], [update(3, {"Definition": model}), update(4, {"Definition": block}), update(5, {"Definition": EFFECTS_OF_CONTROL_PANEL}),
        insert(8, screen), insert(9, {"Definition": None, "Type": LCD_RENDER_TYPE})], [BREAKABLE])},
    "5931874e-15e7-4b21-aee9-68a125b76778")

# The game multiplies a recipe by block mass / recipe mass, rounded but at least 1. The amounts are only right if that
# comes to 1, so the block weighs what goes into it, by the game's own formula for the mass.
cells = 10 * 10 * 10
weight = sum(kg * n for (_, kg), n in CRITICAL + OPTIONAL)
curve = round((weight - 5) / (math.sqrt(cells) * math.log10(cells)), 3)
print(f"{weight} kg of parts, mass curve {curve}")
write(density, f"{NAME}_DensityDefinition.def", BLOCKS + "CubeBlockDensityDefinitionObjectBuilder", {"MassCurveModifier": curve}, "density")
write(block, f"{NAME}_PowerableBlockDefinition.def", BLOCKS + "PowerableBlockDefinitionObjectBuilder", {
    "UIData": {"Name": TITLE, "Icon": ref(icon)}, "PlacerDefinition": STANDS_ON_ITS_BASE,
    "MountPointGeneratorSettings": {"Directions": "Down, Forward"},   # the floor, and the wall behind it (the cabinet's back looks along -Z, the game's forward)
    "Density": density, "Recipe": recipe, "RecipeEfficiency": EFFICIENCY,
    "BlockKind": KIND, "PCU": PCU, "ConsumedResource": {"Type": ELECTRICITY, "Amount": KILOWATTS}}, "794c5233-6a1c-4932-b37c-03a0e539d069")

part = lambda n, mesh, show, material=None: {"Key": key(n), "Value": {"MeshPart": mesh, "ShowPart": show, "SetMaterial": material, "ResetToSkinMaterial": False, "ApplyOnlyWhenDamaged": False}}
stage = lambda n, ratio, at, parts: {"Key": key(n), "Value": {"BuildRatioLowerBound": ratio, "Model": at, "PartChanges": {"_data": parts}}}
straight = {"X": 0, "Y": 0, "Z": 0, "W": 1}
with open(os.path.join(os.environ["TEMP"], "se2-jukebox", "keys.json")) as f:     # written by build_jukebox.py
    KEYS = json.load(f)
dummy = lambda what, type_, at, scale, section, turn=straight, euler=xyz(0, 0, 0): {"Name": what, "Transform": {"Transform": {"Position": at, "Orientation": turn}, "EulerHint": euler},
    "Scale": scale, "Type": type_, "SupportingFracture": None, "HighlightSection": {"Id": section} if section else None}
write(model, f"{NAME}_BlockModelDefinition.def", BLOCKS + "Models.BlockModelComponentDefinitionObjectBuilder", {
    "Model": ref(whole),
    "Dummies": delta([key(0x41 + i) for i in range(8)] + [key(2)], [
        # The player uses the jukebox itself, from any side: a box round the whole cabinet, looking out of its front (+Z).
        # Sizes as in build_jukebox.py's BLOCK line.
        # Where the player aims to use it: the row of four red and four blue selector keys on the front, with a little room around them.
        # Each of the eight selector keys on the front is one: a box just round the key, standing a little proud of it,
        # looking out of the front (+Z). Aiming at a key lights up that key (its section of the model) and nothing else.
        *[insert(i, dummy("TerminalKey%d" % (i + 1), DUMMY_TERMINAL,
                          xyz(*[round((a + b) / 2 + (0.006 if n == 2 else 0), 4) for n, (a, b) in enumerate(zip(k["lo"], k["hi"]))]),
                          xyz(*[round(b - a + (0.02 if n == 2 else 0.006), 4) for n, (a, b) in enumerate(zip(k["lo"], k["hi"]))]),
                          "Key%d" % (i + 1), {"X": 0, "Y": 1, "Z": 0, "W": 0}, xyz(0, 180, 0))) for i, k in enumerate(KEYS)],
        insert(8, dummy("ParticleEffects", DUMMY_PARTICLES, xyz(0.125, 0.125, 0.125), xyz(1, 1, 1), None))], []),
    "FractureModel": ref(fractured), "DamagedModel": ref(bent),
    "BuildProgressModels": [       # a bare frame, then the cabinet in raw metal, then its paint, then the window
        stage(0x10, 0, ref(fractured), [part(0x20, "JukeboxBody", False), part(0x21, "ClearGlass", False), part(0x22, SCREEN[0], False), part(0x28, "Scaffold-BrushedMetal", None, SCAFFOLD)]),
        stage(0x11, 0.3, None, [part(0x30, "Scaffold-BrushedMetal", False), part(0x31, "JukeboxBody", True, RAW), part(0x32, SCREEN[0], False)]),
        stage(0x12, 0.6, ref(whole), [part(0x38, "ClearGlass", False), part(0x39, SCREEN[0], False)]),
        stage(0x13, 0.85, ref(whole), [])]}, "f104e970-bdcc-4a09-892d-8cc96e039998", V40)
items = lambda n, l: [{"Key": key(n + i), "Value": {"Item": item, "Amount": amount}} for i, ((item, _), amount) in enumerate(l)]
write(recipe, f"{NAME}_CubeBlockRecipeDefinition.def", BLOCKS + "CubeBlockRecipeDefinitionObjectBuilder", {"CriticalItems": items(0x40, CRITICAL), "OptionalItems": items(0x48, OPTIONAL)}, "eef8dd23-6600-4fc8-bebb-3c50d3d34e37")

write(KIND, "Jukebox_BlockKindDefinition.def", MENU + "BlockKindDefinitionObjectBuilder", {"Name": TITLE, "Description": DESCRIPTION, "OrderingPriority": 0, "BlockGroups": [{"Key": key(0x50), "Value": GROUP}]}, "kind")
write(GROUP, "Jukebox_BlockGroupDefinition.def", MENU + "BlockGroupDefinitionObjectBuilder", {"Name": TITLE, "Order": 50, "Subcategories": [{"Key": key(0x51), "Value": SOUND}], "BlockKinds": []}, "group")

look = lambda state, add, shine: {"DefaultState": state, "PinTextures": False, "ColorMetalTexture": ref(cm), "NormalRoughnessTexture": ref(nr), "ExtensionsTexture": ref(add), "EmissivityMultiplier": shine}
write(BODY, "Jukebox_Body.def", MATERIALS + "PBRMaterialDefinitionObjectBuilder", look(STILL, off_add, 0), "material", VMAT)
write(LIFE_ON, "JukeboxLife_On.def", MATERIALS + "PBRMaterialDefinitionObjectBuilder", look(SKINNED, on_add, 8), "material", VMAT)
write(LIFE_OFF, "JukeboxLife_Off.def", MATERIALS + "PBRMaterialDefinitionObjectBuilder", look(SKINNED, off_add, 0), "material", VMAT)

for g, file in ((whole, f"Models/{NAME}.vrm"), (fractured, f"Models/{NAME}_Fractured.vrm"), (bent, f"Models/{NAME}_Deformed.vrm"), (icon, f"Icons/{NAME}_Icon.png"),
                (life_on, "Models/JukeboxLife_On.vrm"), (life_off, "Models/JukeboxLife_Off.vrm"),
                (cm, "Textures/Jukebox_cm.dds"), (nr, "Textures/Jukebox_nr.dds"), (on_add, "Textures/Jukebox_on_add.dds"), (off_add, "Textures/Jukebox_off_add.dds")):
    manifest.append((g, file, "file"))
with open(os.path.join(OUT, "manifest.txt"), "w", encoding="utf-8", newline="\n") as f:
    f.write("# GUID | file | the stock definition it is a copy of (or kind, group, density, material, file). Written by Art/make_definitions.py.\n")
    f.writelines(" | ".join(m) + "\n" for m in manifest)
    f.writelines(f"{g} | - | needs\n" for g in sorted(needs))
print(len(manifest), "entries")
