using Microsoft.Graphics.Canvas;
using PulseWall.Visualization;
using Windows.UI;

namespace PulseWall.Windows.Rendering;

/// <summary>
/// Two full-screen animated wallpaper compositions. Every effect is procedural,
/// so there are no downloaded assets, disk reads, or per-frame random flicker.
/// </summary>
internal static class WallpaperRenderer
{
    private static readonly Color[] AuroraPalette =
    {
        Color.FromArgb(255, 69, 240, 220),
        Color.FromArgb(255, 54, 194, 255),
        Color.FromArgb(255, 111, 131, 255),
        Color.FromArgb(255, 188, 104, 255),
        Color.FromArgb(255, 246, 121, 205)
    };

    private static readonly Color[] OrbitPalette =
    {
        Color.FromArgb(255, 74, 221, 255),
        Color.FromArgb(255, 92, 148, 255),
        Color.FromArgb(255, 163, 104, 255),
        Color.FromArgb(255, 237, 117, 228)
    };

    public static void Draw(
        CanvasDrawingSession session,
        VisualizerSnapshot snapshot,
        VisualizationStyle style,
        float width,
        float height)
    {
        var time = snapshot.UpdatedAt.UtcTicks / (double)TimeSpan.TicksPerSecond;
        session.Clear(Color.FromArgb(255, 3, 6, 16));
        DrawStarfield(session, width, height, time);

        if (style == VisualizationStyle.NeonOrbit)
            DrawNeonOrbit(session, snapshot.Bands, width, height, time, snapshot.AudioBlend);
        else
            DrawAuroraSpectrum(session, snapshot.Bands, snapshot.Waveform, width, height, time, snapshot.AudioBlend);
    }

    private static void DrawAuroraSpectrum(
        CanvasDrawingSession session,
        float[] bands,
        float[] waveform,
        float width,
        float height,
        double time,
        float audioBlend)
    {
        DrawAuroraAtmosphere(session, width, height, time);
        DrawAuroraRibbons(session, width, height, time);

        const int barCount = 192;
        const float sidePadding = 10f;
        var baseline = height * 0.82f;
        var availableWidth = Math.Max(1f, width - sidePadding * 2f);
        var availableHeight = height * 0.70f;
        var gap = Math.Clamp(availableWidth / barCount * 0.23f, 1f, 4.5f);
        var previousSpectrumPeak = System.Numerics.Vector2.Zero;
        var barWidth = Math.Max(1.2f, (availableWidth - gap * (barCount - 1)) / barCount);

        // A soft horizon makes the equalizer feel anchored in the wallpaper.
        session.DrawLine(
            sidePadding - 8f,
            baseline + 1f,
            width - sidePadding + 8f,
            baseline + 1f,
            Color.FromArgb(38, 90, 189, 223),
            1f);

        for (var index = 0; index < barCount; index++)
        {
            var bandPosition = index * (bands.Length - 1d) / (barCount - 1d);
            var lowerBand = Math.Clamp((int)Math.Floor(bandPosition), 0, bands.Length - 1);
            var upperBand = Math.Min(lowerBand + 1, bands.Length - 1);
            var bandFraction = (float)(bandPosition - lowerBand);
            var level = Math.Clamp(
                bands[lowerBand] + (bands[upperBand] - bands[lowerBand]) * bandFraction,
                0f,
                1f);
            var shaped = MathF.Pow(level, 0.78f);
            var barHeight = Math.Max(2f, 5f + shaped * availableHeight);
            var x = sidePadding + index * (barWidth + gap);
            var y = baseline - barHeight;
            var color = ColorAt(AuroraPalette, index / (float)(barCount - 1), 232);
            var spectrumPeak = new System.Numerics.Vector2(x + barWidth * 0.5f, y - 2.5f);

            // Long translucent rails remain visible in idle mode.
            session.FillRoundedRectangle(
                x,
                baseline - availableHeight,
                barWidth,
                availableHeight,
                barWidth * 0.5f,
                barWidth * 0.5f,
                Color.FromArgb(10, color.R, color.G, color.B));

            // Wide glow pass, bright glass core, and a fine highlight cap.
            session.FillRoundedRectangle(
                x - 2.2f,
                y - 3f,
                barWidth + 4.4f,
                barHeight + 6f,
                (barWidth + 4.4f) * 0.5f,
                (barWidth + 4.4f) * 0.5f,
                Color.FromArgb(25, color.R, color.G, color.B));
            session.FillRoundedRectangle(
                x,
                y,
                barWidth,
                barHeight,
                barWidth * 0.5f,
                barWidth * 0.5f,
                color);
            session.FillRoundedRectangle(
                x,
                y,
                barWidth,
                Math.Min(3.2f, barHeight),
                barWidth * 0.5f,
                barWidth * 0.5f,
                Color.FromArgb(225, 222, 250, 255));

            // A continuous spectral trace rides just above the glowing bar caps.
            // The broad pass creates a soft neon halo; the thin pass keeps the curve crisp.
            if (index > 0)
            {
                var traceColor = ColorAt(AuroraPalette, index / (float)(barCount - 1), 190);
                session.DrawLine(previousSpectrumPeak, spectrumPeak,
                    Color.FromArgb(38, traceColor.R, traceColor.G, traceColor.B), 13f);
                session.DrawLine(previousSpectrumPeak, spectrumPeak,
                    Color.FromArgb(190, traceColor.R, traceColor.G, traceColor.B), 1.6f);
            }
            previousSpectrumPeak = spectrumPeak;

            // Short floor reflections add depth without making the desktop busy.
            session.FillRoundedRectangle(
                x,
                baseline + 7f,
                barWidth,
                Math.Min(22f, barHeight * 0.16f),
                barWidth * 0.5f,
                barWidth * 0.5f,
                Color.FromArgb(23, color.R, color.G, color.B));
        }

        DrawWaveformLayers(session, waveform, width, height, time, audioBlend);
        DrawFloatingParticles(session, width, height, time, 34, AuroraPalette);
    }

