using System.Collections.Concurrent;
using System.Text.Json;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Variables;
using MacroDeck.Sdk.Widgets;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.References;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using Serilog;

namespace TempsPlugin;

public sealed class TempsIntegration : IPluginIntegration, IWidgetTypeProvider, IUiProvider, IVariableProvider
{
	private const string Schema = """
		{
		  "type": "object",
		  "properties": {
		    "title": { "type": "string" },
		    "subtitle": { "type": "string" },
		    "showSubtitle": { "type": "boolean" },
		    "sensor": { "type": "string" },
		    "showClock": { "type": "boolean" },
		    "showCpuLoad": { "type": "boolean" },
		    "showGpuLoad": { "type": "boolean" },
		    "showRamUsage": { "type": "boolean" },
		    "showCpu": { "type": "boolean" },
		    "showGpu": { "type": "boolean" },
		    "showCoolant": { "type": "boolean" },
		    "showRam": { "type": "boolean" },
		    "showEachRam": { "type": "boolean" },
		    "stackRam": { "type": "boolean" },
		    "showSsd": { "type": "boolean" },
		    "showEachSsd": { "type": "boolean" },
		    "readingOrder": { "type": "array", "items": { "type": "string" } },
		    "unit": { "type": "string" },
		    "titleSize": { "type": "number" },
		    "titleColor": { "type": "string" },
		    "valueSize": { "type": "number" },
		    "valueColor": { "type": "string" },
		    "graphColor": { "type": "string" },
		    "minValue": { "type": "number" },
		    "maxValue": { "type": "number" },
		    "accentColor": { "type": "string" },
		    "backgroundColor": { "type": "string" },
		    "thresholdsEnabled": { "type": "boolean" },
		    "thresholds": { "type": "object" },
		    "border": { "type": "object" },
		    "label": { "type": "string" },
		    "labelColor": { "type": "string" },
		    "flows": {}
		  }
		}
		""";

	private const string DefaultData = """
		{
		  "title": "",
		  "subtitle": "",
		  "showSubtitle": true,
		  "sensor": "cpu",
		  "showClock": true,
		  "showCpuLoad": true,
		  "showGpuLoad": true,
		  "showRamUsage": true,
		  "showCpu": true,
		  "showGpu": true,
		  "showCoolant": true,
		  "showRam": true,
		  "showEachRam": true,
		  "stackRam": false,
		  "showSsd": true,
		  "showEachSsd": true,
		  "unit": "celsius",
		  "titleSize": 12,
		  "titleColor": "#d4d4d8",
		  "valueSize": 28,
		  "valueColor": "#8b5cf6",
		  "graphColor": "#8b5cf6",
		  "minValue": 30,
		  "maxValue": 95,
		  "accentColor": "#8b5cf6",
		  "backgroundColor": "transparent",
		  "thresholdsEnabled": false,
		  "border": { "style": "off" },
		  "flows": []
		}
		""";

	private readonly ILogger _logger;
	private readonly CancellationTokenSource _stop = new();
	private readonly UiState<TempSnapshot> _reading = new(TempSnapshot.Empty);
	private readonly UiState<UsageSnapshot> _usage = new(UsageSnapshot.Empty);
	private readonly UiState<IReadOnlyList<double>> _cpuHistory = new([]);
	private readonly UiState<IReadOnlyList<double>> _gpuHistory = new([]);
	private readonly UiState<IReadOnlyList<double>> _coolantHistory = new([]);
	private readonly UiState<IReadOnlyList<double>> _ssdHistory = new([]);
	private readonly UiState<IReadOnlyList<double>> _ramHistory = new([]);
	private readonly UiState<IReadOnlyList<double>> _cpuLoadHistory = new([]);
	private readonly UiState<IReadOnlyList<double>> _gpuLoadHistory = new([]);
	private readonly UiState<IReadOnlyList<double>> _ramUsageHistory = new([]);
	private readonly ConcurrentDictionary<string, UiState<IReadOnlyList<double>>> _driveHistory = new(StringComparer.OrdinalIgnoreCase);
	private Task _loop = Task.CompletedTask;
	private string? _widgetTypeId;

	public TempsIntegration(ILogger logger)
	{
		_logger = logger.ForContext<TempsIntegration>();
	}

