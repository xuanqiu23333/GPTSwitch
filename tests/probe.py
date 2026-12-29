"""Offline PoC. Never reads an auth file or prints Codex output."""
import os, json, subprocess as sp, tempfile, shutil
from pathlib import Path
cli = shutil.which("codex.cmd")
engine = os.getenv("CODEX_APP_RUNTIME_CLI_PATH")
if not engine:
    engine = str(max((Path(os.environ['LOCALAPPDATA'])/'OpenAI/Codex/bin').glob('*/codex.exe'),key=lambda p:p.stat().st_mtime))
assert cli and Path(engine).is_file()
def run(binary, args, home, stdin=""):
    env={k:v for k,v in os.environ.items() if not k.startswith(("CODEX_", "OPENAI_","CHATGPT_"))}
    env['CODEX_HOME']=str(home)
    cmd=[binary]+args.split()
    if binary.endswith('.cmd'):
        cmd=[os.environ['ComSpec'],'/d','/c']+cmd
    if args.startswith("app-server"):
        import threading
        with sp.Popen(cmd,stdin=sp.PIPE, stdout=sp.PIPE,stderr=sp.DEVNULL,cwd=home,
                      text=True,encoding="utf-8",env=env) as p:
            timer=threading.Timer(20,p.stdin.close)
            timer.start()
            lines=[]
            try:
                for line in stdin.splitlines():
                    p.stdin.write(line+'\n')
                    p.stdin.flush()
                    req=json.loads(line)
                    if 'id' in req:
                        for msg in p.stdout:
                            if json.loads(msg).get('id')==req['id']:
                                lines.append(msg)
                                break
            finally:
                timer.cancel()
                p.stdin.close()
            return sp.CompletedProcess(cmd,p.wait(timeout=8),''.join(lines))
    return sp.run(cmd, input=stdin, stdout=sp.PIPE, stderr=sp.DEVNULL, cwd=home,
                  text=True, encoding="utf-8", errors="replace",env=env,timeout=20)
def probe(binary,home,expected):
    payload=[dict(method="initialize",id=1,params=dict(clientInfo=dict(name="gptswitch_probe",version="1.0"))),
             dict(method="initialized",params={}),
             dict(method="account/read",id=2,params=dict(refreshToken=False))]
    r=run(binary,'app-server --stdio',home,''.join(json.dumps(i)+'\n' for i in payload))
    results={i.get('id'):i.get('result') for i in map(json.loads,r.stdout.splitlines())}
    assert 1 in results and 2 in results, (r.returncode, list(results))
    assert Path(results[1]['codexHome']).resolve()==home.resolve()
    assert (results[2]['account'] or {}).get('type')==expected
    assert (run(binary,'login status',home).returncode==0)==bool(expected)
    print('CLI' if binary==cli else 'Desktop runtime (not GUI)', home.name, 'home + account/read + login status OK',expected)
import uuid
t=Path(__file__).resolve().parent/'scratch'/uuid.uuid4().hex
t.mkdir(parents=True)
try:
    a,b=Path(t)/'A',Path(t)/'B'
    for h in (a,b):
        h.mkdir()
        (h/'config.toml').write_text('cli_auth_credentials_store = "file"\n[analytics]\nenabled = false\n')
    probe(cli,a,None)
    # Non-secret, deliberately unusable test string. Never sent to a model.
    assert run(cli,'login --with-api-key',a,'offline-test-invalid\n').returncode==0
    for h,mode in [(a,'apiKey'),(b,None),(a,'apiKey')]:
        for binary in (cli,engine):
            probe(binary,h,mode)
finally:
    shutil.rmtree(t)
