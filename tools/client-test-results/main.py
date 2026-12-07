#!/usr/bin/env python3
"""Fail-closed placeholder for a client-only test-result assessment capability."""

import json
import sys


def main() -> int:
    try:
        request = json.loads(sys.stdin.readline())
    except (TypeError, json.JSONDecodeError):
        return 2

    response = {
        "protocolVersion": 1,
        "requestId": request.get("requestId"),
        "success": False,
        "error": (
            "This capability is client-only. The connected client must provide "
            "an implementation that assesses test output from its own process result."
        ),
    }
    sys.stdout.write(json.dumps(response, separators=(",", ":")) + "\n")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
