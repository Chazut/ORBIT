import importlib.util
from pathlib import Path

root = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('parser', root / 'dashboard/parse_log.py')
parser = importlib.util.module_from_spec(spec)
spec.loader.exec_module(parser)

def evaluate(bodies):
    return {v['name']: v for v in parser.process_raid([('Info', i, b) for i, b in enumerate(bodies)])['validations.json']}

label = 'Native Ghost: remote AI warning resolved'
assert evaluate([])[label]['status'] == 'grey'
lines = [
    'NATIVE GHOST WARNING: Stas [abc] AI warning resolved in Ghost target=def phase=goTo expired=False',
    'NATIVE GHOST WARNING: Grisha [ghi] AI warning resolved in Ghost target=jkl phase=stay expired=True',
    'NATIVE GHOST: Stas fallback to awake: action requires its body: warnPlayer warnTarget=human warnAI=False warnPhase=goTo warnRemaining=23.0s',
    'NATIVE GHOST REFUSED: Grisha [abc] reason=unsupported-action warnTarget=ai warnAI=True warnPhase=shoot warnRemaining=15.0s',
]
row = evaluate(lines)[label]
assert row['status'] == 'green' and row['count'] == 2
assert evaluate(lines[2:])[label]['count'] == 0
print('Warning dashboard: 3 checks passed.')
