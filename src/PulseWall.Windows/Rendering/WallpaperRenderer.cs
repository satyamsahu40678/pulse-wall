using Microsoft.Graphics.Canvas;
using PulseWall.Visualization;
using Windows.UI;

namespace PulseWall.Windows.Rendering;

internal static class WallpaperRenderer
{
    private static readonly Color[] Palette =
    {
        Color.FromArgb(255, 74, 235, 224),
        Color.FromArgb(255, 71, 184, 255),
        Color.FromArgb(255, 132, 133, 255),
        Color.FromArgb(255, 220, 113, 255)
    };

    public static void Draw(CanvasDrawingSession session, VisualizerSnapshot snapshot,
        VisualizationStyle style, float width, float height)
    {
        session.Clear(Color.FromArgb(255, 3, 7, 17));
        DrawAmbientGlow(session, width, height);

        if (style == VisualizationStyle.NeonOrbit)
            DrawNeonOrbit(session, snapshot.Bands, width, height);
        else
            DrawAuroraSpectrum(session, snapshot.Bands, snapshot.Waveform, width, height);
    }

    private static void DrawAmbientGlow(CanvasDrawingSession session, float width, float height)
    {
        var shortest = Math.Min(width, height);
        session.FillCircle(new System.Numerics.Vector2(width * 0.17f, height * 0.46f),
            shortest * 0.32f, Color.FromArgb(10, 18, 184, 209));
        session.FillCircle(new System.Numerics.Vector2(width * 0.79f, height * 0.43f),
            shortest * 0.35f, Color.FromArgb(10, 111, 67, 207));
        session.FillCircle(new System.Numerics.Vector2(width * 0.52f, height * 0.83f),
            shortest * 0.28f, Color.FromArgb(7, 27, 116, 163));
    }

    private static void DrawAuroraSpectrum(CanvasDrawingSession session, float[] bands, float[] waveform, float width, float height)
    {
        const float side = 54f;
        var baseline = height * 0.79f;
        var availableWidth = Math.Max(1f, width - side * 2f);
        var availableHeight = height * 0.59f;
        var gap = Math.Clamp(availableWidth / bands.Length * 0.28f, 2f, 9f);
        var barWidth = Math.Max(1.5f, (availableWidth - gap * (bands.Length - 1)) / bands.Length);

        for (var index = 0; index < bands.Length; index++)
        {
            var x = side + index * (barWidth + gap);
            session.FillRoundedRectangle(x, baseline - availableHeight, barWidth, availableHeight,
                barWidth / 2f, barWidth / 2f, Color.FromArgb(16, 111, 174, 212));
        }

        for (var index = 0; index < bands.Length; index++)
        {
            var level = Math.Clamp(bands[index], 0f, 1f);
            var x = side + index * (barWidth + gap);
            var barHeight = Math.Max(3f, 5f + level * availableHeight);
            var y = baseline - barHeight;
            var color = ColorAt(index / (float)Math.Max(1, bands.Length - 1), 230);

            session.FillRoundedRectangle(x - 1.5f, y - 2f, barWidth + 3f, barHeight + 4f,
                (barWidth + 3f) / 2f, (barWidth + 3f) / 2f,
                Color.FromArgb(24, color.R, color.G, color.B));
            session.FillRoundedRectangle(x, y, barWidth, barHeight,
                barWidth / 2f, barWidth / 2f, color);
            session.FillRoundedRectangle(x, y, barWidth, Math.Min(3f, barHeight),
                barWidth / 2f, barWidth / 2f, Color.FromArgb(245, 221, 250, 255));
            session.FillRoundedRectangle(x, baseline + 5f, barWidth,
                Math.Min(16f, barHeight * 0.12f), barWidth / 2f, barWidth / 2f,
                Color.FromArgb(25, color.R, color.G, color.B));
        }

        var left = side;
        var right = width - side;
        var centerY = height * 0.87f;
        var amplitude = height * 0.075f;
        var previous = new System.Numerics.Vector2(left, centerY);
        for (var point = 0; point < waveform.Length; point++)
        {
            var x = left + point / (float)(waveform.Length - 1) * (right - left);
            var y = centerY - Math.Clamp(waveform[point], -1f, 1f) * amplitude;
            var current = new System.Numerics.Vector2(x, y);
            if (point > 0)
            {
                session.DrawLine(previous, current, Color.FromArgb(85, 103, 205, 243), 1.1f);
                if (point % 3 == 0)
                    session.DrawLine(previous, current, Color.FromArgb(42, 115, 231, 234), 3.5f);
            }
            previous = current;
        }
    }

