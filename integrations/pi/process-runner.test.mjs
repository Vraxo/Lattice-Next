import assert from "node:assert/strict";
import { mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import test from "node:test";

import {
  getProgramInterpreter,
  runGeneratedProgram,
} from "./process-runner.mjs";

async function withProgram(source, action) {
  const workspace = await mkdtemp(join(tmpdir(), "lattice-pi-runner-"));
  const fileName = "generated.py";
  const targetPath = join(workspace, fileName);

  try {
    await writeFile(targetPath, source, "utf8");
    return await action({ workspace, targetPath, fileName });
  } finally {
    await rm(workspace, { recursive: true, force: true });
  }
}

test("runs Python and captures exit code, stdout, and stderr", async () => {
  await withProgram(
    "import sys\nsys.stdout.write('hello')\nsys.stderr.write('warning')\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await runGeneratedProgram(
        targetPath,
        workspace,
        "python",
        fileName,
      );

      assert.equal(report.status, "exited");
      assert.equal(report.exitCode, 0);
      assert.equal(report.exitCodeText, "0");
      assert.equal(report.stdout, "hello");
      assert.ok(report.stderr.endsWith("warning"), report.stderr);
      assert.equal(report.stdoutTruncated, false);
      assert.equal(report.stderrTruncated, false);
      assert.equal(report.fileName, fileName);
      assert.equal(report.language, "python");
      assert.equal(report.interpreter, "python");
    },
  );
});

test("preserves a non-zero process exit code", async () => {
  await withProgram(
    "raise SystemExit(7)\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await runGeneratedProgram(
        targetPath,
        workspace,
        "python",
        fileName,
      );

      assert.equal(report.status, "exited");
      assert.equal(report.exitCode, 7);
      assert.equal(report.exitCodeText, "7");
    },
  );
});

test("terminates a program that exceeds its runtime limit", async () => {
  await withProgram(
    "import time\ntime.sleep(10)\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await runGeneratedProgram(
        targetPath,
        workspace,
        "python",
        fileName,
        undefined,
        { timeoutMs: 150 },
      );

      assert.equal(report.status, "timed-out");
      assert.equal(report.exitCode, null);
      assert.equal(report.exitCodeText, "unavailable");
    },
  );
});

test("terminates a running program when its AbortSignal is cancelled", async () => {
  await withProgram(
    "import time\ntime.sleep(10)\n",
    async ({ workspace, targetPath, fileName }) => {
      const controller = new AbortController();
      const running = runGeneratedProgram(
        targetPath,
        workspace,
        "python",
        fileName,
        controller.signal,
      );

      setTimeout(() => controller.abort(), 100);
      const report = await running;

      assert.equal(report.status, "cancelled");
      assert.equal(report.exitCode, null);
      assert.equal(report.exitCodeText, "unavailable");
    },
  );
});

test("terminates a program and caps captured output", async () => {
  await withProgram(
    "import sys\nsys.stdout.write('x' * 8192)\nsys.stdout.flush()\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await runGeneratedProgram(
        targetPath,
        workspace,
        "python",
        fileName,
        undefined,
        { maxOutputBytes: 128 },
      );

      assert.equal(report.status, "output-limit");
      assert.equal(report.stdoutTruncated, true);
      assert.ok(Buffer.byteLength(report.stdout, "utf8") <= 128);
    },
  );
});

test("keeps Unicode output within the exact byte limit", async () => {
  await withProgram(
    "import sys\nsys.stdout.write('é' * 1000)\nsys.stdout.flush()\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await runGeneratedProgram(
        targetPath,
        workspace,
        "python",
        fileName,
        undefined,
        { maxOutputBytes: 127 },
      );

      assert.equal(report.status, "output-limit");
      assert.equal(report.stdoutTruncated, true);
      assert.ok(Buffer.byteLength(report.stdout, "utf8") <= 127);
    },
  );
});

test("caps standard error independently of standard output", async () => {
  await withProgram(
    "import sys\nsys.stderr.write('e' * 1024)\nsys.stderr.flush()\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await runGeneratedProgram(
        targetPath,
        workspace,
        "python",
        fileName,
        undefined,
        { maxOutputBytes: 96 },
      );

      assert.equal(report.status, "output-limit");
      assert.equal(report.stdout, "");
      assert.equal(report.stderrTruncated, true);
      assert.ok(Buffer.byteLength(report.stderr, "utf8") <= 96);
    },
  );
});

test("removes API-key environment variables before starting generated code", async () => {
  const previous = process.env.LATTICE_SERVER_API_KEY;
  process.env.LATTICE_SERVER_API_KEY = "test-secret-that-must-not-leak";

  try {
    await withProgram(
      "import os\nprint(os.getenv('LATTICE_SERVER_API_KEY', ''))\n",
      async ({ workspace, targetPath, fileName }) => {
        const report = await runGeneratedProgram(
          targetPath,
          workspace,
          "python",
          fileName,
        );

        assert.equal(report.status, "exited");
        assert.equal(report.stdout, "\n");
        assert.doesNotMatch(report.stdout, /test-secret-that-must-not-leak/);
      },
    );
  } finally {
    if (previous === undefined) {
      delete process.env.LATTICE_SERVER_API_KEY;
    } else {
      process.env.LATTICE_SERVER_API_KEY = previous;
    }
  }
});

test("rejects languages that have no active generation route", () => {
  assert.throws(
    () => getProgramInterpreter("javascript"),
    /Python programs only/,
  );
});

test("rejects limits above the production caps", async () => {
  await withProgram(
    "print('not run')\n",
    async ({ workspace, targetPath, fileName }) => {
      assert.throws(
        () => runGeneratedProgram(
          targetPath,
          workspace,
          "python",
          fileName,
          undefined,
          { timeoutMs: 120_001 },
        ),
        /between 1 and 120,000 ms/,
      );

      assert.throws(
        () => runGeneratedProgram(
          targetPath,
          workspace,
          "python",
          fileName,
          undefined,
          { maxOutputBytes: 2_049 },
        ),
        /between 1 and 2,048 bytes/,
      );
    },
  );
});
