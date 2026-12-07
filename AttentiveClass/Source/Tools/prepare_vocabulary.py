"""Build the quiz dictionary from ECDICT CSV; preserve the source license separately."""
import argparse
import collections
import csv
import json
import re
from pathlib import Path

PREFIX = re.compile(r'^(vt|vi|v|n|adj|adv|a|ad|prep|pron|conj|interj|int|num|art|aux)\.\s*', re.I)
POS = {'vt': 'v', 'vi': 'v', 'a': 'adj', 'ad': 'adv', 'int': 'interj', 'art': 'det', 'aux': 'v'}
OVERRIDES = {
    'funding': ('n', '资金；资助'),
    'bug': ('n', '小虫；程序错误；窃听器'),
}
EXCLUDED = {'attent': 'archaic spelling', 'grants': 'inflected grant'}
PHONETIC_VARIANTS = {
    'distil': 'distill',
    'reservior': 'reservoir',
    'theatre': 'theater',
    'uptodate': 'up-to-date',
    'waggon': 'wagon',
    'well-known': 'well known',
    'world-wide': 'worldwide',
}
PHONETIC_OVERRIDES = {
    # Fix ECDICT tight-dot variants and OCR glitches.
    'abuse': "əˈbjuːs",
    'bath': "bɑːθ",
    'bow': "bəu",
    'brass': "brɑːs",
    'cigaret': "ˌsiɡəˈret",
    'conversely': "ˈkɔnvɜːsli",
    'permanently': "ˈpɜːmənəntli",
    'simultaneously': "ˌsiməlˈteiniəsli",
    'universally': "ˌjuːniˈvɜːsəli",
    # Fill the 20 CET entries whose ECDICT rows omit phonetics.
    'consistently': "kənˈsistəntli",
    'consultancy': "kənˈsʌltənsi",
    'disillusioned': "ˌdisiˈluːʒənd",
    'firework': "ˈfaiəwɜːk",
    'first-rate': "ˌfɜːst ˈreit",
    'indefinitely': "inˈdefinitli",
    'instinctively': "inˈstiŋktivli",
    'intellectually': "ˌintəˈlektʃuəli",
    'inversely': "inˈvɜːsli",
    'ironically': "aiˈrɒnikli",
    'living-room': "ˈliviŋ ruːm",
    'paradoxically': "ˌpærəˈdɒksikli",
    'positively': "ˈpɒzitivli",
    'predominantly': "priˈdɒminəntli",
    'sitting-room': "ˈsitiŋ ruːm",
    'so-called': "ˌsəuˈkɔːld",
    'superficially': "ˌsjuːpəˈfiʃəli",
    'surprisingly': "səˈpraiziŋli",
    'videotape': "ˈvidiəuteip",
    'vividly': "ˈvividli",
}
PHONETIC_ALLOWED = re.compile(r"^[a-z ()ˈˌːæðŋɑɒɔəɛɡɪʃʊʌʒθɜ]+$")


def clean_phonetic(word, raw, fallback_lookup):
    if word in PHONETIC_OVERRIDES:
        ph = PHONETIC_OVERRIDES[word]
    else:
        ph = (raw or '').strip()
        if not ph and word in PHONETIC_VARIANTS:
            ph = fallback_lookup.get(PHONETIC_VARIANTS[word], '')
        if not ph:
            return ''
        # Take primary pronunciation when multiple variants are listed.
        ph = re.split(r';\s*|,\s+|\.\s+', ph, maxsplit=1)[0].strip()
        ph = ph.replace('\u04d9', 'ə').replace('\u0454', 'ɛ').replace('^', 'ɡ')
        ph = ph.replace(':', 'ː').replace("'", 'ˈ').replace('.', 'ˌ').replace(',', 'ˌ')
    if not PHONETIC_ALLOWED.fullmatch(ph):
        raise ValueError(f'Unexpected IPA characters in phonetic for {word!r}: {ph!r}')
    return ph


