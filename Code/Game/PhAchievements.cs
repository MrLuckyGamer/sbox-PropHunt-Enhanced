/// <summary>Achievements and stats</summary>
public static class PhAchievements
{
	// ---- Stats (achievements on sbox.game unlock from these) ----
	public const string StatPropsFound = "props_found";
	public const string StatRoundsSurvived = "rounds_survived";
	public const string StatTaunts = "taunts_played";
	public const string StatRoundsPlayed = "rounds_played";
	public const string StatRoundsWon = "rounds_won";

	// ---- Achievements unlocked directly ----
	public const string FirstFind = "first_find";
	public const string Ace = "ace";
	public const string Crowbar = "crowbar_kill";
	public const string LongShot = "long_shot";
	public const string Guilty = "guilty";
	public const string Untouched = "untouched";
	public const string LastProp = "last_prop_standing";
	public const string QuickChange = "quick_change";
	public const string Survivor = "first_survival";

	const int AceKills = 5;
	const float LongShotDistance = 1500f;
	const int QuickChangeCount = 15;

	/// <summary>What one player has done this round (host only)</summary>
	sealed class RoundRecord
	{
		public int Kills;
		public bool TookDamage;
		public int Disguises;
	}

	static readonly Dictionary<PhPlayer, RoundRecord> Round = new();

	static RoundRecord RecordOf( PhPlayer p )
	{
		if ( !Round.TryGetValue( p, out var r ) )
			Round[p] = r = new RoundRecord();
		return r;
	}

	static bool Counts( PhPlayer p ) => Networking.IsHost && p.IsValid();

	// ---- Hooks (host) ----

	public static void OnRoundStarted() => Round.Clear();

	public static void OnDamaged( PhPlayer victim, PhPlayer attacker )
	{
		if ( !Networking.IsHost || !victim.IsValid() ) return;
		if ( victim.Team == Team.Props && attacker.IsValid() && attacker != victim )
			RecordOf( victim ).TookDamage = true;
	}

	public static void OnKilled( PhPlayer victim, PhPlayer killer, string weapon )
	{
		if ( !Networking.IsHost || !victim.IsValid() ) return;

		if ( weapon == "guilt" )
		{
			Unlock( victim, Guilty );
			return;
		}

		if ( !Counts( killer ) || killer == victim ) return;
		if ( killer.Team != Team.Hunters || victim.Team != Team.Props ) return;

		var record = RecordOf( killer );
		record.Kills++;

		Stat( killer, StatPropsFound );
		Unlock( killer, FirstFind );

		if ( record.Kills == AceKills ) Unlock( killer, Ace );
		if ( weapon == "Crowbar" ) Unlock( killer, Crowbar );
		if ( killer.WorldPosition.Distance( victim.WorldPosition ) >= LongShotDistance ) Unlock( killer, LongShot );
	}

	public static void OnDisguised( PhPlayer player )
	{
		if ( !Counts( player ) ) return;
		var record = RecordOf( player );
		record.Disguises++;
		if ( record.Disguises == QuickChangeCount ) Unlock( player, QuickChange );
	}

	public static void OnTaunted( PhPlayer player )
	{
		if ( Counts( player ) ) Stat( player, StatTaunts );
	}

	public static void OnRoundEnded( Team winner )
	{
		if ( !Networking.IsHost ) return;

		var playing = PhPlayer.All.Where( x => x.Team.IsPlaying() ).ToList();
		var aliveProps = PhPlayer.All.Where( x => x.Team == Team.Props && x.IsAlive ).ToList();

		foreach ( var p in playing )
		{
			Stat( p, StatRoundsPlayed );
			if ( winner != Team.None && p.Team == winner ) Stat( p, StatRoundsWon );
		}

		if ( winner == Team.Props )
		{
			foreach ( var p in aliveProps.Where( Counts ) )
			{
				Stat( p, StatRoundsSurvived );
				Unlock( p, Survivor );

				if ( !RecordOf( p ).TookDamage ) Unlock( p, Untouched );
				if ( aliveProps.Count == 1 && PhPlayer.All.Count( x => x.Team == Team.Props ) > 1 ) Unlock( p, LastProp );
			}
		}

		Round.Clear();
	}

	// ---- Delivery ----

	static void Unlock( PhPlayer p, string name )
	{
		if ( Counts( p ) ) p.AchievementRpc( true, name, 0 );
	}

	static void Stat( PhPlayer p, string name, double amount = 1 )
	{
		if ( Counts( p ) ) p.AchievementRpc( false, name, amount );
	}
}

public sealed partial class PhPlayer
{
	/// <summary>Runs on this player's own client: achievements and stats belong to whoever is playing</summary>
	[Rpc.Owner( NetFlags.HostOnly )]
	internal void AchievementRpc( bool unlock, string name, double amount )
	{
		if ( unlock )
			Sandbox.Services.Achievements.Unlock( name );
		else
			Sandbox.Services.Stats.Increment( name, amount );
	}
}
