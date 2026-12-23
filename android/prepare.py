"""Build overlay for a clean Moonlight Android v12.2 checkout, GPL-3.0."""
from pathlib import Path
from PIL import Image
import subprocess
import sys

root = Path(sys.argv[1]).resolve()
project = Path(__file__).resolve().parents[1]
sha = "b48494cb96bff23d8886c4775cc4f39a1075495d"
if subprocess.check_output(["git","rev-parse","HEAD"],cwd=root,text=True).strip()!=sha:
    raise SystemExit("Unexpected upstream revision")
def change(name, replacements):
    path=root/name
    data=path.read_text(encoding="utf-8")
    for old,new in replacements:
        if old not in data:
            raise ValueError(old)
        data=data.replace(old,new)
    path.write_text(data,encoding="utf-8")

change("app/build.gradle", [
    ('applicationId "com.limelight"', 'applicationId "io.github.lemiiiii.yaoying"'),
    ('versionName "12.2"', 'versionName "0.12.0"'),
    ('versionCode = 315', 'versionCode = 1200'),
    ('"app_label", "Moonlight"', '"app_label", "遥映"'),
    ('"app_label", "Moonlight (Debug)"','"app_label", "遥映 (Debug)"')])
change("app/src/main/java/com/limelight/preferences/PreferenceConfiguration.java",[
    ('DEFAULT_RESOLUTION = "1280x720"', 'DEFAULT_RESOLUTION = "1920x1080"'),
    ('config.bitrate = getDefaultBitrate(context);','config.bitrate = config.width == 1920 && config.height == 1080 && config.fps == 60 ? 8000 : getDefaultBitrate(context);')])
change("app/src/main/res/xml/preferences.xml",[
    ('android:defaultValue="1280x720"', 'android:defaultValue="1920x1080"')])
icon=Image.open(project/"installer"/"yaoying.png").convert("RGBA")
res=root/"app/src/main/res"
for folder in res.glob("mipmap-*"):
    for name,scale in [("ic_launcher.png",.88),("ic_launcher_foreground.png",.59)]:
        path=folder/name
        if not path.exists(): continue
        size=Image.open(path).width
        tile=Image.new("RGBA",(size,size),(0,0,0,0) if scale<.7 else (245,247,250,255))
        logo=icon.copy()
        logo.thumbnail((int(scale*size),int(scale*size)),Image.Resampling.LANCZOS)
        tile.alpha_composite(logo,((size-logo.width)//2,(size-logo.height)//2))
        tile.save(path)
(root/"YAoying-NOTICE.md").write_bytes((project/"android/README.md").read_bytes())