    private static void DrawAuroraAtmosphere(CanvasDrawingSession session, float width, float height, double time)
    {
        var shortSide = Math.Min(width, height);
        session.FillCircle(
            new System.Numerics.Vector2(width * 0.18f, height * 0.30f),
            shortSide * 0.55f,
            Color.FromArgb(13, 16, 178, 194));
        session.FillCircle(
            new System.Numerics.Vector2(width * 0.78f, height * 0.24f),
            shortSide * 0.48f,
            Color.FromArgb(12, 100, 78, 202));
        session.FillCircle(
            new System.Numerics.Vector2(width * 0.53f, height * 0.58f),
            shortSide * 0.40f,
            Color.FromArgb(9, 36, 110, 186));

        // Slowly moving aurora curtains across the top half of the screen.
        for (var layer = 0; layer < 4; layer++)
        {
            var baseY = height * (0.20f + layer * 0.085f);
            var amplitude = height * (0.055f + layer * 0.009f);
            var frequency = 1.5d + layer * 0.25d;
            var phase = time * (0.16d + layer * 0.025d) + layer * 1.7d;
            var color = ColorAt(AuroraPalette, 0.12f + layer * 0.22f, (byte)(24 - layer * 3));

            var previous = new System.Numerics.Vector2(0f, baseY);
            const int segments = 120;
            for (var point = 1; point <= segments; point++)
            {
                var u = point / (float)segments;
                var x = u * width;
                var primary = Math.Sin(u * Math.PI * 2d * frequency + phase);
                var secondary = Math.Sin(u * Math.PI * 5.1d - phase * 0.72d + layer);
                var envelope = 0.35d + 0.65d * Math.Sin(Math.PI * u);
                var y = baseY
                    + (float)((primary * 0.72d + secondary * 0.28d) * amplitude * envelope);

                var current = new System.Numerics.Vector2(x, y);
                session.DrawLine(previous, current,
                    Color.FromArgb(16, color.R, color.G, color.B),
                    28f - layer * 3f);
                session.DrawLine(previous, current,
                    Color.FromArgb(36, color.R, color.G, color.B),
                    8f - layer * 0.7f);
                session.DrawLine(previous, current,
                    Color.FromArgb(52, color.R, color.G, color.B),
                    1.25f);
                previous = current;
            }
        }
    }

