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

Format the 60 GB data disk as XFS and mount it at `/data`. Use the UUID in `/etc/fstab`:

```bash
mkfs.xfs -f /dev/vdb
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
write-kubeconfig-mode: "0644"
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

### 3.3 Tooling

```bash
# helm (adjust the version as needed)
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
- Workflow: `.github/workflows/ci-cd.yml`
  - push to `develop` → `test` → `build` → `deploy(test)`
  - push to `main` → `test` → `build` → `deploy(production)`
  - pull requests → `test` only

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

### 5.3 Container Registry (GHCR)

The workflow pushes `ghcr.io/<owner>/sharpnote-server:<sha>` and `sharpnote-web:<sha>` using `GITHUB_TOKEN`. For k3s to pull the images, set both GitHub packages to **Public** (Package settings → Danger Zone → Change visibility → Public). Alternatively configure an `imagePullSecret` on k3s, which requires more maintenance (token rotation).

### 5.4 Deployment Flow

1. Commit and push to `develop`.
2. GitHub Actions runs `test` → `build` (push images to GHCR) → `deploy`.
3. The `deploy` job renders `deploy/helm/sharpnote/values-ci.tpl.yaml` from the environment variables/secrets with `envsubst`, uploads the chart and values to `/tmp/sharpnote` over SSH.
4. It runs `helm upgrade --install sharpnote /tmp/sharpnote/deploy/helm/sharpnote -f ... --wait`.
5. The chart's `pre-install/pre-upgrade` hook runs a migration Job first (the `efbundle` binary inside the backend image applies EF migrations), then the frontend and backend roll out and the Ingress takes effect.
6. The pipeline ends with a health check: `curl https://<APP_HOST>/health/ready`.

Before the first deployment, make sure the server can reach GHCR, PostgreSQL is listening on the node IP, and `pg_hba.conf` allows `10.42.0.0/16`.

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
- Make sure every production prerequisite is ready before the first push to `main`.
