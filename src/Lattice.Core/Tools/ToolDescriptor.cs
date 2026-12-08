using System.Collections.Immutable;
using Lattice.Core.Verification;

namespace Lattice.Core.Tools;

public sealed record ToolDescriptor(
    string Id,
    string Name,
    string Description,
    ImmutableArray<ToolInputDescriptor> Inputs,
    ToolPermission RequiredPermissions = ToolPermission.None,
    ImmutableArray<ToolIntentDefinition> Intents = default,
    ImmutableArray<ToolObservationBinding> ObservationBindings = default,
    ImmutableArray<VerifierCapability> VerificationCapabilities = default);
