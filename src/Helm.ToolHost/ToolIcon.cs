using Avalonia.Media;
using Helm.Core.Modules;
using Helm.Sdk;

namespace Helm.ToolHost;

public static class ToolLook
{
    /// <summary>A generic box, for a tool without an icon.</summary>
    private const string Box = "M12 2 L21 7 V17 L12 22 L3 17 V7 Z M3 7 L12 12 L21 7 M12 12 V22";

    /// <summary>The tool's picture icon: its geometry in its colour (a stroke for the generic box).</summary>
    public static IImage Icon(ToolInfo info)
    {
        var brush = new SolidColorBrush(Color.TryParse(info.Color, out var color) ? color : Colors.SkyBlue);
        var drawing = info.Icon is { } path
            ? new GeometryDrawing { Geometry = Geometry.Parse(path), Brush = brush }
            : new GeometryDrawing { Geometry = Geometry.Parse(Box), Pen = new Pen(brush, 1.6, lineJoin: PenLineJoin.Round) };
        return new DrawingImage(new DrawingGroup { Children = { new GeometryDrawing { Geometry = new RectangleGeometry(new Avalonia.Rect(0, 0, 24, 24)), Brush = Brushes.Transparent }, drawing } });
    }

    public static ModuleGroup Group(ToolGroup group) => group switch
    {
        ToolGroup.MoneyAndMedia => ModuleGroup.MoneyAndMedia,
        ToolGroup.SecurityAndServers => ModuleGroup.SecurityAndServers,
        ToolGroup.WindowsAndDesktop => ModuleGroup.WindowsAndDesktop,
        ToolGroup.Learning => ModuleGroup.Learning,
        ToolGroup.Messages => ModuleGroup.Messages,
        _ => ModuleGroup.Planning,
    };
}
