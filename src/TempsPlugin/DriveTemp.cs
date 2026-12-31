namespace TempsPlugin;

internal sealed record DriveTemp(string Id, string Label, string Model, double Celsius)
{
	public string ChoiceLabel
	{
		get
		{
			var model = Model.Trim();
			return model.Length == 0 ? $"{Label} ({Id})" : $"{model} ({Id})";
		}
	}
}
