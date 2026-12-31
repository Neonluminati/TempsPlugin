using System.Text.Json;
using MacroDeck.Ui.Config;

namespace TempsPlugin;

internal sealed class WidgetSettings
{
	public string Title { get; init; } = "Temps";
	public string Subtitle { get; init; } = "";
	public bool ShowSubtitle { get; init; } = true;
	public bool ShowCpu { get; init; } = true;
	public bool ShowGpu { get; init; } = true;
	public bool ShowSsd { get; init; } = true;
	public bool ShowEachSsd { get; init; }
	public double MinValue { get; init; } = 30;
	public double MaxValue { get; init; } = 95;
	public string AccentColor { get; init; } = "#8b5cf6";
	public string BackgroundColor { get; init; } = "transparent";
	public bool ThresholdsEnabled { get; init; }
	public UiThresholds? Thresholds { get; init; }

	public static WidgetSettings Default { get; } = new();

	public static WidgetSettings Read(JsonElement data)
	{
		if (data.ValueKind != JsonValueKind.Object)
		{
			return Default;
		}

		UiThresholds? thresholds = null;
		if (data.TryGetProperty("thresholds", out var raw))
		{
			UiThresholds.TryParse(raw, out thresholds);
		}

		return new WidgetSettings
		{
			Title = ReadString(data, "title") ?? Default.Title,
			Subtitle = ReadString(data, "subtitle") ?? "",
			ShowSubtitle = ReadBool(data, "showSubtitle", true),
			ShowCpu = ReadBool(data, "showCpu", true),
			ShowGpu = ReadBool(data, "showGpu", true),
			ShowSsd = ReadBool(data, "showSsd", true),
			ShowEachSsd = ReadBool(data, "showEachSsd", false),
			MinValue = ReadNumber(data, "minValue", 30),
			MaxValue = ReadNumber(data, "maxValue", 95),
			AccentColor = ReadString(data, "accentColor") ?? Default.AccentColor,
			BackgroundColor = ReadString(data, "backgroundColor") ?? "transparent",
			ThresholdsEnabled = ReadBool(data, "thresholdsEnabled", false),
			Thresholds = thresholds
		};
	}

	public string ColorFor(double? value)
	{
		if (!ThresholdsEnabled || value is not double reading || Thresholds is null)
		{
			return AccentColor;
		}

		string? color = null;
		foreach (var band in Thresholds.Bands)
		{
			if (band.From is null || reading >= band.From)
			{
				color = band.Color;
			}
		}

		return string.IsNullOrWhiteSpace(color) ? AccentColor : color;
	}

	public double Fraction(double? value)
	{
		if (value is not double reading)
		{
			return 0;
		}

		var span = Math.Max(1, MaxValue - MinValue);
		return Math.Clamp((reading - MinValue) / span, 0.04, 1);
	}

	private static string? ReadString(JsonElement data, string key)
		=> data.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
			? value.GetString()
			: null;

	private static bool ReadBool(JsonElement data, string key, bool fallback)
		=> data.TryGetProperty(key, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
			? value.GetBoolean()
			: fallback;

	private static double ReadNumber(JsonElement data, string key, double fallback)
		=> data.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
			? number
			: fallback;
}
