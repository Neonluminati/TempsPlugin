using System.Globalization;
using System.Text.RegularExpressions;

namespace TempsPlugin;

internal static partial class SensorReader
{
	private const string HwmonRoot = "/sys/class/hwmon";

	public static TempSnapshot Read()
	{
		if (!Directory.Exists(HwmonRoot))
		{
			return TempSnapshot.Empty;
		}

		double? cpu = null;
		double? gpu = null;
		var gpuScore = -1;
		var drives = new List<DriveTemp>();
		var rams = new List<(string Device, string Model, double Celsius)>();

		foreach (var chip in Directory.EnumerateDirectories(HwmonRoot))
		{
			var name = ReadText(Path.Combine(chip, "name"));
			if (string.IsNullOrWhiteSpace(name))
			{
				continue;
			}

			var temps = ReadTemps(chip);
			if (temps.Count == 0)
			{
				continue;
			}

			if (IsCpu(name))
			{
				cpu ??= Pick(temps, "Tctl", "Tdie", "Package id 0", "CPU") ?? temps[0].Value;
				continue;
			}

			if (IsGpu(name))
			{
				var score = GpuScore(name, temps);
				if (score > gpuScore)
				{
					gpuScore = score;
					gpu = Pick(temps, "junction", "edge", "GPU") ?? temps[0].Value;
				}

				continue;
			}

			if (name is "nvme" || name is "drivetemp")
			{
				var drive = ReadDrive(chip, name, temps);
				if (drive is not null)
				{
					drives.Add(drive);
				}

				continue;
			}

			if (IsRam(name))
			{
				rams.Add(ReadRam(chip, temps));
			}
		}

		return new TempSnapshot(cpu, gpu, CoolantReader.Read(), UniqueLabels(drives), LabelRam(rams));
	}

	private static bool IsRam(string name)
		=> name is "spd5118" or "ee1004" or "jc42" || name.StartsWith("jc42", StringComparison.OrdinalIgnoreCase);

	private static bool IsCpu(string name)
		=> name is "k10temp" or "zenpower" or "coretemp" or "cpu_thermal" or "soc_thermal";

	private static bool IsGpu(string name)
		=> name is "amdgpu" or "nouveau" or "nvidia" or "i915" or "xe";

	private static int GpuScore(string name, IReadOnlyList<(string Label, double Value)> temps)
	{
		var score = name is "i915" ? 1 : 2;
		if (temps.Any(temp => temp.Label is "junction" or "mem"))
		{
			score += 2;
		}

		return score;
	}

	private static DriveTemp? ReadDrive(string chip, string kind, IReadOnlyList<(string Label, double Value)> temps)
	{
		if (kind is "drivetemp" && IsRotational(chip))
		{
			return null;
		}

		var celsius = Pick(temps, "Composite") ?? temps[0].Value;
		var device = DeviceName(chip, kind);
		var model = ReadText(Path.Combine(chip, "device", "model"));
		var id = Sanitize(device);
		var label = ShortLabel(model, device);
		return new DriveTemp(id, label, model.Trim(), celsius);
	}

	private static (string Device, string Model, double Celsius) ReadRam(
		string chip,
		IReadOnlyList<(string Label, double Value)> temps)
	{
		var device = Path.GetFileName(ReadLink(Path.Combine(chip, "device")));
		if (string.IsNullOrWhiteSpace(device))
		{
			device = Path.GetFileName(chip);
		}

		return (device, ReadRamModel(chip), temps[0].Value);
	}

