"""Build simplified, unambiguous couplets from the MIT Chinese Poetry collection."""
import json
import re
from collections import defaultdict, Counter
from pathlib import Path
from urllib.request import urlopen
from urllib.parse import quote
from opencc import OpenCC

root = Path(__file__).resolve().parents[2]
out = root / 'Package'
cache = root / '.cache' / 'poetry'
out.mkdir(parents=True, exist_ok=True)
cache.mkdir(parents=True, exist_ok=True)
cc = OpenCC('t2s')
base = 'https://raw.githubusercontent.com/chinese-poetry/chinese-poetry/master/'
sources = ['蒙学/tangshisanbaishou.json', '宋词/宋词三百首.json']
entries = []
for source in sources:
    raw = urlopen(base + quote(source, safe='/')).read()
    (cache / Path(source).name).write_bytes(raw)
    data = json.loads(raw)
    poems = [p for section in data['content'] for p in section['content']] if isinstance(data, dict) else data
    for poem in poems:
        for paragraph in poem['paragraphs']:
            text = cc.convert(re.sub(r'[（(][^）)]*[）)]', '', paragraph))
            for sentence in re.split(r'[。！？!?]', text):
                match = re.fullmatch(r'([\u4e00-\u9fff]{4,12})，([\u4e00-\u9fff]{4,12})[，]?', sentence.strip())
                if not match:
                    continue
                upper, lower = match.groups()
                entries.append(dict(word=upper, meaning=lower, level='Poetry', pos=str(len(lower)),
                    title=cc.convert(poem.get('chapter') or poem.get('rhythmic') or ''), author=cc.convert(poem['author'])))
by_upper = defaultdict(list)
for entry in entries:
    by_upper[entry['word']].append(entry)
# Exclude prompts with conflicting continuations; distractors share the answer's length.
unique = [group[0] for group in by_upper.values() if len({e['meaning'] for e in group}) == 1]
groups = Counter(e['pos'] for e in unique)
unique = [e for e in unique if groups[e['pos']] >= 4]
assert len(unique) > 500
assert all(len({v['meaning'] for v in unique if v['pos'] == e['pos']}) >= 4 for e in unique)
out.joinpath('poetry.json').write_text(json.dumps(unique, ensure_ascii=False, indent=2), encoding='utf-8')
license_text = urlopen(base + 'LICENSE').read().decode('utf-8')
out.joinpath('POETRY-LICENSE.txt').write_text('Chinese Poetry: https://github.com/chinese-poetry/chinese-poetry\n'
    + 'Sources: ' + ', '.join(sources) + '\nSimplified Chinese conversion; annotations and ambiguous prompts removed.\n\n'
    + license_text, encoding='utf-8')
print(f'{len(unique)} couplets; answer lengths: {dict(Counter(len(e["meaning"]) for e in unique))}')
