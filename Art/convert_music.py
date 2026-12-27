"""Makes the jukebox's own music: every file under ../SE1 and ../WorkingAsIntended.mp3, as Ogg Vorbis in ../Music, with
the list of them in Music/tracks.json (id, title, file). Runs inside Blender, whose sound library reads the .xwm files
of Space Engineers 1:  blender -b --factory-startup --python convert_music.py
Files already converted are kept; delete Music to start over.
No song twice: the folders in ALREADY_IN_GAME are left out, and so is a file with the same contents as an earlier one."""
import hashlib, json, os, re
import aud

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, ".."))
SOURCE, OUT = os.path.join(ROOT, "SE1"), os.path.join(ROOT, "Music")
GIVEN = {"WorkingAsIntended": "Working As Intended", "se_mainmenu1": "Space Engineers Main Menu"}
# Space Engineers 2 has these songs itself (its Sound Block's "Music: 01" to "Music: 20"), and the jukebox plays those.
ALREADY_IN_GAME = {"MusCompetition3"}
WORDS = {"Mus": "", "KA": "KA", "MM": "MM", "se": "", "SE": "", "PvP": "PvP", "MT": "Main Theme", "rev": "(Reversed)", "10YA": "10th Anniversary Concert:"}


def title(name):
    """What the player reads, from the file's name."""
    if name in GIVEN:
        return GIVEN[name]
    name = re.sub(r"^Track_", "", name)
    name = re.sub(r"(?i)^se_track(\d+)$", r"Space Engineers Track \1", name)
    name = re.sub(r"_mix\d+$", "", name)
    name = re.sub(r"(?<=[a-z])(?=[A-Z])|(?<=[A-Za-z])(?=\d)", " ", name.replace("_", " "))
    words = [WORDS.get(w, w if any(c.isupper() for c in w) or w[0].isdigit() else w.capitalize()) for w in name.split()]
    return " ".join(w for w in words if w)


def convert(source, target):
    if os.path.exists(target) and os.path.getsize(target) > 0:
        return
    os.makedirs(os.path.dirname(target), exist_ok=True)
    sound = aud.Sound(source)
    rate, channels = sound.specs
    sound.write(target + ".part", int(rate), channels, aud.FORMAT_FLOAT32, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 192000)
    os.replace(target + ".part", target)


sources = [os.path.join(ROOT, "WorkingAsIntended.mp3")]
for folder, _, files in os.walk(SOURCE):
    sources += [os.path.join(folder, f) for f in sorted(files) if f.lower().endswith((".xwm", ".wav", ".mp3", ".ogg", ".flac"))]
sources = [s for s in sources if not ALREADY_IN_GAME & set(os.path.relpath(s, ROOT).replace("\\", "/").split("/"))]
tracks, failed, contents, wanted = [], 0, set(), set()
for i, source in enumerate(sources):
    with open(source, "rb") as f:
        same = hashlib.md5(f.read()).hexdigest()
    if same in contents:
        print("MUSIC left out, same as another file:", os.path.relpath(source, ROOT))
        continue
    contents.add(same)
    rel = os.path.splitext(os.path.relpath(source, ROOT))[0].replace("\\", "/")
    file = rel + ".ogg"
    try:
        convert(source, os.path.join(OUT, file))
        tracks.append({"id": "file:" + rel, "title": title(os.path.basename(rel)), "file": file})
        wanted.add(os.path.normcase(os.path.join(OUT, file.replace("/", os.sep))))
    except Exception as e:
        failed += 1
        print("MUSIC failed", rel, e)
    if i % 20 == 0:
        print("MUSIC", i + 1, "of", len(sources), flush=True)
for folder, _, files in os.walk(OUT):      # what an earlier run made and this one leaves out
    for f in files:
        if f.lower().endswith(".ogg") and os.path.normcase(os.path.join(folder, f)) not in wanted:
            os.remove(os.path.join(folder, f))
seen = {}
for t in tracks:       # the same title twice: tell them apart by their folder
    seen.setdefault(t["title"], []).append(t)
for same in seen.values():
    if len(same) > 1:
        for t in same:
            t["title"] += " (" + t["file"].split("/")[-2] + ")"
with open(os.path.join(OUT, "tracks.json"), "w", encoding="utf-8") as f:
    json.dump(sorted(tracks, key=lambda t: t["title"].lower()), f, indent=1, ensure_ascii=False)
print("MUSIC done:", len(tracks), "tracks,", failed, "failed")