	public IReadOnlyList<IActionDefinition> Actions { get; } = [];

	public IReadOnlyList<VariableDefinition> Variables { get; } =
	[
		VariableDefinition.Eager("temps_cpu", VariableType.Numeric, decimalPlaces: 0, refreshInterval: TimeSpan.FromSeconds(1))
			with { Id = "cpu", DisplayName = "CPU temperature", Unit = "°C" },
		VariableDefinition.Eager("temps_gpu", VariableType.Numeric, decimalPlaces: 0, refreshInterval: TimeSpan.FromSeconds(1))
			with { Id = "gpu", DisplayName = "GPU temperature", Unit = "°C" },
		VariableDefinition.Eager("temps_coolant", VariableType.Numeric, decimalPlaces: 0, refreshInterval: TimeSpan.FromSeconds(1))
			with { Id = "coolant", DisplayName = "Coolant temperature", Unit = "°C" },
		VariableDefinition.Eager("temps_ssd", VariableType.Numeric, decimalPlaces: 0, refreshInterval: TimeSpan.FromSeconds(1))
			with { Id = "ssd", DisplayName = "Hottest SSD temperature", Unit = "°C" },
		VariableDefinition.Eager("temps_ram", VariableType.Numeric, decimalPlaces: 0, refreshInterval: TimeSpan.FromSeconds(1))
			with { Id = "ram", DisplayName = "Hottest RAM temperature", Unit = "°C" }
	];

	public Task InitializeAsync(IIntegrationContext context)
	{
		Refresh();
		_loop = Task.Run(() => RefreshLoopAsync(_stop.Token));
		_logger.Information(
			"Reading CPU {Cpu}, GPU {Gpu}, RAM {Ram}, SSD {Ssd} from {DriveCount} drive(s) and {RamCount} RAM module(s)",
			_reading.Value.Cpu,
			_reading.Value.Gpu,
			_reading.Value.Ram,
			_reading.Value.Ssd,
			_reading.Value.Ssds.Count,
			_reading.Value.Rams.Count);
		return Task.CompletedTask;
	}

	public async Task ShutdownAsync()
	{
		await _stop.CancelAsync();
		try
		{
			await _loop;
		}
		catch (OperationCanceledException)
		{
		}
	}

	public async Task InitializeAsync(IWidgetTypeProviderContext context, CancellationToken cancellationToken = default)
	{
		var registration = await context.RegisterWidgetTypeAsync(
			new WidgetTypeDescriptor(
				"bar",
				"Computer Temps",
				"CPU, GPU, RAM, and SSD temperatures. Stretch it to two columns and several rows for the full dashboard.",
				DefaultData: DefaultData,
				DataSchema: Schema,
				HasConfiguration: true)
			{
				SupportsFlows = true,
				AppearanceProperties =
				[
					WidgetAppearanceProperty.BackgroundColor,
					WidgetAppearanceProperty.AccentColor
				]
			},
			cancellationToken);
		_widgetTypeId = registration.WidgetTypeId;
	}

	public IReadOnlyList<UiSurfaceDeclaration> Surfaces { get; } =
	[
		new() { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Exclusive },
		new() { Kind = UiSurfaceKinds.Preview, SessionMode = UiSessionModes.Shared },
		new() { Kind = UiSurfaceKinds.Config, SessionMode = UiSessionModes.Exclusive }
	];

