using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NotificationHub;

public enum WeatherKind { Sun, Moon, PartlySunny, PartlyMoon, Cloud, Fog, Rain, Snow, Storm }

public sealed record WeatherNow(int Temp, int High, int Low, string Text, WeatherKind Kind);

/// <summary>Current weather for Mamaroneck, NY from Open-Meteo (free, no account).</summary>
public static class WeatherService
{
    private const string Url =
        "https://api.open-meteo.com/v1/forecast?latitude=40.9487&longitude=-73.7326" +
        "&current=temperature_2m,weather_code,is_day" +
        "&daily=temperature_2m_max,temperature_2m_min" +
        "&temperature_unit=fahrenheit&timezone=America%2FNew_York&forecast_days=1";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public static async Task<WeatherNow> GetAsync()
    {
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(Url));
        var current = doc.RootElement.GetProperty("current");
        var daily = doc.RootElement.GetProperty("daily");
        int temp = (int)Math.Round(current.GetProperty("temperature_2m").GetDouble());
        int code = current.GetProperty("weather_code").GetInt32();
        bool day = current.GetProperty("is_day").GetInt32() == 1;
        int high = (int)Math.Round(daily.GetProperty("temperature_2m_max")[0].GetDouble());
        int low = (int)Math.Round(daily.GetProperty("temperature_2m_min")[0].GetDouble());
        var (text, kind) = Describe(code, day);
        return new WeatherNow(temp, high, low, text, kind);
    }

    private static (string, WeatherKind) Describe(int code, bool day) => code switch
    {
        0 => (day ? "Sunny" : "Clear", day ? WeatherKind.Sun : WeatherKind.Moon),
        1 => (day ? "Mostly Sunny" : "Mostly Clear", day ? WeatherKind.Sun : WeatherKind.Moon),
        2 => ("Partly Cloudy", day ? WeatherKind.PartlySunny : WeatherKind.PartlyMoon),
        3 => ("Cloudy", WeatherKind.Cloud),
        45 or 48 => ("Foggy", WeatherKind.Fog),
        >= 51 and <= 57 => ("Drizzle", WeatherKind.Rain),
        >= 61 and <= 67 => ("Rain", WeatherKind.Rain),
        >= 71 and <= 77 => ("Snow", WeatherKind.Snow),
        >= 80 and <= 82 => ("Showers", WeatherKind.Rain),
        85 or 86 => ("Snow Showers", WeatherKind.Snow),
        >= 95 => ("Thunderstorms", WeatherKind.Storm),
        _ => ("—", WeatherKind.Cloud),
    };
}

/// <summary>Draws a simple weather icon on a 64x64 canvas.</summary>
public static class WeatherIcon
{
    private static readonly Brush SunBrush = Frozen("#FFC83D");
    private static readonly Brush CloudBrush = Frozen("#DCDFE6");
    private static readonly Brush RainBrush = Frozen("#5AB0FF");
    private static readonly Brush MoonBrush = Frozen("#F2E6B8");

    public static UIElement Build(WeatherKind kind)
    {
        var c = new Canvas { Width = 64, Height = 64 };
        switch (kind)
        {
            case WeatherKind.Sun: Sun(c, 32, 32, 1.0); break;
            case WeatherKind.Moon: Moon(c, 32, 32, 1.0); break;
            case WeatherKind.PartlySunny: Sun(c, 24, 22, 0.7); Cloud(c, 6, 26); break;
            case WeatherKind.PartlyMoon: Moon(c, 24, 22, 0.7); Cloud(c, 6, 26); break;
            case WeatherKind.Cloud: Cloud(c, 4, 16); break;
            case WeatherKind.Fog:
                for (int i = 0; i < 3; i++) Line(c, 10 + i * 4, 22 + i * 10, 54 - i * 4, 22 + i * 10, CloudBrush, 5);
                break;
            case WeatherKind.Rain:
                Cloud(c, 4, 8);
                for (int i = 0; i < 3; i++) Line(c, 20 + i * 12, 46, 16 + i * 12, 58, RainBrush, 4);
                break;
            case WeatherKind.Snow:
                Cloud(c, 4, 8);
                for (int i = 0; i < 3; i++) Dot(c, 20 + i * 12, 52, 7, Brushes.White);
                break;
            case WeatherKind.Storm:
                Cloud(c, 4, 6);
                var bolt = new Polygon
                {
                    Fill = SunBrush,
                    Points = new PointCollection { new(34, 38), new(24, 52), new(31, 52), new(27, 63), new(40, 47), new(33, 47), new(38, 38) },
                };
                c.Children.Add(bolt);
                break;
        }
        return new Viewbox { Child = c };
    }

    private static void Sun(Canvas c, double cx, double cy, double s)
    {
        double r = 11 * s, r1 = 16 * s, r2 = 23 * s;
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4;
            Line(c, cx + r1 * Math.Cos(a), cy + r1 * Math.Sin(a), cx + r2 * Math.Cos(a), cy + r2 * Math.Sin(a), SunBrush, 4 * s);
        }
        Dot(c, cx, cy, r * 2, SunBrush);
    }

    private static void Moon(Canvas c, double cx, double cy, double s)
    {
        double r = 18 * s;
        var geo = new CombinedGeometry(GeometryCombineMode.Exclude,
            new EllipseGeometry(new Point(cx, cy), r, r),
            new EllipseGeometry(new Point(cx + r * 0.6, cy - r * 0.45), r * 0.85, r * 0.85));
        c.Children.Add(new Path { Fill = MoonBrush, Data = geo });
    }

    private static void Cloud(Canvas c, double x, double y)
    {
        var g = new GeometryGroup { FillRule = FillRule.Nonzero };
        g.Children.Add(new EllipseGeometry(new Point(x + 18, y + 22), 12, 12));
        g.Children.Add(new EllipseGeometry(new Point(x + 32, y + 16), 15, 15));
        g.Children.Add(new EllipseGeometry(new Point(x + 44, y + 24), 11, 11));
        g.Children.Add(new RectangleGeometry(new Rect(x + 8, y + 22, 46, 13), 6, 6));
        c.Children.Add(new Path { Fill = CloudBrush, Data = g });
    }

    private static void Line(Canvas c, double x1, double y1, double x2, double y2, Brush b, double w) =>
        c.Children.Add(new Line
        {
            X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = b, StrokeThickness = w,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        });

    private static void Dot(Canvas c, double cx, double cy, double d, Brush b)
    {
        var e = new Ellipse { Width = d, Height = d, Fill = b };
        Canvas.SetLeft(e, cx - d / 2);
        Canvas.SetTop(e, cy - d / 2);
        c.Children.Add(e);
    }

    private static Brush Frozen(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }
}
