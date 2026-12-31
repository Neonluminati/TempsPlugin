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
		var settings = WidgetSettings.Read(data);
		var title = new UiState<string>(settings.Title);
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
						Label = "Sensor",
						Binding = Bind.To(sensor),
						Options = new UiOption[]
						{
							UiOption.Of("cpu", "CPU"),
							UiOption.Of("gpu", "GPU"),
							UiOption.Of("ssd", "SSD")
						}
					},
					new UiStringInput { Key = "title", Label = "Title", Binding = Bind.To(title) },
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