	public Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken)
	{
		var surface = request.Surface;
		if (surface.Kind == UiSurfaceKinds.Config)
		{
			if (!IsWidgetConfig(surface))
			{
				return Task.FromResult<IUiSession?>(null);
			}

			var data = surface.Attributes.TryGetValue(UiConfigSurfaceAttributes.WidgetData, out var stored)
				? stored
				: default;
			return Task.FromResult<IUiSession?>(new ViewSession(new UiView(surface, WidgetConfigView.Build(data))));
		}

		if (surface.Kind is not (UiSurfaceKinds.Widget or UiSurfaceKinds.Preview))
		{
			return Task.FromResult<IUiSession?>(null);
		}

		if (_widgetTypeId is not null
			&& surface.Attributes.TryGetValue(UiWidgetSurfaceAttributes.WidgetType, out var type)
			&& type.GetString() != _widgetTypeId)
		{
			return Task.FromResult<IUiSession?>(null);
		}

		var sample = surface.Kind == UiSurfaceKinds.Preview
			&& surface.Attributes.TryGetValue(UiWidgetSurfaceAttributes.Sample, out var sampleFlag)
			&& sampleFlag.ValueKind == JsonValueKind.True;

		var widgetData = surface.Attributes.TryGetValue(UiWidgetSurfaceAttributes.Data, out var widgetStored)
			? widgetStored
			: default;
		var settings = WidgetSettings.Read(widgetData);
		return Task.FromResult<IUiSession?>(new ViewSession(new UiView(surface, BuildBar(sample, settings))));
	}

	public ValueTask<VariableReading> ReadAsync(string localId, CancellationToken cancellationToken = default)
	{
		var reading = _reading.Value;
		return ValueTask.FromResult(localId switch
		{
			"cpu" => Number(reading.Cpu),
			"gpu" => Number(reading.Gpu),
			"coolant" => Number(reading.Coolant),
			"ssd" => Number(reading.Ssd),
			"ram" => Number(reading.Ram),
			_ => VariableReading.Unavailable
		});
	}

	private bool IsWidgetConfig(UiSurface surface)
		=> surface.Attributes.TryGetValue(UiConfigSurfaceAttributes.EntryPoint, out var entry)
			&& entry.GetString() == UiConfigEntryPoints.WidgetConfig
			&& (_widgetTypeId is null
				|| (surface.Attributes.TryGetValue(UiConfigSurfaceAttributes.WidgetType, out var type)
					&& type.GetString() == _widgetTypeId));

	private UiResponsive BuildBar(bool sample, WidgetSettings settings) => new()
	{
		Key = "temps",
		Fill = true,
		Default = settings.ShowStackedRam
			? RamStack(sample, settings)
			: new UiStack
			{
				Key = "compact",
				Background = settings.BackgroundColor,
				Children =
				[
					Graph(
						"compact-graph",
						sample,
						settings,
						() => settings.DisplayTitle(Current(sample)),
						() => settings.ValueOf(Current(sample)),
						() => History(sample, settings.Sensor))
				]
			},
		Variants =
		[
			new UiResponsiveVariant
			{
				MinWidth = 1.5,
				MinHeight = 1.5,
				Content = new UiStack
				{
					Key = "dashboard-root",
					Background = settings.BackgroundColor,
					Children = [Dashboard(sample, settings)]
				}
			},
			new UiResponsiveVariant
			{
				MinWidth = 1.5,
				Content = Wide(sample, settings)
			}
		]
	};

	private UiStack RamStack(bool sample, WidgetSettings settings, string prefix = "")
	{
		var ids = Current(sample).Rams.Select(module => module.Id).ToArray();
		if (ids.Length == 0)
		{
			ids = ["ram1", "ram2"];
		}

		return new UiStack
		{
			Key = $"{prefix}ram-stack",
			Gap = UiSize.FromBasis(0.04, 0.08),
			Background = settings.BackgroundColor,
			Children = ids
				.Select(id => (UiElement)Graph(
					$"{prefix}{id}",
					sample,
					settings,
					() => settings.Name($"nameModule_{id}", Current(sample).Module(id)?.Label ?? (id.StartsWith("ram", StringComparison.OrdinalIgnoreCase) ? $"RAM {id[3..]}" : id)),
					() => Current(sample).Module(id)?.Celsius,
					() => History(sample, id),
					0.62))
				.ToArray()
		};
	}

	private UiGrid Dashboard(bool sample, WidgetSettings settings)
	{
		var items = new Dictionary<string, UiElement>(StringComparer.OrdinalIgnoreCase);
		if (settings.ShowClock)
		{
			items["clock"] = ClockCell(settings);
		}

		if (settings.ShowCpuLoad)
		{
			items["cpuLoad"] = LoadGraph(
				"dash-cpu-load",
				sample,
				settings,
				() => settings.Name("nameCpuLoad", "CPU Load"),
				() => CurrentUsage(sample).CpuName,
				() => CurrentUsage(sample).CpuLoad,
				() => LoadHistory(sample, "cpu"));
		}

		if (settings.ShowCpu)
		{
			items["cpu"] = Graph("dash-cpu-temp", sample, settings, () => settings.Name("nameCpuTemp", "CPU Temp"), () => Current(sample).Cpu, () => History(sample, "cpu"));
		}

		if (settings.ShowGpuLoad)
		{
			items["gpuLoad"] = LoadGraph(
				"dash-gpu-load",
				sample,
				settings,
				() => settings.Name("nameGpuLoad", "GPU Load"),
				() => CurrentUsage(sample).GpuName,
				() => CurrentUsage(sample).GpuLoad,
				() => LoadHistory(sample, "gpu"));
		}

		if (settings.ShowGpu)
		{
			items["gpu"] = Graph("dash-gpu-temp", sample, settings, () => settings.Name("nameGpuTemp", "GPU Temp"), () => Current(sample).Gpu, () => History(sample, "gpu"));
		}

		if (settings.ShowCoolant)
		{
			items["coolant"] = Graph("dash-coolant", sample, settings, () => settings.Name("nameCoolant", "Coolant"), () => Current(sample).Coolant, () => History(sample, "coolant"));
		}

		if (settings.ShowRamUsage)
		{
			items["ramUsage"] = LoadGraph(
				"dash-ram-usage",
				sample,
				settings,
				() => settings.Name("nameRamUsage", "RAM Usage"),
				() => RamUsageSubtitle(CurrentUsage(sample)),
				() => CurrentUsage(sample).RamPercent,
				() => LoadHistory(sample, "ram"));
		}

		if (settings.ShowRam && settings.ShowEachRam)
		{
			foreach (var module in Current(sample).Rams.Where(module => settings.IsModuleVisible(module.Id)))
			{
				var id = module.Id;
				items[id] = Graph(
					$"dash-{id}",
					sample,
					settings,
					() => settings.Name($"nameModule_{id}", Current(sample).Module(id)?.Label ?? id),
					() => Current(sample).Module(id)?.Celsius,
					() => History(sample, id));
			}
		}
		else if (settings.ShowRam)
		{
			items["ram"] = Graph("dash-ram-temp", sample, settings, () => settings.Name("nameRamTemp", "RAM Temp"), () => Current(sample).Ram, () => History(sample, "ram"));
		}

		if (settings.ShowSsd && settings.ShowEachSsd)
		{
			foreach (var drive in Current(sample).Ssds.Where(drive => settings.IsDriveVisible(drive.Id)))
			{
				var id = drive.Id;
				items[id] = Graph(
					$"dash-{id}",
					sample,
					settings,
					() => settings.Name($"nameDrive_{id}", Current(sample).Drive(id)?.Label ?? id),
					() => Current(sample).Drive(id)?.Celsius,
					() => History(sample, id));
			}
		}
		else if (settings.ShowSsd)
		{
			items["ssd"] = Graph("dash-ssd-temp", sample, settings, () => settings.Name("nameSsdTemp", "SSD Temp"), () => Current(sample).Ssd, () => History(sample, "ssd"));
		}

		var children = ReadingOrder.Apply(ReadingOrder.Resolve(settings.ReadingOrder, Current(sample)), items);
		if (children.Count == 0)
		{
			children.Add(Graph("dash-temp", sample, settings, () => settings.DisplayTitle(Current(sample)), () => settings.ValueOf(Current(sample)), () => History(sample, settings.Sensor)));
		}

		return new UiGrid
		{
			Key = "dashboard",
			Fill = true,
			Columns = 2,
			Gap = UiSize.FromBasis(0.06, 0.1),
			Children = children
		};
	}

	private static UiStack ClockCell(WidgetSettings settings) => new()
	{
		Key = "dash-clock",
		ColumnSpan = 2,
		Justify = UiComponentJustify.Center,
		Align = UiComponentAlignments.Center,
		Background = settings.BackgroundColor,
		Children =
		[
			new UiDynamicText
			{
				Key = "dash-clock-time",
				Value = UiTimeReference.Now(),
				Format = UiTimeFormats.Time24Hour,
				Seconds = true,
				Size = UiSize.FromBasis(0.16, 0.28),
				Weight = UiComponentTextWeights.Bold,
				Color = string.IsNullOrWhiteSpace(settings.NameColor) ? "#ffffff" : settings.NameColor,
				Align = UiComponentAlignments.Center,
				RequiredComponentVersion = 2,
				Fallback = new UiDynamicText
				{
					Key = "dash-clock-time-fallback",
					Value = UiTimeReference.Now(),
					Format = UiTimeFormats.Time,
					Seconds = true,
					Size = UiSize.FromBasis(0.16, 0.28),
					Weight = UiComponentTextWeights.Bold,
					Align = UiComponentAlignments.Center
				}
			},
			new UiDynamicText
			{
				Key = "dash-clock-date",
				Value = UiTimeReference.Now(),
				Format = UiTimeFormats.Date,
				Size = UiSize.FromBasis(0.08, 0.14),
				Role = UiComponentTextRoles.Secondary,
				Align = UiComponentAlignments.Center
			}
		]
	};

	private UiLayer LoadGraph(
		string key,
		bool sample,
		WidgetSettings settings,
		Func<string> title,
		Func<string> subtitle,
		Func<double?> value,
		Func<IReadOnlyList<double>> history) => new()
	{
		Key = key,
		Fill = true,
		Children =
		[
			new UiChart
			{
				Key = $"{key}-chart",
				Fill = true,
				Points = UiValue.From(() => settings.NormalizeLoad(history())),
				Color = UiValue.From(() => string.IsNullOrWhiteSpace(settings.GraphColor) ? settings.AccentColor : settings.GraphColor),
				PlotTop = 0.66,
				Thickness = UiSize.Capped(2d / 120d, 2)
			},
			new UiStack
			{
				Key = $"{key}-labels",
				Fill = true,
				Padding = 0.08,
				Justify = UiComponentJustify.Start,
				Align = UiComponentAlignments.Stretch,
				Gap = UiSize.FromBasis(0.02, 0.06),
				Background = settings.BackgroundColor,
				Children =
				[
					NameRun($"{key}-title", UiText.From(title), settings),
					NameRun($"{key}-subtitle", UiText.From(() => settings.ShowSubtitle ? subtitle() : ""), settings, 0.08)
				]
			},
			new UiStack
			{
				Key = $"{key}-reading",
				Fill = true,
				Padding = 0.08,
				Justify = UiComponentJustify.Center,
				Align = UiComponentAlignments.Stretch,
				Children =
				[
					new UiTextRun
					{
						Key = $"{key}-value",
						Text = UiText.From(() => WidgetSettings.FormatLoad(value())),
						Size = UiSize.FromBasis(settings.ValueSize / 100d, Math.Max(settings.ValueSize / 100d, 0.36)),
						Weight = UiComponentTextWeights.Bold,
						Color = UiValue.From(() => string.IsNullOrWhiteSpace(settings.ValueColor) ? settings.AccentColor : settings.ValueColor),
						Align = UiComponentAlignments.Center,
						Digits = 4,
						MaxLines = 1
					}
				]
			}
		]
	};

	private UiStack Wide(bool sample, WidgetSettings settings) => new()
	{
		Key = "wide",
		Direction = UiComponentDirections.Horizontal,
		Gap = UiSize.FromBasis(0.02, 0.06),
		Background = settings.BackgroundColor,
		Children = WideGraphs(sample, settings)
	};

	private UiElement[] WideGraphs(bool sample, WidgetSettings settings)
	{
		var items = new Dictionary<string, UiElement>(StringComparer.OrdinalIgnoreCase);
		if (settings.ShowCpu)
		{
			items["cpu"] = Graph("cpu", sample, settings, () => settings.Name("nameCpuTemp", "CPU Temp"), () => Current(sample).Cpu, () => History(sample, "cpu"));
		}

		if (settings.ShowGpu)
		{
			items["gpu"] = Graph("gpu", sample, settings, () => settings.Name("nameGpuTemp", "GPU Temp"), () => Current(sample).Gpu, () => History(sample, "gpu"));
		}

		if (settings.ShowCoolant)
		{
			items["coolant"] = Graph("coolant", sample, settings, () => settings.Name("nameCoolant", "Coolant"), () => Current(sample).Coolant, () => History(sample, "coolant"));
		}

		if (settings.ShowRam && settings.ShowEachRam)
		{
			foreach (var module in Current(sample).Rams.Where(module => settings.IsModuleVisible(module.Id)))
			{
				var id = module.Id;
				items[id] = Graph(
					id,
					sample,
					settings,
					() => settings.Name($"nameModule_{id}", Current(sample).Module(id)?.Label ?? id),
					() => Current(sample).Module(id)?.Celsius,
					() => History(sample, id));
			}
		}
		else if (settings.ShowRam)
		{
			items["ram"] = Graph("ram", sample, settings, () => settings.Name("nameRamTemp", "RAM Temp"), () => Current(sample).Ram, () => History(sample, "ram"));
		}

		if (settings.ShowSsd && settings.ShowEachSsd)
		{
			foreach (var drive in Current(sample).Ssds.Where(drive => settings.IsDriveVisible(drive.Id)))
			{
				var id = drive.Id;
				items[id] = Graph(
					id,
					sample,
					settings,
					() => settings.Name($"nameDrive_{id}", Current(sample).Drive(id)?.Label ?? id),
					() => Current(sample).Drive(id)?.Celsius,
					() => History(sample, id));
			}
		}
		else if (settings.ShowSsd)
		{
			items["ssd"] = Graph("ssd", sample, settings, () => settings.Name("nameSsdTemp", "SSD Temp"), () => Current(sample).Ssd, () => History(sample, "ssd"));
		}

		var children = ReadingOrder.Apply(ReadingOrder.Resolve(settings.ReadingOrder, Current(sample)), items);
		return children.Count == 0
			? [Graph("temp", sample, settings, () => settings.DisplayTitle(Current(sample)), () => settings.ValueOf(Current(sample)), () => History(sample, settings.Sensor))]
			: [.. children];
	}

	private UiLayer Graph(
		string key,
		bool sample,
		WidgetSettings settings,
		Func<string> title,
		Func<double?> value,
		Func<IReadOnlyList<double>> history,
		double scale = 1) => new()
	{
		Key = key,
		Fill = true,
		Children =
		[
			new UiChart
			{
				Key = $"{key}-chart",
				Fill = true,
				Points = UiValue.From(() => settings.Normalize(history())),
				Color = UiValue.From(() => settings.GraphColorFor(value())),
				PlotTop = 0.66,
				Thickness = UiSize.Capped(2d / 120d, 2)
			},
			new UiStack
			{
				Key = $"{key}-labels",
				Fill = true,
				Padding = 0.08,
				Justify = UiComponentJustify.Start,
				Align = UiComponentAlignments.Stretch,
				Gap = UiSize.FromBasis(0.02, 0.06),
				Background = settings.BackgroundColor,
				Children =
				[
					NameRun($"{key}-title", UiText.From(title), settings, scale: scale),
					NameRun($"{key}-subtitle", settings.ShowSubtitle ? settings.Subtitle : "", settings, 0.08, scale)
				]
			},
			new UiStack
			{
				Key = $"{key}-reading",
				Fill = true,
				Padding = 0.08,
				Justify = UiComponentJustify.Center,
				Align = UiComponentAlignments.Stretch,
				Children =
				[
					new UiTextRun
					{
						Key = $"{key}-value",
						Text = UiText.From(() => settings.Format(value())),
						Size = UiSize.FromBasis(settings.ValueSize / 100d * scale, Math.Max(settings.ValueSize / 100d * scale, 0.36)),
						Weight = UiComponentTextWeights.Bold,
						Color = UiValue.From(() => settings.ColorFor(value())),
						Align = UiComponentAlignments.Center,
						Digits = 4,
						MaxLines = 1
					}
				]
			}
		]
	};

	private static UiTextRun NameRun(string key, UiText text, WidgetSettings settings, double? size = null, double scale = 1)
	{
		var basis = (size ?? settings.TitleSize) / 100d * scale;
		if (string.IsNullOrWhiteSpace(settings.NameColor))
		{
			return new UiTextRun
			{
				Key = key,
				Text = text,
				Size = UiSize.FromBasis(basis, Math.Max(basis, 0.18)),
				Role = UiComponentTextRoles.Secondary,
				Align = UiComponentAlignments.Start,
				MaxLines = 1
			};
		}

		return new UiTextRun
		{
			Key = key,
			Text = text,
			Size = UiSize.FromBasis(basis, Math.Max(basis, 0.18)),
			Color = settings.NameColor,
			Align = UiComponentAlignments.Start,
			MaxLines = 1
		};
	}

	private TempSnapshot Current(bool sample) => sample ? TempSnapshot.Sample : _reading.Value;

	private UsageSnapshot CurrentUsage(bool sample) => sample ? UsageSnapshot.Sample : _usage.Value;

	private IReadOnlyList<double> LoadHistory(bool sample, string sensor)
	{
		if (sample)
		{
			return sensor switch
			{
				"gpu" => [12, 14, 18, 16, 22, 19, 17, 21, 18],
				"ram" => [38, 39, 40, 41, 40, 42, 41, 41, 41],
				_ => [22, 28, 31, 27, 35, 33, 30, 36, 34]
			};
		}

		_ = _usage.Value;
		return sensor switch
		{
			"gpu" => _gpuLoadHistory.Value,
			"ram" => _ramUsageHistory.Value,
			_ => _cpuLoadHistory.Value
		};
	}

	private static string RamUsageSubtitle(UsageSnapshot usage)
		=> usage.RamUsedGb is double used && usage.RamTotalGb is double total
			? $"{used:0.0} / {total:0} GB"
			: "";

	private IReadOnlyList<double> History(bool sample, string sensor)
	{
		if (sample)
		{
			return sensor switch
			{
				"gpu" => [42, 43, 45, 44, 46, 48, 47, 49, 48],
				"coolant" => [33, 34, 34, 35, 36, 35, 36, 36, 36],
				"ram" or "ramboth" or "ram1" => [40, 41, 42, 43, 44, 43, 44, 45, 44],
				"ram2" => [38, 39, 40, 41, 42, 41, 42, 42, 42],
				"ssd" or "nvme0" => [36, 37, 38, 38, 39, 40, 41, 40, 41],
				"nvme1" => [34, 35, 36, 35, 37, 38, 37, 38, 38],
				"sda" => [33, 34, 34, 35, 36, 36, 35, 36, 36],
				"sdb" => [32, 33, 33, 34, 35, 34, 35, 35, 35],
				_ => [52, 54, 55, 57, 56, 58, 60, 59, 62]
			};
		}

		_ = _reading.Value;
		return sensor switch
		{
			"gpu" => _gpuHistory.Value,
			"coolant" => _coolantHistory.Value,
			"ssd" => _ssdHistory.Value,
			"ram" => _ramHistory.Value,
			"cpu" => _cpuHistory.Value,
			_ => _driveHistory.TryGetValue(sensor, out var history) ? history.Value : []
		};
	}

	private static VariableReading Number(double? value)
		=> value is double reading ? VariableReading.Of(Math.Round(reading)) : VariableReading.Unavailable;

	private async Task RefreshLoopAsync(CancellationToken cancellationToken)
	{
		using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
		while (await timer.WaitForNextTickAsync(cancellationToken))
		{
			Refresh();
		}
	}

	private void Refresh()
	{
		try
		{
			var reading = SensorReader.Read();
			var usage = UsageReader.Read();
			_reading.Value = reading;
			_usage.Value = usage;
			Push(_cpuHistory, reading.Cpu);
			Push(_gpuHistory, reading.Gpu);
			Push(_coolantHistory, reading.Coolant);
			Push(_ssdHistory, reading.Ssd);
			Push(_ramHistory, reading.Ram);
			Push(_cpuLoadHistory, usage.CpuLoad);
			Push(_gpuLoadHistory, usage.GpuLoad);
			Push(_ramUsageHistory, usage.RamPercent);
			foreach (var drive in reading.Ssds.Concat(reading.Rams))
			{
				var history = _driveHistory.GetOrAdd(drive.Id, _ => new UiState<IReadOnlyList<double>>([]));
				Push(history, drive.Celsius);
			}
		}
		catch (Exception exception)
		{
			_logger.Warning(exception, "Could not read hardware temperatures");
		}
	}

	private static void Push(UiState<IReadOnlyList<double>> history, double? value)
	{
		if (value is not double reading)
		{
			return;
		}

		history.Value = [.. history.Value.TakeLast(59), reading];
	}
}
