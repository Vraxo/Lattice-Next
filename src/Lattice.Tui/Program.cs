using System.Text;
using Lattice.Client;
using Lattice.Client.Http;
using Lattice.Core.Context;
using Lattice.Core.Language;
using Lattice.Core.Intelligence;
using Lattice.Core.Semantics;
using Lattice.Core.Tools;
using Lattice.Runtime;
using Lattice.Tooling.Stdio;
using Lattice.Translators.LmStudio;
using Spectre.Console;
using Lattice.Tui;

Console.OutputEncoding = Encoding.UTF8;

if (!TuiOptions.TryParse(args, out var options, out var optionError))
{
    Console.Error.WriteLine(optionError);
    Console.Error.WriteLine(TuiOptions.Usage);
    return 64;
}

if (options!.ShowHelp)
{
    Console.WriteLine(TuiOptions.Usage);
    return 0;
}

if (Console.IsInputRedirected || Console.IsOutputRedirected)
{
    Console.Error.WriteLine("Lattice.Tui requires an interactive terminal. Use Lattice.Cli for piped or scripted input.");
    return 64;
}

using var serverHttpClient = options.ServerUrl is null
    ? null
    : new HttpClient
    {
        BaseAddress = new Uri(options.ServerUrl.TrimEnd('/') + "/"),
        Timeout = Timeout.InfiniteTimeSpan
    };

ILatticeClient runtimeClient = serverHttpClient is null
    ? new LatticeRuntimeClient()
    : new HttpLatticeClient(
        serverHttpClient,
        Environment.GetEnvironmentVariable("LATTICE_SERVER_API_KEY"));

ILatticeSession runtimeSession;

try
{
    runtimeSession = await runtimeClient.CreateSessionAsync();
}
catch (HttpRequestException exception)
{
    Console.Error.WriteLine($"Could not connect to the Lattice server: {exception.Message}");
    return 1;
}

