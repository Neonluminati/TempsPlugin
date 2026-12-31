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
		  "title": "Temps",
		  "subtitle": "",
		  "showSubtitle": true,
		  "showCpu": true,
		  "showGpu": true,
		  "showSsd": true,
		  "showEachSsd": false,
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
				"CPU, GPU, and SSD temperatures. Stretch it across a row for the full bar.",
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
		Default = Compact(sample, settings),
		Variants =
		[
			new UiResponsiveVariant
			{
				MinWidth = 3.5,
				Content = WideAll(sample, settings)
			},
			new UiResponsiveVariant
			{
				MinWidth = 1.5,
				Content = WideSummary(sample, settings)
			},
			new UiResponsiveVariant
			{
				MinHeight = 1.5,
				MaxWidth = 1.5,
				Content = Tall(sample, settings)
			}
		]
	};

	private UiStack Compact(bool sample, WidgetSettings settings) => new()
	{
		Key = "compact",
		Padding = 0.08,
		Justify = UiComponentJustify.SpaceBetween,
		Background = settings.BackgroundColor,
		Children =
		[
			new UiTextRun
			{
				Key = "compact-label",
				Text = UiText.From(() => string.IsNullOrWhiteSpace(settings.Title) ? HottestLabel(Current(sample), settings) : settings.Title),
				Size = UiSize.FromBasis(0.12, 0.22),
				Role = UiComponentTextRoles.Secondary,
				MaxLines = 1
			},
			new UiTextRun
			{
				Key = "compact-temp",
				Text = UiText.From(() => Format(PrimaryValue(Current(sample), settings))),
				Size = UiSize.FromBasis(0.28, 0.42),
				Weight = UiComponentTextWeights.Bold,
				Color = UiValue.From(() => settings.ColorFor(PrimaryValue(Current(sample), settings)))
			},
			Subtitle(settings),
			Bar("compact-bar", () => PrimaryValue(Current(sample), settings), settings)
		]
	};

	private UiStack WideSummary(bool sample, WidgetSettings settings) => new()
	{
		Key = "wide",
		Padding = UiSize.FromBasis(0.04, 0.1),
		Direction = UiComponentDirections.Horizontal,
		Align = "center",
		Gap = UiSize.FromBasis(0.03, 0.08),
		Background = settings.BackgroundColor,
		Children = VisibleMeters(sample, settings, eachSsd: false)
	};

	private UiStack WideAll(bool sample, WidgetSettings settings) => new()
	{
		Key = "wide-all",
		Padding = UiSize.FromBasis(0.04, 0.1),
		Direction = UiComponentDirections.Horizontal,
		Align = "center",
		Gap = UiSize.FromBasis(0.02, 0.06),
		Background = settings.BackgroundColor,
		Children = VisibleMeters(sample, settings, settings.ShowEachSsd)
	};

	private UiStack Tall(bool sample, WidgetSettings settings) => new()
	{
		Key = "tall",
		Padding = 0.08,
		Justify = UiComponentJustify.SpaceBetween,
		Gap = UiSize.FromBasis(0.02, 0.06),
		Background = settings.BackgroundColor,
		Children = VisibleRows(sample, settings)
	};

	private UiElement[] VisibleMeters(bool sample, WidgetSettings settings, bool eachSsd)
	{
		var children = new List<UiElement>();
		if (settings.ShowCpu)
		{
			children.Add(Meter("cpu", "CPU", () => Current(sample).Cpu, settings));
		}

		if (settings.ShowGpu)
		{
			children.Add(Meter("gpu", "GPU", () => Current(sample).Gpu, settings));
		}

		if (settings.ShowSsd && eachSsd)
		{
			children.Add(new UiRepeat<DriveTemp>
			{
				Key = "ssds",
				Items = UiValue.From(() => Current(sample).Ssds),
				KeySelector = drive => drive.Id,
				Template = (drive, key) => Meter(key, drive.Label, () => DriveValue(sample, drive.Id), settings)
			});
		}
		else if (settings.ShowSsd)
		{
			children.Add(Meter("ssd", "SSD", () => Current(sample).Ssd, settings));
		}

		return children.Count == 0
			? [Meter("temp", settings.Title, () => Current(sample).Hottest, settings)]
			: [.. children];
	}

	private UiElement[] VisibleRows(bool sample, WidgetSettings settings)
	{
		var children = new List<UiElement>();
		if (!string.IsNullOrWhiteSpace(settings.Title))
		{
			children.Add(new UiTextRun
			{
				Key = "tall-title",
				Text = settings.Title,
				Size = UiSize.FromBasis(0.1, 0.18),
				Weight = UiComponentTextWeights.Bold,
				MaxLines = 1
			});
		}

		if (settings.ShowCpu)
		{
			children.Add(Row("cpu", "CPU", () => Current(sample).Cpu, settings));
		}

		if (settings.ShowGpu)
		{
			children.Add(Row("gpu", "GPU", () => Current(sample).Gpu, settings));
		}

		if (settings.ShowSsd && settings.ShowEachSsd)
		{
			children.Add(new UiRepeat<DriveTemp>
			{
				Key = "ssds",
				Items = UiValue.From(() => Current(sample).Ssds),
				KeySelector = drive => drive.Id,
				Template = (drive, key) => Row(key, drive.Label, () => DriveValue(sample, drive.Id), settings)
			});
		}
		else if (settings.ShowSsd)
		{
			children.Add(Row("ssd", "SSD", () => Current(sample).Ssd, settings));
		}

		if (settings.ShowSubtitle && !string.IsNullOrWhiteSpace(settings.Subtitle))
		{
			children.Add(Subtitle(settings));
		}

		return [.. children];
	}

	private UiStack Meter(string key, string label, Func<double?> value, WidgetSettings settings) => new()
	{
		Key = key,
		Fill = true,
		Justify = UiComponentJustify.SpaceBetween,
		Gap = UiSize.FromBasis(0.02, 0.08),
		Children =
		[
			new UiTextRun
			{
				Key = $"{key}-label",
				Text = label,
				Size = UiSize.FromBasis(0.08, 0.24),
				Role = UiComponentTextRoles.Secondary,
				MaxLines = 1
			},
			new UiTextRun
			{
				Key = $"{key}-temp",
				Text = UiText.From(() => Format(value())),
				Size = UiSize.FromBasis(0.16, 0.38),
				Weight = UiComponentTextWeights.Bold,
				Color = UiValue.From(() => settings.ColorFor(value())),
				MaxLines = 1
			},
			Bar($"{key}-bar", value, settings)
		]
	};

	private UiStack Row(string key, string label, Func<double?> value, WidgetSettings settings) => new()
	{
		Key = $"{key}-row",
		Fill = true,
		Direction = UiComponentDirections.Horizontal,
		Align = "center",
		Gap = UiSize.FromBasis(0.03, 0.08),
		Children =
		[
			new UiTextRun
			{
				Key = $"{key}-label",
				Text = label,
				Size = UiSize.FromBasis(0.1, 0.5),
				Weight = UiComponentTextWeights.Bold,
				MainSize = 0.28,
				MaxLines = 1
			},
			Bar($"{key}-bar", value, settings),
			new UiTextRun
			{
				Key = $"{key}-temp",
				Text = UiText.From(() => Format(value())),
				Size = UiSize.FromBasis(0.1, 0.5),
				Weight = UiComponentTextWeights.Bold,
				Color = UiValue.From(() => settings.ColorFor(value())),
				Align = "end",
				MainSize = 0.22
			}
		]
	};

	private static UiTextRun Subtitle(WidgetSettings settings) => new()
	{
		Key = "subtitle",
		Text = settings.ShowSubtitle ? settings.Subtitle : "",
		Size = UiSize.FromBasis(0.08, 0.16),
		Role = UiComponentTextRoles.Secondary,
		MaxLines = 1
	};

	private static UiRangeBar Bar(string key, Func<double?> value, WidgetSettings settings) => new()
	{
		Key = key,
		Fill = true,
		Start = 0,
		End = UiValue.From(() => settings.Fraction(value())),
		StartColor = settings.AccentColor,
		EndColor = UiValue.From(() => settings.ColorFor(value())),
		Thickness = UiSize.FromBasis(0.045, 0.28)
	};

	private TempSnapshot Current(bool sample) => sample ? TempSnapshot.Sample : _reading.Value;

	private double? DriveValue(bool sample, string id)
		=> Current(sample).Ssds.FirstOrDefault(drive => drive.Id == id)?.Celsius;

	private static double? PrimaryValue(TempSnapshot reading, WidgetSettings settings)
	{
		if (settings.ShowCpu && reading.Cpu is not null)
		{
			return reading.Cpu;
		}

		if (settings.ShowGpu && reading.Gpu is not null)
		{
			return reading.Gpu;
		}

		if (settings.ShowSsd && reading.Ssd is not null)
		{
			return reading.Ssd;
		}

		return reading.Hottest;
	}

	private static string HottestLabel(TempSnapshot reading, WidgetSettings settings)
	{
		if (settings.ShowCpu && reading.Cpu is not null)
		{
			return "CPU";
		}

		if (settings.ShowGpu && reading.Gpu is not null)
		{
			return "GPU";
		}

		return settings.ShowSsd && reading.Ssd is not null ? "SSD" : "TEMP";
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
			_reading.Value = SensorReader.Read();
		}
		catch (Exception exception)
		{
			_logger.Warning(exception, "Could not read hardware temperatures");
		}
	}
}
