import json
from pathlib import Path
import subprocess
import sys
import unittest


class ClientOnlyRunnerTests(unittest.TestCase):
    def test_stdio_entry_fails_closed_without_a_client_implementation(self):
        script = Path(__file__).with_name("main.py")
        request = {
            "protocolVersion": 1,
            "requestId": "client-only-runner-test",
            "operation": "execute",
            "arguments": {"subject": "Pong", "language": "python"},
        }

        completed = subprocess.run(
            [sys.executable, str(script)],
            input=json.dumps(request) + "\n",
            text=True,
            capture_output=True,
            check=False,
            timeout=5,
        )

        self.assertEqual(0, completed.returncode, completed.stderr)
        response = json.loads(completed.stdout)
        self.assertEqual(1, response["protocolVersion"])
        self.assertEqual("client-only-runner-test", response["requestId"])
        self.assertFalse(response["success"])
        self.assertIn("client-only", response["error"].lower())
        self.assertIn("connected client must provide", response["error"])


if __name__ == "__main__":
    unittest.main()