await using (runtimeSession)
{
    var parser = new LceParser();
    var configurationStore = new LmStudioConfigurationStore();
    var configurationLoaded = configurationStore.TryLoad(
        out var latticeConfiguration,
        out var configurationError);

    if (!configurationLoaded)
    {
        latticeConfiguration = new LatticeConfiguration();
    }

    using var lmStudioHttpClient = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    var lmStudioRuntime = new LmStudioRuntime(
        lmStudioHttpClient,
        latticeConfiguration.LmStudio);
    var translationService = CreateTranslationService(latticeConfiguration.LmStudio);
    var utteranceProcessor = new TuiUtteranceProcessor(runtimeSession);
    var conversationContext = new ConversationContext();
    var configuredToolsDirectory = Environment.GetEnvironmentVariable("LATTICE_TOOLS_DIR");
    var toolsDirectory = ResolveToolsDirectory(configuredToolsDirectory);
    var externalToolsDiscovered = StdioToolProvider.TryDiscover(
        toolsDirectory,
        out var discoveredTools,
        out var toolDiscoveryError);
    var registeredTools = externalToolsDiscovered
        ? discoveredTools
        : Array.Empty<ITool>();
    var grantedPermissions = ToolPermission.None;
    var configuredPermissions = Environment.GetEnvironmentVariable("LATTICE_TOOL_PERMISSIONS");

    if (!string.IsNullOrWhiteSpace(configuredPermissions))
    {
        var knownPermissions = ToolPermission.Read | ToolPermission.Write;

        if (Enum.TryParse<ToolPermission>(configuredPermissions, true, out var parsedPermissions) &&
            (parsedPermissions & ~knownPermissions) == 0)
        {
            grantedPermissions = parsedPermissions;
        }
    }

    var toolAccess = new TuiToolAccess(
        registeredTools,
        grantedPermissions,
        configurationStore,
        configurationLoaded,
        latticeConfiguration);
    var intentRecognizers = registeredTools
        .Where(tool => !tool.Descriptor.Intents.IsDefaultOrEmpty)
        .SelectMany(tool => tool.Descriptor.Intents.Select(
            definition => new ManifestToolIntentRecognizer(tool.Descriptor, definition)));
    var toolIntentResolver = new ToolIntentResolver(intentRecognizers);

        var runtimeLabel = options.ServerUrl is null
        ? "In-process runtime"
        : $"HTTP · {options.ServerUrl}";

    using var screen = new TuiScreen(
        runtimeLabel,
        configurationStore.Path,
        string.IsNullOrWhiteSpace(latticeConfiguration.LmStudio.ModelKey)
            ? "Not configured"
            : latticeConfiguration.LmStudio.ModelKey,
        registeredTools.Count);

    TuiInput.SetReader(screen.ReadPrompt);

    var translationCommands = new TuiTranslationCommands(
        latticeConfiguration,
        translationService,
        configurationStore,
        lmStudioRuntime,
        CreateTranslationService,
        ReportLmStudioStatus,
        utteranceProcessor);

    var sessionCommands = new TuiSessionCommands(
        toolAccess,
        conversationContext,
        runtimeSession,
        toolIntentResolver,
        configurationStore,
        configurationLoaded,
        translationCommands);

    var startup = new List<string>
    {
        "Symbolic intelligence · LCE 0.9",
        "Enter LCE or supported English statements and questions directly.",
        "Use :translate for model-assisted interpretation beyond native coverage.",
        $"Runtime: {runtimeLabel}",
        $"Local configuration: {configurationStore.Path}",
        $"External tools: {registeredTools.Count} registered in {toolsDirectory}"
    };

    if (!configurationLoaded)
    {
        startup.Add($"LM Studio configuration could not be loaded; defaults are in use. {configurationError}");
    }

    if (translationService is null)
    {
        startup.Add("Local translator is not configured. Run :translator setup to choose an installed model.");
    }
    else
    {
        startup.Add($"Local translator configured: {latticeConfiguration.LmStudio.ModelKey}.");
    }

    if (!externalToolsDiscovered)
    {
        startup.Add($"External tool discovery failed: {toolDiscoveryError ?? "Unknown error."}");
    }
    else if (registeredTools.Count == 0)
    {
        startup.Add($"No external tools were discovered in '{toolsDirectory}'.");
    }

    screen.AddAssistant(string.Join(Environment.NewLine, startup));

    try
    {
        while (true)
        {
            var line = screen.ReadTurn();

            if (line is null || string.Equals(line.Trim(), ":quit", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            var input = line.Trim();

            if (input.Length == 0)
            {
                continue;
            }

            screen.AddUser(input);
            screen.SetStatus("Working");

            using var output = new StringWriter();
            var previousConsole = AnsiConsole.Console;
            var capturedConsole = AnsiConsole.Create(new AnsiConsoleSettings
            {
                Ansi = AnsiSupport.No,
                ColorSystem = ColorSystemSupport.NoColors,
                Interactive = InteractionSupport.No,
                Out = new AnsiConsoleOutput(output)
            });
            AnsiConsole.Console = capturedConsole;

            try
            {
                if (string.Equals(input, ":help", StringComparison.OrdinalIgnoreCase))
                {
                    TuiHelp.Write();
                }
                else if (await translationCommands.TryHandleAsync(input))
                {
                    latticeConfiguration = translationCommands.Configuration;
                    translationService = translationCommands.TranslationService;
                    toolAccess.UpdateConfiguration(latticeConfiguration);
                    screen.UpdateTranslator(latticeConfiguration.LmStudio.ModelKey);
                }
                else if (await TuiKnowledgePackCommand.TryHandleAsync(input, runtimeSession))
                {
                }
                else if (await sessionCommands.TryHandleAsync(input))
                {
                }
                else
                {
                    await utteranceProcessor.ProcessAsync(input);
                }
            }
            catch (Exception exception)
            {
                AnsiConsole.MarkupLine($"[bold red]Lattice ›[/] {Markup.Escape(exception.Message)}");
            }
            finally
            {
                AnsiConsole.Console = previousConsole;
            }

            screen.AddAssistant(output.ToString());
            screen.SetStatus("Ready");
        }
    }
    finally
    {
        TuiInput.Clear();
    }

    SemanticTranslationService? CreateTranslationService(LmStudioConfiguration configuration) =>
        string.IsNullOrWhiteSpace(configuration.ModelKey)
            ? null
            : new SemanticTranslationService(
                new LmStudioSemanticsTranslator(
                    lmStudioHttpClient,
                    configuration,
                    lmStudioRuntime,
                    parser,
                    ReportLmStudioStatus));

    void ReportLmStudioStatus(string message) =>
        AnsiConsole.MarkupLine($"[dim]{Markup.Escape(message)}[/]");

    string ResolveToolsDirectory(string? configuredDirectory)
    {
        if (!string.IsNullOrWhiteSpace(configuredDirectory))
        {
            return Path.GetFullPath(configuredDirectory);
        }

        var workingDirectoryTools = Path.Combine(Environment.CurrentDirectory, "tools");

        if (Directory.Exists(workingDirectoryTools))
        {
            return Path.GetFullPath(workingDirectoryTools);
        }

        for (DirectoryInfo? directory = new(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "tools");

            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        return Path.GetFullPath(workingDirectoryTools);
    }
}

return 0;
