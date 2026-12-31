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
			new DriveTemp("nvme0", "NVMe", 41),
			new DriveTemp("sda", "SATA", 38)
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
}
