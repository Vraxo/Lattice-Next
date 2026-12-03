import assert from "node:assert/strict";
import { access, mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import test from "node:test";

import {
  checkGeneratedProgramSyntax,
  inspectGeneratedProgramImports,
  evaluateProgramTaskOutcome,
  evaluateProgramOutputAcceptance,
  getProgramInterpreter,
  runGeneratedProgram,
} from "./process-runner.mjs";

async function withProgram(source, action, language = "python") {
  const workspace = await mkdtemp(join(tmpdir(), "lattice-pi-runner-"));
  const fileName = language === "javascript" ? "generated.js" : "generated.py";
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

test("selects the matching interpreter for Python and JavaScript", () => {
  assert.equal(getProgramInterpreter("python"), "python");
  assert.equal(getProgramInterpreter("javascript"), "node");
  assert.throws(() => getProgramInterpreter("ruby"), /Python and JavaScript programs only/);
});

test("runs JavaScript and captures exit code, stdout, and stderr", async () => {
  await withProgram(
    "process.stdout.write('hello'); process.stderr.write('warning');\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await runGeneratedProgram(targetPath, workspace, "javascript", fileName);
      assert.equal(report.status, "exited");
      assert.equal(report.exitCode, 0);
      assert.equal(report.stdout, "hello");
      assert.equal(report.stderr, "warning");
      assert.equal(report.interpreter, "node");
      assert.equal(report.language, "javascript");
    },
    "javascript",
  );
});

test("checks JavaScript syntax without executing generated source", async () => {
  await withProgram(
    "const fs = require('node:fs'); fs.writeFileSync('js-syntax-check-should-not-run', 'executed');\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await checkGeneratedProgramSyntax(targetPath, workspace, "javascript", fileName);
      assert.equal(report.status, "passed");
      assert.equal(report.exitCode, 0);
      await assert.rejects(access(join(workspace, "js-syntax-check-should-not-run")));
    },
    "javascript",
  );
});

test("rejects invalid JavaScript syntax before execution", async () => {
  await withProgram(
    "function broken( {\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await checkGeneratedProgramSyntax(targetPath, workspace, "javascript", fileName);
      assert.equal(report.status, "failed");
      assert.notEqual(report.exitCode, 0);
      assert.ok(report.stderr.length > 0);
    },
    "javascript",
  );
});

test("inspects JavaScript module references without importing generated modules", async () => {
  await withProgram(
    "const fs = require('node:fs'); require('definitely_missing_lattice_test_js_package');\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await inspectGeneratedProgramImports(targetPath, workspace, "javascript", fileName);
      assert.equal(report.status, "checked", report.stderr || report.error);
      assert.ok(report.imports.includes("node:fs"));
      assert.ok(report.unresolvedImports.includes("definitely_missing_lattice_test_js_package"));
    },
    "javascript",
  );
});

