using System.Text.Json;
using Lattice.Core.Tools;

namespace Lattice.Tooling.Stdio;

/// <summary>
/// Reads the permission set declared by a stdio tool manifest.
/// </summary>
internal static class StdioManifestPermissions
{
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
}
