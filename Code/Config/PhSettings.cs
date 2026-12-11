/// <summary>Describes every ph_* setting the admin menu can change: its range, step, default and how to read/write it</summary>
public enum SettingKind
{
	Bool,
	Int,
	Float,
}

public sealed record PhSetting(
	string ConVar,
	string Category,
	string Title,
	string Help,
	SettingKind Kind,
	float Min,
	float Max,
	float Step,
	float Default,
	Func<float> Get,
	Action<float> Set,
	string Unit = "" )
{
	/// <summary>Snap a value to this setting's type, range and step</summary>
	public float Sanitize( float value )
	{
		if ( Kind == SettingKind.Bool )
			return value > 0.5f ? 1f : 0f;

		value = Math.Clamp( value, Min, Max );

		if ( Kind == SettingKind.Int )
			return MathF.Round( value );

		// keep two decimals so 0.1 steps don't drift into 0.30000001
		return MathF.Round( value * 100f ) / 100f;
	}

	public string Format( float value ) => Kind switch
	{
		SettingKind.Bool => value > 0.5f ? "Enabled" : "Disabled",
		SettingKind.Int => $"{(int)MathF.Round( value )}{Unit}",
		_ => $"{value:0.##}{Unit}",
	};

	public static bool Same( float a, float b ) => MathF.Abs( a - b ) < 0.001f;
}

public static class PhSettings
{
	static float B( bool v ) => v ? 1f : 0f;
	static bool B( float v ) => v > 0.5f;
	static int I( float v ) => (int)MathF.Round( v );

