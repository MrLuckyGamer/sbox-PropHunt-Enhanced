/// <summary>What an admin can do from the admin menu</summary>
public enum AdminAction
{
	RestartRound,
	SkipHiding,
	EndRoundHunters,
	EndRoundProps,
	EndRoundDraw,
	ResetGame,
	SetTeam,
	Slay,
	Respawn,
	Kick,
	ResetAllSettings,
}

/// <summary>Admin menu and team picker, host side</summary>
public sealed partial class PropHuntGame
{
	/// <summary>Host: is this connection an admin?</summary>
	public static bool IsAdmin( Connection connection )
	{
		if ( !Networking.IsHost ) return false;
		if ( connection is null || connection == Connection.Local || connection.IsHost ) return true;

		var id = connection.SteamId.ToString();
		return (PhConfig.Admins ?? "")
			.Split( new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries )
			.Any( x => x.Trim() == id );
	}

	/// <summary>Host: keep the synced IsAdmin flag current (ph_admins can change at any time)</summary>
	void UpdateAdminFlags()
	{
		foreach ( var p in PhPlayer.All )
		{
			var admin = IsAdmin( p.Connection );
			if ( p.IsAdmin != admin ) p.IsAdmin = admin;
		}
	}

	static string CallerName => Rpc.Caller?.DisplayName ?? "Server";

	/// <summary>Host: move a player to a team, killing them quietly if they were alive</summary>
	void MovePlayer( PhPlayer player, Team team, bool allowHidingSpawn = true )
	{
		if ( !player.IsValid() || player.Team == team ) return;

		if ( player.IsAlive ) player.Kill( null, "team change", silent: true );
		player.Team = team;

		if ( team == Team.Spectator )
		{
			player.Notify( "You are now spectating." );
		}
		else if ( State == RoundState.Waiting || (State == RoundState.Hiding && allowHidingSpawn) )
		{
			player.Notify( $"You joined {team.Title()}." );
			SpawnPlayer( player );
		}
		else
		{
			player.Notify( $"You joined {team.Title()}. You will spawn next round." );
		}

		if ( InRound ) CheckRoundEnd();
	}

	// ---- Team picker (Tab menu) ----

	/// <summary>Owner → host: "put me on this team"</summary>
	[Rpc.Host]
	public void RequestTeam( Team team )
	{
		var player = PhPlayer.All.FirstOrDefault( x => x.Network.Owner == Rpc.Caller );
		if ( !player.IsValid() || player.Team == team ) return;
		if ( team is not (Team.Hunters or Team.Props or Team.Spectator) ) return;

		if ( team != Team.Spectator )
		{
			if ( player.IsAlive && InRound )
			{
				player.Notify( "You can't change team while you're alive in a round." );
				return;
			}

			if ( PhConfig.AutoTeamBalance )
			{
				var target = CountOnTeam( team ) + 1;
				var other = CountOnTeam( team.Opposite() ) - (player.Team == team.Opposite() ? 1 : 0);
				if ( target - other > 1 )
				{
					player.Notify( $"{team.Title()} has too many players." );
					return;
				}
			}
		}

		MovePlayer( player, team, allowHidingSpawn: player.Team == Team.Spectator );
		ChatAll( $"{player.DisplayName} joined {team.Title()}." );
	}

	// ---- Admin menu ----

	/// <summary>Admin → host: change one ph_* setting</summary>
	[Rpc.Host]
	public void AdminSetSetting( string convar, float value )
	{
		if ( !IsAdmin( Rpc.Caller ) ) return;

		var setting = PhSettings.Find( convar );
		if ( setting is null ) return;

		value = setting.Sanitize( value );
		if ( PhSetting.Same( setting.Get(), value ) ) return;

		setting.Set( value );
		ApplyLiveSetting( setting );

		Log.Info( $"[admin] {CallerName} set {setting.ConVar} to {value}" );
		ChatAll( $"{CallerName} set {setting.Title} to {setting.Format( value )}." );
	}

	/// <summary>Some settings need a nudge to apply mid-round</summary>
	void ApplyLiveSetting( PhSetting setting )
	{
		if ( setting.ConVar == "ph_rounds_per_map" )
			RoundLimit = PhConfig.RoundsPerMap;
	}

	/// <summary>Admin → host: round and player actions</summary>
	[Rpc.Host]
	public void AdminCommand( AdminAction action, GameObject target, int arg )
	{
		if ( !IsAdmin( Rpc.Caller ) ) return;

		var player = target.IsValid() ? target.GetComponent<PhPlayer>() : null;
		var who = CallerName;

		switch ( action )
		{
			case AdminAction.RestartRound:
				// replay the same round number, and don't swap teams for it
				if ( State is RoundState.Hiding or RoundState.Seeking or RoundState.PostRound )
					RoundNumber = Math.Max( 0, RoundNumber - 1 );
				if ( State == RoundState.GameOver )
					RoundNumber = 0;
				ChatAll( $"{who} restarted the round." );
				StartRound( allowSwap: false );
				break;

			case AdminAction.SkipHiding:
				if ( State != RoundState.Hiding ) return;
				ChatAll( $"{who} released the hunters." );
				BeginSeeking();
				break;

			case AdminAction.EndRoundHunters:
				if ( !InRound ) return;
				EndRound( Team.Hunters, $"Hunters win! (ended by {who})" );
				break;

			case AdminAction.EndRoundProps:
				if ( !InRound ) return;
				EndRound( Team.Props, $"Props win! (ended by {who})" );
				break;

			case AdminAction.EndRoundDraw:
				if ( !InRound ) return;
				EndRound( Team.None, $"Draw! (ended by {who})" );
				break;

			case AdminAction.ResetGame:
				ChatAll( $"{who} reset the game." );
				ClearScheduled();
				Banner = null;
				ResetGame();
				break;

			case AdminAction.SetTeam:
				if ( !player.IsValid() ) return;
				var team = (Team)arg;
				if ( team is not (Team.Hunters or Team.Props or Team.Spectator) ) return;
				MovePlayer( player, team );
				ChatAll( $"{who} moved {player.DisplayName} to {team.Title()}." );
				break;

			case AdminAction.Slay:
				if ( !player.IsValid() || !player.IsAlive ) return;
				player.Kill( null, "slain" );
				ChatAll( $"{who} slayed {player.DisplayName}." );
				break;

			case AdminAction.Respawn:
				if ( !player.IsValid() || !player.Team.IsPlaying() ) return;
				SpawnPlayer( player );
				ChatAll( $"{who} respawned {player.DisplayName}." );
				break;

			case AdminAction.Kick:
				if ( !player.IsValid() ) return;
				if ( player.Connection is null || player.Connection.IsHost ) return;
				ChatAll( $"{who} kicked {player.DisplayName}." );
				player.Connection.Kick( $"Kicked by {who}" );
				break;

			case AdminAction.ResetAllSettings:
				foreach ( var s in PhSettings.All.Where( s => !PhSetting.Same( s.Get(), s.Default ) ) )
				{
					s.Set( s.Default );
					ApplyLiveSetting( s );
				}
				ChatAll( $"{who} reset all game settings to their defaults." );
				break;
		}

		Log.Info( $"[admin] {who}: {action} {player?.DisplayName} {arg}" );
	}
}
