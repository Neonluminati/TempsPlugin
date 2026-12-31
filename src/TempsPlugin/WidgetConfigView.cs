using System.Text.Json;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Config.Options;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Runtime;

namespace TempsPlugin;

internal static class WidgetConfigView
{
	public static UiElement Build(JsonElement data)
	{
		var snapshot = SensorReader.Read();
		if (snapshot.Ssds.Count == 0)
		{
			snapshot = TempSnapshot.Sample;
		}

		var settings = WidgetSettings.Read(data);
		var titleValue = SensorCatalog.IsAutoTitle(settings.Title, snapshot)
			? SensorCatalog.TitleFor(settings.Sensor, snapshot)
			: settings.Title;
		var title = new UiState<string>(titleValue);
		var subtitle = new UiState<string>(settings.Subtitle);
		var showSubtitle = new UiState<bool>(settings.ShowSubtitle);
		var sensor = new UiState<string>(settings.Sensor);
		var showCpu = new UiState<bool>(settings.ShowCpu);
		var showGpu = new UiState<bool>(settings.ShowGpu);
		var showSsd = new UiState<bool>(settings.ShowSsd);
		var showEachSsd = new UiState<bool>(settings.ShowEachSsd);
		var minValue = new UiState<double>(settings.MinValue);
		var maxValue = new UiState<double>(settings.MaxValue);
		var thresholdsEnabled = new UiState<bool>(settings.ThresholdsEnabled);
		var thresholds = new UiState<UiThresholds>(settings.Thresholds ?? DefaultThresholds());
		var flows = new UiState<JsonElement>(ReadFlows(data));
		var options = SensorOptions(snapshot, settings.Sensor);

		return new UiWidgetConfiguration
		{
			Key = "root",
			Properties = new UiWidgetProperties
			{
				Key = "properties",
				Children =
				[
					new UiChoiceInput
					{
						Key = "sensor",
						Label = "Device",
						Description = "Pick the CPU, GPU, or a specific drive. A single cell graphs this device.",
						Binding = Bind.Custom(
							() => sensor.Value,
							value =>
							{
								var previous = sensor.Value;
								sensor.Value = value;
								if (SensorCatalog.IsAutoTitle(title.Value, snapshot)
									|| string.Equals(title.Value, SensorCatalog.TitleFor(previous, snapshot), StringComparison.OrdinalIgnoreCase))
								{
									title.Value = SensorCatalog.TitleFor(value, snapshot);
								}
							}),
						Options = options
					},
					new UiStringInput
					{
						Key = "title",
						Label = "Title",
						Description = "Starts as the device name. Type a different name to keep it.",
						Placeholder = "Device name",
						Binding = Bind.To(title)
					},
					new UiStringInput { Key = "subtitle", Label = "Subtitle", Binding = Bind.To(subtitle) },
					new UiBooleanInput { Key = "showSubtitle", Label = "Show subtitle", Binding = Bind.To(showSubtitle) },
					new UiBooleanInput { Key = "showCpu", Label = "Show CPU on wide tiles", Binding = Bind.To(showCpu) },
					new UiBooleanInput { Key = "showGpu", Label = "Show GPU on wide tiles", Binding = Bind.To(showGpu) },
					new UiBooleanInput { Key = "showSsd", Label = "Show SSD on wide tiles", Binding = Bind.To(showSsd) },
					new UiBooleanInput { Key = "showEachSsd", Label = "Show each SSD", Binding = Bind.To(showEachSsd) },
					new UiNumberInput { Key = "minValue", Label = "Minimum", Min = 0, Max = 120, Binding = Bind.To(minValue) },
					new UiNumberInput { Key = "maxValue", Label = "Maximum", Min = 1, Max = 125, Binding = Bind.To(maxValue) },
					new UiBooleanInput { Key = "thresholdsEnabled", Label = "Colour thresholds", Binding = Bind.To(thresholdsEnabled) },
					new UiThresholdsInput
					{
						Key = "thresholds",
						Label = "Thresholds",
						Binding = Bind.To(thresholds),
						Min = 0,
						Max = 125,
						Step = 1,
						Unit = "°C",
						DefaultValue = DefaultThresholds(),
						SupportsReset = true
					},
					UiWidgetAppearance.Section(
						data,
						UiWidgetAppearanceFields.BackgroundColor
						| UiWidgetAppearanceFields.TransparentBackground
						| UiWidgetAppearanceFields.AccentColor
						| UiWidgetAppearanceFields.Border)
				]
			},
			Editor = new UiWidgetEditor
			{
				Key = "editor",
				Children = [new UiActionsListEditor { Key = "flows", Binding = Bind.To(flows), CanRun = true }]
			}
		};
	}

	private static UiOption[] SensorOptions(TempSnapshot snapshot, string selected)
	{
		var options = SensorCatalog.Options(snapshot)
			.Select(option => UiOption.Of(option.Id, option.Choice))
			.ToList();
		if (!string.IsNullOrWhiteSpace(selected)
			&& options.All(option => !string.Equals(option.Value, selected, StringComparison.OrdinalIgnoreCase)))
		{
			options.Add(UiOption.Of(selected, selected));
		}

		return [.. options];
	}

	private static UiThresholds DefaultThresholds() => new(
	[
		new UiThresholdBand("ok", "#34c759"),
		new UiThresholdBand("warm", "#ffcc00", 70),
		new UiThresholdBand("hot", "#ff3b30", 85)
	]);

	private static JsonElement ReadFlows(JsonElement data)
	{
		if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("flows", out var flows))
		{
			if (flows.ValueKind == JsonValueKind.Array)
			{
				return flows.Clone();
			}

			if (flows.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(flows.GetString()))
			{
				try
				{
					using var document = JsonDocument.Parse(flows.GetString()!);
					if (document.RootElement.ValueKind == JsonValueKind.Array)
					{
						return document.RootElement.Clone();
					}
				}
				catch (JsonException)
				{
				}
			}
		}

		return JsonSerializer.SerializeToElement(Array.Empty<object>());
	}
}
