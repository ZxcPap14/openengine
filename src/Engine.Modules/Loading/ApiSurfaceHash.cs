using System.Reflection;
using System.Text;

namespace OpenEngine.Modules.Loading;

/// <summary>
/// Deterministic hash of the public contracts surface. Used to refuse a module built against
/// a binary-incompatible contracts revision even when the version number looks compatible.
/// </summary>
public static class ApiSurfaceHash
{
    /// <summary>Computes the hash for the assembly that contains the contracts.</summary>
    public static string Compute(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var builder = new StringBuilder(4096);
        foreach (var type in assembly.GetExportedTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            builder.Append(type.FullName).Append('|').Append(type.BaseType?.FullName).Append('|');
            builder.Append(string.Join(',', type.GetInterfaces().Select(i => i.FullName).OrderBy(n => n, StringComparer.Ordinal))).AppendLine();

            var members = type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Select(m => m.ToString())
                .OrderBy(s => s, StringComparer.Ordinal);

            foreach (var member in members)
            {
                builder.Append(member).AppendLine();
            }
        }

        return Fnv1a64(builder.ToString());
    }

    private static string Fnv1a64(string value)
    {
        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;

        var hash = offsetBasis;
        foreach (var c in value)
        {
            hash ^= c;
            hash *= prime;
        }

        return hash.ToString("x16");
    }
}
