using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace TempsPlugin;

internal static class CoolantReader
{
	private static readonly HashSet<string> CommanderIds = new(StringComparer.OrdinalIgnoreCase)
	{
		"00000C1C",
		"00000C2A",
		"00000C32"
	};

	private static double? _last;
	private static int _refreshing;
	private static DateTime _lastRead = DateTime.MinValue;

	public static double? Read()
	{
		if (DateTime.UtcNow - _lastRead >= TimeSpan.FromSeconds(3)
			&& Interlocked.Exchange(ref _refreshing, 1) == 0)
		{
			_ = Task.Run(Refresh);
		}

		return _last ?? ReadHwmon();
	}

	public static double? ReadNow()
	{
		Refresh();
		return _last;
	}

	private static void Refresh()
	{
		try
		{
			_lastRead = DateTime.UtcNow;
			_last = ReadHwmon()
				?? ReadCommanderApp()
				?? ReadLiquidctl()
				?? ReadCommanderDevice()
				?? _last;
		}
		finally
		{
			Interlocked.Exchange(ref _refreshing, 0);
		}
	}

	private static double? ReadHwmon()
	{
		const string root = "/sys/class/hwmon";
		if (!Directory.Exists(root))
		{
			return null;
		}

		foreach (var chip in Directory.EnumerateDirectories(root))
		{
			var chipName = ReadText(Path.Combine(chip, "name"));
			var coolerChip = IsCoolerChip(chipName);
			foreach (var input in Directory.EnumerateFiles(chip, "temp*_input"))
			{
				var label = ReadText(input.Replace("_input", "_label", StringComparison.Ordinal));
				if (!IsCoolantLabel(label) && !(coolerChip && string.IsNullOrWhiteSpace(label)))
				{
					continue;
				}

				var celsius = Millidegrees(input);
				if (celsius is not null)
				{
					return celsius;
				}
			}
		}

		return null;
	}

	private static bool IsCoolerChip(string name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return false;
		}

