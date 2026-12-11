/// <summary>Taunts</summary>
public sealed partial class PhPlayer
{
	/// <summary>Host time of the last taunt, drives the auto taunt</summary>
	public float LastTauntTime { get; set; }

	float _nextRandomTaunt;
	float _nextMenuTaunt;
	string _lastTauntPath;

	SoundHandle _tauntSound;

	/// <summary>Owner-side guess of when taunts are ready again, for the HUD</summary>
	public RealTimeUntil LocalRandomTauntReady { get; private set; }
	public RealTimeUntil LocalMenuTauntReady { get; private set; }

	/// <summary>Owner: F4 / right click (props)</summary>
	public void RequestRandomTaunt( bool randomPitch = false )
	{
		if ( !CanTaunt() || !LocalRandomTauntReady ) return;

		LocalRandomTauntReady = PhConfig.NormalTauntDelay;
		ServerRandomTaunt( randomPitch );
	}

	/// <summary>Owner: a taunt picked in the C menu</summary>
	public void RequestTaunt( string path )
	{
		if ( !CanTaunt() ) return;

		if ( !LocalMenuTauntReady )
		{
			PhUi.AddToast( $"Wait {MathF.Ceiling( (float)LocalMenuTauntReady.Relative )}s before the next taunt." );
			return;
		}

		LocalMenuTauntReady = PhConfig.CustomTauntDelay;
		LocalRandomTauntReady = PhConfig.NormalTauntDelay;
		ServerMenuTaunt( path );
	}

	[Rpc.Host]
	void ServerRandomTaunt( bool randomPitch )
	{
		if ( !CallerIsOwner ) return;
		if ( Time.Now < _nextRandomTaunt ) return;

		_nextRandomTaunt = Time.Now + PhConfig.NormalTauntDelay;
		PlayRandomTaunt( auto: false, randomPitch );
	}

	[Rpc.Host]
	void ServerMenuTaunt( string path )
	{
		if ( !CallerIsOwner ) return;
		if ( !CanTaunt() ) return;

		if ( !Taunts.IsValid( Team, path ) )
		{
			Notify( "That taunt you selected does not exist on the server!" );
			return;
		}

		if ( Time.Now < _nextMenuTaunt )
		{
			Notify( "Please wait a few seconds...!" );
			return;
		}

		_nextMenuTaunt = Time.Now + PhConfig.CustomTauntDelay;
		_nextRandomTaunt = Time.Now + PhConfig.NormalTauntDelay;
		PhAchievements.OnTaunted( this );
		PlayTaunt( path, 1f );
	}

	bool CanTaunt() => IsAlive && Team.IsPlaying()
		&& PropHuntGame.Current?.State is RoundState.Waiting or RoundState.Hiding or RoundState.Seeking;

	/// <summary>Host: play a random taunt for this player's team</summary>
	public void PlayRandomTaunt( bool auto, bool randomPitch = false )
	{
		if ( !Networking.IsHost || !CanTaunt() ) return;

		var taunt = Taunts.Random( Team, _lastTauntPath );
		if ( taunt is null ) return;

		var pitch = 1f;
		if ( randomPitch && PhConfig.TauntPitchAllowed )
			pitch = Game.Random.Next( PhConfig.TauntPitchMin, PhConfig.TauntPitchMax + 1 ) / 100f;

		if ( !auto )
		{
			_lastTauntPath = taunt.Path;
			PhAchievements.OnTaunted( this ); // auto-taunts don't count
		}
		PlayTaunt( taunt.Path, pitch );
	}

	void PlayTaunt( string path, float pitch )
	{
		LastTauntTime = Time.Now;
		BroadcastTaunt( path, pitch );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void BroadcastTaunt( string path, float pitch )
	{
		var file = SoundFile.Load( path );
		if ( file is null ) return;

		if ( _tauntSound.IsValid() ) _tauntSound.Stop();

		_tauntSound = Sound.PlayFile( file, 1f, pitch );
		if ( !_tauntSound.IsValid() ) return;

		if ( IsLocalViewer )
		{
			_tauntSound.ListenLocal = true;
			_tauntSound.Position = Vector3.Zero;
			_tauntSound.SpacialBlend = 0f;
			return;
		}

		_tauntSound.Position = TauntPosition;
	}

	bool IsLocalViewer => !IsProxy;

	Vector3 TauntPosition => WorldPosition + Vector3.Up * (HullSize.z * 0.5f);

	void UpdateTauntSound()
	{
		if ( !_tauntSound.IsValid() ) return;

		if ( !IsAlive )
		{
			// Dying cuts you off mid-sentence, as it should
			_tauntSound.Stop( 0.1f );
			_tauntSound = null;
			return;
		}

		if ( !IsLocalViewer )
			_tauntSound.Position = TauntPosition;
	}
}
