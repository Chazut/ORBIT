import sys
from pathlib import Path
root = Path(__file__).resolve().parents[2]
source = (root / 'Orbit/Systems/MovementSystem.cs').read_text(encoding='utf-8-sig')
start = source.index('    private static Vector2 CalcMoveDirection(')
end = source.index('\n    }', start) + len('\n    }')
method = source[start:end].replace('private static Vector2 CalcMoveDirection(', 'public static Vector2 Calc(')
target = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).with_name('NativeMovement.Generated.cs')
target.parent.mkdir(parents=True, exist_ok=True)
target.write_text('using UnityEngine;\nstatic class NativeMovement\n{\n' + method + '\n}\n', encoding='utf-8')
