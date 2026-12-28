import json
import os
import re
import sys
import tomllib
from pathlib import Path


def parse_bool(name):
    value = os.environ.get(name, "false").strip().lower()
    if value not in ("true", "false"):
        sys.exit(f"{name} must be true or false")
    return value == "true"


def parse_json(name, default):
    raw = os.environ.get(name, "").strip()
    return json.loads(raw) if raw else default


def require(name):
    if not os.environ.get(name, "").strip():
        sys.exit(f"Missing {name}")
    return os.environ[name]


for name in (
    "APP_HOST", "API_HOST", "ALLOWED_HOSTS", "CONNECTION_STRING", "JWT_SIGNING_KEY",
    "ACCESS_CODE_ENCRYPTION_KEY", "MEDIA_UPLOAD_TICKET_KEY", "OAUTH_PUBLIC_BASE_URL",
    "OAUTH_WEB_BASE_URL", "MEDIA_ENDPOINT", "MEDIA_BUCKET", "MEDIA_ACCESS_KEY_ID", "MEDIA_SECRET_ACCESS_KEY",
):
    require(name)

for name in ("APP_HOST", "API_HOST"):
    if not re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9.-]*", os.environ[name]):
        sys.exit(f"Invalid {name}")
    if os.environ[name].lower() not in os.environ["ALLOWED_HOSTS"].lower().split(";"):
        sys.exit(f"ALLOWED_HOSTS must include {name}")

if not parse_json("CORS_ALLOWED_ORIGINS_JSON", []):
    sys.exit("Missing CORS_ALLOWED_ORIGINS_JSON")

if parse_bool("MEDIA_WORKER_ENABLED"):
    require("MEDIA_WORKER_KEY")
    probe = os.environ.get("MEDIA_SMOKE_ID")
    if probe and not re.fullmatch(r"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}", probe):
        sys.exit("Invalid MEDIA_SMOKE_ID")
    config = tomllib.loads(Path("deploy/media-worker/wrangler.toml").read_text(encoding="utf-8"))
    if config["main"] != "src/index.js":
        sys.exit("Unexpected Worker entry point")
    worker = config["env"][require("DEPLOY_ENVIRONMENT")]
    if worker["vars"]["API_ORIGIN"] != "https://" + os.environ["API_HOST"]:
        sys.exit("Worker API_ORIGIN does not match API_HOST")
    if not any(b["binding"] == "MEDIA_BUCKET" and b["bucket_name"] == os.environ["MEDIA_BUCKET"] for b in worker["r2_buckets"]):
        sys.exit("Worker MEDIA_BUCKET binding does not match MEDIA_BUCKET")
    for route in ("media", "pronunciations"):
        if not any(r["pattern"] == f"{os.environ['APP_HOST']}/api/{route}/*" for r in worker["routes"]):
            sys.exit(f"Missing Worker route for {route}")
elif os.environ.get("MEDIA_SMOKE_ID"):
    sys.exit("MEDIA_SMOKE_ID requires MEDIA_WORKER_ENABLED=true")

values = {
    "backend": {
        "replicas": int(os.environ.get("BACKEND_REPLICAS", "1")),
        "image": {
            "repository": os.environ["BACKEND_IMAGE_REPO"],
            "tag": os.environ["IMAGE_TAG"],
            "pullPolicy": "IfNotPresent",
        },
    },
    "frontend": {
        "replicas": int(os.environ.get("FRONTEND_REPLICAS", "1")),
        "image": {
            "repository": os.environ["FRONTEND_IMAGE_REPO"],
            "tag": os.environ["IMAGE_TAG"],
            "pullPolicy": "IfNotPresent",
        },
    },
    "ingress": {
        "appHost": os.environ["APP_HOST"],
        "apiHost": os.environ["API_HOST"],
    },
    "config": {
        "aspnetcoreEnvironment": "Production",
        "allowedHosts": os.environ["ALLOWED_HOSTS"],
        "connectionString": os.environ["CONNECTION_STRING"],
        "jwt": {"signingKey": os.environ["JWT_SIGNING_KEY"]},
        "accessCodeEncryption": {"key": os.environ["ACCESS_CODE_ENCRYPTION_KEY"]},
        "mediaUploadTicket": {"key": os.environ["MEDIA_UPLOAD_TICKET_KEY"]},
        "mediaWorker": {"key": os.environ.get("MEDIA_WORKER_KEY", "")},
        "auth": {"registrationEnabled": parse_bool("REGISTRATION_ENABLED")},
        "oauth": {
            "publicBaseUrl": os.environ["OAUTH_PUBLIC_BASE_URL"],
            "webBaseUrl": os.environ["OAUTH_WEB_BASE_URL"],
        },
        "cors": {"allowedOrigins": parse_json("CORS_ALLOWED_ORIGINS_JSON", [])},
        "forwardedHeaders": {
            "knownNetworks": parse_json("FORWARDED_HEADERS_KNOWN_NETWORKS_JSON", []),
            "forwardLimit": int(os.environ.get("FORWARDED_HEADERS_FORWARD_LIMIT", "1")),
        },
        "ai": {
            "enabled": parse_bool("AI_ENABLED"),
            "baseUrl": os.environ.get("AI_BASE_URL", ""),
            "apiKey": os.environ.get("AI_API_KEY", ""),
            "model": os.environ.get("AI_MODEL", ""),
            "maxToolIterations": int(os.environ.get("AI_MAX_TOOL_ITERATIONS") or "64"),
            "compactThresholdTokens": int(os.environ.get("AI_COMPACT_THRESHOLD_TOKENS") or "750000"),
            "maxOutputTokens": int(os.environ.get("AI_MAX_OUTPUT_TOKENS") or "0"),
        },
        "media": {
            "endpoint": os.environ["MEDIA_ENDPOINT"],
            "bucket": os.environ["MEDIA_BUCKET"],
            "region": os.environ.get("MEDIA_REGION", "auto"),
            "accessKeyId": os.environ["MEDIA_ACCESS_KEY_ID"],
            "secretAccessKey": os.environ["MEDIA_SECRET_ACCESS_KEY"],
            "maxTotalStorageBytes": int(os.environ.get("MEDIA_MAX_TOTAL_STORAGE_BYTES", "107374182400")),
            "dailyUploadLimitBytes": int(os.environ.get("MEDIA_DAILY_UPLOAD_LIMIT_BYTES", "0")),
        },
        "pronunciation": {
            "enabled": parse_bool("PRONUNCIATION_ENABLED"),
            "dictionary": os.environ.get("PRONUNCIATION_DICTIONARY", "collegiate"),
            "apiKey": os.environ.get("PRONUNCIATION_API_KEY", ""),
        },
    },
}
if sys.argv[1:] == ["--render"]:
    print(json.dumps(values))
elif sys.argv[1:] != ["--check"]:
    sys.exit("Expected --check or --render")
