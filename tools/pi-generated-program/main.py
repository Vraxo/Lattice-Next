#!/usr/bin/env python3
"""Fail-closed placeholder for the Pi-only generated-program client capability.

Lattice.Server loads this manifest to advertise the function to compatible clients.
The server never executes this script. Only the matching Pi extension can save files,
because it has the user's interactive approval context and workspace mutation queue.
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
            "This capability is client-only. Load "
            "integrations/pi/lattice-workspace.js in Pi to execute it."
        ),
    }
    sys.stdout.write(json.dumps(response, separators=(",", ":")) + "\n")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
