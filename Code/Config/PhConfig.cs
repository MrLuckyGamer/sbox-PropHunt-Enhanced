/// <summary>Server settings</summary>
public static class PhConfig
{
	const ConVarFlags Server = ConVarFlags.Replicated | ConVarFlags.Server | ConVarFlags.GameSetting | ConVarFlags.Saved;

	// ---- Rounds ----
	[Range( 30, 1800 ), Step( 15 )]
	[ConVar( "ph_round_time", Server, Min = 30, Max = 1800, Help = "Time (in seconds) for each round, including the hiding time." )]
	public static int RoundTime { get; set; } = 300;

	[Range( 0, 120 ), Step( 5 )]
	[ConVar( "ph_hunter_blindlock_time", Server, Min = 0, Max = 120, Help = "How long hunters are blinded (in seconds)." )]
	public static int BlindTime { get; set; } = 30;

	[Range( 1, 50 ), Step( 1 )]
	[ConVar( "ph_rounds_per_map", Server, Min = 1, Max = 50, Help = "Number of rounds played before the final scoreboard." )]
	public static int RoundsPerMap { get; set; } = 10;

	[Range( 3, 30 ), Step( 1 )]
	[ConVar( "ph_post_round_time", Server, Min = 3, Max = 30, Help = "Seconds the round result stays on screen." )]
	public static int PostRoundTime { get; set; } = 8;

	[ConVar( "ph_waitforplayers", Server, Help = "Wait until both teams have ph_min_waitforplayers players before starting rounds." )]
	public static bool WaitForPlayers { get; set; } = true;

	[Range( 1, 16 ), Step( 1 )]
	[ConVar( "ph_min_waitforplayers", Server, Min = 1, Max = 16, Help = "Players needed on each team before a round starts." )]
	public static int MinPlayersPerTeam { get; set; } = 1;

	// ---- Teams ----
	[ConVar( "ph_swap_teams_every_round", Server, Help = "Swap hunters and props every round." )]
	public static bool SwapTeamsEveryRound { get; set; } = true;

	[ConVar( "ph_autoteambalance", Server, Help = "Even out teams at the start of a round." )]
	public static bool AutoTeamBalance { get; set; } = true;

	// ---- Hunters ----
	[Range( 0, 50 ), Step( 1 )]
	[ConVar( "ph_hunter_fire_penalty", Server, Min = 0, Max = 50, Help = "Health removed from hunters when they shoot a prop that isn't a player." )]
	public static int HunterFirePenalty { get; set; } = 5;

	[Range( 0, 100 ), Step( 5 )]
	[ConVar( "ph_hunter_kill_bonus", Server, Min = 0, Max = 100, Help = "Health given back to a hunter after killing a prop." )]
	public static int HunterKillBonus { get; set; } = 100;

	[Range( 0.5f, 3 ), Step( 0.1f )]
	[ConVar( "ph_hunter_jumppower", Server, Min = 0.5f, Max = 3, Help = "Jump power multiplier for hunters." )]
	public static float HunterJumpPower { get; set; } = 1.0f;

	// ---- Props ----
	[Range( 0.5f, 3 ), Step( 0.1f )]
	[ConVar( "ph_prop_jumppower", Server, Min = 0.5f, Max = 3, Help = "Jump power multiplier for props." )]
	public static float PropJumpPower { get; set; } = 1.4f;

	[Range( 10, 500 ), Step( 10 )]
	[ConVar( "ph_prop_max_health", Server, Min = 10, Max = 500, Help = "Upper limit for a prop's health (GMod default was 200)." )]
	public static int PropMaxHealth { get; set; } = 200;

	// ---- Taunts ----
	[Range( 0, 30 ), Step( 0.5f )]
	[ConVar( "ph_normal_taunt_delay", Server, Min = 0, Max = 30, Help = "Seconds between random taunts." )]
	public static float NormalTauntDelay { get; set; } = 2;

	[Range( 0, 60 ), Step( 1 )]
	[ConVar( "ph_customtaunts_delay", Server, Min = 0, Max = 60, Help = "Seconds between taunts picked from the taunt menu." )]
	public static float CustomTauntDelay { get; set; } = 6;

	[ConVar( "ph_autotaunt_enabled", Server, Help = "Make props taunt automatically if they stay quiet." )]
	public static bool AutoTauntEnabled { get; set; } = true;

	[Range( 10, 180 ), Step( 5 )]
	[ConVar( "ph_autotaunt_delay", Server, Min = 10, Max = 180, Help = "Seconds of silence before a prop auto-taunts." )]
	public static float AutoTauntDelay { get; set; } = 45;

	[ConVar( "ph_tauntpitch_allowed", Server, Help = "Allow random taunt pitch (Shift + taunt)." )]
	public static bool TauntPitchAllowed { get; set; } = true;

	[Range( 10, 100 ), Step( 5 )]
	[ConVar( "ph_tauntpitch_min", Server, Min = 10, Max = 100, Help = "Minimum taunt pitch (percent)." )]
	public static int TauntPitchMin { get; set; } = 60;

	[Range( 100, 255 ), Step( 5 )]
	[ConVar( "ph_tauntpitch_max", Server, Min = 100, Max = 255, Help = "Maximum taunt pitch (percent)." )]
	public static int TauntPitchMax { get; set; } = 180;

	// ---- Admin (host only, never sent to clients) ----
	[ConVar( "ph_admins", ConVarFlags.Server | ConVarFlags.Saved, Help = "SteamID64s (comma separated) allowed to use the admin menu (Tab menu → Admin). The host is always an admin." )]
	public static string Admins { get; set; } = "";

	/// <summary>Model hunters use</summary>
	public const string HunterModel = "models/citizen_human/human.vmdl";

	/// <summary>What a prop looks like before it picks something (PH:E used a box too)</summary>
	public const string DefaultPropModel = "models/dev/box.vmdl";
	public const float DefaultPropScale = 0.6f;

	/// <summary>Equivalent of PHE.BANNED_PROP_MODELS.</summary>
	public static readonly HashSet<string> BannedPropModels = new( StringComparer.OrdinalIgnoreCase )
	{
	};
}
