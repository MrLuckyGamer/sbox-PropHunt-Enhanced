/// <summary>The round controller</summary>
public sealed partial class PropHuntGame : Component, Component.INetworkListener
{
	public static PropHuntGame Current { get; private set; }

	[Sync( SyncFlags.FromHost )] public RoundState State { get; set; } = RoundState.Waiting;
	[Sync( SyncFlags.FromHost )] public int RoundNumber { get; set; }
	[Sync( SyncFlags.FromHost )] public int RoundLimit { get; set; }

	/// <summary>Seconds left in the current state</summary>
	[Sync( SyncFlags.FromHost )] public float TimeLeft { get; set; }

	[Sync( SyncFlags.FromHost )] public int HunterScore { get; set; }
	[Sync( SyncFlags.FromHost )] public int PropScore { get; set; }

	/// <summary>Round result / final message shown in the middle of the screen</summary>
	[Sync( SyncFlags.FromHost )] public string Banner { get; set; }
	[Sync( SyncFlags.FromHost )] public Team BannerTeam { get; set; }

	public bool InRound => State is RoundState.Hiding or RoundState.Seeking;
	public bool HuntersBlind => State == RoundState.Hiding;

	float _stateEndsAt;
	int _roundId;

	protected override void OnAwake()
	{
		Current = this;
	}

	protected override void OnDestroy()
	{
		if ( Current == this ) Current = null;
	}

	protected override void OnStart()
	{
		if ( !Networking.IsHost ) return;

		RoundLimit = PhConfig.RoundsPerMap;

		var connections = Connection.All.Where( x => x.IsActive ).ToList();
		if ( connections.Count == 0 && Connection.Local is not null )
			connections.Add( Connection.Local );

		foreach ( var c in connections )
			EnsurePlayer( c );

		SetState( RoundState.Waiting, 0 );
	}

	void Component.INetworkListener.OnActive( Connection channel )
	{
		var player = EnsurePlayer( channel );
		ChatAll( $"{channel.DisplayName} has connected to the server." );

		if ( State == RoundState.Waiting || State == RoundState.Hiding )
			SpawnPlayer( player );
	}

	void Component.INetworkListener.OnDisconnected( Connection channel )
	{
		ChatAll( $"{channel.DisplayName} has left the server." );

		foreach ( var p in PhPlayer.All.Where( x => x.Network.Owner == channel ).ToList() )
			p.GameObject.Destroy();
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost ) return;

		RunScheduled();
		UpdateAdminFlags();

		var remaining = Math.Max( 0f, _stateEndsAt - Time.Now );
		TimeLeft = remaining;

