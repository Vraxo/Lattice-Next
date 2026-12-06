import json
from pathlib import Path
import subprocess
import sys
import unittest


class ClientOnlyToolTests(unittest.TestCase):
    def test_stdio_entry_fails_closed_without_a_client_implementation(self):
        tool = Path(__file__).with_name("main.py")
        request = {
            "protocolVersion": 1,
            "requestId": "client-only-test",
            "operation": "execute",
            "arguments": {"subject": "Pong", "language": "Python"},
        }

        completed = subprocess.run(
            [sys.executable, str(tool)],
            input=json.dumps(request) + "\n",
            text=True,
            capture_output=True,
            check=False,
            timeout=5,
        )

        self.assertEqual(0, completed.returncode, completed.stderr)
        response = json.loads(completed.stdout)
        self.assertEqual(1, response["protocolVersion"])
        self.assertEqual("client-only-test", response["requestId"])
        self.assertFalse(response["success"])
        self.assertIn("client-only", response["error"].lower())
        self.assertIn("connected client must provide", response["error"])


if __name__ == "__main__":
    unittest.main()