	private static string ReadRamModel(string chip)
	{
		try
		{
			var path = Path.Combine(chip, "device", "eeprom");
			if (!File.Exists(path))
			{
				return "";
			}

			var data = File.ReadAllBytes(path);
			if (data.Length > 550 && data[2] == 0x12)
			{
				return Ascii(data, 521, 30);
			}

			if (data.Length > 348)
			{
				return Ascii(data, 329, 20);
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}

		return "";
	}

	private static string Ascii(byte[] data, int start, int length)
	{
		var chars = new char[length];
		var count = 0;
		for (var i = 0; i < length && start + i < data.Length; i++)
		{
			var value = data[start + i];
			if (value is >= 32 and < 127)
			{
				chars[count++] = (char)value;
			}
		}

		return new string(chars, 0, count).Trim();
	}

	private static IReadOnlyList<DriveTemp> LabelRam(List<(string Device, string Model, double Celsius)> rams)
	{
		return rams
			.OrderBy(ram => ram.Device, StringComparer.Ordinal)
			.Select((ram, index) =>
			{
				var id = $"ram{index + 1}";
				var label = $"RAM {index + 1}";
				return new DriveTemp(id, label, ram.Model, ram.Celsius);
			})
			.ToArray();
	}

	private static bool IsRotational(string chip)
	{
		var block = BlockPath(chip);
		if (block is null)
		{
			return false;
		}

		return ReadText(Path.Combine(block, "queue", "rotational")) == "1";
	}

	private static string DeviceName(string chip, string kind)
	{
		if (kind is "nvme")
		{
			var device = Path.GetFileName(ReadLink(Path.Combine(chip, "device")));
			return string.IsNullOrWhiteSpace(device) ? Path.GetFileName(chip) : device;
		}

		var block = BlockPath(chip);
		return block is null ? Path.GetFileName(chip) : Path.GetFileName(block);
	}

	private static string? BlockPath(string chip)
	{
		var blockRoot = Path.Combine(chip, "device", "block");
		if (!Directory.Exists(blockRoot))
		{
			return null;
		}

		return Directory.EnumerateDirectories(blockRoot).FirstOrDefault();
	}

	private static IReadOnlyList<DriveTemp> UniqueLabels(List<DriveTemp> drives)
	{
		var ordered = drives
			.OrderBy(drive => drive.Id, StringComparer.Ordinal)
			.ToList();
		var counts = ordered
			.GroupBy(drive => drive.Label, StringComparer.OrdinalIgnoreCase)
			.ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);

		return ordered
			.Select(drive => counts[drive.Label] > 1 ? drive with { Label = drive.Id } : drive)
			.ToArray();
	}

	private static string ShortLabel(string model, string device)
	{
		var label = model.Trim();
		label = VendorPrefix().Replace(label, "");
		label = SizeSuffix().Replace(label, "");
		label = label.Trim();
		if (label.Length == 0)
		{
			return device;
		}

		return label.Length <= 12 ? label : device;
	}

	private static string Sanitize(string value)
	{
		var cleaned = IdentifierChars().Replace(value, "");
		return cleaned.Length == 0 ? "drive" : cleaned;
	}

	private static double? Pick(IReadOnlyList<(string Label, double Value)> temps, params string[] labels)
	{
		foreach (var label in labels)
		{
			foreach (var temp in temps)
			{
				if (string.Equals(temp.Label, label, StringComparison.OrdinalIgnoreCase))
				{
					return temp.Value;
				}
			}
		}

		return null;
	}

	private static List<(string Label, double Value)> ReadTemps(string chip)
	{
		var temps = new List<(string Label, double Value)>();
		foreach (var input in Directory.EnumerateFiles(chip, "temp*_input"))
		{
			var millidegrees = ReadNumber(input);
			if (millidegrees is null)
			{
				continue;
			}

			var celsius = millidegrees.Value / 1000.0;
			if (celsius is < 1 or > 125)
			{
				continue;
			}

			var labelPath = input.Replace("_input", "_label", StringComparison.Ordinal);
			var label = File.Exists(labelPath) ? ReadText(labelPath) : "";
			temps.Add((label, celsius));
		}

		return temps;
	}

	private static string ReadLink(string path)
	{
		try
		{
			var target = new DirectoryInfo(path).ResolveLinkTarget(returnFinalTarget: true);
			return target?.FullName ?? "";
		}
		catch (IOException)
		{
			return "";
		}
	}

	private static string ReadText(string path)
	{
		try
		{
			return File.Exists(path) ? File.ReadAllText(path).Trim() : "";
		}
		catch (IOException)
		{
			return "";
		}
		catch (UnauthorizedAccessException)
		{
			return "";
		}
	}

	private static double? ReadNumber(string path)
	{
		var text = ReadText(path);
		return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
	}

	[GeneratedRegex(@"^(Samsung SSD|Samsung|WDC|Western Digital|WD|Crucial|Kingston|Seagate|SK hynix|SKhynix)\s+", RegexOptions.IgnoreCase)]
	private static partial Regex VendorPrefix();

	[GeneratedRegex(@"\s+\d+(\.\d+)?\s*(GB|TB)$", RegexOptions.IgnoreCase)]
	private static partial Regex SizeSuffix();

	[GeneratedRegex(@"[^A-Za-z0-9_-]")]
	private static partial Regex IdentifierChars();
}
