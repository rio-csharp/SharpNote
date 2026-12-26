import http.client
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import threading

import yaml


if len(sys.argv) != 2:
    sys.exit('Usage: python deploy/check-chart.py <openapi-output.json> (set HELM_TIMEOUT_SECONDS first)')
output = Path(sys.argv[1])
if not output.parent.is_dir() or output.is_dir():
    sys.exit('Expected a file path in an existing directory for the OpenAPI document')
timeout_seconds = os.environ.get('HELM_TIMEOUT_SECONDS', '')
if not timeout_seconds.isdecimal() or int(timeout_seconds) <= 0:
    sys.exit('Set HELM_TIMEOUT_SECONDS to a positive integer matching CI (e.g. 900)')

chart = 'deploy/helm/sharpnote'
fixture = dict(
    os.environ,
    BACKEND_IMAGE_REPO='example/server', FRONTEND_IMAGE_REPO='example/web', IMAGE_TAG='ci',
    APP_HOST='note.example.com', API_HOST='api.note.example.com',
    ALLOWED_HOSTS='note.example.com;api.note.example.com',
    CONNECTION_STRING='Host=127.0.0.1;Port=1;Database=fixture;Username=ci;Timeout=1',
    JWT_SIGNING_KEY='0123456789abcdef0123456789abcdef',
    ACCESS_CODE_ENCRYPTION_KEY='qxyCpllCGjdGSsXYl79eq3cDUMTIraYgJe0IkF9xGwk=',
    MEDIA_UPLOAD_TICKET_KEY='c2hhcnBub3RlLWRldi11cGxvYWQtdGlja2V0LWtleSE=',
    OAUTH_PUBLIC_BASE_URL='https://api.note.example.com', OAUTH_WEB_BASE_URL='https://note.example.com',
    CORS_ALLOWED_ORIGINS_JSON='["https://note.example.com"]',
    FORWARDED_HEADERS_KNOWN_NETWORKS_JSON='["10.42.0.0/16","127.0.0.0/8"]',
    MEDIA_ENDPOINT='https://storage.example.com', MEDIA_BUCKET='fixture',
    MEDIA_ACCESS_KEY_ID='fixture', MEDIA_SECRET_ACCESS_KEY='fixture', MEDIA_WORKER_ENABLED='false', MEDIA_SMOKE_ID='',
)


def check(condition, message):
    if not condition:
        sys.exit(message)


def render(*options, reject=False):
    result = subprocess.run(['helm', 'template', 'sharpnote', chart, '-f', '-', *options],
                            input=values, capture_output=True, text=True)
    if reject:
        check(result.returncode and 'config.allowedHosts' in result.stderr, 'Host mismatch not rejected')
        return
    check(result.returncode == 0, result.stderr)
    return {item['metadata']['name'] + '/' + item['kind']: item for item in yaml.safe_load_all(result.stdout) if item}


def resolve_env(container):
    env = {}
    for entry in container['env']:
        if 'value' in entry:
            value = entry['value']
        else:
            ref = entry['valueFrom']['secretKeyRef']
            value = objects[ref['name'] + '/Secret']['stringData'][ref['key']]
        env[entry['name']] = value
    return env


generator = [sys.executable, 'deploy/helm-values.py']
for stage, app, api, bucket in (
    ('test', 'test.csharp.host', 'test-api.csharp.host', 'sharpnote-test'),
    ('production', 'csharp.host', 'api.csharp.host', 'sharpnote-prod'),
):
    worker = dict(fixture, DEPLOY_ENVIRONMENT=stage, APP_HOST=app, API_HOST=api, ALLOWED_HOSTS=f'{app};{api}',
                  MEDIA_BUCKET=bucket, MEDIA_WORKER_ENABLED='true', MEDIA_WORKER_KEY='fixture')
    subprocess.run([*generator, '--check'], env=worker, check=True)
    for key, invalid in [('MEDIA_WORKER_KEY', ''), ('MEDIA_BUCKET', 'wrong'), ('MEDIA_SMOKE_ID', 'invalid')]:
        error = subprocess.run([*generator, '--check'], env={**worker, key: invalid}, capture_output=True, text=True)
        check(error.returncode and key in error.stderr, f'Invalid {key} not rejected')

values = subprocess.check_output([*generator, '--render'], env=fixture, text=True)
subprocess.run(['helm', 'lint', chart, '-f', '-'], input=values, text=True, check=True)
objects = render()
upgrade = render('--is-upgrade')
for hook in ('sharpnote-migrate/Job', 'sharpnote-migrate/Secret'):
    check(objects[hook] == upgrade[hook], 'Migration hook differs on upgrade')
render('--set-string', 'config.allowedHosts=api.note.example.com', reject=True)
render('--set-string', 'config.allowedHosts=note.example.com', reject=True)
check(not any('-migrate/' in key for key in render('--set', 'migrate.enabled=false')), 'Unexpected migration hook')
job = objects['sharpnote-migrate/Job']
secret = objects['sharpnote-migrate/Secret']
for item in (secret, job):
    check(item['metadata']['annotations']['helm.sh/hook'] == 'pre-install,pre-upgrade', 'Incorrect migration hook')