		return name.Contains("kraken", StringComparison.OrdinalIgnoreCase)
			|| name.Contains("corsair", StringComparison.OrdinalIgnoreCase)
			|| name.Contains("aquacomputer", StringComparison.OrdinalIgnoreCase)
			|| name.Contains("asetek", StringComparison.OrdinalIgnoreCase)
			|| name.Contains("nzxt", StringComparison.OrdinalIgnoreCase)
			|| name.Contains("liquidctl", StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsCoolantLabel(string label)
		=> label.Contains("coolant", StringComparison.OrdinalIgnoreCase)
			|| label.Contains("water", StringComparison.OrdinalIgnoreCase)
			|| label.Contains("liquid", StringComparison.OrdinalIgnoreCase);

	private static double? Millidegrees(string path)
	{
		var millidegrees = ReadNumber(path);
		if (millidegrees is null)
		{
			return null;
		}

		var celsius = millidegrees.Value / 1000.0;
		return celsius is >= 1 and <= 125 ? celsius : null;
	}

	private static double? ReadCommanderApp()
	{
		var json = HttpGet(27111, "/sensors");
		if (json is null)
		{
			return null;
		}

		try
		{
			using var document = JsonDocument.Parse(json);
			if (!document.RootElement.TryGetProperty("commander", out var commander)
				|| !commander.TryGetProperty("temps", out var temps)
				|| temps.ValueKind != JsonValueKind.Array
				|| temps.GetArrayLength() == 0
				|| temps[0].ValueKind != JsonValueKind.Number)
			{
				return null;
			}

			var celsius = temps[0].GetDouble();
			return celsius is >= 1 and <= 125 ? celsius : null;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static double? ReadLiquidctl()
	{
		var liquidctl = FindLiquidctl();
		if (liquidctl is null)
		{
			return null;
		}

		try
		{
			using var process = new Process
			{
				StartInfo = new ProcessStartInfo
				{
					FileName = liquidctl,
					ArgumentList = { "status", "--json" },
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					UseShellExecute = false
				}
			};
			process.Start();
			if (!process.WaitForExit(4000))
			{
				process.Kill(entireProcessTree: true);
				return null;
			}

			var json = process.StandardOutput.ReadToEnd();
			using var document = JsonDocument.Parse(json);
			if (document.RootElement.ValueKind != JsonValueKind.Array)
			{
				return null;
			}

			foreach (var device in document.RootElement.EnumerateArray())
			{
				if (!device.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.Array)
				{
					continue;
				}

				foreach (var row in status.EnumerateArray())
				{
					var key = row.TryGetProperty("key", out var keyValue) ? keyValue.GetString() ?? "" : "";
					if (!IsCoolantLabel(key) || !row.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Number)
					{
						continue;
					}

					var celsius = value.GetDouble();
					if (celsius is >= 1 and <= 125)
					{
						return celsius;
					}
				}
			}
		}
		catch (Exception)
		{
			return null;
		}

		return null;
	}

	private static string? FindLiquidctl()
	{
		foreach (var path in new[] { "/usr/bin/liquidctl", "/usr/local/bin/liquidctl", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/bin/liquidctl") })
		{
			if (File.Exists(path))
			{
				return path;
			}
		}

		return null;
	}

	private static double? ReadCommanderDevice()
	{
		if (CommanderAppListening())
		{
			return null;
		}

		foreach (var path in CommanderDevices())
		{
			try
			{
				var temp = ReadCommanderHid(path);
				if (temp is not null)
				{
					return temp;
				}
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}

		return null;
	}

	private static bool CommanderAppListening()
		=> HttpGet(27111, "/sensors") is not null || CanConnect(27111);

	private static bool CanConnect(int port)
	{
		try
		{
			using var client = new TcpClient();
			return client.ConnectAsync("127.0.0.1", port).Wait(TimeSpan.FromMilliseconds(150)) && client.Connected;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static string? HttpGet(int port, string path)
	{
		try
		{
			using var client = new TcpClient();
			if (!client.ConnectAsync("127.0.0.1", port).Wait(TimeSpan.FromMilliseconds(200)))
			{
				return null;
			}

			using var stream = client.GetStream();
			stream.ReadTimeout = 3000;
			stream.WriteTimeout = 1000;
			var request = Encoding.ASCII.GetBytes($"GET {path} HTTP/1.0\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
			stream.Write(request, 0, request.Length);
			using var reader = new StreamReader(stream, Encoding.UTF8);
			var response = reader.ReadToEnd();
			var split = response.IndexOf("\r\n\r\n", StringComparison.Ordinal);
			return split < 0 ? null : response[(split + 4)..];
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static IEnumerable<string> CommanderDevices()
	{
		const string root = "/sys/class/hidraw";
		if (!Directory.Exists(root))
		{
			yield break;
		}

		foreach (var hid in Directory.EnumerateDirectories(root))
		{
			var uevent = ReadText(Path.Combine(hid, "device", "uevent"));
			var id = uevent.Split('\n').FirstOrDefault(line => line.StartsWith("HID_ID=", StringComparison.Ordinal));
			if (id is null)
			{
				continue;
			}

			var parts = id["HID_ID=".Length..].Split(':');
			if (parts.Length < 3 || !parts[1].EndsWith("1B1C", StringComparison.OrdinalIgnoreCase) || !CommanderIds.Contains(parts[2]))
			{
				continue;
			}

			if (!uevent.Contains("input0", StringComparison.OrdinalIgnoreCase) && uevent.Contains("input1", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}

			yield return "/dev/" + Path.GetFileName(hid);
		}
	}

	private static double? ReadCommanderHid(string path)
	{
		using var device = HidDevice.Open(path);
		if (device is null)
		{
			return null;
		}

		Send(device, [0x05, 0x01, 0x00]);
		Send(device, [0x01, 0x03, 0x00, 0x02]);
		var opened = Send(device, [0x0d, 0x00, 0x21]);
		if (opened is null || opened[2] != 0x00)
		{
			Send(device, [0x05, 0x01, 0x00]);
			Send(device, [0x01, 0x03, 0x00, 0x02]);
			opened = Send(device, [0x0d, 0x00, 0x21]);
		}

		double? celsius = null;
		if (opened is not null && opened[2] == 0x00)
		{
			var first = Send(device, [0x08, 0x00, 0x01]);
			Send(device, [0x08, 0x00, 0x02]);
			Send(device, [0x08, 0x00, 0x03]);
			if (first is not null && first[3] == 0x10 && first[4] == 0x00 && first[5] >= 1 && first[6] == 0x00)
			{
				var value = (first[7] | (first[8] << 8)) / 10.0;
				if (value is >= 1 and <= 125)
				{
					celsius = value;
				}
			}
		}

		Send(device, [0x05, 0x01, 0x00]);
		Send(device, [0x01, 0x03, 0x00, 0x01]);
		return celsius;
	}

	private static byte[]? Send(HidDevice device, byte[] command)
	{
		var buf = new byte[96];
		buf[0] = 0x08;
		command.CopyTo(buf, 1);
		if (!device.Write(buf))
		{
			return null;
		}

		var deadline = DateTime.UtcNow.AddMilliseconds(400);
		var response = new byte[96];
		while (DateTime.UtcNow < deadline)
		{
			var read = device.Read(response);
			if (read <= 1)
			{
				Thread.Sleep(10);
				continue;
			}

			if (response[0] == 0x00 && response[1] == command[0])
			{
				return response;
			}
		}

		return null;
	}

	private sealed class HidDevice : IDisposable
	{
		private const int OpenReadWrite = 2;
		private const int OpenNonBlock = 0x800;
		private readonly SafeFileHandle _handle;

		private HidDevice(SafeFileHandle handle) => _handle = handle;

		public static HidDevice? Open(string path)
		{
			var fd = open(path, OpenReadWrite | OpenNonBlock);
			return fd < 0 ? null : new HidDevice(new SafeFileHandle(fd, ownsHandle: true));
		}

		public bool Write(byte[] buffer)
			=> write(_handle, buffer, buffer.Length) == buffer.Length;

		public int Read(byte[] buffer)
		{
			var count = read(_handle, buffer, buffer.Length);
			return count < 0 ? 0 : (int)count;
		}

		public void Dispose() => _handle.Dispose();

		[DllImport("libc", SetLastError = true)]
		private static extern int open(string pathname, int flags);

		[DllImport("libc", SetLastError = true)]
		private static extern nint write(SafeFileHandle fd, byte[] buf, nint count);

		[DllImport("libc", SetLastError = true)]
		private static extern nint read(SafeFileHandle fd, byte[] buf, nint count);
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
}
