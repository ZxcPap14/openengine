using System.Globalization;
using System.Reflection;
using System.Text;
using OpenEngine.Core.ECS;

namespace OpenEngine.Core.Scenes;

/// <summary>
/// Exports a world as JSON for reading and diffing. The binary format stays canonical: this is
/// for humans and git, not for the runtime.
/// </summary>
public static class SceneJsonExporter
{
    private const int MaxDepth = 4;

    /// <summary>Returns the world as a JSON document.</summary>
    public static string Export(World world)
    {
        ArgumentNullException.ThrowIfNull(world);

        var builder = new StringBuilder();
        builder.Append("{\n  \"version\": ").Append(SceneFormat.CurrentVersion).Append(",\n  \"entities\": [");

        var buffer = new byte[SceneFormat.MaxComponentSize];
        var firstEntity = true;
        foreach (var archetype in world.Archetypes)
        {
            foreach (var chunk in archetype.Chunks)
            {
                for (var row = 0; row < chunk.Count; row++)
                {
                    builder.Append(firstEntity ? "\n" : ",\n");
                    firstEntity = false;
                    builder.Append("    {");

                    var firstComponent = true;
                    foreach (var id in archetype.ComponentIds)
                    {
                        if (!firstComponent)
                        {
                            builder.Append(',');
                        }

                        firstComponent = false;

                        var column = chunk.Column(id)!;
                        var info = ComponentRegistry.GetInfo(id)!;
                        column.WriteBytes(row, buffer.AsSpan(0, column.Size));
                        var value = ComponentCodec.ToObject(info.Type, buffer.AsSpan(0, column.Size));

                        builder.Append("\n      ");
                        AppendQuoted(builder, info.Name);
                        builder.Append(": ");
                        AppendValue(builder, value, depth: 1);
                    }

                    builder.Append(firstComponent ? "}" : "\n    }");
                }
            }
        }

        builder.Append(firstEntity ? "]\n}" : "\n  ]\n}");
        return builder.ToString();
    }

    /// <summary>Writes the JSON document to a stream as UTF-8.</summary>
    public static void WriteTo(World world, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true);
        writer.Write(Export(world));
    }

    private static void AppendValue(StringBuilder builder, object? value, int depth)
    {
        switch (value)
        {
            case null:
                builder.Append("null");
                return;
            case bool boolean:
                builder.Append(boolean ? "true" : "false");
                return;
            case string text:
                AppendQuoted(builder, text);
                return;
            case Enum enumeration:
                builder.Append(Convert.ToInt64(enumeration, CultureInfo.InvariantCulture));
                return;
            case float single:
                builder.Append(single.ToString("R", CultureInfo.InvariantCulture));
                return;
            case double number:
                builder.Append(number.ToString("R", CultureInfo.InvariantCulture));
                return;
            case byte or sbyte or short or ushort or int or uint or long or ulong:
                builder.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
        }

        var type = value.GetType();
        var fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
        if (fields.Length == 0 || depth >= MaxDepth)
        {
            AppendQuoted(builder, Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
            return;
        }

        builder.Append('{');
        for (var i = 0; i < fields.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(", ");
            }

            AppendQuoted(builder, fields[i].Name);
            builder.Append(": ");
            AppendValue(builder, fields[i].GetValue(value), depth + 1);
        }

        builder.Append('}');
    }

    private static void AppendQuoted(StringBuilder builder, string text)
    {
        builder.Append('"');
        foreach (var c in text)
        {
            switch (c)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        builder.Append('"');
    }
}
