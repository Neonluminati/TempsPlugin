using MacroDeck.Plugin.Hosting;
using MacroDeck.Plugin.Serilog;
using TempsPlugin;

if (args.Contains("--read"))
{
	var reading = SensorReader.Read();
	Console.WriteLine($"CPU {Format(reading.Cpu)} | GPU {Format(reading.Gpu)} | SSD {Format(reading.Ssd)}");
	foreach (var drive in reading.Ssds)
	{
		Console.WriteLine($"  {drive.Id} {drive.ChoiceLabel} {drive.Celsius:0.0}°C");
	}

	return;
}

var plugin = MacroDeckPlugin.CreatePlugin(args)
	.UseMacroDeckLogging()
	.RegisterIntegration<TempsIntegration>()
	.Build();

await plugin.RunAsync();

static string Format(double? value) => value is double reading ? $"{reading:0.0}°C" : "—";
