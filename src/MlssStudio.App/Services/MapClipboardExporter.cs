using System.Globalization;
using System.Text;
using System.Text.Json;
using MlssStudio.Core.Models;

namespace MlssStudio.App.Services;

public sealed class MapClipboardExporter
{
    public MapClipboardExportResult Export(RoomSession session, int roomIndex, string roomName)
    {
        if (roomIndex < 0 || roomIndex >= session.State.LayerReferences.Count)
        {
            return Failure("The selected room is missing one or more layer maps.");
        }

        var refs = session.State.LayerReferences[roomIndex];
        if (!session.State.LayerMaps.TryGetValue(refs.Layer1Index, out var layer1) ||
            !session.State.LayerMaps.TryGetValue(refs.Layer2Index, out var layer2) ||
            !session.State.LayerMaps.TryGetValue(refs.Layer3Index, out var layer3))
        {
            return Failure("The selected room is missing one or more layer maps.");
        }

        var width = layer1.WidthTiles;
        var height = layer1.HeightTiles;
        if (width <= 0 ||
            height <= 0 ||
            layer2.WidthTiles != width ||
            layer2.HeightTiles != height ||
            layer3.WidthTiles != width ||
            layer3.HeightTiles != height)
        {
            return Failure("The selected room has inconsistent layer sizes.");
        }

        if (!session.State.RoomSolidityMaps.TryGetValue(roomIndex, out var solidmap))
        {
            return Failure("The selected room is missing its solidmap.");
        }

        if (solidmap.Width != width || solidmap.Height != height)
        {
            return Failure("The selected room has inconsistent map sizes.");
        }

        return new MapClipboardExportResult
        {
            Success = true,
            StatusMessage = "Copied selected map data to the clipboard.",
            Payload = BuildJson(
                roomName,
                width,
                height,
                layer1.CellIndices,
                layer2.CellIndices,
                layer3.CellIndices,
                solidmap.Values)
        };
    }

    private static MapClipboardExportResult Failure(string message) => new()
    {
        Success = false,
        StatusMessage = message
    };

    private static string BuildJson(
        string roomName,
        int width,
        int height,
        ushort[] layer1,
        ushort[] layer2,
        ushort[] layer3,
        byte[] solidmap)
    {
        var builder = new StringBuilder();
        builder.AppendLine("{");
        builder.AppendLine("  \"format\": \"mlss-map-data\",");
        builder.AppendLine("  \"formatVersion\": 1,");
        builder.Append("  \"name\": ");
        builder.Append(JsonSerializer.Serialize(roomName));
        builder.AppendLine(",");
        builder.AppendLine("  \"size\": {");
        builder.Append("    \"width\": ");
        builder.Append(width.ToString(CultureInfo.InvariantCulture));
        builder.AppendLine(",");
        builder.Append("    \"height\": ");
        builder.Append(height.ToString(CultureInfo.InvariantCulture));
        builder.AppendLine();
        builder.AppendLine("  },");
        builder.AppendLine("  \"layers\": {");
        AppendArray(builder, "layer1", layer1, width, "    ", trailingComma: true);
        AppendArray(builder, "layer2", layer2, width, "    ", trailingComma: true);
        AppendArray(builder, "layer3", layer3, width, "    ", trailingComma: false);
        builder.AppendLine("  },");
        AppendArray(builder, "solidmap", solidmap, width, "  ", trailingComma: false);
        builder.AppendLine("}");
        return builder.ToString();
    }

    private static void AppendArray(
        StringBuilder builder,
        string name,
        ushort[] values,
        int rowWidth,
        string indent,
        bool trailingComma) => AppendNumbers(builder, name, values.Length, index => values[index], rowWidth, indent, trailingComma);

    private static void AppendArray(
        StringBuilder builder,
        string name,
        byte[] values,
        int rowWidth,
        string indent,
        bool trailingComma) => AppendNumbers(builder, name, values.Length, index => values[index], rowWidth, indent, trailingComma);

    private static void AppendNumbers(
        StringBuilder builder,
        string name,
        int valueCount,
        Func<int, int> getValue,
        int rowWidth,
        string indent,
        bool trailingComma)
    {
        builder.Append(indent);
        builder.Append('"');
        builder.Append(name);
        builder.Append("\": [");

        if (valueCount == 0)
        {
            builder.Append(']');
            if (trailingComma)
            {
                builder.Append(',');
            }

            builder.AppendLine();
            return;
        }

        builder.AppendLine();

        var formattedValues = new string[valueCount];
        var maxWidth = 1;
        for (var index = 0; index < valueCount; index++)
        {
            var formatted = getValue(index).ToString(CultureInfo.InvariantCulture);
            formattedValues[index] = formatted;
            maxWidth = Math.Max(maxWidth, formatted.Length);
        }

        var safeRowWidth = Math.Max(1, rowWidth);
        for (var rowStart = 0; rowStart < valueCount; rowStart += safeRowWidth)
        {
            var rowEnd = Math.Min(rowStart + safeRowWidth, valueCount);
            builder.Append(indent);
            builder.Append("  ");
            for (var index = rowStart; index < rowEnd; index++)
            {
                if (index > rowStart)
                {
                    builder.Append(' ');
                }

                builder.Append(formattedValues[index].PadLeft(maxWidth));
                if (index < rowEnd - 1 || rowEnd < valueCount)
                {
                    builder.Append(',');
                }
            }

            builder.AppendLine();
        }

        builder.Append(indent);
        builder.Append(']');
        if (trailingComma)
        {
            builder.Append(',');
        }

        builder.AppendLine();
    }
}
