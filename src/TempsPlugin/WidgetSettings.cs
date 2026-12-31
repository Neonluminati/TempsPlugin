using System.Text.Json;
using MacroDeck.Ui.Config;

namespace TempsPlugin;

internal sealed class WidgetSettings
{
	public string Title { get; init; } = "";
	public string Subtitle { get; init; } = "";
	public bool ShowSubtitle { get; init; } = true;
	public string Sensor { get; init; } = "cpu";
	public bool ShowClock { get; init; } = true;
	public bool ShowCpuLoad { get; init; } = true;
	public bool ShowGpuLoad { get; init; } = true;
	public bool ShowRamUsage { get; init; } = true;
	public bool ShowCpu { get; init; } = true;
	public bool ShowGpu { get; init; } = true;
	public bool ShowCoolant { get; init; } = true;
	public bool ShowRam { get; init; } = true;
	public bool ShowEachRam { get; init; } = true;
	public bool StackRam { get; init; }
	public bool ShowSsd { get; init; } = true;
	public bool ShowEachSsd { get; init; } = true;
	public string Unit { get; init; } = "celsius";
	public double TitleSize { get; init; } = 12;
	public string TitleColor { get; init; } = "";
	public double ValueSize { get; init; } = 28;
	public string ValueColor { get; init; } = "";
	public string GraphColor { get; init; } = "";
	public double MinValue { get; init; } = 30;
	public double MaxValue { get; init; } = 95;
	public string AccentColor { get; init; } = "#8b5cf6";
	public string BackgroundColor { get; init; } = "transparent";
	public bool ThresholdsEnabled { get; init; }
	public UiThresholds? Thresholds { get; init; }
	public IReadOnlyDictionary<string, bool> DriveVisible { get; init; } = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
	public IReadOnlyDictionary<string, bool> ModuleVisible { get; init; } = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
	public IReadOnlyDictionary<string, string> Names { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	public IReadOnlyList<string> ReadingOrder { get; init; } = [];

	public bool Fahrenheit => string.Equals(Unit, "fahrenheit", StringComparison.OrdinalIgnoreCase);

	public bool ShowStackedRam
		=> StackRam || string.Equals(Sensor, "ramboth", StringComparison.OrdinalIgnoreCase);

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

		var driveVisible = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
		var moduleVisible = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
		var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var property in data.EnumerateObject())
		{
			if (property.Name.StartsWith("showDrive_", StringComparison.OrdinalIgnoreCase)
				&& property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
			{
				driveVisible[property.Name["showDrive_".Length..]] = property.Value.GetBoolean();
			}
			else if (property.Name.StartsWith("showModule_", StringComparison.OrdinalIgnoreCase)
				&& property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
			{
				moduleVisible[property.Name["showModule_".Length..]] = property.Value.GetBoolean();
			}
			else if (property.Name.StartsWith("name", StringComparison.OrdinalIgnoreCase)
				&& property.Value.ValueKind == JsonValueKind.String
				&& property.Value.GetString() is string name)
			{
				names[property.Name] = name;
			}
		}

		return new WidgetSettings
		{
			Title = ReadString(data, "title") ?? Default.Title,
			Subtitle = ReadString(data, "subtitle") ?? "",
			ShowSubtitle = ReadBool(data, "showSubtitle", true),
			Sensor = ReadString(data, "sensor") ?? Default.Sensor,
			ShowClock = ReadBool(data, "showClock", true),
			ShowCpuLoad = ReadBool(data, "showCpuLoad", true),
			ShowGpuLoad = ReadBool(data, "showGpuLoad", true),
			ShowRamUsage = ReadBool(data, "showRamUsage", true),
			ShowCpu = ReadBool(data, "showCpu", true),
			ShowGpu = ReadBool(data, "showGpu", true),
			ShowCoolant = ReadBool(data, "showCoolant", true),
			ShowRam = ReadBool(data, "showRam", true),
			ShowEachRam = ReadBool(data, "showEachRam", true),
			StackRam = ReadBool(data, "stackRam", false),
			ShowSsd = ReadBool(data, "showSsd", true),
			ShowEachSsd = ReadBool(data, "showEachSsd", true),
			Unit = ReadString(data, "unit") ?? Default.Unit,
			TitleSize = ReadNumber(data, "titleSize", 12),
			TitleColor = ReadString(data, "titleColor") ?? "",
			ValueSize = ReadNumber(data, "valueSize", 28),
			ValueColor = ReadString(data, "valueColor") ?? "",
			GraphColor = ReadString(data, "graphColor") ?? "",
			MinValue = ReadNumber(data, "minValue", 30),
			MaxValue = ReadNumber(data, "maxValue", 95),
			AccentColor = ReadString(data, "accentColor") ?? Default.AccentColor,
			BackgroundColor = ReadString(data, "backgroundColor") ?? "transparent",
			ThresholdsEnabled = ReadBool(data, "thresholdsEnabled", false),
			Thresholds = thresholds,
			DriveVisible = driveVisible,
			ModuleVisible = moduleVisible,
			Names = names,
			ReadingOrder = ReadOrder(data)
		};
	}

	public bool IsDriveVisible(string id)
		=> !DriveVisible.TryGetValue(id, out var shown) || shown;

	public bool IsModuleVisible(string id)
		=> !ModuleVisible.TryGetValue(id, out var shown) || shown;

	public string Name(string key, string fallback)
		=> Names.TryGetValue(key, out var name) && !string.IsNullOrWhiteSpace(name) ? name : fallback;

	public string ColorFor(double? celsius)
	{
		if (ThresholdsEnabled && celsius is double reading && Thresholds is not null)
		{
			string? color = null;
			foreach (var band in Thresholds.Bands)
			{
				if (band.From is null || reading >= band.From)
				{
					color = band.Color;
				}
			}

			if (!string.IsNullOrWhiteSpace(color))
			{
				return color;
			}
		}

		return string.IsNullOrWhiteSpace(ValueColor) ? AccentColor : ValueColor;
	}

	public string GraphColorFor(double? celsius)
	{
		if (ThresholdsEnabled && celsius is double reading && Thresholds is not null)
		{
			string? color = null;
			foreach (var band in Thresholds.Bands)
			{
				if (band.From is null || reading >= band.From)
				{
					color = band.Color;
				}
			}

			if (!string.IsNullOrWhiteSpace(color))
			{
				return color;
			}
		}

		return string.IsNullOrWhiteSpace(GraphColor) ? AccentColor : GraphColor;
	}

	public string NameColor
		=> string.IsNullOrWhiteSpace(TitleColor) ? "" : TitleColor;

	public double? ValueOf(TempSnapshot reading) => reading.ValueOf(Sensor) ?? (Sensor is "cpu" ? reading.Hottest : null);

	public string DisplayTitle(TempSnapshot reading)
		=> SensorCatalog.IsAutoTitle(Title, reading) ? SensorCatalog.TitleFor(Sensor, reading) : Title;

	public double? Display(double? celsius)
		=> celsius is double reading ? (Fahrenheit ? reading * 9d / 5d + 32d : reading) : null;

	public IReadOnlyList<double> Normalize(IReadOnlyList<double> values)
	{
		var points = new double[values.Count];
		for (var i = 0; i < values.Count; i++)
		{
			points[i] = Fraction(values[i]);
		}

		return points;
	}

	public double Fraction(double? celsius)
	{
		if (celsius is not double reading)
		{
			return 0;
		}

		var span = Math.Max(1, MaxValue - MinValue);
		return Math.Clamp((reading - MinValue) / span, 0.04, 1);
	}

	public string Format(double? celsius)
	{
		var value = Display(celsius);
		return value is double reading ? $"{Math.Round(reading):0}°" : "—";
	}

	public IReadOnlyList<double> NormalizeLoad(IReadOnlyList<double> values)
	{
		var points = new double[values.Count];
		for (var i = 0; i < values.Count; i++)
		{
			points[i] = Math.Clamp(values[i] / 100d, 0.04, 1);
		}

		return points;
	}

	public static string FormatLoad(double? value)
		=> value is double reading ? $"{Math.Round(reading):0}%" : "—";

	private static IReadOnlyList<string> ReadOrder(JsonElement data)
	{
		if (!data.TryGetProperty("readingOrder", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return [];
		}

		return value.EnumerateArray()
			.Where(item => item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
			.Select(item => item.GetString()!)
			.ToArray();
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