	public static readonly PhSetting[] All =
	{
		// ---- Rounds ----
		new( "ph_round_time", "Rounds", "Round time", "Length of each round, including the hiding time.",
			SettingKind.Int, 30, 1800, 15, 300, () => PhConfig.RoundTime, v => PhConfig.RoundTime = I( v ), "s" ),
		new( "ph_hunter_blindlock_time", "Rounds", "Hiding time", "How long hunters are blinded and frozen at the start of a round.",
			SettingKind.Int, 0, 120, 5, 30, () => PhConfig.BlindTime, v => PhConfig.BlindTime = I( v ), "s" ),
		new( "ph_rounds_per_map", "Rounds", "Rounds per game", "Rounds played before the final result.",
			SettingKind.Int, 1, 50, 1, 10, () => PhConfig.RoundsPerMap, v => PhConfig.RoundsPerMap = I( v ) ),
		new( "ph_post_round_time", "Rounds", "Round result time", "How long the round result stays on screen.",
			SettingKind.Int, 3, 30, 1, 8, () => PhConfig.PostRoundTime, v => PhConfig.PostRoundTime = I( v ), "s" ),
		new( "ph_waitforplayers", "Rounds", "Wait for players", "Only start rounds when both teams have enough players.",
			SettingKind.Bool, 0, 1, 1, 1, () => B( PhConfig.WaitForPlayers ), v => PhConfig.WaitForPlayers = B( v ) ),
		new( "ph_min_waitforplayers", "Rounds", "Players needed per team", "Minimum players on each team before a round starts.",
			SettingKind.Int, 1, 16, 1, 1, () => PhConfig.MinPlayersPerTeam, v => PhConfig.MinPlayersPerTeam = I( v ) ),

		// ---- Teams ----
		new( "ph_swap_teams_every_round", "Teams", "Swap teams every round", "Hunters become props and props become hunters each round.",
			SettingKind.Bool, 0, 1, 1, 1, () => B( PhConfig.SwapTeamsEveryRound ), v => PhConfig.SwapTeamsEveryRound = B( v ) ),
		new( "ph_autoteambalance", "Teams", "Auto team balance", "Even out the teams at the start of each round.",
			SettingKind.Bool, 0, 1, 1, 1, () => B( PhConfig.AutoTeamBalance ), v => PhConfig.AutoTeamBalance = B( v ) ),

		// ---- Hunters ----
		new( "ph_hunter_fire_penalty", "Hunters", "Wrong-prop penalty", "Health a hunter loses for shooting a prop that isn't a player.",
			SettingKind.Int, 0, 50, 1, 5, () => PhConfig.HunterFirePenalty, v => PhConfig.HunterFirePenalty = I( v ), " HP" ),
		new( "ph_hunter_kill_bonus", "Hunters", "Kill bonus", "Health a hunter gets back for killing a prop.",
			SettingKind.Int, 0, 100, 5, 100, () => PhConfig.HunterKillBonus, v => PhConfig.HunterKillBonus = I( v ), " HP" ),
		new( "ph_hunter_jumppower", "Hunters", "Hunter jump power", "Jump height multiplier for hunters.",
			SettingKind.Float, 0.5f, 3f, 0.1f, 1f, () => PhConfig.HunterJumpPower, v => PhConfig.HunterJumpPower = v, "x" ),

		// ---- Props ----
		new( "ph_prop_jumppower", "Props", "Prop jump power", "Jump height multiplier for props.",
			SettingKind.Float, 0.5f, 3f, 0.1f, 1.4f, () => PhConfig.PropJumpPower, v => PhConfig.PropJumpPower = v, "x" ),
		new( "ph_prop_max_health", "Props", "Prop max health", "Upper limit for a prop's health. Bigger props get more health up to this.",
			SettingKind.Int, 10, 500, 10, 200, () => PhConfig.PropMaxHealth, v => PhConfig.PropMaxHealth = I( v ), " HP" ),

		// ---- Taunts ----
		new( "ph_normal_taunt_delay", "Taunts", "Random taunt cooldown", "Seconds between random taunts (RMB / F4).",
			SettingKind.Float, 0, 30, 0.5f, 2, () => PhConfig.NormalTauntDelay, v => PhConfig.NormalTauntDelay = v, "s" ),
		new( "ph_customtaunts_delay", "Taunts", "Menu taunt cooldown", "Seconds between taunts picked from the C menu.",
			SettingKind.Float, 0, 60, 1, 6, () => PhConfig.CustomTauntDelay, v => PhConfig.CustomTauntDelay = v, "s" ),
		new( "ph_autotaunt_enabled", "Taunts", "Auto taunt", "Props taunt automatically if they stay quiet too long.",
			SettingKind.Bool, 0, 1, 1, 1, () => B( PhConfig.AutoTauntEnabled ), v => PhConfig.AutoTauntEnabled = B( v ) ),
		new( "ph_autotaunt_delay", "Taunts", "Auto taunt delay", "Seconds of silence before a prop auto-taunts.",
			SettingKind.Float, 10, 180, 5, 45, () => PhConfig.AutoTauntDelay, v => PhConfig.AutoTauntDelay = v, "s" ),
		new( "ph_tauntpitch_allowed", "Taunts", "Random taunt pitch", "Allow Shift + taunt to play at a random pitch.",
			SettingKind.Bool, 0, 1, 1, 1, () => B( PhConfig.TauntPitchAllowed ), v => PhConfig.TauntPitchAllowed = B( v ) ),
		new( "ph_tauntpitch_min", "Taunts", "Minimum pitch", "Lowest random taunt pitch.",
			SettingKind.Int, 10, 100, 5, 60, () => PhConfig.TauntPitchMin, v => PhConfig.TauntPitchMin = I( v ), "%" ),
		new( "ph_tauntpitch_max", "Taunts", "Maximum pitch", "Highest random taunt pitch.",
			SettingKind.Int, 100, 255, 5, 180, () => PhConfig.TauntPitchMax, v => PhConfig.TauntPitchMax = I( v ), "%" ),
	};

	public static PhSetting Find( string convar ) =>
		All.FirstOrDefault( x => string.Equals( x.ConVar, convar, StringComparison.OrdinalIgnoreCase ) );

	public static IEnumerable<string> Categories => All.Select( x => x.Category ).Distinct();
}
