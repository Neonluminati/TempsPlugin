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
		    "showCpu": { "type": "boolean" },
		    "showGpu": { "type": "boolean" },
		    "showSsd": { "type": "boolean" },
		    "showEachSsd": { "type": "boolean" },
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
		  "showCpu": true,
		  "showGpu": true,
		  "showSsd": true,
		  "showEachSsd": true,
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
	private readonly UiState<IReadOnlyList<double>> _cpuHistory = new([]);
	private readonly UiState<IReadOnlyList<double>> _gpuHistory = new([]);
	private readonly UiState<IReadOnlyList<double>> _ssdHistory = new([]);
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
		VariableDefinition.Eager("temps_ssd", VariableType.Numeric, decimalPlaces: 0, refreshInterval: TimeSpan.FromSeconds(1))
			with { Id = "ssd", DisplayName = "Hottest SSD temperature", Unit = "°C" }
	];

	public Task InitializeAsync(IIntegrationContext context)
	{
		Refresh();
		_loop = Task.Run(() => RefreshLoopAsync(_stop.Token));
		_logger.Information(
			"Reading CPU {Cpu}, GPU {Gpu}, SSD {Ssd} from {DriveCount} drive(s)",
			_reading.Value.Cpu,
			_reading.Value.Gpu,
			_reading.Value.Ssd,
			_reading.Value.Ssds.Count);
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
				"CPU, GPU, and each SSD temperature. Stretch it across a row for the full bar.",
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
			"ssd" => Number(reading.Ssd),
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
		Default = new UiStack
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
				Content = Wide(sample, settings)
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
		var children = new List<UiElement>();
		if (settings.ShowCpu)
		{
			children.Add(Graph("cpu", sample, settings, () => "CPU Temp", () => Current(sample).Cpu, () => History(sample, "cpu")));
		}

		if (settings.ShowGpu)
		{
			children.Add(Graph("gpu", sample, settings, () => "GPU Temp", () => Current(sample).Gpu, () => History(sample, "gpu")));
		}

		if (settings.ShowSsd && settings.ShowEachSsd)
		{
			foreach (var drive in Current(sample).Ssds)
			{
				var id = drive.Id;
				children.Add(Graph(
					id,
					sample,
					settings,
					() => Current(sample).Drive(id)?.Label ?? id,
					() => Current(sample).Drive(id)?.Celsius,
					() => History(sample, id)));
			}
		}
		else if (settings.ShowSsd)
		{
			children.Add(Graph("ssd", sample, settings, () => "SSD Temp", () => Current(sample).Ssd, () => History(sample, "ssd")));
		}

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
				Points = UiValue.From(() => settings.Normalize(history())),
				Color = UiValue.From(() => settings.ColorFor(value())),
				PlotTop = 0.66,
				Thickness = UiSize.Capped(2d / 120d, 2)
			},
			new UiStack
			{
				Key = $"{key}-labels",
				Fill = true,
				Padding = 0.08,
				Justify = UiComponentJustify.Start,
				Gap = UiSize.FromBasis(0.02, 0.06),
				Background = settings.BackgroundColor,
				Children =
				[
					new UiTextRun
					{
						Key = $"{key}-title",
						Text = UiText.From(title),
						Size = UiSize.FromBasis(0.1, 0.18),
						Role = UiComponentTextRoles.Secondary,
						MaxLines = 1
					},
					new UiTextRun
					{
						Key = $"{key}-value",
						Text = UiText.From(() => Format(value())),
						Size = UiSize.FromBasis(0.22, 0.36),
						Weight = UiComponentTextWeights.Bold,
						Color = UiValue.From(() => settings.ColorFor(value())),
						Digits = 3,
						MaxLines = 1
					},
					new UiTextRun
					{
						Key = $"{key}-subtitle",
						Text = settings.ShowSubtitle ? settings.Subtitle : "",
						Size = UiSize.FromBasis(0.08, 0.14),
						Role = UiComponentTextRoles.Secondary,
						MaxLines = 1
					}
				]
			}
		]
	};

	private TempSnapshot Current(bool sample) => sample ? TempSnapshot.Sample : _reading.Value;

	private IReadOnlyList<double> History(bool sample, string sensor)
	{
		if (sample)
		{
			return sensor switch
			{
				"gpu" => [42, 43, 45, 44, 46, 48, 47, 49, 48],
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
			"ssd" => _ssdHistory.Value,
			"cpu" => _cpuHistory.Value,
			_ => _driveHistory.TryGetValue(sensor, out var history) ? history.Value : []
		};
	}

	private static string Format(double? value) => value is double reading ? $"{Math.Round(reading):0}°" : "—";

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
			_reading.Value = reading;
			Push(_cpuHistory, reading.Cpu);
			Push(_gpuHistory, reading.Gpu);
			Push(_ssdHistory, reading.Ssd);
			foreach (var drive in reading.Ssds)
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
