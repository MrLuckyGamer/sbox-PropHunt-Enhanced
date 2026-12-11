public enum Team
{
	None = 0,
	Hunters = 1,
	Props = 2,
	Spectator = 3,
}

public enum RoundState
{
	/// <summary>Not enough players</summary>
	Waiting,
	/// <summary>Props hide, hunters are blinded and locked (ph_hunter_blindlock_time)</summary>
	Hiding,
	/// <summary>Hunters are released</summary>
	Seeking,
	/// <summary>Round result is on screen</summary>
	PostRound,
	/// <summary>All rounds for this map are played; final scores on screen</summary>
	GameOver,
}

public static class TeamExtensions
{
	public static string Title( this Team team ) => team switch
	{
		Team.Hunters => "Hunters",
		Team.Props => "Props",
		Team.Spectator => "Spectators",
		_ => "Unassigned",
	};

	// Same colours as team.SetUp in the GMod version
	public static Color GetColor( this Team team ) => team switch
	{
		Team.Hunters => new Color( 150 / 255f, 205 / 255f, 1f ),
		Team.Props => new Color( 1f, 60 / 255f, 60 / 255f ),
		_ => new Color( 0.7f, 0.7f, 0.7f ),
	};

	public static string CssClass( this Team team ) => team.ToString().ToLowerInvariant();

	public static bool IsPlaying( this Team team ) => team is Team.Hunters or Team.Props;

	public static Team Opposite( this Team team ) => team switch
	{
		Team.Hunters => Team.Props,
		Team.Props => Team.Hunters,
		_ => team,
	};
}
