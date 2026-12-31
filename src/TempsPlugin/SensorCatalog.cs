namespace TempsPlugin;

internal static class SensorCatalog
{
	public static IReadOnlyList<(string Id, string Choice, string Title)> Options(TempSnapshot snapshot)
	{
		var options = new List<(string Id, string Choice, string Title)>
		{
			("cpu", "CPU", "CPU Temp"),
			("gpu", "GPU", "GPU Temp"),
			("ssd", "Hottest SSD", "SSD Temp")
		};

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

		if (title is "CPU Temp" or "GPU Temp" or "SSD Temp" or "Temps" or "CPU" or "GPU" or "SSD" or "Hottest SSD")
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

		foreach (var drive in TempSnapshot.Sample.Ssds)
		{
			if (string.Equals(drive.Label, title, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(drive.ChoiceLabel, title, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		return false;
	}
}