test("does not execute JavaScript while inspecting module references", async () => {
  await withProgram(
    "const fs = require('node:fs'); fs.writeFileSync('js-import-check-should-not-run', 'executed');\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await inspectGeneratedProgramImports(targetPath, workspace, "javascript", fileName);
      assert.equal(report.status, "checked", report.stderr || report.error);
      await assert.rejects(access(join(workspace, "js-import-check-should-not-run")));
    },
    "javascript",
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


const outcomeCases = [
  {
    name: "declined execution",
    report: { status: "saved-not-run" },
    expected: ["not-run", "not-assessed", "await-user-direction"],
  },
  {
    name: "cancelled execution",
    report: { status: "cancelled" },
    expected: ["cancelled", "unverified", "await-user-direction"],
  },
  {
    name: "invalid Python syntax",
    report: { status: "syntax-error" },
    expected: ["not-started", "unverified", "repair-syntax"],
  },
  {
    name: "process launch error",
    report: { status: "spawn-error" },
    expected: ["launch-failed", "unverified", "inspect-launch-error"],
  },
  {
    name: "timeout",
    report: { status: "timed-out" },
    expected: ["timed-out", "unverified", "inspect-timeout"],
  },
  {
    name: "output limit",
    report: { status: "output-limit" },
    expected: ["output-limited", "unverified", "inspect-output"],
  },
  {
    name: "zero exit code",
    report: { status: "exited", exitCode: 0 },
    expected: ["process-succeeded", "unverified", "verify-application-behavior"],
  },
  {
    name: "non-zero exit code",
    report: { status: "exited", exitCode: 7 },
    expected: ["process-failed", "unverified", "inspect-process-error"],
  },
  {
    name: "exit without an exit code",
    report: { status: "exited", exitCode: null },
    expected: ["unknown", "unverified", "inspect-process-report"],
  },
  {
    name: "failed import inspection",
    report: { status: "failed", importStatus: "failed" },
    expected: ["preflight-failed", "unverified", "inspect-preflight-report"],
  },
  {
    name: "invalid import inspection report",
    report: { status: "invalid-report", importStatus: "invalid-report" },
    expected: ["preflight-failed", "unverified", "inspect-preflight-report"],
  },
  {
    name: "unknown process status",
    report: { status: "unexpected" },
    expected: ["unknown", "unverified", "inspect-process-report"],
  },
];

for (const { name, report, expected } of outcomeCases) {
  test(`classifies ${name} without overstating goal completion`, () => {
    const outcome = evaluateProgramTaskOutcome(report);

    assert.deepEqual(
      [outcome.processOutcome, outcome.goalAssessment, outcome.nextAction],
      expected,
    );
    assert.ok(outcome.outcomeExplanation.length > 0);
  });
}

test("passes an explicit stdout acceptance criterion while keeping the application goal unverified", () => {
  const acceptance = evaluateProgramOutputAcceptance({
    status: "exited",
    exitCode: 0,
    stdout: "Hello, world!\r\n",
    stdoutTruncated: false,
  }, '"Hello, world!"');

  assert.equal(acceptance.acceptanceAssessment, "passed");
  assert.equal(acceptance.acceptanceCheck.criterion, "stdout-equals");
  assert.equal(acceptance.acceptanceCheck.expectedOutput, "Hello, world!");
  assert.equal(acceptance.acceptanceCheck.expectedOutputWasQuoted, true);
  assert.equal(acceptance.acceptanceCheck.passed, true);

  const processOutcome = evaluateProgramTaskOutcome({ status: "exited", exitCode: 0 });
  assert.equal(processOutcome.goalAssessment, "unverified");
});

test("fails an explicit stdout acceptance criterion when the output differs", () => {
  const acceptance = evaluateProgramOutputAcceptance({
    status: "exited",
    exitCode: 0,
    stdout: "Goodbye!\n",
    stdoutTruncated: false,
  }, "Hello, world!");

  assert.equal(acceptance.acceptanceAssessment, "failed");
  assert.equal(acceptance.acceptanceCheck.passed, false);
  assert.equal(acceptance.acceptanceCheck.actualOutput, "Goodbye!\n");
});

test("does not evaluate stdout acceptance when the process failed or output was truncated", () => {
  const failed = evaluateProgramOutputAcceptance({
    status: "exited",
    exitCode: 1,
    stdout: "Hello, world!\n",
    stdoutTruncated: false,
  }, "Hello, world!");
  assert.equal(failed.acceptanceAssessment, "not-evaluated");

  const truncated = evaluateProgramOutputAcceptance({
    status: "exited",
    exitCode: 0,
    stdout: "Hello",
    stdoutTruncated: true,
  }, "Hello, world!");
  assert.equal(truncated.acceptanceAssessment, "not-evaluated");
  assert.match(truncated.acceptanceCheck.reason, /truncated/i);
});

test("does not invent an acceptance criterion when the user did not state one", () => {
  const acceptance = evaluateProgramOutputAcceptance({
    status: "exited",
    exitCode: 0,
    stdout: "anything",
  }, undefined);

  assert.equal(acceptance.acceptanceAssessment, "not-requested");
  assert.equal(acceptance.acceptanceCheck, null);
});

test("a zero exit code never marks the requested application goal as verified", () => {
  const outcome = evaluateProgramTaskOutcome({ status: "exited", exitCode: 0 });

  assert.equal(outcome.processOutcome, "process-succeeded");
  assert.equal(outcome.goalAssessment, "unverified");
  assert.match(outcome.outcomeExplanation, /does not verify/i);
});


test("checks Python syntax without executing the generated source", async () => {
  await withProgram(
    "from pathlib import Path\nPath('syntax-check-should-not-run').write_text('executed')\nraise RuntimeError('must not execute')\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await checkGeneratedProgramSyntax(
        targetPath,
        workspace,
        "python",
        fileName,
      );

      assert.equal(report.status, "passed");
      assert.equal(report.exitCode, 0);
      assert.equal(report.stderr, "");
      assert.equal(report.fileName, fileName);
      await assert.rejects(
        access(join(workspace, "syntax-check-should-not-run")),
      );
    },
  );
});

test("rejects invalid Python syntax before execution", async () => {
  await withProgram(
    "def broken(:\n    pass\n",
    async ({ workspace, targetPath, fileName }) => {
      const report = await checkGeneratedProgramSyntax(
        targetPath,
        workspace,
        "python",
        fileName,
      );

      assert.equal(report.status, "failed");
      assert.notEqual(report.exitCode, 0);
      assert.match(report.stderr, /SyntaxError/);
    },
  );
});

test("honors cancellation before starting the Python syntax checker", async () => {
  await withProgram(
    "print('not executed')\n",
    async ({ workspace, targetPath, fileName }) => {
      const controller = new AbortController();
      controller.abort();

      const report = await checkGeneratedProgramSyntax(
        targetPath,
        workspace,
        "python",
        fileName,
        controller.signal,
      );

      assert.equal(report.status, "cancelled");
      assert.equal(report.exitCode, null);
      assert.equal(report.exitCodeText, "unavailable");
    },
  );
});

test("reports unresolved imports without importing generated modules", async () => {
  await withProgram("import json\nimport definitely_missing_lattice_test_package\n", async ({ workspace, targetPath, fileName }) => {
    const report = await inspectGeneratedProgramImports(targetPath, workspace, "python", fileName);
    assert.equal(report.status, "checked", report.stderr || report.error);
    assert.ok(report.imports.includes("json"));
    assert.ok(report.unresolvedImports.includes("definitely_missing_lattice_test_package"));
  });
});

test("does not execute generated code during import inspection", async () => {
  await withProgram("from pathlib import Path\nPath('import-check-should-not-run').write_text('executed')\n", async ({ workspace, targetPath, fileName }) => {
    const report = await inspectGeneratedProgramImports(targetPath, workspace, "python", fileName);
    assert.equal(report.status, "checked", report.stderr || report.error);
    await assert.rejects(access(join(workspace, "import-check-should-not-run")));
  });
});