check(int(secret['metadata']['annotations']['helm.sh/hook-weight']) < int(job['metadata']['annotations']['helm.sh/hook-weight']),
      'Secret must precede migration')
check(job['spec']['activeDeadlineSeconds'] + 300 <= int(timeout_seconds), 'Insufficient Helm timeout')
migration = job['spec']['template']['spec']['containers'][0]
check(fixture['CONNECTION_STRING'] not in json.dumps(job), 'Connection string exposed in Job')
check(migration['command'] == ['./efbundle'] and not migration.get('args'), 'Unexpected migration command')
ref = next(e for e in migration['env'] if e['name'] == 'ConnectionStrings__SharpNote')['valueFrom']['secretKeyRef']
check(ref['name'] == secret['metadata']['name'], 'Job must reference the pre-install Secret')
backend = objects['sharpnote-backend/Deployment']['spec']['template']['spec']['containers'][0]
config = resolve_env(backend)
migration_env = resolve_env(migration)
for name in ('ASPNETCORE_ENVIRONMENT', 'AllowedHosts', 'ConnectionStrings__SharpNote'):
    check(migration_env[name] == config[name], f'Mismatched migration setting: {name}')
check(config['ConnectionStrings__SharpNote'] == fixture['CONNECTION_STRING'], 'Unexpected database connection')
check(config['ASPNETCORE_ENVIRONMENT'] == 'Production', 'Expected Production')
check(backend['readinessProbe']['timeoutSeconds'] > int(config['HealthChecks__ReadyTimeoutSeconds']),
      'Readiness probe can expire before the backend check')
for probe in ('livenessProbe', 'readinessProbe'):
    headers = backend[probe]['httpGet']['httpHeaders']
    check({'name': 'Host', 'value': fixture['APP_HOST']} in headers, 'Incorrect probe host')

host = Path('server/src/SharpNote.Host/bin/Release/net10.0/SharpNote.Host.dll').resolve()
with tempfile.TemporaryDirectory() as root:
    Path(root, 'appsettings.json').write_bytes(Path('server/src/SharpNote.Host/appsettings.json').read_bytes())
    for mode in ('Production', 'Development'):
        env = {**os.environ, **config, 'DOTNET_ENVIRONMENT': mode, 'ASPNETCORE_ENVIRONMENT': mode,
               'ASPNETCORE_URLS': 'http://127.0.0.1:0', 'Serilog__MinimumLevel__Override__Microsoft.Hosting.Lifetime': 'Information'}
        if mode == 'Development':
            env['AllowedHosts'] = 'localhost'
        with subprocess.Popen(['dotnet', str(host)], cwd=root, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                              text=True, encoding='utf-8', errors='replace') as app:
            timeout = threading.Timer(45, app.kill)
            timeout.start()
            try:
                for line in app.stdout:
                    if 'Now listening on: http://127.0.0.1:' in line:
                        port = int(line.rsplit(':', 1)[1].split()[0])
                        break
                    print(line, end='')
                else:
                    sys.exit('Backend did not start')
                drain = threading.Thread(target=app.stdout.read, daemon=True)
                drain.start()
                if mode == 'Production':
                    for probe, domain, status, body in (
                        ('livenessProbe', fixture['APP_HOST'], 200, b'Healthy'),
                        ('livenessProbe', fixture['API_HOST'], 200, b'Healthy'),
                        ('livenessProbe', 'invalid.example.com', 400, None),
                        ('readinessProbe', fixture['APP_HOST'], 503, b'Unhealthy'),
                    ):
                        client = http.client.HTTPConnection('127.0.0.1', port, timeout=10)
                        client.request('GET', backend[probe]['httpGet']['path'], headers={'Host': domain})
                        response = client.getresponse()
                        check(response.status == status and (body is None or response.read() == body),
                              f'Unexpected {probe} for {domain}: HTTP {response.status}')
                        client.close()
                else:
                    client = http.client.HTTPConnection('127.0.0.1', port, timeout=15)
                    client.request('GET', '/openapi/v1.json', headers={'Host': 'localhost:5080'})
                    response = client.getresponse()
                    document = response.read()
                    check(response.status == 200, 'Missing OpenAPI document')
                    spec = json.loads(document)
                    for endpoint in ('/api/media/{id}/authorize', '/api/pronunciations/{word}/audio/authorize'):
                        response_type = spec['paths'][endpoint]['get']['responses']['200']['content']['application/json']['schema']
                        check(response_type.get('$ref') == '#/components/schemas/MediaAuthorizeResponse', 'Worker contract changed')
                    fields = spec['components']['schemas']['MediaAuthorizeResponse']['properties']
                    for name in ('storageKey', 'sha256', 'contentType', 'sizeBytes'):
                        check(fields[name]['type'] == ('integer' if name == 'sizeBytes' else 'string'), f'Invalid Worker field: {name}')
                    output.write_bytes(document)
                    client.close()
            finally:
                timeout.cancel()
                app.kill()
                app.wait()
print('Chart, migration hooks, Production startup probes and OpenAPI export passed')
