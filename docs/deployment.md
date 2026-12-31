# SharpNote Deployment Guide (From Scratch)

> This guide records how we set up our own environments. It is provided for reference only; adapt it to your own infrastructure as needed.

This guide describes how to deploy SharpNote to a fresh Linux server, using the test environment `test.csharp.host` as the reference. The production environment follows the same steps with the production domain, IP addresses, and secrets.

## Architecture

- **Cloudflare Tunnel** (a `cloudflared` systemd service on the host) forwards public HTTPS traffic to the local Traefik instance. The origin server does not need to expose ports 80/443.
- **k3s** (single node) runs Traefik, CoreDNS, metrics-server, local-path-provisioner, and the SharpNote frontend / backend Pods.
- **PostgreSQL 19** runs directly on the host. Its data directory is `/data/pgdata`, and it only accepts connections from localhost and the k3s Pod network.
- **GitHub Actions** builds images and pushes them to GHCR, then deploys over SSH with Helm. The `develop` branch deploys to the `test` environment; the `main` branch deploys to `production`.

## 1. Base System Configuration

Commands below use Rocky Linux 9. OpenCloudOS 9 is similar; the package management commands are the same.

### 1.1 Updates and Hardening

```bash
dnf -y makecache && dnf -y upgrade && reboot
```

SSH:

- Log in with an ed25519 key; `~/.ssh/authorized_keys` must be mode 600.
- `/etc/ssh/sshd_config`: `PasswordAuthentication no`, `PermitRootLogin prohibit-password`, `PubkeyAuthentication yes`.
- Hardening: `MaxAuthTries 3`, `X11Forwarding no`, `AllowTcpForwarding no`, `ClientAliveInterval 60`, `ClientAliveCountMax 3`.
- Use a non-standard SSH port (for example `12345`).

Firewall (firewalld) allows SSH only:

```bash
firewall-cmd --permanent --add-port=12345/tcp
firewall-cmd --reload
```

Start SELinux in permissive mode: set `SELINUX=permissive` in `/etc/selinux/config` and reboot. Consider moving to enforcing later after confirming there are no denials.

Swap (optional but recommended for small instances):

```bash
swapon --show || true
fallocate -l 4G /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile
echo '/swapfile none swap sw 0 0' >> /etc/fstab
```

NTP: use a public pool (`/etc/chrony.conf`):

```
pool 2.rocky.pool.ntp.org iburst
```

```bash
systemctl restart chronyd && chronyc tracking
```

### 1.2 Data Disk

This example assumes a new, empty data disk. **Formatting destroys existing data.** Verify the device and mount points with `lsblk -f` first. Replace `/dev/vdb` with the verified device. If the disk already holds data, skip formatting and confirm the mount and backup before proceeding.

```bash
mkfs.xfs /dev/vdb
lsblk -f /dev/vdb
mkdir -p /data
# Replace the matching line in /etc/fstab with: UUID=<uuid> /data xfs defaults 0 0
systemctl daemon-reload && mount -a
mkdir -p /data/logs
```

## 2. Cloudflare Tunnel

1. Add the domain to Cloudflare and change the name servers at the registrar to the two Cloudflare nameservers. Wait until the zone status is Active.
2. Install `cloudflared` and register it as a service. Create a Cloudflared tunnel in the Cloudflare dashboard (Networking → Tunnels), copy the token, and run:

```bash
curl -fsSL https://pkg.cloudflare.com/cloudflared.repo | tee /etc/yum.repos.d/cloudflared.repo
dnf -y install cloudflared
cloudflared service install <TUNNEL_TOKEN>
```

3. Add two **Published application** routes on the tunnel:

| Hostname | Service URL |
|---|---|
| `test.csharp.host` | `http://localhost:80` |
| `test-api.csharp.host` | `http://localhost:80` |

Cloudflare creates the proxied CNAME records automatically. TLS is terminated at the Cloudflare edge, so the origin does not need a certificate.

## 3. k3s and Helm

### 3.1 Kernel Modules and Firewall