		switch ( State )
		{
			case RoundState.Waiting:
				TickWaiting();
				break;

			case RoundState.Hiding:
				if ( remaining <= 0 )
					BeginSeeking();
				else
					CheckRoundEnd();
				TickAutoTaunt();
				break;

			case RoundState.Seeking:
				if ( remaining <= 0 )
				{
					// GM:RoundTimerEnd - time ran out, props survived
					EndRound( Team.Props, "Props win! (time is up)" );
					break;
				}
				CheckRoundEnd();
				TickAutoTaunt();
				break;

			case RoundState.PostRound:
				if ( remaining <= 0 )
				{
					if ( RoundNumber >= RoundLimit )
						EndGame();
					else if ( !EnoughPlayers() )
						BackToWaiting();
					else
						StartRound();
				}
				break;

			case RoundState.GameOver:
				if ( remaining <= 0 )
					ResetGame();
				break;
		}
	}

	void SetState( RoundState state, float duration )
	{
		State = state;
		_stateEndsAt = Time.Now + duration;
		TimeLeft = duration;
	}

	// ---- Round flow ----

	int CountOnTeam( Team team ) => PhPlayer.All.Count( x => x.Team == team );

	bool EnoughPlayers()
	{
		var hunters = CountOnTeam( Team.Hunters );
		var props = CountOnTeam( Team.Props );

		if ( !PhConfig.WaitForPlayers )
			return hunters + props > 0;

		var min = Math.Max( 1, PhConfig.MinPlayersPerTeam );
		return hunters >= min && props >= min;
	}

	void TickWaiting()
	{
		// Keep everyone alive while we wait so people can mess about
		foreach ( var p in PhPlayer.All.Where( x => x.Team.IsPlaying() && !x.IsAlive ) )
			SpawnPlayer( p );

		if ( EnoughPlayers() )
			StartRound();
	}

	void BackToWaiting()
	{
		ClearScheduled();
		Banner = null;
		RoundNumber = 0;
		SetState( RoundState.Waiting, 0 );
		ChatAll( "Not enough players, waiting for more to join." );
	}

	void ResetGame()
	{
		HunterScore = 0;
		PropScore = 0;
		RoundNumber = 0;
		foreach ( var p in PhPlayer.All ) { p.Kills = 0; p.Deaths = 0; }
		if ( EnoughPlayers() ) StartRound(); else BackToWaiting();
	}

	void StartRound( bool allowSwap = true )
	{
		_roundId++;
		ClearScheduled();

		RoundLimit = PhConfig.RoundsPerMap;
		RoundNumber++;

		// GM:OnPreRoundStart - swap teams every round (not on the first one)
		if ( allowSwap && PhConfig.SwapTeamsEveryRound && RoundNumber > 1 )
		{
			foreach ( var p in PhPlayer.All.Where( x => x.Team.IsPlaying() ) )
				p.Team = p.Team.Opposite();

			ChatAll( "Teams have been swapped!" );
		}

		if ( PhConfig.AutoTeamBalance )
			BalanceTeams();

		Banner = null;
		PhAchievements.OnRoundStarted();

		foreach ( var p in PhPlayer.All )
		{
			p.ResetForRound();

			if ( p.Team.IsPlaying() )
				SpawnPlayer( p );
		}

		var hunterCount = CountOnTeam( Team.Hunters );
		if ( hunterCount >= 4 )
		{
			var (min, max) = hunterCount > 8 ? (3, 7) : (1, 3);
			foreach ( var p in PhPlayer.All.Where( x => x.Team == Team.Props ) )
				p.Armour = Game.Random.Next( min, max + 1 ) * 15;
		}

		_roundHadHunters = PhPlayer.All.Any( x => x.Team == Team.Hunters && x.IsAlive );
		_roundHadProps = PhPlayer.All.Any( x => x.Team == Team.Props && x.IsAlive );

		var blind = Math.Clamp( PhConfig.BlindTime, 0, PhConfig.RoundTime );
		_roundEndsAt = Time.Now + PhConfig.RoundTime;
		SetState( RoundState.Hiding, blind );

		ChatAll( $"Round {RoundNumber} of {RoundLimit}. Props have {blind} seconds to hide!" );
	}

	float _roundEndsAt;

	void BeginSeeking()
	{
		State = RoundState.Seeking;
		_stateEndsAt = _roundEndsAt;
		ChatAll( "Ready or not, here we come!" );
	}

	bool _roundHadHunters, _roundHadProps;

	/// <summary>GM:CheckPlayerDeathRoundEnd</summary>
	void CheckRoundEnd()
	{
		var hunters = PhPlayer.All.Count( x => x.Team == Team.Hunters && x.IsAlive );
		var props = PhPlayer.All.Count( x => x.Team == Team.Props && x.IsAlive );

		var huntersOut = _roundHadHunters && hunters == 0;
		var propsOut = _roundHadProps && props == 0;

		if ( huntersOut && propsOut )
			EndRound( Team.None, "Draw, everyone loses!" );
		else if ( propsOut )
			EndRound( Team.Hunters, "Hunters win!" );
		else if ( huntersOut )
			EndRound( Team.Props, "Props win!" );
	}

	void EndRound( Team winner, string message )
	{
		if ( !InRound ) return;

		ClearScheduled();

		if ( winner == Team.Hunters ) HunterScore++;
		if ( winner == Team.Props ) PropScore++;

		Banner = message;
		BannerTeam = winner;
		SetState( RoundState.PostRound, PhConfig.PostRoundTime );

		Log.Info( $"Round result: {message}" );
		ChatAll( message );
		PhAchievements.OnRoundEnded( winner );

		PlayGlobalSound( winner switch
		{
			Team.Hunters => "sounds/misc/ph_hunterwin.wav",
			Team.Props => "sounds/misc/ph_propwin.wav",
			_ => Game.Random.Next( 2 ) == 0 ? "sounds/misc/ph_rounddraw_1.wav" : "sounds/misc/ph_rounddraw_2.wav",
		} );
	}

	void EndGame()
	{
		var result = HunterScore == PropScore ? "It's a tie!"
			: HunterScore > PropScore ? "Hunters win the map!" : "Props win the map!";

		Banner = $"Game over - {result}  ({HunterScore} : {PropScore})";
		BannerTeam = HunterScore == PropScore ? Team.None : HunterScore > PropScore ? Team.Hunters : Team.Props;
		SetState( RoundState.GameOver, 15 );
		ChatAll( Banner + " A new game starts in 15 seconds." );
	}

	/// <summary>Host: called by PhPlayer when it dies</summary>
	internal void OnPlayerKilled( PhPlayer victim, PhPlayer attacker, string weapon )
	{
		var killerName = attacker.IsValid() && attacker != victim ? attacker.DisplayName : null;
		BroadcastKill( killerName, attacker?.Team ?? Team.None, victim.DisplayName, victim.Team, weapon ?? "" );

		CheckRoundEnd();
	}

	// ---- Teams & spawning ----

	PhPlayer EnsurePlayer( Connection connection )
	{
		var existing = PhPlayer.All.FirstOrDefault( x => x.Network.Owner == connection );
		if ( existing.IsValid() ) return existing;

		return PhPlayer.Create( connection, PickTeamForNewPlayer() );
	}

	Team PickTeamForNewPlayer()
	{
		var hunters = CountOnTeam( Team.Hunters );
		var props = CountOnTeam( Team.Props );

		// Fill props first so the first player can hide around while waiting
		return hunters < props ? Team.Hunters : Team.Props;
	}

	/// <summary>GM:CheckTeamBalance - move random players off the bigger team until it's within one</summary>
	void BalanceTeams()
	{
		while ( true )
		{
			var hunters = PhPlayer.All.Where( x => x.Team == Team.Hunters ).ToList();
			var props = PhPlayer.All.Where( x => x.Team == Team.Props ).ToList();

			if ( Math.Abs( hunters.Count - props.Count ) <= 1 )
				return;

			var bigger = hunters.Count > props.Count ? hunters : props;
			var mover = bigger[Game.Random.Next( bigger.Count )];
			mover.Team = mover.Team.Opposite();
			mover.Notify( $"You have been moved to {mover.Team.Title()} to balance the teams." );
		}
	}

	/// <summary>Host: puts a player into the world, alive, at a spawn point for their team</summary>
	public void SpawnPlayer( PhPlayer player )
	{
		if ( !Networking.IsHost || !player.IsValid() || !player.Team.IsPlaying() ) return;

		player.Respawn( FindSpawn( player.Team ) );
	}

	Transform FindSpawn( Team team )
	{
		var tag = team == Team.Hunters ? "hunters" : "props";
		var all = Scene.GetAllComponents<SpawnPoint>().ToList();
		var teamSpawns = all.Where( x => x.GameObject.Tags.Has( tag ) ).ToList();
		var spawns = teamSpawns.Count > 0 ? teamSpawns : all;

		if ( spawns.Count == 0 )
			return new Transform( Vector3.Up * 64 );

		// Prefer the spawn point with the fewest living players near it
		var alive = PhPlayer.All.Where( x => x.IsAlive ).Select( x => x.WorldPosition ).ToList();
		var best = spawns
			.OrderBy( s => alive.Count( p => p.Distance( s.WorldPosition ) < 64 ) )
			.ThenBy( _ => Game.Random.Next() )
			.First();

		return best.WorldTransform;
	}

	/// <summary>Console command: join the spectators / rejoin a team</summary>
	[ConCmd( "ph_spectate" )]
	public static void SpectateCommand()
	{
		Current?.ToggleSpectate();
	}

	[Rpc.Host]
	void ToggleSpectate()
	{
		var player = PhPlayer.All.FirstOrDefault( x => x.Network.Owner == Rpc.Caller );
		if ( !player.IsValid() ) return;

		MovePlayer( player, player.Team == Team.Spectator ? PickTeamForNewPlayer() : Team.Spectator );
	}

	// ---- Auto taunt (sv_autotaunt.lua) ----

	void TickAutoTaunt()
	{
		foreach ( var p in PhPlayer.All.Where( x => x.Team == Team.Props && x.IsAlive ) )
		{
			if ( !PhConfig.AutoTauntEnabled )
			{
				p.AutoTauntIn = -1;
				continue;
			}

			var left = p.LastTauntTime + PhConfig.AutoTauntDelay - Time.Now;
			p.AutoTauntIn = MathF.Max( 0, left );

			if ( left <= 0 )
				p.PlayRandomTaunt( auto: true );
		}
	}

	// ---- Messages & sounds ----

	/// <summary>Host: print a line in everyone's chat</summary>
	public void ChatAll( string message ) => ChatRpc( message );

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void ChatRpc( string message )
	{
		Sandbox.Platform.Chat.AddText( $"[PH: Enhanced] {message}" );
	}

	/// <summary>Host: play a non-positional sound for everyone</summary>
	public void PlayGlobalSound( string path ) => GlobalSoundRpc( path );

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void GlobalSoundRpc( string path )
	{
		PlayUiSound( path );
	}

	public static void PlayUiSound( string path, float volume = 1f )
	{
		var file = SoundFile.Load( path );
		if ( file is null ) return;

		var handle = Sound.PlayFile( file, volume );
		if ( !handle.IsValid() ) return;
		handle.ListenLocal = true;
		handle.Position = Vector3.Zero;
		handle.SpacialBlend = 0;
		handle.OcclusionEnabled = false;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void BroadcastKill( string killer, Team killerTeam, string victim, Team victimTeam, string weapon )
	{
		KillFeed.Add( killer, killerTeam, victim, victimTeam, weapon );
	}

	// ---- Delayed actions (replacement for timer.Simple). Cleared every round. ----

	readonly List<(float At, int Round, Action Action)> _scheduled = new();

	/// <summary>Host: run an action after a delay, unless the round ends first</summary>
	public void Schedule( float delay, Action action )
	{
		_scheduled.Add( (Time.Now + delay, _roundId, action) );
	}

	void RunScheduled()
	{
		if ( _scheduled.Count == 0 ) return;

		var due = _scheduled.Where( x => x.At <= Time.Now ).ToList();
		_scheduled.RemoveAll( x => x.At <= Time.Now );

		foreach ( var item in due.Where( x => x.Round == _roundId ) )
		{
			try { item.Action(); }
			catch ( Exception e ) { Log.Warning( $"Scheduled action failed: {e}" ); }
		}
	}

	void ClearScheduled() => _scheduled.Clear();
}