def clean(row):
    word = row['word'].strip()
    tags = set(row['tag'].split())
    if not tags.intersection({'cet4', 'cet6'}): return None, 'outside CET'
    if word in EXCLUDED: return None, EXCLUDED[word]
    if not re.fullmatch(r"[a-z][a-z '-]{0,30}", word): return None, 'capitalized or invalid spelling'
    if word in OVERRIDES:
        pos, meaning = OVERRIDES[word]
    else:
        pos, meaning = None, None
        for line in row['translation'].replace('\\n', '\n').splitlines():
            match = PREFIX.match(line.strip())
            if not match: continue
            pos = POS.get(match[1].lower(), match[1].lower())
            text = PREFIX.sub('', line.strip())
            text = re.sub(r'\b(?:vt|vi|v|n|adj|adv|a|ad|prep|pron|conj|interj|int|num|art|aux)\.\s*', '', text).lstrip('& /')
            text = re.sub(r'\[[^\]]*\]|\([^)]*\)|（[^）]*）', '', text)
            senses = []
            for sense in re.split(r'[,，;；、]', text):
                sense = sense.strip(' .。:：')
                if not sense or not re.search(r'[\u4e00-\u9fff]', sense): continue
                if re.search(r'的(复数|过去|现在分词|第三人称)|[<>=\\\ufffd]', sense): continue
                if sense not in senses and len('；'.join(senses + [sense])) <= 24: senses.append(sense)
                if len(senses) == 3: break
            if senses:
                meaning = '；'.join(senses)
                break
        if not meaning: return None, 'missing usable POS or concise meaning'
    return {'word': word, 'phonetic': (row.get('phonetic') or '').strip(), 'meaning': meaning, 'pos': pos, 'level': 'CET4' if 'cet4' in tags else 'CET6'}, None

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('csv'); parser.add_argument('output'); parser.add_argument('--audit', required=True)
    args = parser.parse_args()
    words, seen, excluded, fallback_lookup = [], set(), [], {}
    needed_variants = set(PHONETIC_VARIANTS.values())
    with open(args.csv, encoding='utf-8-sig', newline='') as source:
        for row in csv.DictReader(source):
            raw_word = row['word'].strip()
            if raw_word in needed_variants and raw_word not in fallback_lookup and (row.get('phonetic') or '').strip():
                fallback_lookup[raw_word] = row['phonetic'].strip()
            item, reason = clean(row)
            if item and item['word'] not in seen:
                words.append(item); seen.add(item['word'])
            elif reason != 'outside CET': excluded.append({'word':row['word'], 'reason':reason or 'duplicate'})
    for item in words:
        item['phonetic'] = clean_phonetic(item['word'], item['phonetic'], fallback_lookup)
    # Every retained word must have three same-POS, same-level, non-overlapping distractors.
    groups = collections.defaultdict(list)
    for item in words: groups[(item['pos'], item['level'])].append(item)
    kept = []
    for item in words:
        meanings = {w['meaning'] for w in groups[(item['pos'], item['level'])]
                    if not set(w['meaning'].split('；')).intersection(item['meaning'].split('；'))}
        if len(meanings) >= 3: kept.append(item)
        else: excluded.append({'word':item['word'], 'reason':'insufficient matching distractors'})
    kept.sort(key=lambda w: w['word'])
    output=Path(args.output); output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(kept, ensure_ascii=False, indent=2), encoding='utf-8')
    audit={'total':len(kept), 'levels':dict(collections.Counter(w['level'] for w in kept)),
           'withPhonetic':sum(1 for w in kept if w['phonetic']),
           'maxPhoneticLength':max(len(w['phonetic']) for w in kept),
           'maxMeaningLength':max(len(w['meaning']) for w in kept), 'excluded':excluded,
           'overrides':list(OVERRIDES)}
    Path(args.audit).write_text(json.dumps(audit, ensure_ascii=False, indent=2), encoding='utf-8')
    print(json.dumps({k:v for k,v in audit.items() if k!='excluded'}))

if __name__ == '__main__': main()
