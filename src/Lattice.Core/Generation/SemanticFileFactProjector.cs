using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class SemanticFileFactProjector
{
    private const string DirectoryListingFactId = "program.requirement.directory-listing";
    private const string SerializationRoundTripFactId = "program.requirement.serialization-round-trip";
    private const string FileLinesFactId = "program.requirement.file-lines";
    private const string FileLinesPathValueId = "path";
    private const string FileLinesStreamValueId = "stream";
    private const string FileLinesItemValueId = "item";
    private const string FileLinesCounterValueId = "counter";

    /// <summary>
    /// Projects a request that writes held data to a file in a serialized form and reads it back. The request
    /// supplies the data, the file, the format, and every name; the model supplies the encode and decode
    /// steps, and the pack decides which calls spell the format.
    /// </summary>
    internal static bool TryProjectSerializationRoundTrips(
        ImmutableArray<SequenceSemanticFact> facts,
        ImmutableArray<ProgramRequirement>.Builder declarations,
        out string? error)
    {
        error = null;
        var fact = facts.FirstOrDefault(candidate => candidate.Id == SerializationRoundTripFactId);
        if (fact is null)
        {
            return true;
        }

        string[] scalars =
        [
            "records",
            "path",
            "result-prefix",
            "output-stream",
            "input-stream",
            "format",
            "indent",
            "module"
        ];
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var valueId in scalars)
        {
            if (!TryGetCollection(fact, valueId, out var captured) || captured.Length != 1)
            {
                error = $"A serialization round trip requires exactly one '{valueId}' value.";
                return false;
            }

            values[valueId] = captured[0];
        }

        if (!TryGetCollection(fact, "fields", out var fields) || fields.IsDefaultOrEmpty)
        {
            error = "A serialization round trip requires the field names of the data it holds.";
            return false;
        }

        if (!TryGetCollection(fact, "values", out var cells) || cells.IsDefaultOrEmpty)
        {
            error = "A serialization round trip requires the values of the data it holds.";
            return false;
        }

        if (fields.Length == 0 || cells.Length == 0 || cells.Length % fields.Length != 0)
        {
            error = "A serialization round trip needs one value per field for every record it holds.";
            return false;
        }

        var records = ImmutableArray.CreateBuilder<SemanticExpression>();
        for (var offset = 0; offset < cells.Length; offset += fields.Length)
        {
            var entries = ImmutableArray.CreateBuilder<SemanticRecordEntry>();
            for (var index = 0; index < fields.Length; index++)
            {
                entries.Add(new SemanticRecordEntry(
                    fields[index],
                    DataValue(cells[offset + index])));
            }

            records.Add(new SemanticRecordLiteralExpression(entries.ToImmutable()));
        }

        var recordsName = values["records"];
        var resultName = values["result-prefix"] + recordsName;
        var inputStream = values["input-stream"];
        declarations.Add(new ImportRequirement(values["module"]));
        declarations.Add(new AssignmentRequirement(
            recordsName,
            new SemanticListLiteralExpression(records.ToImmutable())));
        declarations.Add(new FileWriteRequirement(
            values["path"],
            values["output-stream"],
            [
                new SerializeRequirement(
                    values["format"],
                    new SemanticNameExpression(recordsName),
                    values["output-stream"],
                    values["indent"])
            ]));
        declarations.Add(new FileReadRequirement(
            values["path"],
            inputStream,
            [
                new DeserializeRequirement(values["format"], inputStream, resultName)
            ]));
        declarations.Add(new OutputRequirement(new SemanticNameExpression(resultName)));
        return true;
    }

    /// <summary>
    /// Reads one declared data cell as the value kind it names: a canonical number stays a number and every
    /// other cell is text.
    /// </summary>
    private static SemanticExpression DataValue(string cell) =>
        cell.Length > 0 && cell.All(char.IsAsciiDigit)
            ? new SemanticNumberExpression(cell)
            : new SemanticTextExpression(cell);

    /// <summary>
    /// Projects a request that lists the files of a directory and reports each one's name and size, with a
    /// named failure handled. The request supplies every name and text fragment; the requirement model
    /// supplies the shape, and the pack spells the scan, the ordering, and the handler.
    /// </summary>
    internal static bool TryProjectDirectoryListings(
        ImmutableArray<SequenceSemanticFact> facts,
        ImmutableArray<ProgramRequirement>.Builder declarations,
        out string? error)
    {
        error = null;
        var fact = facts.FirstOrDefault(candidate => candidate.Id == DirectoryListingFactId);
        if (fact is null)
        {
            return true;
        }

        string[] required =
        [
            "directory",
            "item",
            "member",
            "size-call",
            "size-member",
            "filter",
            "error",
            "position",
            "message",
            "recovery",
            "imports"
        ];
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var modules = ImmutableArray<string>.Empty;
        foreach (var valueId in required)
        {
            if (!TryGetCollection(fact, valueId, out var captured) || captured.IsDefaultOrEmpty)
            {
                error = $"A directory listing requires a '{valueId}' value.";
                return false;
            }

            if (!string.Equals(valueId, "imports", StringComparison.Ordinal) && captured.Length != 1)
            {
                error = $"A directory listing requires exactly one '{valueId}' value.";
                return false;
            }

            if (string.Equals(valueId, "imports", StringComparison.Ordinal))
            {
                modules = captured;
                continue;
            }

            values[valueId] = captured[0];
        }

        if (!int.TryParse(
                values["position"],
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var position))
        {
            error = "A directory listing requires an argument position the program reads.";
            return false;
        }

        foreach (var module in modules)
        {
            declarations.Add(new ImportRequirement(module));
        }

        var directory = values["directory"];
        var item = values["item"];
        declarations.Add(new AssignmentRequirement(
            directory,
            new SemanticProgramArgumentExpression(position)));
        declarations.Add(new TryRequirement(
            [
                new DirectoryListingRequirement(
                    new SemanticNameExpression(directory),
                    item,
                    new SemanticMemberAccessExpression(new SemanticNameExpression(item), values["member"]),
                    [
                        new ConditionalRequirement(
                            new SemanticMethodCallExpression(
                                new SemanticNameExpression(item),
                                values["filter"],
                                []),
                            [
                                new OutputRequirement(BuildMessage(
                                    values["message"],
                                    [
                                        new SemanticMemberAccessExpression(
                                            new SemanticNameExpression(item),
                                            values["member"]),
                                        new SemanticMemberAccessExpression(
                                            new SemanticMethodCallExpression(
                                                new SemanticNameExpression(item),
                                                values["size-call"],
                                                []),
                                            values["size-member"])
                                    ]))
                            ],
                            [])
                    ])
            ],
            [
                new HandlerRequirement(
                    values["error"],
                    [
                        new OutputRequirement(BuildMessage(
                            values["recovery"],
                            [new SemanticNameExpression(directory)]))
                    ])
            ],
            ResultName: null));
        return true;
    }

    /// <summary>
    /// Builds one text template from a message the request declares and the values it reports. The text
    /// between placeholders stays request data, in placeholder order, so no shared code spells it.
    /// </summary>
    private static SemanticTextTemplateExpression BuildMessage(
        string template,
        ImmutableArray<SemanticExpression> values)
    {
        var parts = ImmutableArray.CreateBuilder<SemanticExpression>();
        var remaining = template;
        for (var index = 0; index < values.Length; index++)
        {
            var marker = "{" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";
            var position = remaining.IndexOf(marker, StringComparison.Ordinal);
            if (position < 0)
            {
                parts.Add(values[index]);
                continue;
            }

            if (position > 0)
            {
                parts.Add(new SemanticTextExpression(remaining[..position]));
            }

            parts.Add(values[index]);
            remaining = remaining[(position + marker.Length)..];
        }

        if (remaining.Length > 0)
        {
            parts.Add(new SemanticTextExpression(remaining));
        }

        return new SemanticTextTemplateExpression([.. parts]);
    }

    /// <summary>
    /// Projects a request that counts the non-empty lines of a text file. The request supplies the path
    /// and every name; the shape — start at zero, read the file, test each line, update, then report — is
    /// the requirement model's, and the pack spells each statement.
    /// </summary>
    internal static bool TryProjectFileLines(
        ImmutableArray<SequenceSemanticFact> facts,
        ImmutableArray<ProgramRequirement>.Builder declarations,
        out string? error)
    {
        error = null;
        var fact = facts.FirstOrDefault(candidate => candidate.Id == FileLinesFactId);
        if (fact is null)
        {
            return true;
        }

        if (!TryGetCollection(fact, FileLinesPathValueId, out var paths) ||
            paths.Length != 1 ||
            string.IsNullOrWhiteSpace(paths[0]) ||
            !TryGetCollection(fact, FileLinesStreamValueId, out var streams) ||
            streams.Length != 1 ||
            !TryGetCollection(fact, FileLinesItemValueId, out var items) ||
            items.Length != 1 ||
            !TryGetCollection(fact, FileLinesCounterValueId, out var counters) ||
            counters.Length != 1)
        {
            error = "A file line count requires one path, stream name, line name, and counter name.";
            return false;
        }

        var counter = counters[0];
        declarations.Add(new AssignmentRequirement(counter, new SemanticNumberExpression("0")));
        declarations.Add(new FileReadRequirement(
            paths[0],
            streams[0],
            [
                new IterationRequirement(
                    items[0],
                    new SemanticNameExpression(streams[0]),
                    [
                        new ConditionalRequirement(
                            new SemanticMethodCallExpression(
                                new SemanticNameExpression(items[0]),
                                "strip",
                                []),
                            [
                                new AugmentedAssignmentRequirement(
                                    new SemanticNameExpression(counter),
                                    SemanticExpressionOperator.Add,
                                    new SemanticNumberExpression("1"))
                            ],
                            [])
                    ])
            ]));
        declarations.Add(new OutputRequirement(new SemanticNameExpression(counter)));
        return true;
    }

}
