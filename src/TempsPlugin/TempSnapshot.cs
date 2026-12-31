namespace TempsPlugin;

internal sealed record TempSnapshot(
	double? Cpu,
	double? Gpu,
	double? Coolant,
	IReadOnlyList<DriveTemp> Ssds,
	IReadOnlyList<DriveTemp> Rams)
{
	public static TempSnapshot Empty { get; } = new(null, null, null, [], []);

	public static TempSnapshot Sample { get; } = new(
		62,
		48,
		36,
		[
			new DriveTemp("nvme0", "960 EVO", "Samsung SSD 960 EVO 250GB", 41),
			new DriveTemp("nvme1", "980", "Samsung SSD 980 1TB", 38),
			new DriveTemp("sda", "sda", "SATA SSD", 36),
			new DriveTemp("sdb", "sdb", "SATA SSD", 35)
		],
		[
			new DriveTemp("ram1", "RAM 1", "CMH32GX5M2E6000C36", 44),
			new DriveTemp("ram2", "RAM 2", "CMH32GX5M2E6000C36", 42)
		]);

	public double? Ssd => HottestOf(Ssds);

	public double? Ram => HottestOf(Rams);

	public double? Hottest
	{
		get
		{
			double? hottest = Cpu ?? Gpu ?? Coolant ?? Ssd ?? Ram;
			foreach (var value in new[] { Cpu, Gpu, Coolant, Ssd, Ram })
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

	public DriveTemp? Module(string id)
		=> Rams.FirstOrDefault(module => string.Equals(module.Id, id, StringComparison.OrdinalIgnoreCase));

	public double? ValueOf(string sensor) => sensor switch
	{
		"gpu" => Gpu,
		"ssd" => Ssd,
		"ram" or "ramboth" => Ram,
		"coolant" => Coolant,
		"cpu" => Cpu,
		_ => Drive(sensor)?.Celsius ?? Module(sensor)?.Celsius
	};

	private static double? HottestOf(IReadOnlyList<DriveTemp> items)
	{
		double? hottest = null;
		foreach (var item in items)
		{
			if (hottest is null || item.Celsius > hottest)
			{
				hottest = item.Celsius;
			}
		}

		return hottest;
	}
}
