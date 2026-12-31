using MacroDeck.Ui.Dsl;

namespace TempsPlugin;

internal static class ReadingOrder
{
	public static IReadOnlyList<string> Default(TempSnapshot snapshot)
	{
		var order = new List<string>
		{
			"clock",
			"cpuLoad",
			"cpu",
			"gpuLoad",
			"gpu",
			"coolant",
			"ramUsage",
			"ram"
		};
		order.AddRange(snapshot.Rams.Select(module => module.Id));
		order.Add("ssd");
		order.AddRange(snapshot.Ssds.Select(drive => drive.Id));
		return order;
	}

	public static IReadOnlyList<(string Id, string Label)> Choices(TempSnapshot snapshot, WidgetSettings settings)
	{
		var choices = new List<(string Id, string Label)>
		{
			("clock", settings.Name("nameClock", "Clock")),
			("cpuLoad", settings.Name("nameCpuLoad", "CPU Load")),
			("cpu", settings.Name("nameCpuTemp", "CPU Temp")),
			("gpuLoad", settings.Name("nameGpuLoad", "GPU Load")),
			("gpu", settings.Name("nameGpuTemp", "GPU Temp")),
			("coolant", settings.Name("nameCoolant", "Coolant")),
			("ramUsage", settings.Name("nameRamUsage", "RAM Usage")),
			("ram", settings.Name("nameRamTemp", "RAM Temp")),
			("ssd", settings.Name("nameSsdTemp", "SSD Temp"))
		};

		foreach (var module in snapshot.Rams)
		{
			choices.Add((module.Id, settings.Name($"nameModule_{module.Id}", module.Label)));
		}

		foreach (var drive in snapshot.Ssds)
		{
			choices.Add((drive.Id, settings.Name($"nameDrive_{drive.Id}", drive.Label)));
		}

		return choices;
	}

	public static IReadOnlyList<string> Resolve(IReadOnlyList<string> saved, TempSnapshot snapshot)
	{
		var defaults = Default(snapshot);
		if (saved.Count == 0)
		{
			return defaults;
		}

		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var order = new List<string>();
		foreach (var id in saved.Concat(defaults))
		{
			if (seen.Add(id))
			{
				order.Add(id);
			}
		}

		return order;
	}

	public static List<UiElement> Apply(IReadOnlyList<string> order, IReadOnlyDictionary<string, UiElement> items)
	{
		var children = new List<UiElement>();
		var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var id in order)
		{
			if (items.TryGetValue(id, out var item) && used.Add(id))
			{
				children.Add(item);
			}
		}

		foreach (var pair in items)
		{
			if (used.Add(pair.Key))
			{
				children.Add(pair.Value);
			}
		}

		return children;
	}
}