```bash
cat > /etc/modules-load.d/k3s.conf <<'EOF'
br_netfilter
overlay
vxlan
EOF
modprobe br_netfilter overlay vxlan

cat > /etc/sysctl.d/90-k3s.conf <<'EOF'
net.ipv4.ip_forward = 1
net.bridge.bridge-nf-call-iptables = 1
net.bridge.bridge-nf-call-ip6tables = 1
EOF
sysctl --system

firewall-cmd --permanent --zone=trusted --add-source=10.42.0.0/16
firewall-cmd --permanent --zone=trusted --add-source=10.43.0.0/16
firewall-cmd --reload
```

### 3.2 Install k3s

If the host has swap, tell kubelet not to fail on it:

```bash
mkdir -p /etc/rancher/k3s
cat > /etc/rancher/k3s/config.yaml <<'EOF'
write-kubeconfig-mode: "0600"
kubelet-arg:
  - "fail-swap-on=false"
EOF
curl -sfL https://get.k3s.io | sh -
```

Verify:

```bash
systemctl is-active k3s
k3s kubectl get nodes
k3s kubectl get pods -A
```

Keep the k3s admin kubeconfig private. Configure the deployment account's access to the release namespace separately. Verify that Helm can reach the intended cluster from a non-interactive SSH session as `SSH_USER`; the workflow does not upload a kubeconfig.

### 3.3 Tooling

```bash
# Match HELM_VERSION in .github/workflows/ci-cd.yml on both deployment hosts.
cd /tmp && curl -sL -o helm.tar.gz https://get.helm.sh/helm-v4.3.3-linux-amd64.tar.gz
tar -xzf helm.tar.gz linux-amd64/helm && install -m 755 linux-amd64/helm /usr/local/bin/helm

# k9s (terminal dashboard)
cd /tmp && curl -sL -o k9s.tar.gz https://github.com/derailed/k9s/releases/latest/download/k9s_Linux_amd64.tar.gz
tar -xzf k9s.tar.gz k9s && install -m 755 k9s /usr/local/bin/k9s
mkdir -p /root/.kube && ln -sf /etc/rancher/k3s/k3s.yaml /root/.kube/config
```

## 4. PostgreSQL 19 (on the Host)

```bash
dnf -y module disable postgresql
dnf -y install https://download.postgresql.org/pub/repos/yum/reporpms/EL-9-x86_64/pgdg-redhat-repo-latest.noarch.rpm
rpm --import /etc/pki/rpm-gpg/PGDG-RPM-GPG-KEY-RHEL
dnf -y install postgresql19-server postgresql19-contrib

mkdir -p /data/pgdata && chown postgres:postgres /data/pgdata && chmod 700 /data/pgdata
su - postgres -s /bin/sh -c "/usr/pgsql-19/bin/initdb -D /data/pgdata --locale=C.UTF-8 --encoding=UTF8"

mkdir -p /etc/systemd/system/postgresql-19.service.d
printf '[Service]\nEnvironment=PGDATA=/data/pgdata\n' > /etc/systemd/system/postgresql-19.service.d/override.conf
systemctl daemon-reload && systemctl enable --now postgresql-19
```

In `/data/pgdata/postgresql.conf`:

```ini
listen_addresses = 'localhost,10.0.81.130'   # 10.0.81.130 is the node's private IP
```

Append to `/data/pgdata/pg_hba.conf`:

```
host    all             all             10.42.0.0/16           scram-sha-256
```

Also change the `127.0.0.1/32` and `::1/128` entries from `trust` to `scram-sha-256`. Create the role and database (generate the password yourself and store it in the GitHub environment secret):

```bash
su - postgres -s /bin/sh -c "/usr/pgsql-19/bin/psql -c \"CREATE ROLE sharpnote LOGIN PASSWORD '<DB_PASSWORD>';\""
su - postgres -s /bin/sh -c "/usr/pgsql-19/bin/psql -c \"CREATE DATABASE sharpnote OWNER sharpnote;\""
su - postgres -s /bin/sh -c "/usr/pgsql-19/bin/psql -d sharpnote -c \"CREATE EXTENSION pg_trgm;\""
systemctl restart postgresql-19
```

## 5. GitHub Environments and CI/CD

### 5.1 Branches and Environments

