import http.client
import os
import re
import sys
import time


def probe(label, path, media=False):
    for attempt in range(1, 4):
        client = http.client.HTTPSConnection(os.environ["APP_HOST"], timeout=10)
        try:
            client.request("GET", path, headers={"Range": "bytes=0-0"} if media else {})
            result = client.getresponse()
            expected = 206 if media else 200
            if result.status != expected:
                reason = f"HTTP {result.status}, expected {expected}"
                if 300 <= result.status < 400:
                    reason += " (redirect not followed)"
            elif media and result.getheader("X-SharpNote-Media") != "worker":
                reason = "missing or incorrect X-SharpNote-Media header"
            elif media and not re.fullmatch(r"bytes 0-0/[1-9][0-9]*", result.getheader("Content-Range", "")):
                reason = "expected Content-Range: bytes 0-0/<positive size>"
            elif media and len(result.read(2)) != 1:
                reason = "expected exactly one media byte"
            elif not media and result.read(8) != b"Healthy":
                reason = "expected readiness body Healthy"
            else:
                print(f"{label} passed")
                return
        except (OSError, http.client.HTTPException) as error:
            reason = type(error).__name__
        finally:
            client.close()
        print(f"{label} attempt {attempt}: {reason}", flush=True)
        if attempt < 3:
            time.sleep(3)
    sys.exit(f"::error::{label} failed after Helm completed. No rollback requested; see docs/deployment.md.")


if __name__ == "__main__":
    probe("External readiness", "/health/ready")
    if media_id := os.environ.get("MEDIA_SMOKE_ID"):
        probe("Worker media", f"/api/media/{media_id}", media=True)
    else:
        print("Worker media probe not configured")
