namespace TempsPlugin;

internal sealed record UsageSnapshot(
	double? CpuLoad,
	double? GpuLoad,
	double? RamPercent,
	double? RamUsedGb,
	double? RamTotalGb,
	string CpuName,
	string GpuName)
{
	public static UsageSnapshot Empty { get; } = new(null, null, null, null, null, "CPU", "GPU");

	public static UsageSnapshot Sample { get; } = new(34, 18, 41, 13.1, 32, "Ryzen 5 7600X", "Radeon RX 9060 XT");
}