- Branches: `develop` (test), `main` (production).
- Environments: `test` only allows deployments from `develop`; `production` only allows `main` (optionally enable Required reviewers).
- Protect `main` against direct pushes. Require a pull request from this repository's `develop` and a successful verification job. This is a repository setting, not something the workflow can enforce after a push.
- In `.github/workflows/ci-cd.yml`, pushes and manual runs on `develop` require successful server, web and chart/API checks plus both image builds before deployment to `test`. Builds can run alongside checks. Other branches and tags cannot be deployed manually.
- Pull requests never deploy or publish images. PRs to `develop` run checks and builds. PRs to `main` require a successful `test` deployment of the exact PR head from `develop` and reuse that verification.
- On `main`, pushes and manual runs must match the tested SHA or the exact Git tree of a successful `develop` deployment among the ten recent test deployments. A merge that changes the tree must go through test again. Only this verified path accepts skipped checks. Both image jobs must still succeed.
- CI requires PostgreSQL 17 for integration tests, including the populated upgrade from `20261222160251_RefactorBlocksAndStorage`. It does not support upgrading obsolete identity or storage layouts. Never rewrite applied migrations or edit `__EFMigrationsHistory` to make a check pass.
- Chart validation uses synthetic settings and a Release build. It starts a Production host on loopback, verifies Host filtering, liveness and the expected readiness failure with an unreachable fixture database. A separate Development host exports OpenAPI with Host `localhost:5080`. CI checks the Worker metadata contract and regenerates the web API types from that export. New, removed or changed files fail CI. See [API contract rules](../AGENTS.md#code-and-contracts) for local generation.

### 5.2 Configuration per Environment

**Secrets**

| Name | Description |
|---|---|
| `SSH_HOST` | Server IP (kept in secrets so it is masked in public repository logs) |
| `SSH_PORT` | SSH port, e.g. `12345` (kept in secrets so it is masked in public repository logs) |
| `SSH_USER` | SSH user, e.g. `sharpnote_user` (kept in secrets so it is masked in public repository logs) |
| `SSH_PRIVATE_KEY` | Dedicated ed25519 private key for CI (public key added to the server's `authorized_keys`) |
| `SSH_KNOWN_HOSTS` | The matching known_hosts line for the host and port (`[ip]:port ssh-ed25519 AAAA...`) |
| `CONNECTION_STRING` | `Host=<node private IP>;Port=5432;Database=sharpnote;Username=sharpnote;Password=<DB_PASSWORD>` |
| `JWT_SIGNING_KEY` | Random key (at least 32 bytes; `openssl rand -base64 32`) |
| `ACCESS_CODE_ENCRYPTION_KEY` | Random base64 32-byte key (`openssl rand -base64 32`) |
| `MEDIA_UPLOAD_TICKET_KEY` | Independent random base64 32-byte upload ticket key |
| `MEDIA_ACCESS_KEY_ID` / `MEDIA_SECRET_ACCESS_KEY` | Object store credentials for the backend |
| `MEDIA_WORKER_KEY` | Required for Worker routing; must match the secret in the same Cloudflare environment |
| `PRONUNCIATION_API_KEY` | Dictionary provider key when enabled |
| `AI_API_KEY` | AI provider key (may be empty when `AI_ENABLED=false`) |

**Variables**

| Name | Example (test) |
|---|---|
| `APP_HOST` | `test.csharp.host` |
| `API_HOST` | `test-api.csharp.host` |
| `ALLOWED_HOSTS` | `test.csharp.host;test-api.csharp.host` |
| `OAUTH_PUBLIC_BASE_URL` | `https://test.csharp.host` |
| `OAUTH_WEB_BASE_URL` | `https://test.csharp.host` |
| `CORS_ALLOWED_ORIGINS_JSON` | `["https://test.csharp.host"]` |
| `FORWARDED_HEADERS_KNOWN_NETWORKS_JSON` | `["10.42.0.0/16","127.0.0.0/8"]` |
| `FORWARDED_HEADERS_FORWARD_LIMIT` | `2` |
| `REGISTRATION_ENABLED` | `true` |
| `AI_ENABLED` | `false` |
| `AI_BASE_URL` / `AI_MODEL` | Empty or as needed |
| `AI_MAX_TOOL_ITERATIONS` / `AI_COMPACT_THRESHOLD_TOKENS` / `AI_MAX_OUTPUT_TOKENS` | Defaults: `64` / `750000` / `0` (`0` uses provider default) |
| `BACKEND_REPLICAS` / `FRONTEND_REPLICAS` | Defaults: 1 in test and 2 in production |
| `MEDIA_ENDPOINT` | `https://<account>.r2.cloudflarestorage.com` |
| `MEDIA_BUCKET` / `MEDIA_REGION` | `sharpnote-test` / `auto` |
| `MEDIA_MAX_TOTAL_STORAGE_BYTES` / `MEDIA_DAILY_UPLOAD_LIMIT_BYTES` | `107374182400` / `0` (no daily limit) |
| `MEDIA_WORKER_ENABLED` | `true` if the Worker serves this environment; defaults to `false` |
| `MEDIA_SMOKE_ID` | Optional UUID of a dedicated public test file; requires Worker checks |
| `PRONUNCIATION_ENABLED` / `PRONUNCIATION_DICTIONARY` | `false` / `collegiate` |

### 5.3 Container Registry (GHCR)

The workflow pushes `ghcr.io/<owner>/sharpnote-server:<sha>` and `sharpnote-web:<sha>` using `GITHUB_TOKEN`. For k3s to pull the images, set both GitHub packages to **Public** (Package settings → Danger Zone → Change visibility → Public). Alternatively configure an `imagePullSecret` on k3s, which requires more maintenance (token rotation).

### 5.4 Deployment Flow

1. Before deployment, verify GHCR access, database connectivity from the Pod network, migration compatibility and recovery readiness (section 5.6). Both ingress names must appear in semicolon-separated `ALLOWED_HOSTS`. Confirm the remote deploy user's `helm version --template '{{.Version}}'` returns `v4.3.3`. The workflow checks this before uploading the chart. Change the pinned CI and server versions together.
2. `deploy/helm-values.py --check` validates environment inputs before SSH. The runner verifies the pinned SSH host key, uploads the chart to a run-specific directory, and pipes JSON from `--render` directly over SSH to `helm upgrade --install sharpnote <chart> -f - --rollback-on-failure --timeout 900s`. Do not print or archive rendered values.
3. On install and upgrade a Secret hook (weight −10) precedes the migration Job (−5). The Job uses the backend's environment and AllowedHosts, reads only the connection string from that Secret and starts `./efbundle` without CLI credentials. Its deadline is 600 s; CI requires at least 300 s extra in Helm's per-operation timeout. The hook does not depend on a previous release's application Secret.
4. Successful hooks are scheduled for removal. After interruption or failure, check for leftover Job and Secret resources named `sharpnote-migrate`. Collect logs before the next attempt; the next hook run replaces prior resources. Do not remove a Secret while migration Pods still need it. Restrict access to Kubernetes Secrets, Pod environments, backups and Helm release records: values remain sensitive even with Secret references.
5. Helm waits for resource readiness. After success, `deploy/verify-deployment.py` checks public HTTPS readiness (HTTP 200 and exactly `Healthy`) and optionally media. Each probe gets three attempts with 10-second socket timeouts and 3-second retry delays. The step is limited to three minutes. Redirects are not followed. Failure marks the deployment unsuccessful and blocks verification reuse for that deployment; it does **not** undo the Helm release or database changes.

### 5.5 Media Worker

The backend can serve media without the Worker. When Cloudflare routes are active, set `MEDIA_WORKER_ENABLED=true` for that GitHub Environment. The flag enables validation; it does not publish the Worker, change its routes, or replace its secret. Leaving it unset does not remove an existing backend key.

- CI runs `node --test deploy/media-worker/index.test.mjs` with simulated origin, cache and R2. Both environments in `deploy/media-worker/wrangler.toml` are checked. Deployment preflight compares app routes, API origin and R2 binding with the selected environment, and requires a nonempty shared key. It cannot compare live Cloudflare secrets.
- Release the Worker separately using the matching Wrangler environment (`test` or `production`). Check both authorization endpoints before changing routes. The API origin must reach the backend directly. For incompatible changes, deploy a backward-compatible origin first and keep the previous Worker version available.
- To enable the end-to-end check, first publish a Worker that returns `X-SharpNote-Media: worker`, then set `MEDIA_SMOKE_ID` to a stable, nonempty public fixture in that environment. No credentials or notebook codes are sent. The check requests `bytes=0-0` and requires 206, a matching Content-Range, one byte and the Worker header. A backend-only response cannot pass. Without this ID the workflow explicitly skips this probe.
- If only media fails, check the fixture's visibility, Worker version, routes, shared key, authorization response and R2 object. Fix or revert the Worker independently. A missing pronunciation object still needs restoration; a later read can succeed once it exists again.

### 5.6 Database migration and recovery

**Helm rollback is not database rollback.** Old Pods can serve traffic during a pre-upgrade migration. Prefer adding compatible structures, migrating and verifying data in a later release, and dropping old structures only after the rollback window. If that is impossible, schedule maintenance and stop all writers, including background jobs, before migration. Do not start a destructive release without a tested restore plan.

1. Record the release revision, image SHA and last applied migration. Before risky changes, take a protected PostgreSQL backup and retain corresponding media objects and encryption keys. Use PostgreSQL tools compatible with the server and a secured connection profile. For example, run `pg_dump -Fc -d sharpnote -f "$BACKUP"` after writes are stopped. Store the backup outside the deployment host.
2. Restore to a **new isolated database**, never over the live database: create the database and required extensions/roles, then use `pg_restore --exit-on-error --no-owner -d "$RESTORE_DB" "$BACKUP"` as the intended owner. Verify migration history, ownership, page/block counts, representative notebook reads and media references with the matching application version. Isolate background jobs from live storage. A dump file alone is not proof of recoverability.
3. If the migration fails or times out, stop retries. Inspect Job status, events, logs and applied migrations. Confirm no migration is still running. A failed release may already have applied some changes. Prefer a reviewed forward fix; never assume `Down()` restores dropped data.
4. If the rollout fails, check `helm history sharpnote`, running images and database compatibility. Helm attempts application rollback on upgrade failure (uninstall on failed first install). If the old version cannot use the migrated schema, keep writes stopped. Have the operator choose a compatible forward release or a verified restore with matching images, keys and storage. Preserve the failed database, reconcile post-backup writes, and obtain approval before switching traffic. Avoid rerunning the failed migration during recovery.
5. If only the public probe fails, compare Pod readiness with a local Traefik request using the app Host. Check DNS, TLS, Tunnel, Ingress and Worker separately. Fix routing first. Only consider a manual application rollback if the release is faulty and schema compatibility is confirmed. After recovery verify readiness, existing content, a controlled save and media before resuming normal traffic.

## 6. Verification and Troubleshooting

```bash
k3s kubectl get pods
k3s kubectl get ingress
curl -H 'Host: test.csharp.host' http://localhost/health/ready
curl https://test.csharp.host/health/live
```

Common issues:

- **Image pull returns 401 / ErrImagePull / ImagePullBackOff**: the GHCR package is still private; change it to Public.
- **Backend Pod probe returns 400 / CrashLoopBackOff**: the kubelet probe uses the Pod IP as Host by default, which `AllowedHosts` rejects. The chart sets a `Host: <APP_HOST>` header on the probes (see `backend-deployment.yaml`).
- **`/health/ready` returns 503**: the database is unreachable or migrations have not been applied. Check `CONNECTION_STRING`, `pg_hba.conf`, and whether the Pod can reach port 5432 on the node IP.
- **Helm reports the migrate Job is not ready**: inspect the migration Pod logs with `k3s kubectl get pods -A` and `k3s kubectl logs`; the usual causes are image pull or database connectivity.
- **`AllowedHosts` validation fails**: outside Development it cannot be empty or `*`; configure specific host names.

## 7. Production Environment (OpenCloudOS / Tencent Cloud)

Follow the same steps on the production server with these differences:

- The operating system is OpenCloudOS (RHEL 9 compatible; commands are essentially the same).
- Create (or reuse) a Cloudflare Tunnel and add the production hostnames (for example `csharp.host`, `api.csharp.host`) as Routes pointing to that server's Traefik.
- Generate all secrets fresh (JWT signing key, access code key, database password, CI SSH key). Do not reuse the test secrets.
- Fill in the corresponding Secrets/Variables in the GitHub `production` environment. Required reviewers are recommended for production.
- Verify production prerequisites before merging the first `develop` → `main` pull request.
