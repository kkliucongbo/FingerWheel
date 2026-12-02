using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace WheelMenu;

internal readonly record struct WheelPlacement(Point Center, float Scale)
{
    public static WheelPlacement At(Point origin)
    {
        var point = new NativePoint { X = origin.X, Y = origin.Y };
        var monitor = MonitorFromPoint(point, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
            return new WheelPlacement(origin, 1);

        float scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96f : 1f;
        float fit = Math.Min((info.Bounds.Right - info.Bounds.Left) / (float)WheelGeometry.Width,
            (info.Bounds.Bottom - info.Bounds.Top) / (float)WheelGeometry.Height);
        scale = Math.Min(scale, fit);
        int halfWidth = (int)(WheelGeometry.Width * scale / 2);
        int halfHeight = (int)(WheelGeometry.Height * scale / 2);
        return new WheelPlacement(new Point(
            Math.Clamp(origin.X, info.Bounds.Left + halfWidth, info.Bounds.Right - halfWidth),
            Math.Clamp(origin.Y, info.Bounds.Top + halfHeight, info.Bounds.Bottom - halfHeight)), scale);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Bounds, Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativePoint { public int X, Y; }

internal readonly record struct WheelSector(float Near, float Far, float Angle, float Sweep)
{
    public PointF AtRadius(float radius)
    {
        float radians = Angle * (MathF.PI / 180);
        return new PointF(radius * MathF.Cos(radians), radius * MathF.Sin(radians));
    }
}

internal static class WheelGeometry
{
    public const int Width = 628;
    public const int Height = Width;
    public const int InnerSlots = 8;
    public const int MiddleSlots = 16;
    public const int OuterSlots = 24;
    public const int TwoRingSlots = InnerSlots + MiddleSlots;
    public const int SlotCount = TwoRingSlots + OuterSlots;
    public const float HubRadius = 32;
    public const float MiddleRadius = 214;
    public const float OuterRadius = 302;

    private static readonly Ring[] Rings =
    [
        new(0, InnerSlots, HubRadius, 126),
        new(InnerSlots, MiddleSlots, 126, MiddleRadius),
        new(TwoRingSlots, OuterSlots, MiddleRadius, OuterRadius)
    ];

    private static readonly string[] MiddleDirections =
    ["上", "北偏东", "右上", "东偏北", "右", "东偏南", "右下", "南偏东",
        "下", "南偏西", "左下", "西偏南", "左", "西偏北", "左上", "北偏西"];
    private static readonly string[] InnerDirections = MiddleDirections.Where((_, i) => i % 2 == 0).ToArray();

    public static readonly string[] SlotNames = InnerDirections.Select(name => "内圈 · " + name)
        .Concat(MiddleDirections.Select(name => "中圈 · " + name))
        .Concat(Enumerable.Range(0, OuterSlots).Select(i => "外圈 · " + OuterDirection(i)))
        .ToArray();

    private static string OuterDirection(int slot)
    {
        int direction = slot / 3;
        return (slot % 3) switch
        {
            0 => InnerDirections[direction],
            1 => $"{InnerDirections[direction]}顺时针 15°",
            _ => $"{InnerDirections[(direction + 1) % InnerSlots]}逆时针 15°"
        };
    }

    public static double DistanceSquared(Point center, Point point)
    {
        double dx = point.X - center.X;
        double dy = point.Y - center.Y;
        return dx * dx + dy * dy;
    }

    public static int Hit(float x, float y)
    {
        float distanceSquared = x * x + y * y;
        if (distanceSquared < HubRadius * HubRadius || distanceSquared > OuterRadius * OuterRadius)
            return -1;
        float angle = MathF.Atan2(x, -y) * (180 / MathF.PI);
        foreach (Ring ring in Rings)
            if (distanceSquared < ring.Far * ring.Far)
                return ring.SlotAt(angle);
        return Rings[^1].SlotAt(angle);
    }

    public static int Hit(Point center, Point pointer, float scale) =>
        Hit((pointer.X - center.X) / scale, (pointer.Y - center.Y) / scale);

    public static WheelSector Sector(int index)
    {
        Ring ring = Rings[RingIndex(index)];
        return new WheelSector(ring.Near, ring.Far, ring.Heading(index) - 90, ring.Sweep);
    }

    public static int Navigate(int slot, Keys key)
    {
        int ringIndex = RingIndex(slot);
        Ring ring = Rings[ringIndex];
        int local = slot - ring.First;
        return key switch
        {
            Keys.Left => ring.First + (local + ring.Count - 1) % ring.Count,
            Keys.Right => ring.First + (local + 1) % ring.Count,
            Keys.Up when ringIndex > 0 => Rings[ringIndex - 1].SlotAt(ring.Heading(slot)),
            Keys.Down when ringIndex + 1 < Rings.Length => Rings[ringIndex + 1].SlotAt(ring.Heading(slot)),
            _ => slot
        };
    }

    private static int RingIndex(int slot) => Array.FindLastIndex(Rings, ring => slot >= ring.First);

    private readonly record struct Ring(int First, int Count, float Near, float Far)
    {
        public float Sweep => 360f / Count;
        public float Heading(int slot) => (slot - First) * Sweep;
        public int SlotAt(float heading) => First + ((int)MathF.Floor(heading / Sweep + .5f) + Count) % Count;
    }
}

internal static class WheelPainter
{
    private static readonly SizeF LabelSize = new(70, 40);
    private static readonly RectangleF HubTitleBox = new(-28, 4, 56, 16);

    public static void Draw(Graphics graphics, WheelSlots wheel, int selected, bool preview, int backgroundTransparency, int dragSource = -1,
        bool showOuterRing = true, PointF? pointerOffset = null, Bitmap? skin = null)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        int visibleSlots = showOuterRing ? wheel.Actions.Length : WheelGeometry.TwoRingSlots;
        float radius = showOuterRing ? WheelGeometry.OuterRadius : WheelGeometry.MiddleRadius;
        using var shadow = new Pen(Color.FromArgb(60, 0, 14, 20), 4);
        graphics.DrawEllipse(shadow, -radius - 2, -radius + 1, 2 * radius + 4, 2 * radius + 4);

        float opacity = (100 - backgroundTransparency) / 100f;
        float tintOpacity = skin is null ? opacity : opacity * .44f;
        if (skin is not null && opacity > 0)
            DrawSkin(graphics, skin, radius, (opacity - tintOpacity) / (1 - tintOpacity));

        // Keep the layered window hit-testable for the cursor even when the background looks transparent.
        int sectorOpacity = Math.Max(1, (int)MathF.Round(255 * tintOpacity));
        using var inner = new SolidBrush(Color.FromArgb(sectorOpacity, 24, 56, 65));
        using var middle = new SolidBrush(Color.FromArgb(sectorOpacity, 17, 39, 48));
        using var middleAlternate = new SolidBrush(Color.FromArgb(sectorOpacity, 22, 46, 55));
        using var outer = new SolidBrush(Color.FromArgb(sectorOpacity, 12, 31, 44));
        using var outerAlternate = new SolidBrush(Color.FromArgb(sectorOpacity, 16, 37, 50));
        using var accent = new SolidBrush(Color.FromArgb(228, 145, 241, 211));
        using var previewEmpty = new SolidBrush(Color.FromArgb(112, 151, 157));
        using var brightText = new SolidBrush(Color.FromArgb(243, 254, 252));
        using var inheritedText = new SolidBrush(Color.FromArgb(165, 202, 204));
        using var darkText = new SolidBrush(Color.FromArgb(12, 47, 46));
        using var textShadow = skin is not null || backgroundTransparency >= 50
            ? new SolidBrush(Color.FromArgb(224, 6, 17, 23)) : null;
        using var dividingLine = new Pen(Color.FromArgb(176, 78, 113, 120), 1.2f);
        using var keyline = new Pen(Color.FromArgb(225, 125, 176, 178), 1.3f);
        using var dragLine = new Pen(Color.FromArgb(214, 158, 243, 221), 2f) { DashStyle = DashStyle.Dash };
        using var innerFont = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var outerFont = new Font("Microsoft YaHei UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.LineLimit
        };

        for (int i = 0; i < visibleSlots; i++)
        {
            using var sector = SectorPath(WheelGeometry.Sector(i));
            bool active = i == selected;
            var baseColor = i switch
            {
                < WheelGeometry.InnerSlots => inner,
                < WheelGeometry.TwoRingSlots => i % 2 == 0 ? middle : middleAlternate,
                _ => i % 2 == 0 ? outer : outerAlternate
            };
            graphics.FillPath(active ? accent : baseColor, sector);
            graphics.DrawPath(dividingLine, sector);
            if (!active && i == dragSource)
                graphics.DrawPath(dragLine, sector);
        }

        graphics.DrawEllipse(keyline, -radius, -radius, radius * 2, radius * 2);
        float hubRadius = WheelGeometry.HubRadius;
        int hubOpacity = Math.Max(1, (int)MathF.Round(255 * opacity));
        using var hub = new SolidBrush(Color.FromArgb(hubOpacity, 12, 30, 37));
        graphics.FillEllipse(hub, -hubRadius, -hubRadius, hubRadius * 2, hubRadius * 2);
        graphics.DrawEllipse(keyline, -hubRadius, -hubRadius, hubRadius * 2, hubRadius * 2);
        if (selected >= 0 && selected < visibleSlots)
        {
            WheelAction action = wheel[selected];
            Font font = selected < WheelGeometry.InnerSlots ? innerFont : outerFont;
            SizeF textSize = action.Kind == ActionKind.Empty ? new SizeF(4, 4) :
                graphics.MeasureString(action.Label, font, LabelSize, format);
            var state = graphics.Save();
            if (wheel.IsScene)
                graphics.SetClip(RectangleF.Inflate(HubTitleBox, 0, -2), CombineMode.Exclude);
            DrawArrow(graphics, WheelGeometry.Sector(selected), textSize, pointerOffset);
            graphics.Restore(state);
        }

        for (int i = 0; i < visibleSlots; i++)
        {
            var action = wheel[i];
            bool active = i == selected;
            bool isInner = i < WheelGeometry.InnerSlots;
            WheelSector geometry = WheelGeometry.Sector(i);
            PointF point = geometry.AtRadius(LabelRadius(geometry));

            if (action.Kind == ActionKind.Empty)
            {
                if (preview || active)
                    graphics.FillEllipse(active ? darkText : previewEmpty, point.X - 2, point.Y - 2, 4, 4);
                continue;
            }

            using var sector = SectorPath(geometry);
            var state = graphics.Save();
            graphics.SetClip(sector, CombineMode.Intersect);
            var textBox = new RectangleF(point.X - LabelSize.Width / 2, point.Y - LabelSize.Height / 2,
                LabelSize.Width, LabelSize.Height);
            var textBrush = active ? darkText : preview && wheel.Inherits(i) ? inheritedText : brightText;
            DrawLabel(graphics, action.Label, isInner ? innerFont : outerFont, textBrush, textBox, format,
                active ? null : textShadow);
            graphics.Restore(state);
        }

        graphics.FillEllipse(accent, -2, -2, 4, 4);
        if (wheel.IsScene)
        {
            using var hubFont = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
            format.FormatFlags = StringFormatFlags.NoWrap;
            DrawLabel(graphics, wheel.Title, hubFont, brightText, HubTitleBox, format, textShadow);
        }
    }

    private static void DrawLabel(Graphics graphics, string label, Font font, Brush text, RectangleF bounds,
        StringFormat format, Brush? shadow)
    {
        if (shadow is not null)
        {
            var shadowBounds = bounds;
            shadowBounds.Offset(1, 1);
            graphics.DrawString(label, font, shadow, shadowBounds, format);
        }
        graphics.DrawString(label, font, text, bounds, format);
    }

    private static void DrawSkin(Graphics graphics, Bitmap skin, float visibleRadius, float opacity)
    {
        using var clip = new GraphicsPath();
        clip.AddEllipse(-visibleRadius, -visibleRadius, 2 * visibleRadius, 2 * visibleRadius);
        float hubRadius = WheelGeometry.HubRadius;
        clip.AddEllipse(-hubRadius, -hubRadius, 2 * hubRadius, 2 * hubRadius);
        var state = graphics.Save();
        graphics.SetClip(clip, CombineMode.Intersect);
        int radius = (int)WheelGeometry.OuterRadius;
        using var attributes = new ImageAttributes();
        attributes.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
        graphics.DrawImage(skin, new Rectangle(-radius, -radius, 2 * radius, 2 * radius),
            0, 0, skin.Width, skin.Height, GraphicsUnit.Pixel, attributes);
        graphics.Restore(state);
    }

    private static GraphicsPath SectorPath(WheelSector geometry)
    {
        var (near, far, angle, sweep) = geometry;
        float start = angle - sweep / 2;
        var path = new GraphicsPath();
        path.AddArc(-far, -far, far * 2, far * 2, start, sweep);
        path.AddArc(-near, -near, near * 2, near * 2, start + sweep, -sweep);
        path.CloseFigure();
        return path;
    }

    private static float LabelRadius(WheelSector geometry) => (geometry.Near + geometry.Far) / 2 +
        (geometry.Near == WheelGeometry.HubRadius ? 6 : 0);

    private static void DrawArrow(Graphics graphics, WheelSector geometry, SizeF textSize, PointF? pointerOffset)
    {
        PointF direction = geometry.AtRadius(1);
        float pointerRadius = float.PositiveInfinity;
        if (pointerOffset is { } pointer)
        {
            pointerRadius = MathF.Sqrt(pointer.X * pointer.X + pointer.Y * pointer.Y);
            direction = new PointF(pointer.X / pointerRadius, pointer.Y / pointerRadius);
        }
        float halfWidth = Math.Clamp(textSize.Width / 2, 2, LabelSize.Width / 2);
        float halfHeight = Math.Clamp(textSize.Height / 2, 2, LabelSize.Height / 2);
        float textEdge = MathF.Min(halfWidth / MathF.Abs(direction.X), halfHeight / MathF.Abs(direction.Y));
        float tipRadius = MathF.Min(LabelRadius(geometry) - textEdge - 5, pointerRadius - 8);
        float stemRadius = tipRadius - 15;
        PointF tip = new(direction.X * tipRadius, direction.Y * tipRadius);
        PointF stem = new(direction.X * stemRadius, direction.Y * stemRadius);
        var head = new PointF[]
        {
            tip,
            new(stem.X - direction.Y * 6, stem.Y + direction.X * 6),
            new(stem.X + direction.Y * 6, stem.Y - direction.X * 6)
        };
        var arrowColor = Color.FromArgb(234, 190, 255, 230);
        var outlineColor = Color.FromArgb(175, 11, 30, 37);
        using var shadow = new Pen(outlineColor, 5) { StartCap = LineCap.Round };
        using var line = new Pen(arrowColor, 2.4f) { StartCap = LineCap.Round };
        using var headBorder = new Pen(outlineColor, 1.3f) { LineJoin = LineJoin.Round };
        using var headFill = new SolidBrush(arrowColor);
        graphics.DrawLine(shadow, PointF.Empty, stem);
        graphics.DrawLine(line, PointF.Empty, stem);
        graphics.FillPolygon(headFill, head);
        graphics.DrawPolygon(headBorder, head);
    }
}

internal sealed class WheelOverlay : Form
{
    private const uint ShowTopmostFlags = 0x0040 | 0x0010 | 0x0002 | 0x0001;
    private Bitmap? skin;

    public WheelOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        Cursor = Cursors.Default;
        StartPosition = FormStartPosition.Manual;
        Text = "指尖轮盘 · 轮盘菜单";
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x00080000 | 0x08000000 | 0x00000080;
            return parameters;
        }
    }

    public void SetSkin(byte[]? data)
    {
        var next = WheelSkin.OpenBackdrop(data);
        skin?.Dispose();
        skin = next;
    }

    public void UpdateWheel(WheelPlacement placement, WheelSlots wheel, WheelSelection selection, int backgroundTransparency)
    {
        int width = (int)(WheelGeometry.Width * placement.Scale / 2) * 2;
        int height = (int)(WheelGeometry.Height * placement.Scale / 2) * 2;
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.TranslateTransform(width / 2f, height / 2f);
            graphics.ScaleTransform(placement.Scale, placement.Scale);
            WheelPainter.Draw(graphics, wheel, selection.Slot, preview: false, backgroundTransparency,
                showOuterRing: selection.OuterRingVisible,
                pointerOffset: selection.Slot >= 0 ? selection.PointerOffset : null, skin: skin);
        }

        var location = new NativePoint { X = placement.Center.X - width / 2, Y = placement.Center.Y - height / 2 };
        var size = new NativePoint { X = width, Y = height };
        var source = new NativePoint();
        var blend = new BlendFunction { ConstantAlpha = 255, AlphaFormat = 1 };
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
        IntPtr image = bitmap.GetHbitmap(Color.FromArgb(0));
        IntPtr old = SelectObject(dc, image);
        try
        {
            if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref location, ref size, dc, ref source, 0, ref blend, 2))
                throw new Win32Exception();
            if (!SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, ShowTopmostFlags))
                throw new Win32Exception();
        }
        finally
        {
            SelectObject(dc, old);
            DeleteObject(image);
            DeleteDC(dc);
        }
    }

    public void Clear() => ShowWindow(Handle, 0);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            skin?.Dispose();
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendFunction { public byte Operation, Flags, ConstantAlpha, AlphaFormat; }

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr dst, ref NativePoint position,
        ref NativePoint size, IntPtr source, ref NativePoint sourcePosition, uint colorKey, ref BlendFunction blend, uint flags);
}
