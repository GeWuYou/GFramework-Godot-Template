using Godot;

namespace TemplateGame.Menu;

/// <summary>
///     主菜单环境微粒数据（低开销漂浮尘埃/微光粒子）。
/// </summary>
internal readonly record struct MenuAmbientParticle(
    Vector2 Position,
    Vector2 Velocity,
    Color Color,
    float Radius,
    float Phase);

/// <summary>
///     主菜单封面氛围与可读性遮罩绘制器：提供 5 段 GPU 顶点色平滑左侧 Scrim、底缘暗角、
///     极简右侧取景角标，以及未挂载自定义实景宿主时的默认暗色景深氛围兜底。
/// </summary>
internal static class MainMenuScrimRenderer
{
    private static readonly Color DeepVoidTop = new(0.043f, 0.051f, 0.074f, 1f);
    private static readonly Color DeepVoidBottom = new(0.068f, 0.082f, 0.118f, 1f);
    private static readonly Color ScrimBase = new(0.036f, 0.043f, 0.062f, 1f);
    private static readonly Color VignetteBase = new(0.020f, 0.024f, 0.036f, 1f);
    private static readonly Color AccentSlate = new(0.42f, 0.62f, 0.88f, 1f);
    private static readonly Color SteelHairline = new(0.56f, 0.68f, 0.84f, 1f);

    /// <summary>
    ///     未接入外部实景封面时绘制具有景深与焦点的默认大气暗角背景。
    /// </summary>
    internal static void DrawDefaultAtmosphere(
        CanvasItem canvas,
        Rect2 rect,
        float elapsed,
        Vector2 parallaxOffset)
    {
        if (rect.Size.X <= 1f || rect.Size.Y <= 1f)
        {
            return;
        }

        DrawVerticalBackdropGradient(canvas, rect);
        DrawFocalGlowAndArcs(canvas, rect, elapsed, parallaxOffset);
    }

    /// <summary>
    ///     在实景或默认背景之上绘制无色带 5 段左侧平滑可读性遮罩、底缘暗角与克制右侧取景角标。
    /// </summary>
    internal static void DrawLiveCoverOverlay(
        CanvasItem canvas,
        Rect2 rect,
        float elapsed,
        Vector2 parallaxOffset,
        IReadOnlyList<MenuAmbientParticle> particles)
    {
        if (rect.Size.X <= 1f || rect.Size.Y <= 1f)
        {
            return;
        }

        DrawSmoothLeftScrim(canvas, rect);
        DrawBottomEdgeVignette(canvas, rect);
        DrawRightCornerHairlines(canvas, rect);
        DrawAmbientParticles(canvas, particles, elapsed, parallaxOffset);
    }

    /// <summary>生成确定性的初始漂浮微光粒子集合。</summary>
    internal static List<MenuAmbientParticle> CreateInitialParticles(int count = 28)
    {
        var particles = new List<MenuAmbientParticle>(count);
        var rng = new Random(202604);
        for (var i = 0; i < count; i++)
        {
            var bright = i % 3 == 0;
            var x = bright
                ? 520f + ((float)rng.NextDouble() * 1360f)
                : 60f + ((float)rng.NextDouble() * 1760f);
            var y = (float)rng.NextDouble() * 1080f;
            var vx = bright ? -10f - ((float)rng.NextDouble() * 12f) : -4f + ((float)rng.NextDouble() * 8f);
            var vy = -10f - ((float)rng.NextDouble() * 18f);
            var color = bright
                ? AccentSlate with { A = 0.42f }
                : SteelHairline with { A = 0.28f };
            var radius = 1.2f + ((float)rng.NextDouble() * 1.8f);
            var phase = (float)(rng.NextDouble() * Math.PI * 2.0);
            particles.Add(new MenuAmbientParticle(new Vector2(x, y), new Vector2(vx, vy), color, radius, phase));
        }

        return particles;
    }

    /// <summary>按帧步进漂浮粒子位置并在越界后无缝回绕。</summary>
    internal static void StepParticles(List<MenuAmbientParticle> particles, Rect2 rect, float elapsed, float dt)
    {
        for (var i = 0; i < particles.Count; i++)
        {
            var p = particles[i];
            var sway = MathF.Sin((elapsed * 1.3f) + p.Phase) * 7f * dt;
            var next = p.Position + (p.Velocity * dt) + new Vector2(sway, 0f);
            if (next.Y < -12f)
            {
                next.Y = rect.Size.Y + 12f;
            }

            if (next.X < -12f)
            {
                next.X = rect.Size.X + 12f;
            }
            else if (next.X > rect.Size.X + 12f)
            {
                next.X = -12f;
            }

            particles[i] = p with { Position = next };
        }
    }

    private static void DrawVerticalBackdropGradient(CanvasItem canvas, Rect2 rect)
    {
        Vector2[] quad =
        [
            new(0f, 0f),
            new(rect.Size.X, 0f),
            new(rect.Size.X, rect.Size.Y),
            new(0f, rect.Size.Y)
        ];
        Color[] colors = [DeepVoidTop, DeepVoidTop, DeepVoidBottom, DeepVoidBottom];
        canvas.DrawPolygon(quad, colors);
    }