    private static void DrawAuroraRibbons(CanvasDrawingSession session, float width, float height, double time)
    {
        for (var ribbon = 0; ribbon < 3; ribbon++)
        {
            var baseY = height * (0.40f + ribbon * 0.075f);
            var amplitude = height * (0.10f - ribbon * 0.012f);
            var phase = time * (0.32d + ribbon * 0.06d) + ribbon * 2.3d;
            var previous = new System.Numerics.Vector2(0f, baseY);
            const int segments = 144;

            for (var point = 1; point <= segments; point++)
            {
                var u = point / (float)segments;
                var x = u * width;
                var wave = Math.Sin(u * Math.PI * (2.1d + ribbon * 0.3d) + phase);
                var fine = Math.Sin(u * Math.PI * 8d - phase * 0.6d + ribbon);
                var y = baseY + (float)(wave * 0.76d + fine * 0.24d) * amplitude;

                var current = new System.Numerics.Vector2(x, y);
                var color = ColorAt(AuroraPalette, u * 0.75f + ribbon * 0.08f, 160);
                session.DrawLine(previous, current,
                    Color.FromArgb(18, color.R, color.G, color.B), 20f);
                session.DrawLine(previous, current,
                    Color.FromArgb(38, color.R, color.G, color.B), 5f);
                session.DrawLine(previous, current,
                    Color.FromArgb(85, color.R, color.G, color.B), 1.2f);
                previous = current;
            }
        }
    }

    private static void DrawWaveformLayers(
        CanvasDrawingSession session,
        float[] waveform,
        float width,
        float height,
        double time,
        float audioBlend)
    {
        var left = 38f;
        var right = width - 38f;
        var centerY = height * 0.89f;
        var amplitude = height * (0.025f + (0.05f * Math.Clamp(audioBlend, 0f, 1f)));

        for (var layer = 0; layer < 3; layer++)
        {
            var scale = 1f + layer * 0.4f;
            var alpha = (byte)(layer == 0 ? 190 : layer == 1 ? 46 : 20);
            var previous = new System.Numerics.Vector2(left, centerY);

            for (var point = 0; point < waveform.Length; point++)
            {
                var u = point / (float)(waveform.Length - 1);
                var x = left + u * (right - left);
                var sample = Math.Clamp(waveform[point], -1f, 1f);
                var y = centerY - sample * amplitude * scale
                    + (float)Math.Sin(u * Math.PI * 4d + time * 0.3d + layer) * height * 0.004f;
                var current = new System.Numerics.Vector2(x, y);

                if (point > 0)
                {
                    var color = ColorAt(AuroraPalette, u, alpha);
                    session.DrawLine(previous, current,
                        Color.FromArgb((byte)(alpha / 5), color.R, color.G, color.B),
                        layer == 0 ? 8f : 14f);
                    if (layer == 0)
                        session.DrawLine(previous, current, color, 1.35f);
                }

                previous = current;
            }
        }
    }

