using System.Globalization;

namespace TempsPlugin;

internal static class UsageReader
{
	private static long _prevIdle;
	private static long _prevTotal;
	private static bool _haveCpuSample;

	public static UsageSnapshot Read()
	{
		var cpu = ReadCpuLoad();
		var gpu = ReadGpuLoad();
		var (ramPercent, ramUsedGb, ramTotalGb) = ReadRam();
		return new UsageSnapshot(cpu, gpu, ramPercent, ramUsedGb, ramTotalGb, ReadCpuName(), ReadGpuName());
	}

	private static double? ReadCpuLoad()
	{
		try
		{
			var line = File.ReadLines("/proc/stat").FirstOrDefault();
			if (line is null || !line.StartsWith("cpu ", StringComparison.Ordinal))
			{
				return null;
			}

			var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length < 5)
			{
				return null;
			}

			long total = 0;
			for (var i = 1; i < parts.Length; i++)
			{
				if (long.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
				{
					total += value;
				}
			}

			var idle = ParseLong(parts[4]) + (parts.Length > 5 ? ParseLong(parts[5]) : 0);
			if (!_haveCpuSample)
			{
				_prevIdle = idle;
				_prevTotal = total;
				_haveCpuSample = true;
				return null;
			}

			var idleDelta = idle - _prevIdle;
			var totalDelta = total - _prevTotal;
			_prevIdle = idle;
			_prevTotal = total;
			if (totalDelta <= 0)
			{
				return null;
			}

			return Math.Clamp((1d - idleDelta / (double)totalDelta) * 100d, 0, 100);
		}
		catch (IOException)
		{
			return null;
		}
	}

	private static double? ReadGpuLoad()
	{
		try
		{
			double? best = null;
			var bestScore = -1;
			foreach (var card in Directory.EnumerateDirectories("/sys/class/drm", "card*"))
			{
				var name = Path.GetFileName(card);
				if (name.Contains('-', StringComparison.Ordinal))
				{
					continue;
				}

				var busyPath = Path.Combine(card, "device", "gpu_busy_percent");
				if (!File.Exists(busyPath))
				{
					continue;
				}

				if (!double.TryParse(File.ReadAllText(busyPath).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var busy))
				{
					continue;
				}

				var score = File.Exists(Path.Combine(card, "device", "mem_info_vram_total")) ? 2 : 1;
				if (score > bestScore)
				{
					bestScore = score;
					best = Math.Clamp(busy, 0, 100);
				}
			}

			return best;
		}
		catch (IOException)
		{
			return null;
		}
	}

	private static (double? Percent, double? UsedGb, double? TotalGb) ReadRam()
	{
		try
		{
			double? totalKb = null;
			double? availableKb = null;
			foreach (var line in File.ReadLines("/proc/meminfo"))
			{
				if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
				{
					totalKb = ParseMemKb(line);
				}
				else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
				{
					availableKb = ParseMemKb(line);
				}
			}

			if (totalKb is not double total || availableKb is not double available || total <= 0)
			{
				return (null, null, null);
			}

			var usedKb = Math.Max(0, total - available);
			return (usedKb / total * 100d, usedKb / 1024d / 1024d, total / 1024d / 1024d);
		}
		catch (IOException)
		{
			return (null, null, null);
		}
	}

	private static string ReadCpuName()
	{
		try
		{
			foreach (var line in File.ReadLines("/proc/cpuinfo"))
			{
				if (!line.StartsWith("model name", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}

				var name = line.Split(':', 2)[1].Trim();
				name = name.Replace("AMD ", "", StringComparison.OrdinalIgnoreCase)
					.Replace("Intel ", "", StringComparison.OrdinalIgnoreCase)
					.Replace(" 6-Core Processor", "", StringComparison.OrdinalIgnoreCase)
					.Replace(" Processor", "", StringComparison.OrdinalIgnoreCase);
				return string.IsNullOrWhiteSpace(name) ? "CPU" : name;
			}
		}
		catch (IOException)
		{
		}

		return "CPU";
	}

	private static string ReadGpuName()
	{
		try
		{
			foreach (var card in Directory.EnumerateDirectories("/sys/class/drm", "card*"))
			{
				var name = Path.GetFileName(card);
				if (name.Contains('-', StringComparison.Ordinal))
				{
					continue;
				}

				if (!File.Exists(Path.Combine(card, "device", "mem_info_vram_total")))
				{
					continue;
				}

				var product = Path.Combine(card, "device", "product_name");
				if (File.Exists(product))
				{
					var text = File.ReadAllText(product).Trim();
					if (text.Length > 0)
					{
						return text;
					}
				}
			}
		}
		catch (IOException)
		{
		}

		return "GPU";
	}

	private static long ParseLong(string value)
		=> long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0;

	private static double? ParseMemKb(string line)
	{
		var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		return parts.Length >= 2 && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
			? value
			: null;
	}
}
