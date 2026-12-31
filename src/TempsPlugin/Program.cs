using MacroDeck.Plugin.Hosting;
using MacroDeck.Plugin.Serilog;
using TempsPlugin;

if (args.Contains("--read"))
{
	CoolantReader.ReadNow();
	var reading = SensorReader.Read();
	Console.WriteLine($"CPU {Format(reading.Cpu)} | GPU {Format(reading.Gpu)} | Coolant {Format(reading.Coolant)} | RAM {Format(reading.Ram)} | SSD {Format(reading.Ssd)}");
	foreach (var module in reading.Rams)
	{
		Console.WriteLine($"  {module.Id} {module.Label} {module.Model} {module.Celsius:0.0}°C");
	}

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
