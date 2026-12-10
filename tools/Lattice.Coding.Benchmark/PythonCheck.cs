sealed record PythonCheck(string Status, bool? SyntaxValid, int? ExitCode, string Output);
