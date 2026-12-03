import importlib.util
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / "dashboard"))
spec = importlib.util.spec_from_file_location("parser", root / "dashboard/parse_log.py")
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)

def rows(messages):
    return {v["name"]: v for v in parser.process_raid([
        ("Debug", i, message) for i, message in enumerate(messages)
    ])["validations.json"]}

name = "Marked rush: stopped short of door access"
assert rows([])[name]["status"] == "grey"
observed = rows([
    "RUSH REACH: Squad 4 door=door_custom_Tamozhnya_00000 reason=stopped-before-access feet=(1,2,3) anchor=(1,2,4) gap=1.00m",
    "RUSH REACH: Squad 4 door=door_custom_Tamozhnya_00000 reason=obstructed blocker=cadin_lod1 feet=(1,2,3) anchor=(1,2,4) gap=1.00m"
])
assert observed[name]["count"] == 1
assert observed["Marked rush: interaction surface blocked"]["count"] == 1
assert observed[name]["status"] == "green"
name = "Marked rush: open requested after displacement"
assert rows([])[name]["count"] == 0
observed = rows(["RUSH DOOR: Squad(id: 5) door=dorms314 open-requested actor=nonjugam ghost=False feet=(1,2,3) anchor=(1,2,4) gap=1.50m reason=clear"])
assert observed[name]["count"] == 1
assert observed["Marked rush: interaction surface blocked"]["count"] == 0
print("PASS 7 marked door dashboard checks")
