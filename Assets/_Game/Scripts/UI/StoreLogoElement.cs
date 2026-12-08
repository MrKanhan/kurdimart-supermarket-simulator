using KurdiMart.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// Draws a store logo (badge shape + emblem) with UI Toolkit vector graphics, so it stays sharp at
    /// any size: the profile editor, the HUD, leaderboards and the store sign all use it.
    /// </summary>
    public sealed class StoreLogoElement : VisualElement
    {
        StoreLogo m_Logo;

        public StoreLogo Logo
        {
            get => m_Logo;
            set
            {
                m_Logo = value;
                MarkDirtyRepaint();
            }
        }

        public StoreLogoElement() : this(StoreLogo.Default)
        {
        }

        public StoreLogoElement(StoreLogo logo)
        {
            m_Logo = logo;
            AddToClassList("store-logo");
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext context)
        {
            var rect = contentRect;
            var size = Mathf.Min(rect.width, rect.height);
            if (size < 4f)
                return;
            var origin = new Vector2(rect.x + (rect.width - size) * 0.5f, rect.y + (rect.height - size) * 0.5f);
            var painter = context.painter2D;
            var background = StoreLogo.ColorAt(m_Logo.Background);
            var foreground = StoreLogo.ColorAt(m_Logo.Foreground);
            if (Mathf.Abs(background.r - foreground.r) + Mathf.Abs(background.g - foreground.g) + Mathf.Abs(background.b - foreground.b) < 0.2f)
                foreground = background.grayscale > 0.5f ? new Color(0.1f, 0.1f, 0.1f) : Color.white;

            Vector2 P(float x, float y) => origin + new Vector2(x, y) * size;

            // Badge with a thin light rim.
            painter.fillColor = Color.Lerp(background, Color.white, 0.75f);
            Shape(painter, m_Logo.Shape, P, 0f);
            painter.Fill();
            painter.fillColor = background;
            Shape(painter, m_Logo.Shape, P, 0.045f);
            painter.Fill();

            painter.fillColor = foreground;
            painter.strokeColor = foreground;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            Emblem(painter, m_Logo.Emblem, P, size, background);
        }

        delegate Vector2 Point(float x, float y);

        static void Shape(Painter2D p, int shape, Point P, float inset)
        {
            var i = inset;
            p.BeginPath();
            switch (Mathf.Abs(shape) % StoreLogo.ShapeCount)
            {
                case 0: // circle
                    Circle(p, P(0.5f, 0.5f), Dist(P, 0.48f - i));
                    return;
                case 1: // shield
                    p.MoveTo(P(0.12f + i, 0.08f + i));
                    p.LineTo(P(0.88f - i, 0.08f + i));
                    p.LineTo(P(0.88f - i, 0.5f));
                    p.BezierCurveTo(P(0.88f - i, 0.74f), P(0.7f, 0.88f - i * 0.5f), P(0.5f, 0.96f - i));
                    p.BezierCurveTo(P(0.3f, 0.88f - i * 0.5f), P(0.12f + i, 0.74f), P(0.12f + i, 0.5f));
                    p.ClosePath();
                    return;
                case 2: // rounded square
                {
                    var r = 0.2f;
                    p.MoveTo(P(0.04f + i + r, 0.04f + i));
                    p.LineTo(P(0.96f - i - r, 0.04f + i));
                    p.ArcTo(P(0.96f - i, 0.04f + i), P(0.96f - i, 0.04f + i + r), Dist(P, r));
                    p.LineTo(P(0.96f - i, 0.96f - i - r));
                    p.ArcTo(P(0.96f - i, 0.96f - i), P(0.96f - i - r, 0.96f - i), Dist(P, r));
                    p.LineTo(P(0.04f + i + r, 0.96f - i));
                    p.ArcTo(P(0.04f + i, 0.96f - i), P(0.04f + i, 0.96f - i - r), Dist(P, r));
                    p.LineTo(P(0.04f + i, 0.04f + i + r));
                    p.ArcTo(P(0.04f + i, 0.04f + i), P(0.04f + i + r, 0.04f + i), Dist(P, r));
                    p.ClosePath();
                    return;
                }
                default: // hexagon
                    for (var k = 0; k < 6; k++)
                    {
                        var a = Mathf.Deg2Rad * (60f * k - 90f);
                        var radius = 0.48f - i;
                        var point = P(0.5f + Mathf.Cos(a) * radius, 0.5f + Mathf.Sin(a) * radius);
                        if (k == 0)
                            p.MoveTo(point);
                        else
                            p.LineTo(point);
                    }
                    p.ClosePath();
                    return;
            }
        }

        static float Dist(Point P, float units) => (P(units, 0f) - P(0f, 0f)).magnitude;

        static void Circle(Painter2D p, Vector2 center, float radius)
        {
            p.Arc(center, radius, Angle.Degrees(0f), Angle.Degrees(360f));
            p.ClosePath();
        }

        static void Polygon(Painter2D p, Point P, params float[] xy)
        {
            p.BeginPath();
            p.MoveTo(P(xy[0], xy[1]));
            for (var k = 2; k < xy.Length; k += 2)
                p.LineTo(P(xy[k], xy[k + 1]));
            p.ClosePath();
            p.Fill();
        }

        static void Emblem(Painter2D p, int emblem, Point P, float size, Color background)
        {
            switch (Mathf.Abs(emblem) % StoreLogo.EmblemCount)
            {
                case 0: // shopping cart
                    Polygon(p, P, 0.27f, 0.36f, 0.76f, 0.36f, 0.69f, 0.58f, 0.33f, 0.58f);
                    p.lineWidth = size * 0.045f;
                    p.BeginPath();
                    p.MoveTo(P(0.18f, 0.3f));
                    p.LineTo(P(0.26f, 0.3f));
                    p.LineTo(P(0.34f, 0.66f));
                    p.LineTo(P(0.7f, 0.66f));
                    p.Stroke();
                    p.BeginPath();
                    Circle(p, P(0.38f, 0.74f), size * 0.055f);
                    p.Fill();
                    p.BeginPath();
                    Circle(p, P(0.65f, 0.74f), size * 0.055f);
                    p.Fill();
                    break;
                case 1: // mountains with snow
                    Polygon(p, P, 0.14f, 0.72f, 0.4f, 0.3f, 0.6f, 0.62f, 0.68f, 0.48f, 0.86f, 0.72f);
                    p.fillColor = background;
                    Polygon(p, P, 0.4f, 0.3f, 0.47f, 0.42f, 0.42f, 0.4f, 0.38f, 0.44f, 0.33f, 0.41f);
                    break;
                case 2: // the 21-ray sun
                    p.lineWidth = size * 0.022f;
                    for (var k = 0; k < 21; k++)
                    {
                        var a = Mathf.PI * 2f * k / 21f;
                        p.BeginPath();
                        p.MoveTo(P(0.5f + Mathf.Cos(a) * 0.2f, 0.5f + Mathf.Sin(a) * 0.2f));
                        p.LineTo(P(0.5f + Mathf.Cos(a) * 0.33f, 0.5f + Mathf.Sin(a) * 0.33f));
                        p.Stroke();
                    }
                    p.BeginPath();
                    Circle(p, P(0.5f, 0.5f), size * 0.16f);
                    p.Fill();
                    break;
                case 3: // leaf
                    p.BeginPath();
                    p.MoveTo(P(0.26f, 0.74f));
                    p.BezierCurveTo(P(0.22f, 0.4f), P(0.48f, 0.22f), P(0.78f, 0.24f));
                    p.BezierCurveTo(P(0.78f, 0.56f), P(0.58f, 0.78f), P(0.26f, 0.74f));
                    p.ClosePath();
                    p.Fill();
                    p.strokeColor = background;
                    p.lineWidth = size * 0.025f;
                    p.BeginPath();
                    p.MoveTo(P(0.27f, 0.73f));
                    p.LineTo(P(0.66f, 0.36f));
                    p.Stroke();
                    break;
                case 4: // star
                {
                    var points = new float[20];
                    for (var k = 0; k < 10; k++)
                    {
                        var a = Mathf.Deg2Rad * (-90f + 36f * k);
                        var r = k % 2 == 0 ? 0.33f : 0.14f;
                        points[k * 2] = 0.5f + Mathf.Cos(a) * r;
                        points[k * 2 + 1] = 0.53f + Mathf.Sin(a) * r;
                    }
                    Polygon(p, P, points);
                    break;
                }
                case 5: // wheat
                    p.lineWidth = size * 0.03f;
                    p.BeginPath();
                    p.MoveTo(P(0.5f, 0.82f));
                    p.LineTo(P(0.5f, 0.22f));
                    p.Stroke();
                    for (var k = 0; k < 4; k++)
                    {
                        var y = 0.3f + k * 0.11f;
                        Grain(p, P, 0.42f, y, -1f, size);
                        Grain(p, P, 0.58f, y, 1f, size);
                    }
                    p.BeginPath();
                    Circle(p, P(0.5f, 0.2f), size * 0.04f);
                    p.Fill();
                    break;
                case 6: // shopping bag
                    Polygon(p, P, 0.28f, 0.38f, 0.72f, 0.38f, 0.76f, 0.8f, 0.24f, 0.8f);
                    p.lineWidth = size * 0.04f;
                    p.BeginPath();
                    p.Arc(P(0.5f, 0.38f), size * 0.12f, Angle.Degrees(180f), Angle.Degrees(360f));
                    p.Stroke();
                    break;
                case 7: // crown
                    Polygon(p, P, 0.2f, 0.7f, 0.2f, 0.34f, 0.36f, 0.5f, 0.5f, 0.28f, 0.64f, 0.5f, 0.8f, 0.34f, 0.8f, 0.7f);
                    p.fillColor = background;
                    p.BeginPath();
                    Circle(p, P(0.5f, 0.6f), size * 0.04f);
                    p.Fill();
                    break;
                case 8: // water drop
                    p.BeginPath();
                    p.MoveTo(P(0.5f, 0.18f));
                    p.BezierCurveTo(P(0.62f, 0.38f), P(0.74f, 0.5f), P(0.74f, 0.62f));
                    p.Arc(P(0.5f, 0.62f), size * 0.24f, Angle.Degrees(0f), Angle.Degrees(180f));
                    p.BezierCurveTo(P(0.26f, 0.5f), P(0.38f, 0.38f), P(0.5f, 0.18f));
                    p.ClosePath();
                    p.Fill();
                    break;
                case 9: // heart
                    p.BeginPath();
                    p.MoveTo(P(0.5f, 0.8f));
                    p.BezierCurveTo(P(0.18f, 0.6f), P(0.16f, 0.32f), P(0.34f, 0.28f));
                    p.BezierCurveTo(P(0.44f, 0.26f), P(0.5f, 0.34f), P(0.5f, 0.38f));
                    p.BezierCurveTo(P(0.5f, 0.34f), P(0.56f, 0.26f), P(0.66f, 0.28f));
                    p.BezierCurveTo(P(0.84f, 0.32f), P(0.82f, 0.6f), P(0.5f, 0.8f));
                    p.ClosePath();
                    p.Fill();
                    break;
                case 10: // lightning bolt
                    Polygon(p, P, 0.56f, 0.16f, 0.28f, 0.56f, 0.47f, 0.56f, 0.42f, 0.84f, 0.72f, 0.42f, 0.53f, 0.42f);
                    break;
                default: // pomegranate
                    p.BeginPath();
                    Circle(p, P(0.5f, 0.56f), size * 0.25f);
                    p.Fill();
                    Polygon(p, P, 0.42f, 0.34f, 0.4f, 0.22f, 0.46f, 0.28f, 0.5f, 0.2f, 0.54f, 0.28f, 0.6f, 0.22f, 0.58f, 0.34f);
                    p.fillColor = background;
                    p.BeginPath();
                    Circle(p, P(0.42f, 0.5f), size * 0.03f);
                    p.Fill();
                    break;
            }
        }

        static void Grain(Painter2D p, Point P, float x, float y, float side, float size)
        {
            p.BeginPath();
            p.MoveTo(P(0.5f, y + 0.06f));
            p.BezierCurveTo(P(x, y + 0.06f), P(x + side * -0.02f, y - 0.02f), P(x + side * 0.02f, y - 0.04f));
            p.BezierCurveTo(P(0.5f + side * 0.02f, y - 0.02f), P(0.5f, y + 0.02f), P(0.5f, y + 0.06f));
            p.ClosePath();
            p.Fill();
        }
    }
}
