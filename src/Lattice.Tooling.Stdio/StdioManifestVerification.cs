using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lattice.Core.Verification;
using static Lattice.Tooling.Stdio.StdioManifestJson;

namespace Lattice.Tooling.Stdio;

/// <summary>Reads the verification capabilities a tool manifest declares and the two result kinds they may name.</summary>
internal static class StdioManifestVerification
{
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

            var supportedCriterionKinds = criterionKinds.ToImmutable();
            if (supportedCriterionKinds.Any(kind =>
                    !VerificationResultCompatibility.IsCompatible(resultKind, kind)))
            {
                return false;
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
                supportedCriterionKinds,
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

    /// <summary>True when a criterion property name is a plain identifier the verifier can be handed.</summary>
    private static bool IsVerifierPropertyName(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 128 &&
        Regex.IsMatch(value, "^[A-Za-z][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);
}
