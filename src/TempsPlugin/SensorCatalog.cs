namespace TempsPlugin;

internal static class SensorCatalog
{
	public static IReadOnlyList<(string Id, string Choice, string Title)> Options(TempSnapshot snapshot)
	{
		var options = new List<(string Id, string Choice, string Title)>
		{
			("cpu", "CPU", "CPU Temp"),
			("gpu", "GPU", "GPU Temp"),
			("coolant", "Coolant", "Coolant"),
			("ram", "Hottest RAM", "RAM Temp"),
			("ramboth", "Both RAM slots", "RAM"),
			("ssd", "Hottest SSD", "SSD Temp")
		};

		foreach (var module in snapshot.Rams)
		{
			var choice = string.IsNullOrWhiteSpace(module.Model)
				? module.Label
				: $"{module.Label}: {module.Model}";
			options.Add((module.Id, choice, module.Label));
		}

		foreach (var drive in snapshot.Ssds)
		{
			options.Add((drive.Id, drive.ChoiceLabel, drive.Label));
		}

		return options;
	}

	public static string TitleFor(string sensor, TempSnapshot snapshot)
	{
		foreach (var option in Options(snapshot))
		{
			if (string.Equals(option.Id, sensor, StringComparison.OrdinalIgnoreCase))
			{
				return option.Title;
			}
		}

		return string.IsNullOrWhiteSpace(sensor) ? "CPU Temp" : sensor;
	}

	public static bool IsAutoTitle(string? title, TempSnapshot snapshot)
	{
		if (string.IsNullOrWhiteSpace(title))
		{
			return true;
		}

		if (title is "CPU Temp" or "GPU Temp" or "SSD Temp" or "RAM Temp" or "Temps"
			or "CPU" or "GPU" or "SSD" or "RAM" or "Coolant" or "Hottest SSD" or "Hottest RAM" or "Both RAM slots")
		{
			return true;
		}

		foreach (var option in Options(snapshot))
		{
			if (string.Equals(option.Title, title, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(option.Choice, title, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(option.Id, title, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		foreach (var item in TempSnapshot.Sample.Ssds.Concat(TempSnapshot.Sample.Rams))
		{
			if (string.Equals(item.Label, title, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(item.ChoiceLabel, title, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		return false;
	}
}
