namespace TempsPlugin;

internal sealed record TempSnapshot(
	double? Cpu,
	double? Gpu,
	IReadOnlyList<DriveTemp> Ssds)
{
	public static TempSnapshot Empty { get; } = new(null, null, []);

	public static TempSnapshot Sample { get; } = new(
		62,
		48,
		[
			new DriveTemp("nvme0", "960 EVO", "Samsung SSD 960 EVO 250GB", 41),
			new DriveTemp("nvme1", "980", "Samsung SSD 980 1TB", 38),
			new DriveTemp("sda", "sda", "SATA SSD", 36),
			new DriveTemp("sdb", "sdb", "SATA SSD", 35)
		]);

	public double? Ssd
	{
		get
		{
			double? hottest = null;
			foreach (var drive in Ssds)
			{
				if (hottest is null || drive.Celsius > hottest)
				{
					hottest = drive.Celsius;
				}
			}

			return hottest;
		}
	}

	public double? Hottest
	{
		get
		{
			double? hottest = Cpu ?? Gpu ?? Ssd;
			foreach (var value in new[] { Cpu, Gpu, Ssd })
			{
				if (value is double reading && (hottest is null || reading > hottest))
				{
					hottest = reading;
				}
			}

			return hottest;
		}
	}

	public DriveTemp? Drive(string id)
		=> Ssds.FirstOrDefault(drive => string.Equals(drive.Id, id, StringComparison.OrdinalIgnoreCase));

	public double? ValueOf(string sensor) => sensor switch
	{
		"gpu" => Gpu,
		"ssd" => Ssd,
		"cpu" => Cpu,
		_ => Drive(sensor)?.Celsius
	};
}
