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
		if (snapshot.Ssds.Count == 0 && snapshot.Rams.Count == 0)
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
		var showClock = new UiState<bool>(settings.ShowClock);
		var showCpuLoad = new UiState<bool>(settings.ShowCpuLoad);
		var showGpuLoad = new UiState<bool>(settings.ShowGpuLoad);
		var showRamUsage = new UiState<bool>(settings.ShowRamUsage);
		var showCpu = new UiState<bool>(settings.ShowCpu);
		var showGpu = new UiState<bool>(settings.ShowGpu);
		var showCoolant = new UiState<bool>(settings.ShowCoolant);
		var showRam = new UiState<bool>(settings.ShowRam);
		var showEachRam = new UiState<bool>(settings.ShowEachRam);
		var stackRam = new UiState<bool>(settings.ShowStackedRam);
		var showSsd = new UiState<bool>(settings.ShowSsd);
		var showEachSsd = new UiState<bool>(settings.ShowEachSsd);
		var readingOrder = new UiState<IReadOnlyList<string>>(ReadingOrder.Resolve(settings.ReadingOrder, snapshot));
		var unit = new UiState<string>(settings.Fahrenheit ? "fahrenheit" : "celsius");
		var titleSize = new UiState<double>(settings.TitleSize);
		var titleColor = new UiState<string>(string.IsNullOrWhiteSpace(settings.TitleColor) ? "#d4d4d8" : settings.TitleColor);
		var valueSize = new UiState<double>(settings.ValueSize);
		var valueColor = new UiState<string>(string.IsNullOrWhiteSpace(settings.ValueColor) ? settings.AccentColor : settings.ValueColor);
		var graphColor = new UiState<string>(string.IsNullOrWhiteSpace(settings.GraphColor) ? settings.AccentColor : settings.GraphColor);
		var minValue = new UiState<double>(settings.MinValue);
		var maxValue = new UiState<double>(settings.MaxValue);
		var thresholdsEnabled = new UiState<bool>(settings.ThresholdsEnabled);
		var thresholds = new UiState<UiThresholds>(settings.Thresholds ?? DefaultThresholds());
		var flows = new UiState<JsonElement>(ReadFlows(data));
		var options = SensorOptions(snapshot, settings.Sensor);
		var fields = new List<UiElement>
		{
					new UiChoiceInput
					{
						Key = "sensor",
						Label = "Device",
						Description = "Pick the CPU, GPU, RAM, both RAM slots, or a specific drive. A single cell graphs this device.",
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
					new UiChoiceInput
					{
						Key = "unit",
						Label = "Unit",
						Binding = Bind.To(unit),
						Options = new UiOption[]
						{
							UiOption.Of("celsius", "Celsius"),
							UiOption.Of("fahrenheit", "Fahrenheit")
						}
					},
					new UiStringInput
					{
						Key = "title",
						Label = "Title",
						Description = "Starts as the device name. Type a different name to keep it.",
						Placeholder = "Device name",
						Binding = Bind.To(title)
					},
					new UiNumberInput
					{
						Key = "titleSize",
						Label = "Name size",
						Min = 6,
						Max = 28,
						Step = 1,
						ShowSlider = true,
						Binding = Bind.To(titleSize)
					},
					new UiColorInput { Key = "titleColor", Label = "Name colour", Binding = Bind.To(titleColor) },
					new UiNumberInput
					{
						Key = "valueSize",
						Label = "Number size",
						Min = 12,
						Max = 56,
						Step = 1,
						ShowSlider = true,
						Binding = Bind.To(valueSize)
					},
					new UiColorInput { Key = "valueColor", Label = "Number colour", Binding = Bind.To(valueColor) },
					new UiColorInput { Key = "graphColor", Label = "Graph colour", Binding = Bind.To(graphColor) },
					new UiStringInput { Key = "subtitle", Label = "Subtitle", Binding = Bind.To(subtitle) },
					new UiBooleanInput { Key = "showSubtitle", Label = "Show subtitle", Binding = Bind.To(showSubtitle) },
					new UiBooleanInput { Key = "showCpu", Label = "Show CPU on wide tiles", Binding = Bind.To(showCpu) },
					new UiBooleanInput { Key = "showGpu", Label = "Show GPU on wide tiles", Binding = Bind.To(showGpu) },
					new UiBooleanInput { Key = "showCoolant", Label = "Show coolant temp", Binding = Bind.To(showCoolant) },
					new UiBooleanInput { Key = "showRam", Label = "Show RAM on wide tiles", Binding = Bind.To(showRam) },
					new UiBooleanInput { Key = "showEachRam", Label = "Show each RAM module", Binding = Bind.To(showEachRam) },
					new UiBooleanInput
					{
						Key = "stackRam",
						Label = "Both RAM slots on one tile",
						Description = "Show RAM 1 on top and RAM 2 on the bottom of a single cell.",
						Binding = Bind.To(stackRam)
					},
					new UiBooleanInput { Key = "showSsd", Label = "Show SSD on wide tiles", Binding = Bind.To(showSsd) },
					new UiBooleanInput { Key = "showEachSsd", Label = "Show each SSD", Binding = Bind.To(showEachSsd) },
					new UiBooleanInput { Key = "showClock", Label = "Show clock on the dashboard", Binding = Bind.To(showClock) },
					new UiBooleanInput { Key = "showCpuLoad", Label = "Show CPU load on the dashboard", Binding = Bind.To(showCpuLoad) },
					new UiBooleanInput { Key = "showGpuLoad", Label = "Show GPU load on the dashboard", Binding = Bind.To(showGpuLoad) },
					new UiBooleanInput { Key = "showRamUsage", Label = "Show RAM usage on the dashboard", Binding = Bind.To(showRamUsage) },
					new UiMultiSelectInput
					{
						Key = "readingOrder",
						Label = "Reading order",
						Description = "Drag the readings into the order they should appear on wide tiles and the dashboard. The show switches still choose which ones are visible.",
						Reorderable = true,
						Binding = Bind.To(readingOrder),
						Options = ReadingOrder.Choices(snapshot, settings)
							.Select(choice => UiOption.Of(choice.Id, choice.Label))
							.ToArray()
					},
					NameField("nameCpuLoad", "CPU load name", settings.Name("nameCpuLoad", "CPU Load")),
					NameField("nameCpuTemp", "CPU temp name", settings.Name("nameCpuTemp", "CPU Temp")),
					NameField("nameGpuLoad", "GPU load name", settings.Name("nameGpuLoad", "GPU Load")),
					NameField("nameGpuTemp", "GPU temp name", settings.Name("nameGpuTemp", "GPU Temp")),
					NameField("nameCoolant", "Coolant name", settings.Name("nameCoolant", "Coolant")),
					NameField("nameRamUsage", "RAM usage name", settings.Name("nameRamUsage", "RAM Usage")),
					NameField("nameRamTemp", "RAM temp name", settings.Name("nameRamTemp", "RAM Temp")),
					NameField("nameSsdTemp", "SSD temp name", settings.Name("nameSsdTemp", "SSD Temp"))
		};

		foreach (var module in snapshot.Rams)
		{
			var shown = new UiState<bool>(settings.IsModuleVisible(module.Id));
			fields.Add(new UiBooleanInput
			{
				Key = $"showModule_{module.Id}",
				Label = $"Show {module.ChoiceLabel}",
				Binding = Bind.To(shown)
			});
			fields.Add(NameField($"nameModule_{module.Id}", $"{module.Label} name", settings.Name($"nameModule_{module.Id}", module.Label)));
		}

		foreach (var drive in snapshot.Ssds)
		{
			var shown = new UiState<bool>(settings.IsDriveVisible(drive.Id));
			fields.Add(new UiBooleanInput
			{
				Key = $"showDrive_{drive.Id}",
				Label = $"Show {drive.ChoiceLabel}",
				Binding = Bind.To(shown)
			});
			fields.Add(NameField($"nameDrive_{drive.Id}", $"{drive.Label} name", settings.Name($"nameDrive_{drive.Id}", drive.Label)));
		}

		fields.Add(new UiNumberInput { Key = "minValue", Label = "Minimum", Min = 0, Max = 120, Binding = Bind.To(minValue) });
		fields.Add(new UiNumberInput { Key = "maxValue", Label = "Maximum", Min = 1, Max = 125, Binding = Bind.To(maxValue) });
		fields.Add(new UiBooleanInput { Key = "thresholdsEnabled", Label = "Colour thresholds", Binding = Bind.To(thresholdsEnabled) });
		fields.Add(new UiThresholdsInput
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
		});
		fields.Add(UiWidgetAppearance.Section(
			data,
			UiWidgetAppearanceFields.BackgroundColor
			| UiWidgetAppearanceFields.TransparentBackground
			| UiWidgetAppearanceFields.AccentColor
			| UiWidgetAppearanceFields.Border));

		return new UiWidgetConfiguration
		{
			Key = "root",
			Properties = new UiWidgetProperties
			{
				Key = "properties",
				Children = fields
			},
			Editor = new UiWidgetEditor
			{
				Key = "editor",
				Children = [new UiActionsListEditor { Key = "flows", Binding = Bind.To(flows), CanRun = true }]
			}
		};
	}

	private static UiStringInput NameField(string key, string label, string value)
	{
		var state = new UiState<string>(value);
		return new UiStringInput
		{
			Key = key,
			Label = label,
			Placeholder = value,
			Binding = Bind.To(state)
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