    private static void DrawNeonOrbit(CanvasDrawingSession session, float[] bands, float width, float height)
    {
        var center = new System.Numerics.Vector2(width / 2f, height / 2f);
        var radius = Math.Min(width, height) * 0.205f;

        session.FillCircle(center, radius * 1.38f, Color.FromArgb(8, 50, 100, 211));
        session.DrawEllipse(center, radius * 1.30f, radius * 1.30f, Color.FromArgb(35, 109, 115, 242), 1.2f);
        session.DrawEllipse(center, radius * 0.84f, radius * 0.84f, Color.FromArgb(42, 85, 205, 228), 1f);
        session.DrawEllipse(center, radius * 0.56f, radius * 0.56f, Color.FromArgb(25, 197, 126, 245), 1f);

        for (var index = 0; index < bands.Length; index++)
        {
            var angle = (Math.PI * 2d * index / bands.Length) - (Math.PI / 2d);
            var level = Math.Clamp(bands[index], 0f, 1f);
            var inner = radius * 0.91f;
            var outer = inner + 8f + level * radius * 0.62f;
            var start = new System.Numerics.Vector2(
                center.X + (float)Math.Cos(angle) * inner,
                center.Y + (float)Math.Sin(angle) * inner);
            var end = new System.Numerics.Vector2(
                center.X + (float)Math.Cos(angle) * outer,
                center.Y + (float)Math.Sin(angle) * outer);
            var color = ColorAt(index / (float)bands.Length, (byte)(150 + level * 105));

            session.DrawLine(start, end, Color.FromArgb(30, color.R, color.G, color.B),
                Math.Max(6f, radius * 0.04f));
            session.DrawLine(start, end, color, Math.Max(2f, radius * 0.017f));
            session.FillCircle(end, Math.Max(1.7f, radius * 0.009f),
                Color.FromArgb(205, 225, 247, 255));
        }

        for (var marker = 0; marker < 24; marker++)
        {
            var angle = Math.PI * 2d * marker / 24d;
            var markerRadius = radius * 1.48f;
            var point = new System.Numerics.Vector2(
                center.X + (float)Math.Cos(angle) * markerRadius,
                center.Y + (float)Math.Sin(angle) * markerRadius);
            session.FillCircle(point, marker % 3 == 0 ? 2.4f : 1.25f,
                Color.FromArgb(marker % 3 == 0 ? (byte)105 : (byte)48, 132, 174, 250));
        }

        session.FillCircle(center, radius * 0.37f, Color.FromArgb(18, 67, 186, 218));
        session.DrawEllipse(center, radius * 0.31f, radius * 0.31f,
            Color.FromArgb(95, 111, 211, 246), 1.4f);
        session.FillCircle(center, radius * 0.095f, Color.FromArgb(230, 104, 229, 234));
        session.FillCircle(center, radius * 0.045f, Color.FromArgb(255, 231, 250, 255));
    }

    private static Color ColorAt(float position, byte alpha)
    {
        position = Math.Clamp(position, 0f, 1f);
        var scaled = position * (Palette.Length - 1);
        var index = Math.Min((int)scaled, Palette.Length - 2);
        var amount = scaled - index;
        var first = Palette[index];
        var second = Palette[index + 1];

        return Color.FromArgb(
            alpha,
            (byte)(first.R + (second.R - first.R) * amount),
            (byte)(first.G + (second.G - first.G) * amount),
            (byte)(first.B + (second.B - first.B) * amount));
    }
}
