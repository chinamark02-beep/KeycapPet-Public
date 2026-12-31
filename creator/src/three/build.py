"""Bundle a single local, standalone file for the native 3D keyboard surface."""
import argparse
import html
import os
from pathlib import Path
import shutil
import subprocess

root = Path(__file__).resolve().parent
parser = argparse.ArgumentParser()
parser.add_argument("--entry", default="entry-evo80.js")
parser.add_argument("--output", type=Path, required=True)
parser.add_argument("--esbuild", help="Path to the native esbuild executable")
parser.add_argument("--inspect", action="store_true", help="Expose the scene for render QA")
args = parser.parse_args()
platform_bin = root / "node_modules" / "@esbuild" / "win32-x64" / "esbuild.exe"
esbuild = args.esbuild or (str(platform_bin) if platform_bin.is_file() else shutil.which("esbuild"))
if not esbuild:
    parser.error("Install dependencies and provide the native esbuild path with --esbuild")
env = dict(os.environ)
env['NODE_PATH'] = os.pathsep.join(filter(None, [str(root/'node_modules'),env.get('NODE_PATH')]))
js = subprocess.run([esbuild, args.entry, "--bundle", "--format=iife", "--minify",
    "--target=es2020", "--charset=utf8", "--legal-comments=inline", "--loader:.png=dataurl",
    "--define:__INSPECT__=" + str(args.inspect).lower()], cwd=root, check=True, env=env,
    stdout=subprocess.PIPE).stdout.decode("utf8")
notices = "\n\n".join(f.name + "\n" + f.read_text(encoding="utf-8-sig")
                       for f in sorted((root/"licenses").glob("*.txt")))
template = (root/"scene.html").read_text(encoding="utf8")
template = template.replace("<!--NOTICES-->", '<template id="licenses"><pre>'+html.escape(notices)+'</pre></template>')
args.output.parent.mkdir(parents=True, exist_ok=True)
args.output.write_text(template.replace("/*SCENE*/",js.replace("</script","<\\/script")), encoding="utf8")