    private static void DrawNeonOrbit(
        CanvasDrawingSession session,
        float[] bands,
        float width,
        float height,
        double time,
        float audioBlend)
    {
        var center = new System.Numerics.Vector2(width * 0.5f, height * 0.52f);
        var radius = Math.Min(width, height) * 0.205f;
        var pulseFrequency = 0.35d + (0.8d * Math.Clamp(audioBlend, 0f, 1f));
        var pulse = 1f + 0.018f * (float)Math.Sin(time * pulseFrequency);

        session.FillCircle(center, radius * 1.82f, Color.FromArgb(5, 42, 98, 218));
        session.FillCircle(center, radius * 1.28f, Color.FromArgb(8, 94, 61, 202));
        session.DrawEllipse(center, radius * 1.68f, radius * 1.68f,
            Color.FromArgb(25, 85, 124, 247), 1.2f);
        session.DrawEllipse(center, radius * 1.38f, radius * 1.38f,
            Color.FromArgb(28, 72, 193, 245), 1.1f);
        session.DrawEllipse(center, radius * 0.78f, radius * 0.78f,
            Color.FromArgb(37, 147, 109, 255), 1.1f);

        DrawOrbitTrack(session, center, radius * 1.47f, radius * 0.53f, time * 0.12d, OrbitPalette[1]);
        DrawOrbitTrack(session, center, radius * 1.58f, radius * 0.38f, -time * 0.09d, OrbitPalette[3]);

        const int rayCount = 192;
        for (var index = 0; index < rayCount; index++)
        {
            var position = index / (float)rayCount;
            var source = (int)(position * bands.Length) % bands.Length;
            var level = Math.Clamp(bands[source], 0f, 1f);
            var shaped = MathF.Pow(level, 0.72f);
            var angle = position * Math.PI * 2d - Math.PI / 2d + time * 0.018d;
            var inner = radius * 0.90f * pulse;
            var outer = inner + radius * (0.10f + shaped * 0.72f);
            var start = Polar(center, inner, angle);
            var end = Polar(center, outer, angle);
            var color = ColorAt(OrbitPalette, position, (byte)(135 + shaped * 120));

            session.DrawLine(start, end,
                Color.FromArgb(23, color.R, color.G, color.B),
                Math.Max(7f, radius * 0.04f));
            session.DrawLine(start, end, color,
                Math.Max(1.3f, radius * 0.012f));
            if (index % 2 == 0)
            {
                session.FillCircle(end, Math.Max(1.2f, radius * 0.008f),
                    Color.FromArgb(190, 223, 246, 255));
            }
        }

        // A glowing central core with orbital halos.
        session.FillCircle(center, radius * 0.61f, Color.FromArgb(12, 73, 155, 242));
        session.FillCircle(center, radius * 0.42f, Color.FromArgb(18, 104, 110, 240));
        session.DrawEllipse(center, radius * 0.38f, radius * 0.38f,
            Color.FromArgb(80, 100, 196, 255), 1.5f);
        session.FillCircle(center, radius * 0.23f,
            Color.FromArgb(22, 139, 204, 255));
        session.FillCircle(center, radius * 0.14f,
            Color.FromArgb(165, 109, 222, 255));
        session.FillCircle(center, radius * 0.065f,
            Color.FromArgb(255, 232, 249, 255));

        DrawOrbitParticles(session, center, radius, time);
        DrawFloatingParticles(session, width, height, time, 52, OrbitPalette);
    }

    private static void DrawOrbitTrack(
        CanvasDrawingSession session,
        System.Numerics.Vector2 center,
        float radiusX,
        float radiusY,
        double phase,
        Color color)
    {
        const int segments = 160;
        var previous = PolarEllipse(center, radiusX, radiusY, phase);
        for (var index = 1; index <= segments; index++)
        {
            var angle = phase + Math.PI * 2d * index / segments;
            var current = PolarEllipse(center, radiusX, radiusY, angle);
            session.DrawLine(previous, current,
                Color.FromArgb(18, color.R, color.G, color.B), 8f);
            session.DrawLine(previous, current,
                Color.FromArgb(55, color.R, color.G, color.B), 1.1f);
            previous = current;
        }
    }