    private static void DrawFocalGlowAndArcs(
        CanvasItem canvas,
        Rect2 rect,
        float elapsed,
        Vector2 parallaxOffset)
    {
        var focal = new Vector2(rect.Size.X * 0.68f, rect.Size.Y * 0.50f) + parallaxOffset;
        var minDim = MathF.Min(rect.Size.X, rect.Size.Y);
        canvas.DrawCircle(focal, minDim * 0.46f, AccentSlate with { A = 0.055f });
        canvas.DrawCircle(focal, minDim * 0.28f, AccentSlate with { A = 0.070f });
        canvas.DrawCircle(focal, minDim * 0.14f, AccentSlate with { A = 0.085f });

        var rot = elapsed * 0.04f;
        var outerR = minDim * 0.42f;
        var innerR = minDim * 0.31f;
        var outerCol = SteelHairline with { A = 0.16f };
        var innerCol = AccentSlate with { A = 0.24f };
        for (var i = 0; i < 3; i++)
        {
            var a0 = rot + (i * (MathF.Tau / 3f));
            canvas.DrawArc(focal, outerR, a0, a0 + 0.78f, 36, outerCol, 1.2f, antialiased: true);
            canvas.DrawArc(focal, innerR, -a0 + 0.30f, -a0 + 0.92f, 28, innerCol, 1.2f, antialiased: true);
        }
    }

    private static void DrawSmoothLeftScrim(CanvasItem canvas, Rect2 rect)
    {
        var h = rect.Size.Y;
        var span = MathF.Min(rect.Size.X * 0.60f, MathF.Max(520f, rect.Size.X * 0.48f));
        ReadOnlySpan<(float Ratio, float Alpha)> stops =
        [
            (0.00f, 0.94f),
            (0.38f, 0.85f),
            (0.60f, 0.52f),
            (0.80f, 0.18f),
            (1.00f, 0.00f)
        ];

        for (var i = 0; i < stops.Length - 1; i++)
        {
            var x0 = span * stops[i].Ratio;
            var x1 = span * stops[i + 1].Ratio;
            var c0 = ScrimBase with { A = stops[i].Alpha };
            var c1 = ScrimBase with { A = stops[i + 1].Alpha };
            Vector2[] quad = [new(x0, 0f), new(x1, 0f), new(x1, h), new(x0, h)];
            Color[] colors = [c0, c1, c1, c0];
            canvas.DrawPolygon(quad, colors);
        }
    }

    private static void DrawBottomEdgeVignette(CanvasItem canvas, Rect2 rect)
    {
        var topY = MathF.Max(0f, rect.Size.Y - 84f);
        var clear = VignetteBase with { A = 0f };
        var edge = VignetteBase with { A = 0.56f };
        Vector2[] quad = [new(0f, topY), new(rect.Size.X, topY), new(rect.Size.X, rect.Size.Y), new(0f, rect.Size.Y)];
        Color[] colors = [clear, clear, edge, edge];
        canvas.DrawPolygon(quad, colors);
    }

    private static void DrawRightCornerHairlines(CanvasItem canvas, Rect2 rect)
    {
        var accent = SteelHairline with { A = 0.26f };
        const float pad = 22f;
        const float topSafeY = 24f;
        const float bottomSafeInset = 46f;
        const float arm = 20f;
        var right = rect.Size.X - pad;
        var bottom = rect.Size.Y - bottomSafeInset;
        if (right <= arm + 16f || bottom - topSafeY < arm * 2.5f)
        {
            return;
        }

        canvas.DrawLine(new Vector2(right - arm, topSafeY), new Vector2(right, topSafeY), accent, 1.2f, antialiased: true);
        canvas.DrawLine(new Vector2(right, topSafeY), new Vector2(right, topSafeY + arm), accent, 1.2f, antialiased: true);
        canvas.DrawLine(new Vector2(right - arm, bottom), new Vector2(right, bottom), accent, 1.2f, antialiased: true);
        canvas.DrawLine(new Vector2(right, bottom - arm), new Vector2(right, bottom), accent, 1.2f, antialiased: true);
    }

    private static void DrawAmbientParticles(
        CanvasItem canvas,
        IReadOnlyList<MenuAmbientParticle> particles,
        float elapsed,
        Vector2 parallaxOffset)
    {
        var offset = parallaxOffset * 0.35f;
        for (var i = 0; i < particles.Count; i++)
        {
            var p = particles[i];
            var flicker = 0.55f + (0.45f * MathF.Sin((elapsed * 3.1f) + p.Phase));
            var col = p.Color with { A = p.Color.A * flicker };
            var pos = p.Position + offset;
            canvas.DrawCircle(pos, p.Radius * 2.1f, col with { A = col.A * 0.24f });
            canvas.DrawCircle(pos, p.Radius, col);
        }
    }
}
