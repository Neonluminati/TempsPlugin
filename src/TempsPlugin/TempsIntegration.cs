using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Variables;
using MacroDeck.Sdk.Widgets;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using Serilog;

namespace TempsPlugin;

public sealed class TempsIntegration : IPluginIntegration, IWidgetTypeProvider, IUiProvider, IVariableProvider
{
	private const double ScaleLow = 30;
	private const double ScaleHigh = 95;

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
				"CPU, GPU, and SSD temperatures. Stretch it across a row for the full bar."),
			cancellationToken);
		_widgetTypeId = registration.WidgetTypeId;
	}

	public IReadOnlyList<UiSurfaceDeclaration> Surfaces { get; } =
	[
		new() { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared },
		new() { Kind = UiSurfaceKinds.Preview, SessionMode = UiSessionModes.Shared }
	];

	public Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken)
	{
		var surface = request.Surface;
		if (surface.Kind is not (UiSurfaceKinds.Widget or UiSurfaceKinds.Preview))
		{
			return Task.FromResult<IUiSession?>(null);
		}

		if (_widgetTypeId is not null
			&& surface.Attributes[UiWidgetSurfaceAttributes.WidgetType].GetString() != _widgetTypeId)
		{
			return Task.FromResult<IUiSession?>(null);
		}

		var sample = surface.Kind == UiSurfaceKinds.Preview
			&& surface.Attributes.TryGetValue(UiWidgetSurfaceAttributes.Sample, out var sampleFlag)
			&& sampleFlag.ValueKind == System.Text.Json.JsonValueKind.True;

		return Task.FromResult<IUiSession?>(new ViewSession(new UiView(surface, BuildBar(sample))));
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

	private UiResponsive BuildBar(bool sample) => new()
	{
		Key = "temps",
		Fill = true,
		Default = Compact(sample),
		Variants =
		[
			new UiResponsiveVariant
			{
				MinWidth = 3.5,
				Content = WideAll(sample)
			},
			new UiResponsiveVariant
			{
				MinWidth = 1.5,
				Content = WideSummary(sample)
			},
			new UiResponsiveVariant
			{
				MinHeight = 1.5,
				MaxWidth = 1.5,
				Content = Tall(sample)
			}
		]
	};

	private UiStack Compact(bool sample) => new()
	{
		Key = "compact",
		Fill = true,
		Padding = 0.08,
		Justify = UiComponentJustify.SpaceBetween,
		Children =
		[
			new UiTextRun
			{
				Key = "compact-label",
				Text = UiText.From(() => HottestLabel(Current(sample))),
				Size = UiSize.FromBasis(0.12, 0.22),
				Role = UiComponentTextRoles.Secondary,
				MaxLines = 1
			},
			new UiTextRun
			{
				Key = "compact-temp",
				Text = UiText.From(() => Format(Current(sample).Hottest)),
				Size = UiSize.FromBasis(0.28, 0.42),
				Weight = UiComponentTextWeights.Bold
			},
			Bar("compact-bar", () => Current(sample).Hottest)
		]
	};

	private UiStack WideSummary(bool sample) => new()
	{
		Key = "wide",
		Fill = true,
		Padding = UiSize.FromBasis(0.04, 0.1),
		Direction = UiComponentDirections.Horizontal,
		Align = "center",
		Gap = UiSize.FromBasis(0.03, 0.08),
		Children =
		[
			Meter("cpu", "CPU", () => Current(sample).Cpu),
			Meter("gpu", "GPU", () => Current(sample).Gpu),
			Meter("ssd", "SSD", () => Current(sample).Ssd)
		]
	};

	private UiStack WideAll(bool sample) => new()
	{
		Key = "wide-all",
		Fill = true,
		Padding = UiSize.FromBasis(0.04, 0.1),
		Direction = UiComponentDirections.Horizontal,
		Align = "center",
		Gap = UiSize.FromBasis(0.02, 0.06),
		Children =
		[
			Meter("cpu", "CPU", () => Current(sample).Cpu),
			Meter("gpu", "GPU", () => Current(sample).Gpu),
			new UiRepeat<DriveTemp>
			{
				Key = "ssds",
				Items = UiValue.From(() => Current(sample).Ssds),
				KeySelector = drive => drive.Id,
				Template = (drive, key) => Meter(key, drive.Label, () => DriveValue(sample, drive.Id))
			}
		]
	};

	private UiStack Tall(bool sample) => new()
	{
		Key = "tall",
		Fill = true,
		Padding = 0.08,
		Justify = UiComponentJustify.SpaceBetween,
		Gap = UiSize.FromBasis(0.02, 0.06),
		Children =
		[
			Row("cpu", "CPU", () => Current(sample).Cpu),
			Row("gpu", "GPU", () => Current(sample).Gpu),
			new UiRepeat<DriveTemp>
			{
				Key = "ssds",
				Items = UiValue.From(() => Current(sample).Ssds),
				KeySelector = drive => drive.Id,
				Template = (drive, key) => Row(key, drive.Label, () => DriveValue(sample, drive.Id))
			}
		]
	};

	private UiStack Meter(string key, string label, Func<double?> value) => new()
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
				MaxLines = 1
			},
			Bar($"{key}-bar", value)
		]
	};

	private UiStack Row(string key, string label, Func<double?> value) => new()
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
			Bar($"{key}-bar", value),
			new UiTextRun
			{
				Key = $"{key}-temp",
				Text = UiText.From(() => Format(value())),
				Size = UiSize.FromBasis(0.1, 0.5),
				Weight = UiComponentTextWeights.Bold,
				Align = "end",
				MainSize = 0.22
			}
		]
	};

	private static UiRangeBar Bar(string key, Func<double?> value) => new()
	{
		Key = key,
		Fill = true,
		Start = 0,
		End = UiValue.From(() => Fraction(value())),
		StartColor = "#7CDB4A",
		EndColor = "#E85D04",
		Thickness = UiSize.FromBasis(0.045, 0.28)
	};

	private TempSnapshot Current(bool sample) => sample ? TempSnapshot.Sample : _reading.Value;

	private double? DriveValue(bool sample, string id)
		=> Current(sample).Ssds.FirstOrDefault(drive => drive.Id == id)?.Celsius;

	private static string HottestLabel(TempSnapshot reading)
	{
		if (reading.Cpu is double cpu && cpu == reading.Hottest)
		{
			return "CPU";
		}

		if (reading.Gpu is double gpu && gpu == reading.Hottest)
		{
			return "GPU";
		}

		return reading.Ssd is not null ? "SSD" : "TEMP";
	}

	private static string Format(double? value) => value is double reading ? $"{Math.Round(reading):0}°" : "—";

	private static double Fraction(double? value)
		=> value is double reading ? Math.Clamp((reading - ScaleLow) / (ScaleHigh - ScaleLow), 0.04, 1) : 0;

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
