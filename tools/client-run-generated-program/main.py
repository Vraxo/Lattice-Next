#!/usr/bin/env python3
"""Fail-closed placeholder for a client-only generated-program runner.

Lattice.Server advertises this function to tool-calling clients but never executes
this placeholder. The connected client supplies the implementation and owns all
workspace, process, and approval behavior.
"""

import json
import sys


def main() -> int:
    line = sys.stdin.readline()
    try:
        request = json.loads(line)
    except (TypeError, json.JSONDecodeError):
        return 2

    response = {
        "protocolVersion": 1,
        "requestId": request.get("requestId"),
        "success": False,
        "error": (
            "This capability is client-only. The connected client must provide "
            "an implementation with its own workspace, process, and approval context."
        ),
    }
    sys.stdout.write(json.dumps(response, separators=(",", ":")) + "\\n")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