    private static void DrawOrbitParticles(
        CanvasDrawingSession session,
        System.Numerics.Vector2 center,
        float radius,
        double time)
    {
        for (var index = 0; index < 10; index++)
        {
            var angle = time * (0.11d + index * 0.003d) + index * Math.PI * 0.2d;
            var orbitRadius = radius * (1.12f + (index % 3) * 0.17f);
            var x = center.X + (float)Math.Cos(angle) * orbitRadius;
            var y = center.Y + (float)Math.Sin(angle * 1.23d) * orbitRadius * 0.64f;
            var point = new System.Numerics.Vector2(x, y);
            var color = ColorAt(OrbitPalette, index / 9f, 185);
            session.FillCircle(point, index % 3 == 0 ? 3.1f : 1.8f,
                Color.FromArgb(32, color.R, color.G, color.B));
            session.FillCircle(point, index % 3 == 0 ? 1.5f : 0.9f, color);
        }
    }

    private static void DrawFloatingParticles(
        CanvasDrawingSession session,
        float width,
        float height,
        double time,
        int count,
        Color[] palette)
    {
        for (var index = 0; index < count; index++)
        {
            // Golden-ratio distribution keeps particles evenly spread without random flicker.
            var phase = index * 2.399963229728653d;
            var orbitX = 0.38d + (index % 5) * 0.018d;
            var orbitY = 0.31d + (index % 7) * 0.012d;
            var x = (float)(0.5d + orbitX * Math.Sin(time * (0.041d + (index % 5) * 0.0037d) + phase)) * width;
            var y = (float)(0.5d + orbitY * Math.Sin(time * (0.033d + (index % 7) * 0.0029d) + phase * 1.37d)) * height;
            var twinkleRate = 0.19d + (index % 11) * 0.0137d;
            var twinkle = 0.35d + 0.65d * (0.5d + 0.5d *
                Math.Sin(time * twinkleRate + index * 1.71d +
                         Math.Sin(time * 0.037d + index) * 0.42d));
            var alpha = (byte)(18 + twinkle * 70);
            var color = palette[index % palette.Length];
            var point = new System.Numerics.Vector2(x, y);
            session.FillCircle(point, index % 13 == 0 ? 2.0f : 1.0f,
                Color.FromArgb(alpha, color.R, color.G, color.B));
        }
    }

    private static void DrawStarfield(CanvasDrawingSession session, float width, float height, double time)
    {
        for (var index = 0; index < 110; index++)
        {
            var x = (float)((index * 0.61803398875d) % 1d) * width;
            var y = (float)((index * 0.41421356237d) % 1d) * height;
            var twinkleRate = 0.11d + (index % 19) * 0.0063d;
            var twinkle = 0.25d + 0.75d * (0.5d + 0.5d *
                Math.Sin(time * twinkleRate + index * 2.17d +
                         Math.Sin(time * 0.029d + index * 0.71d) * 0.36d));
            var alpha = (byte)(14 + twinkle * 60);
            var radius = index % 17 == 0 ? 1.65f : 0.75f;
            session.FillCircle(new System.Numerics.Vector2(x, y), radius,
                Color.FromArgb(alpha, 174, 213, 255));
        }
    }

    private static System.Numerics.Vector2 Polar(
        System.Numerics.Vector2 center,
        float radius,
        double angle) =>
        new(center.X + (float)Math.Cos(angle) * radius,
            center.Y + (float)Math.Sin(angle) * radius);

    private static System.Numerics.Vector2 PolarEllipse(
        System.Numerics.Vector2 center,
        float radiusX,
        float radiusY,
        double angle) =>
        new(center.X + (float)Math.Cos(angle) * radiusX,
            center.Y + (float)Math.Sin(angle) * radiusY);

    private static Color ColorAt(Color[] palette, float position, byte alpha)
    {
        position = Math.Clamp(position, 0f, 1f);
        var scaled = position * (palette.Length - 1);
        var index = Math.Min((int)scaled, palette.Length - 2);
        var amount = scaled - index;
        var first = palette[index];
        var second = palette[index + 1];

        return Color.FromArgb(
            alpha,
            (byte)(first.R + (second.R - first.R) * amount),
            (byte)(first.G + (second.G - first.G) * amount),
            (byte)(first.B + (second.B - first.B) * amount));
    }
}
