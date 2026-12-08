using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lattice.Core.Tools;
using Lattice.Core.Verification;

namespace Lattice.Tooling.Stdio;

internal static class StdioToolManifestParser
{
    private const long MaximumManifestBytes = 1024 * 1024;

        internal static bool TryLoadTool(
            string manifestPath,
            string toolDirectory,
            out ITool? tool,
            out string? error) =>
            TryLoadTool(manifestPath, toolDirectory, out tool, out error, out _);

        internal static bool TryLoadTool(
            string manifestPath,
            string toolDirectory,
            out ITool? tool,
            out string? error,
            out bool clientOnly)
        {
            tool = null;
            error = null;
            clientOnly = false;
    
            try
            {
                var file = new FileInfo(manifestPath);
    
                if (file.Length > MaximumManifestBytes)
                {
                    error = $"Tool manifest '{manifestPath}' exceeds the one-megabyte limit.";
                    return false;
                }
    
                using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
                var root = document.RootElement;
    
                if (root.ValueKind != JsonValueKind.Object ||
                    !HasOnlyProperties(
                        root,
                        "protocolVersion",
                        "id",
                        "name",
                        "description",
                        "command",
                        "arguments",
                        "inputs",
                        "permissions",
                        "intents",
                        "observationBindings",
                        "verificationCapabilities",
                        "clientOnly"))
                {
                    error = $"Tool manifest '{manifestPath}' has an invalid root object or unknown properties.";
                    return false;
                }
    
                if (root.TryGetProperty("clientOnly", out var clientOnlyValue))
                {
                    if (clientOnlyValue.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        error = $"Tool manifest '{manifestPath}' has an invalid clientOnly value.";
                        return false;
                    }

                    clientOnly = clientOnlyValue.GetBoolean();
                }

                if (!TryGetInteger(root, "protocolVersion", out var protocolVersion) ||
                    protocolVersion != 1)
                {
                    error = $"Tool manifest '{manifestPath}' uses an unsupported protocol version.";
                    return false;
                }
    
                if (!TryGetString(root, "id", out var id) ||
                    !TryGetString(root, "name", out var name) ||
                    !TryGetString(root, "description", out var description) ||
                    !TryGetString(root, "command", out var command))
                {
                    error = $"Tool manifest '{manifestPath}' must define id, name, description, and command.";
                    return false;
                }
    
                if (!TryGetArguments(root, out var arguments) ||
                    !TryGetInputs(root, out var inputs) ||
                    !TryGetPermissions(root, out var permissions) ||
                    !TryGetIntents(root, inputs, out var intents) ||
                    !TryGetObservationBindings(root, out var observationBindings) ||
                    !TryGetVerificationCapabilities(root, out var verificationCapabilities))
                {
                    error = $"Tool manifest '{manifestPath}' contains an invalid arguments, inputs, permissions, intents, or observation bindings value.";
                    return false;
                }
    
                if (!TryResolveCommand(command!, toolDirectory, out var resolvedCommand))
                {
                    error = $"Tool manifest '{manifestPath}' points to an executable outside its tool directory.";
                    return false;
                }
    
                var descriptor = new ToolDescriptor(
                    id!,
                    name!,
                    description!,
                    inputs,
                    permissions,
                    intents,
                    observationBindings,
                    verificationCapabilities);
    
                if (string.IsNullOrWhiteSpace(descriptor.Id) ||
                    string.IsNullOrWhiteSpace(descriptor.Name) ||
                    string.IsNullOrWhiteSpace(descriptor.Description))
                {
                    error = $"Tool manifest '{manifestPath}' contains an empty required value.";
                    return false;
                }
    
                tool = new StdioTool(
                    descriptor,
                    resolvedCommand!,
                    arguments,
                    Path.GetFullPath(toolDirectory));
    
                return true;
            }
            catch (Exception exception) when (
                exception is IOException or
                UnauthorizedAccessException or
                JsonException or
                ArgumentException or
                NotSupportedException)
            {
                error = $"Tool manifest '{manifestPath}' could not be read or parsed.";
                return false;
            }
        }
    
        internal static bool TryGetArguments(
            JsonElement root,
            out IReadOnlyList<string> arguments)
        {
            arguments = Array.Empty<string>();
    
            if (!root.TryGetProperty("arguments", out var value))
            {
                return true;
            }
    
            if (value.ValueKind != JsonValueKind.Array)
            {
                return false;
            }
    
            var parsed = new List<string>();
    
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    return false;
                }
    
