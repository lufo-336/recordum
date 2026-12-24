#!/usr/bin/env python3
"""Le prove come in CI, in poco tempo: compila, poi lancia insieme quello che non si da' fastidio e dice solo i rossi.

    python3 tools/suite.py                 tutto: prima le veloci, poi Data, poi l'interfaccia
    python3 tools/suite.py veloci          Core, Plugins, export, grafici e Presentation in italiano e in inglese americano (su Windows, nella lingua del sistema)
    python3 tools/suite.py data | ui       una parte sola; "ui" gira in quattro processi, come in CI, o in meno se la memoria e' poca
    python3 tools/suite.py ui HomeLayoutTests Settings.SettingsWindowTests     solo queste classi dell'interfaccia

I registri interi restano in TestResults/suite/ (fuori da git)."""
import collections, ctypes, glob, json, os, re, subprocess, sys, time
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
OUT = os.path.join(ROOT, 'TestResults', 'suite')
# Le categorie che anche .github/workflows/ci.yml salta su questo sistema; il portachiavi di prova c'e' solo su Linux.
SKIP = ['Performance', 'FixtureGenerator', 'UnixOnly' if os.name == 'nt' else 'WindowsOnly'] + ([] if sys.platform.startswith('linux') else ['Keyring'])
os.makedirs(OUT, exist_ok=True)
red = 0


def start(name, args, env=None):
    log = os.path.join(OUT, name + '.log')
    return name, log, subprocess.Popen(args, cwd=ROOT, stdout=open(log, 'w', encoding='utf-8'), stderr=subprocess.STDOUT, env={**os.environ, **(env or {})})


def finish(runs):
    global red
    for name, log, p in runs:
        code = p.wait()
        text = re.sub(r'\x1b\[[0-9;]*m', '', open(log, encoding='utf-8', errors='replace').read())
        total = re.findall(r'Total: \d+, Errors: \d+, Failed: \d+, Skipped: \d+|(?:Passed!|Failed!|Superato!|Non superato!)[^\n]*?Total[^,\n]*|[^\n]*(?:Total tests|Totale)[^\n]*', text)
        failed = sorted(set(re.findall(r'^\s*(?:\[[^\]]*\]\s*)?(\S[^\n]*?) \[FAIL\]', text, re.M)))
        red += len(failed) or (1 if code else 0)
        print(f"{name}: {total[-1].strip() if total else 'NESSUN RIEPILOGO'}" + ('' if code == 0 else f'  (esito {code}, {os.path.relpath(log, ROOT)})'), flush=True)
        for f in failed: print('   ROSSO', f[:200], flush=True)


def build(what):
    r = subprocess.run(['dotnet', 'build', what, '-v', 'q', '-nologo', '-p:EnableWindowsTargeting=true'], cwd=ROOT, capture_output=True, text=True, encoding='utf-8', errors='replace')
    if r.returncode:                    # mai lanciare le prove dopo una compilazione fallita: girerebbero sui binari di prima
        print('\n'.join(sorted({l.split(' [')[0] for l in r.stdout.splitlines() if ' error ' in l})[:12]) or r.stdout[-2000:])
        sys.exit('NON COMPILA')


def test(project, name=None, env=None):
    return start(name or project, ['dotnet', 'test', f'tests/Recordum.{project}.Tests', '--no-build', '-nologo', '--filter', '&'.join('Category!=' + c for c in SKIP)], env)


def ui(classes):
    exe = next(f for f in glob.glob(os.path.join(ROOT, 'tests/Recordum.UI.Tests/bin/Debug/net10.0/*/Recordum.UI.Tests*')) if f.endswith(('Tests', '.exe')))
    if classes:
        return [('ui', [exe] + [a for c in classes for a in ('-class', 'Recordum.UI.Tests.' + c)])]
    listed = subprocess.run([exe, '-list', 'full/json'], capture_output=True, text=True, encoding='utf-8').stdout
    names = sorted({t.get('Class') or t.get('class') or t['TestClass'] for t in json.loads(listed[listed.index('['):listed.rindex(']') + 1])})
    parts = collections.defaultdict(list)
    for c in names:                     # gli stessi quattro pezzi di .github/workflows/ci.yml
        parts['telefono' if '.Phone.' in c else 'abitudine' if '.UI.Tests.HabitScreen.' in c else 'configura' if '.UI.Tests.HabitEditor.' in c else 'resto'].append(c)
    return [('ui-' + p, [exe] + [a for c in cs for a in ('-class', c)] + [a for c in SKIP for a in ('-trait-', 'Category=' + c)]) for p, cs in parts.items()]


def together(jobs, each=1.9):
    """Quanti pezzi dell'interfaccia insieme: uno prende fino a 1,9 GB, e a memoria finita il sistema li chiude a meta'."""
    if os.name == 'nt':
        m = (ctypes.c_ulonglong * 8)(64)            # MEMORYSTATUSEX: la sua lunghezza, poi [2] fisica libera e [4] ancora impegnabile
        ctypes.windll.kernel32.GlobalMemoryStatusEx(m)
        free = min(m[2], m[4]) / 2**30
    elif os.path.exists('/proc/meminfo'):
        free = int(re.search(r'MemAvailable:\s+(\d+)', open('/proc/meminfo').read())[1]) / 2**20
    else: return len(jobs)
    n = max(1, min(len(jobs), int((free - 1) / each)))      # 1 GB resta al sistema
    if n < len(jobs): print(f'interfaccia: {n} per volta invece di {len(jobs)}, {free:.1f} GB liberi', flush=True)
    return n


want = sys.argv[1:2] or ['veloci', 'data', 'ui']
if want[0] not in ('veloci', 'data', 'ui'): sys.exit(__doc__)
t0 = time.time()
build('tests/Recordum.UI.Tests' if sys.argv[2:] else 'Recordum.slnx')
if 'veloci' in want:
    languages = [None] if os.name == 'nt' else ['it_IT', 'en_US']      # la CI e' in inglese, il PC Windows in italiano: devono passare tutte e due
    finish([test('Presentation', f'Presentation {l or ""}'.strip(), {'LC_ALL': l + '.UTF-8', 'LANG': l + '.UTF-8'} if l else None) for l in languages]
           + [test(p) for p in ('Core', 'Plugins', 'Plugins.ExportEngine', 'Plugins.ChartEngine')])
if 'data' in want: finish([test('Data')])
if 'ui' in want:
    jobs = ui(sys.argv[2:])
    n = together(jobs)
    for i in range(0, len(jobs), n): finish([start(*j) for j in jobs[i:i + n]])
print(f'{red} rossi, {time.time() - t0:.0f} s')
sys.exit(1 if red else 0)