                parsed.Add(item.GetString()!);
            }
    
            arguments = parsed;
            return true;
        }
    
        internal static bool TryGetInputs(
            JsonElement root,
            out ImmutableArray<ToolInputDescriptor> inputs)
        {
            inputs = ImmutableArray<ToolInputDescriptor>.Empty;
    
            if (!root.TryGetProperty("inputs", out var value))
            {
                return true;
            }
    
            if (value.ValueKind != JsonValueKind.Array)
            {
                return false;
            }
    
            var parsed = ImmutableArray.CreateBuilder<ToolInputDescriptor>();
            var names = new HashSet<string>(StringComparer.Ordinal);
    
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !HasOnlyProperties(item, "name", "description", "type", "required") ||
                    !TryGetString(item, "name", out var name) ||
                    !TryGetString(item, "description", out var description) ||
                    !TryGetString(item, "type", out var type) ||
                    string.IsNullOrWhiteSpace(name) ||
                    string.IsNullOrWhiteSpace(description) ||
                    !names.Add(name!))
                {
                    return false;
                }
    
                var inputType = type switch
                {
                    "string" => ToolInputType.String,
                    "number" => ToolInputType.Number,
                    "boolean" => ToolInputType.Boolean,
                    _ => (ToolInputType?)null
                };
    
                if (inputType is null)
                {
                    return false;
                }
    
                var required = true;
    
                if (item.TryGetProperty("required", out var requiredValue))
                {
                    if (requiredValue.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        return false;
                    }
    
                    required = requiredValue.GetBoolean();
                }
    
                parsed.Add(new ToolInputDescriptor(
                    name!,
                    description!,
                    inputType.Value,
                    required));
            }
    
            inputs = parsed.ToImmutable();
            return true;
        }
    
        internal static bool TryGetIntents(
            JsonElement root,
            ImmutableArray<ToolInputDescriptor> inputs,
            out ImmutableArray<ToolIntentDefinition> intents)
        {
            intents = ImmutableArray<ToolIntentDefinition>.Empty;
    
            if (!root.TryGetProperty("intents", out var value))
            {
                return true;
            }
    
            if (value.ValueKind != JsonValueKind.Array)
            {
                return false;
            }
    
            var inputsByName = inputs.ToDictionary(input => input.Name, StringComparer.Ordinal);
            var inputNames = inputsByName.Keys.ToHashSet(StringComparer.Ordinal);
            var requiredInputNames = inputs
                .Where(input => input.Required)
                .Select(input => input.Name)
                .ToHashSet(StringComparer.Ordinal);
            var parsed = ImmutableArray.CreateBuilder<ToolIntentDefinition>();
    
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !HasOnlyProperties(item, "pattern", "arguments", "response", "responseCases") ||
                    !TryGetString(item, "pattern", out var pattern) ||
                    !TryGetString(item, "response", out var response) ||
                    !item.TryGetProperty("arguments", out var argumentValues) ||
                    argumentValues.ValueKind != JsonValueKind.Object ||
                    !StdioToolIntentPatternParser.TryGetPatternSlots(pattern!, out var slots))
                {
                    return false;
                }
    
                var argumentBindings = ImmutableDictionary.CreateBuilder<string, ToolIntentBinding>(StringComparer.Ordinal);
    
                foreach (var argument in argumentValues.EnumerateObject())
                {
                    if (!inputNames.Contains(argument.Name) ||
                        argumentBindings.ContainsKey(argument.Name))
                    {
                        return false;
                    }
    
                    if (argument.Value.ValueKind == JsonValueKind.String)
                    {
                        var text = argument.Value.GetString();
    
                        if (string.IsNullOrWhiteSpace(text))
                        {
                            return false;
                        }
    
                        if (text.StartsWith("$", StringComparison.Ordinal))
                        {
                            var reference = text[1..];
    
                            var referenceType = ToolObservationReference.TryGetType(reference, out var previousType)
                                ? previousType
                                : slots.TryGetValue(reference, out var slotType)
                                    ? slotType
                                    : null;
    
                            if (referenceType is null ||
                                !StdioToolIntentPatternParser.MatchesIntentSlotType(inputsByName[argument.Name].Type, referenceType))
                            {
                                return false;
                            }
    
                            argumentBindings.Add(
                                argument.Name,
                                new ToolIntentBinding(reference, null));
                            continue;
                        }
                    }
    
                    if (argument.Value.ValueKind is not (
                        JsonValueKind.String or
                        JsonValueKind.Number or
                        JsonValueKind.True or
                        JsonValueKind.False))
                    {
                        return false;
                    }
    
                    var constantType = argument.Value.ValueKind switch
                    {
                        JsonValueKind.String => ToolInputType.String,
                        JsonValueKind.Number => ToolInputType.Number,
                        JsonValueKind.True or JsonValueKind.False => ToolInputType.Boolean,
                        _ => (ToolInputType?)null
                    };
    
                    if (constantType is null ||
                        constantType != inputsByName[argument.Name].Type ||
                        (constantType == ToolInputType.Number && !argument.Value.TryGetDecimal(out _)))
                    {
                        return false;
                    }
    
                    argumentBindings.Add(
                        argument.Name,
                        new ToolIntentBinding(null, argument.Value.Clone()));
                }
    
                if (!requiredInputNames.IsSubsetOf(argumentBindings.Keys) ||
                    !StdioToolIntentPatternParser.TryValidateResponseTemplate(response!, argumentBindings.Keys) ||
                    !TryGetResponseCases(item, argumentBindings.Keys, out var responseCases))
                {
                    return false;
                }
    
                parsed.Add(new ToolIntentDefinition(
                    pattern!,
                    argumentBindings.ToImmutable(),
                    response!)
                {
                    ResponseCases = responseCases
                });
            }
    
            intents = parsed.ToImmutable();
            return true;
        }
    

        private static bool TryGetResponseCases(
            JsonElement intent,
            IEnumerable<string> argumentNames,
            out ImmutableArray<ToolIntentResponseCase> responseCases)
        {
            responseCases = ImmutableArray<ToolIntentResponseCase>.Empty;

            if (!intent.TryGetProperty("responseCases", out var value))
            {
                return true;
            }

            if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > 16)
            {
                return false;
            }

            var parsed = ImmutableArray.CreateBuilder<ToolIntentResponseCase>();
            var signatures = new HashSet<string>(StringComparer.Ordinal);

            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !HasOnlyProperties(item, "when", "response") ||
                    !item.TryGetProperty("when", out var when) ||
                    when.ValueKind != JsonValueKind.Object ||
                    when.EnumerateObject().Count() is < 1 or > 8 ||
                    !TryGetString(item, "response", out var response) ||
                    !StdioToolIntentPatternParser.TryValidateResponseTemplate(response!, argumentNames))
                {
                    return false;
                }

                var conditions = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);

                foreach (var condition in when.EnumerateObject())
                {
                    if (!Regex.IsMatch(
                            condition.Name,
                            "^[A-Za-z][A-Za-z0-9_]*$",
                            RegexOptions.CultureInvariant) ||
                        condition.Name.Length > 128 ||
                        condition.Value.ValueKind != JsonValueKind.String)
                    {
                        return false;
                    }

                    var expectedValue = condition.Value.GetString();

                    if (string.IsNullOrWhiteSpace(expectedValue) ||
                        expectedValue.Length > 128 ||
                        conditions.ContainsKey(condition.Name))
                    {
                        return false;
                    }

                    conditions.Add(condition.Name, expectedValue);
                }

                var signature = string.Join(
                    "\u001f",
                    conditions
                        .OrderBy(condition => condition.Key, StringComparer.Ordinal)
                        .Select(condition =>
                            $"{condition.Key.Length}:{condition.Key}{condition.Value.Length}:{condition.Value}"));

                if (!signatures.Add(signature))
                {
                    return false;
                }

                parsed.Add(new ToolIntentResponseCase(
                    conditions.ToImmutable(),
                    response!));
            }

            responseCases = parsed.ToImmutable();
            return true;
        }

        internal static bool TryGetObservationBindings(
            JsonElement root,
            out ImmutableArray<ToolObservationBinding> bindings)
        {
            bindings = ImmutableArray<ToolObservationBinding>.Empty;

            if (!root.TryGetProperty("observationBindings", out var value))
            {
                return true;
            }

            if (value.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            var parsed = ImmutableArray.CreateBuilder<ToolObservationBinding>();
            var properties = new HashSet<string>(StringComparer.Ordinal);

            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !HasOnlyProperties(item, "property", "subject", "attribute", "type", "freshnessSeconds", "currencySymbol", "unit") ||
                    !TryGetString(item, "property", out var property) ||
                    !TryGetString(item, "subject", out var subject) ||
                    !TryGetString(item, "attribute", out var attribute) ||
                    !TryGetString(item, "type", out var type) ||
                    property!.Length > 128 ||
                    subject!.Length > 256 ||
                    attribute!.Length > 128 ||
                    !properties.Add(property))
                {
                    return false;
                }

                string? currencySymbol = null;

                if (item.TryGetProperty("currencySymbol", out _) &&
                    (!TryGetString(item, "currencySymbol", out currencySymbol) ||
                     currencySymbol!.Length > 8))
                {
                    return false;
                }

                string? unit = null;

                if (item.TryGetProperty("unit", out _) &&
                    (!TryGetString(item, "unit", out unit) || unit!.Length > 32))
                {
                    return false;
                }

                var valueType = type switch
                {
                    "string" => ToolObservationValueType.String,
                    "number" => ToolObservationValueType.Number,
                    "boolean" => ToolObservationValueType.Boolean,
                    _ => (ToolObservationValueType?)null
                };

                var freshnessSeconds = 300;

                if (item.TryGetProperty("freshnessSeconds", out var freshness) &&
                    (!freshness.TryGetInt32(out freshnessSeconds) ||
                     freshnessSeconds < 1 ||
                     freshnessSeconds > 604800))
                {
                    return false;
                }

                if (valueType is null ||
                    (currencySymbol is not null && valueType != ToolObservationValueType.Number) ||
                    (unit is not null && valueType != ToolObservationValueType.Number) ||
                    (currencySymbol is not null && unit is not null))
                {
                    return false;
                }

                parsed.Add(new ToolObservationBinding(
                    property,
                    subject,
                    attribute,
                    valueType.Value,
                    freshnessSeconds,
                    currencySymbol,
                    unit));
            }

            bindings = parsed.ToImmutable();
            return true;
        }

        internal static bool TryGetVerificationCapabilities(
            JsonElement root,
            out ImmutableArray<VerifierCapability> capabilities)
        {
            capabilities = ImmutableArray<VerifierCapability>.Empty;

            if (!root.TryGetProperty("verificationCapabilities", out var value))
            {
                return true;
            }

            if (value.ValueKind != JsonValueKind.Array ||
                value.GetArrayLength() > AcceptanceCriterionVerificationResultParser.MaximumCapabilities)
            {
                return false;
            }

            var parsed = ImmutableArray.CreateBuilder<VerifierCapability>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var propertyPairs = new HashSet<string>(StringComparer.Ordinal);

            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !HasOnlyProperties(
                        item,
                        "id",
                        "resultKind",
                        "criterionKinds",
                        "criterionIdProperty",
                        "outcomeProperty",
                        "freshnessSeconds") ||
                    !TryGetString(item, "id", out var id) ||
                    !TryGetString(item, "resultKind", out var resultKindText) ||
                    !TryGetString(item, "criterionIdProperty", out var criterionIdProperty) ||
                    !TryGetString(item, "outcomeProperty", out var outcomeProperty) ||
                    string.IsNullOrWhiteSpace(id) ||
                    id!.Length > 64 ||
                    !Regex.IsMatch(id, "^[A-Za-z0-9][A-Za-z0-9._-]*$", RegexOptions.CultureInvariant) ||
                    !ids.Add(id) ||
                    !TryParseVerificationResultKind(resultKindText, out var resultKind) ||
                    !IsVerifierPropertyName(criterionIdProperty) ||
                    !IsVerifierPropertyName(outcomeProperty) ||
                    string.Equals(criterionIdProperty, outcomeProperty, StringComparison.Ordinal) ||
                    !item.TryGetProperty("criterionKinds", out var criterionKindValues) ||
                    criterionKindValues.ValueKind != JsonValueKind.Array ||
                    criterionKindValues.GetArrayLength() is < 1 or > 16)
                {
                    return false;
                }

                var criterionKinds = ImmutableArray.CreateBuilder<AcceptanceCriterionKind>();
                var distinctKinds = new HashSet<AcceptanceCriterionKind>();

                foreach (var criterionKindValue in criterionKindValues.EnumerateArray())
                {
                    if (criterionKindValue.ValueKind != JsonValueKind.String ||
                        !AcceptanceCriterionKindParser.TryParse(
                            criterionKindValue.GetString(),
                            out var criterionKind) ||
                        !distinctKinds.Add(criterionKind))
                    {
                        return false;
                    }

                    criterionKinds.Add(criterionKind);
                }

                var freshnessSeconds = 300;
                if (item.TryGetProperty("freshnessSeconds", out var freshness) &&
                    (!freshness.TryGetInt32(out freshnessSeconds) ||
                     freshnessSeconds < 1 ||
                     freshnessSeconds > 604800))
                {
                    return false;
                }

                var propertyPair = criterionIdProperty + "\u001f" + outcomeProperty;
                if (!propertyPairs.Add(propertyPair))
                {
                    return false;
                }

                parsed.Add(new VerifierCapability(
                    id,
                    resultKind,
                    criterionKinds.ToImmutable(),
                    criterionIdProperty!,
                    outcomeProperty!,
                    freshnessSeconds));
            }

            capabilities = parsed.ToImmutable();
            return true;
        }

        private static bool TryParseVerificationResultKind(
            string? value,
            out VerificationResultKind resultKind)
        {
            resultKind = value switch
            {
                "syntax" => VerificationResultKind.Syntax,
                "dependency" => VerificationResultKind.Dependency,
                "process" => VerificationResultKind.Process,
                "test-suite" => VerificationResultKind.TestSuite,
                "application-behavior" => VerificationResultKind.ApplicationBehavior,
                _ => (VerificationResultKind)(-1)
            };

            return Enum.IsDefined(resultKind);
        }

        private static bool IsVerifierPropertyName(string? value) =>
            !string.IsNullOrWhiteSpace(value) &&
            value.Length <= 128 &&
            Regex.IsMatch(value, "^[A-Za-z][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);

        internal static bool TryGetPermissions(
            JsonElement root,
            out ToolPermission permissions)
        {
            permissions = ToolPermission.None;
    
            if (!root.TryGetProperty("permissions", out var value))
            {
                return true;
            }
    
            if (value.ValueKind != JsonValueKind.Array)
            {
                return false;
            }
    
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    return false;
                }
    
                permissions |= item.GetString() switch
                {
                    "read" => ToolPermission.Read,
                    "write" => ToolPermission.Write,
                    _ => (ToolPermission)(-1)
                };
    
                if ((permissions & ~(ToolPermission.Read | ToolPermission.Write)) != 0)
                {
                    return false;
                }
            }
    
            return true;
        }
    
        internal static bool TryResolveCommand(
            string command,
            string toolDirectory,
            out string? resolvedCommand)
        {
            resolvedCommand = null;
    
            if (string.IsNullOrWhiteSpace(command))
            {
                return false;
            }
    
            if (Path.IsPathRooted(command))
            {
                resolvedCommand = command;
                return true;
            }
    
            if (!command.Contains(Path.DirectorySeparatorChar) &&
                !command.Contains(Path.AltDirectorySeparatorChar))
            {
                var localCommandPath = Path.Combine(toolDirectory, command);
    
                resolvedCommand = File.Exists(localCommandPath)
                    ? Path.GetFullPath(localCommandPath)
                    : command;
                return true;
            }
    
            var fullToolDirectory = Path.GetFullPath(toolDirectory);
            var fullCommandPath = Path.GetFullPath(command, fullToolDirectory);
            var relativePath = Path.GetRelativePath(fullToolDirectory, fullCommandPath);
    
            if (relativePath == ".." ||
                relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                Path.IsPathRooted(relativePath))
            {
                return false;
            }
    
            resolvedCommand = fullCommandPath;
            return true;
        }
    
        internal static bool TryGetString(
            JsonElement element,
            string propertyName,
            out string? value)
        {
            value = null;
    
            if (!element.TryGetProperty(propertyName, out var property) ||
                property.ValueKind != JsonValueKind.String)
            {
                return false;
            }
    
            value = property.GetString();
            return !string.IsNullOrWhiteSpace(value);
        }
    
        internal static bool TryGetInteger(
            JsonElement element,
            string propertyName,
            out int value)
        {
            value = 0;
    
            return element.TryGetProperty(propertyName, out var property) &&
                property.ValueKind == JsonValueKind.Number &&
                property.TryGetInt32(out value);
        }
    
        internal static bool HasOnlyProperties(
            JsonElement element,
            params string[] allowedProperties)
        {
            var allowed = new HashSet<string>(allowedProperties, StringComparer.Ordinal);
            var supplied = new HashSet<string>(StringComparer.Ordinal);
    
            foreach (var property in element.EnumerateObject())
            {
                if (!allowed.Contains(property.Name) || !supplied.Add(property.Name))
                {
                    return false;
                }
            }
    
            return true;
        }
}
