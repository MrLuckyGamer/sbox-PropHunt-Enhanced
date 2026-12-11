/// <summary>One per connection, kept for the whole session (team, score) and respawned each round</summary>
public sealed partial class PhPlayer : Component, Component.IDamageable
{
	public static IEnumerable<PhPlayer> All => Game.ActiveScene?.GetAllComponents<PhPlayer>() ?? Enumerable.Empty<PhPlayer>();

	/// <summary>The player this client controls, or null</summary>
	public static PhPlayer Local => All.FirstOrDefault( x => !x.IsProxy );

	[Sync( SyncFlags.FromHost )] public Team Team { get; set; }

	/// <summary>Can use the admin menu</summary>
	[Sync( SyncFlags.FromHost )] public bool IsAdmin { get; set; }
	[Sync( SyncFlags.FromHost )] public bool IsAlive { get; set; }

	/// <summary>Goes up every respawn, so the HUD can tell a new life began</summary>
	[Sync( SyncFlags.FromHost )] public int LifeId { get; set; }

	[Sync( SyncFlags.FromHost )] public float Health { get; set; } = 100;
	[Sync( SyncFlags.FromHost )] public float MaxHealth { get; set; } = 100;
	[Sync( SyncFlags.FromHost )] public float Armour { get; set; }
	public float MaxArmour => 255;

	[Sync( SyncFlags.FromHost )] public int Kills { get; set; }
	[Sync( SyncFlags.FromHost )] public int Deaths { get; set; }

	/// <summary>Who killed us last, for the freeze cam</summary>
	[Sync( SyncFlags.FromHost )] public GameObject KillerObject { get; set; }

	public PhPlayer Killer
	{
		get => KillerObject.IsValid() ? KillerObject.GetComponent<PhPlayer>() : null;
		set => KillerObject = value.IsValid() ? value.GameObject : null;
	}

	/// <summary>Seconds until the next auto taunt (props), -1 when disabled</summary>
	[Sync( SyncFlags.FromHost )] public float AutoTauntIn { get; set; } = -1;

	public string DisplayName => Network.Owner?.DisplayName ?? GameObject.Name;
	public Connection Connection => Network.Owner;

	public PlayerController Controller => _controller ??= GetComponent<PlayerController>();
	PlayerController _controller;

	public HunterWeapons Weapons => _weapons ??= GetComponent<HunterWeapons>();
	HunterWeapons _weapons;

	public GameObject BodyObject => GameObject.Children.FirstOrDefault( x => x.Name == "Body" );
	public GameObject DisguiseObject => GameObject.Children.FirstOrDefault( x => x.Name == "Disguise" );

	/// <summary>Hunters are blinded and frozen during the hiding phase</summary>
	public bool IsBlind => Team == Team.Hunters && IsAlive && (PropHuntGame.Current?.HuntersBlind ?? false);

	/// <summary>Local time we died at (client side, for the freeze cam)</summary>
	public RealTimeSince TimeSinceDeath { get; private set; }
	public Vector3 DeathEyePosition { get; private set; }

	/// <summary>Host: build the player object for a connection and hand it to them</summary>
	public static PhPlayer Create( Connection connection, Team team )
	{
		var go = new GameObject( false, connection.DisplayName );
		go.Tags.Add( "player" );

		var body = new GameObject( go, true, "Body" );
		var skinned = body.AddComponent<SkinnedModelRenderer>();
		skinned.Model = Model.Load( PhConfig.HunterModel );
		skinned.CreateBoneObjects = true; // so weapons can be attached to the hand bone

		// The player's own s&box avatar
		var dresser = body.AddComponent<Dresser>();
		dresser.BodyTarget = skinned;
		dresser.Source = Dresser.ClothingSource.OwnerConnection;
		body.AddComponent<PhOutfit>().Dresser = dresser;

		var disguise = new GameObject( go, true, "Disguise" );
		var renderer = disguise.AddComponent<ModelRenderer>();
		renderer.Model = Model.Load( PhConfig.DefaultPropModel );
		disguise.LocalScale = PhConfig.DefaultPropScale;

		var controller = go.AddComponent<PlayerController>();
		controller.Renderer = skinned;
		controller.ThirdPerson = false;

		var player = go.AddComponent<PhPlayer>();
		player.Team = team;
		player.IsAlive = false;

		go.AddComponent<HunterWeapons>();
		go.AddComponent<PhVoice>();

		go.NetworkSpawn( connection );
		go.Network.SetOwnerTransfer( OwnerTransfer.Fixed );

		return player;
	}

	protected override void OnStart()
	{
		_wasAlive = IsAlive;
		ApplyLifeState( force: true );
	}

	protected override void OnUpdate()
	{
		ApplyLifeState();
		UpdateDisguiseVisual();
		UpdateTauntSound();
		UpdateFlashlight();

		if ( !IsProxy )
			UpdateOwner();
	}

	// ---- Life state - each client shows/hides things from the synced values ----

	bool _wasAlive;
	(bool Alive, Team Team, bool Disguised)? _appliedLife;

	/// <summary>Props look like the player model until they pick a prop (like PH:E did)</summary>
	public bool IsDisguised => Team == Team.Props && !string.IsNullOrEmpty( DisguiseModel );

	void ApplyLifeState( bool force = false )
	{
		if ( _wasAlive && !IsAlive )
		{
			TimeSinceDeath = 0;
			DeathEyePosition = Controller.IsValid() ? Controller.EyePosition : WorldPosition + Vector3.Up * 64;
		}
		_wasAlive = IsAlive;

		var alive = IsAlive && Team.IsPlaying();
		var disguised = IsDisguised;
		var state = (alive, Team, disguised);
		if ( !force && _appliedLife == state ) return;
		_appliedLife = state;

		var showBody = alive && !disguised;

		var aPose = showBody && Team == Team.Props;

		var controller = Controller;
		if ( controller.IsValid() )
		{
			controller.Enabled = alive;
			if ( controller.Body.IsValid() ) controller.Body.Enabled = alive;
			if ( controller.ColliderObject.IsValid() ) controller.ColliderObject.Enabled = alive;
			controller.UseAnimatorControls = showBody && !aPose;

			if ( controller.Renderer.IsValid() )
				controller.Renderer.UseAnimGraph = !aPose;
		}

		var body = BodyObject;
		if ( body.IsValid() ) body.Enabled = showBody;

		var disguise = DisguiseObject;
		if ( disguise.IsValid() ) disguise.Enabled = alive && disguised;

		// force the hull to be rebuilt for the new team
		_appliedDisguise = null;
	}

	// ---- Owner: input, camera, movement settings ----

	void UpdateOwner()
	{
		var c = Controller;
		if ( !c.IsValid() || !IsAlive || !Team.IsPlaying() ) return;

		var locked = IsBlind;

		c.UseInputControls = !locked;
		c.UseLookControls = !IsBlind;
		if ( locked ) c.WishVelocity = 0;

		var menuOpen = PhUi.BlocksGameplay;

		if ( !menuOpen && Input.Pressed( "Flashlight" ) ) ToggleFlashlight();

		if ( Team == Team.Props )
		{
			// class_prop.lua: walk 250 / run 275
			c.WalkSpeed = 250;
			c.RunSpeed = 275;
			c.JumpSpeed = DefaultJumpSpeed * PhConfig.PropJumpPower;
			c.ThirdPerson = true;
			c.ToggleCameraModeButton = "";

			if ( !locked && !menuOpen )
			{
				if ( Input.Pressed( "attack1" ) ) TryDisguise();
				if ( Input.Pressed( "attack2" ) ) RequestRandomTaunt( Input.Down( "Run" ) );
				if ( Input.Pressed( "Reload" ) ) ToggleRotationLock();
			}

			if ( !RotationLocked )
				DisguiseYaw = c.EyeAngles.yaw;
		}
		else
		{
			// class_hunter.lua: walk 230 / run 290
			c.WalkSpeed = 230;
			c.RunSpeed = 290;
			c.JumpSpeed = DefaultJumpSpeed * PhConfig.HunterJumpPower;
			c.ThirdPerson = false;
			c.ToggleCameraModeButton = "";
		}

		if ( !menuOpen && Input.Pressed( "Taunt" ) ) RequestRandomTaunt( Input.Down( "Run" ) );
	}

	/// <summary>PlayerController's default jump speed (MovementMath.JumpSpeed is internal).</summary>
	const float DefaultJumpSpeed = 268.33f;

	/// <summary>Where the local player is aiming from: the camera in third person, the eyes otherwise</summary>
	Ray AimRay()
	{
		var cam = Scene.Camera;
		if ( Controller.ThirdPerson && cam.IsValid() )
			return new Ray( cam.WorldPosition, cam.WorldRotation.Forward );

		return new Ray( Controller.EyePosition, Controller.EyeAngles.Forward );
	}

	// ---- Host: damage, death, respawn ----

	void Component.IDamageable.OnDamage( in DamageInfo damage )
	{
		var attacker = damage.Attacker?.GetComponentInParent<PhPlayer>();
		TakeDamage( damage.Damage, attacker, damage.Weapon?.Name );
	}

	/// <summary>Host: hurt this player</summary>
	public void TakeDamage( float amount, PhPlayer attacker, string weapon )
	{
		if ( !Networking.IsHost || !IsAlive || amount <= 0 ) return;
		if ( !(PropHuntGame.Current?.InRound ?? false) ) return;

		// No friendly fire
		if ( attacker.IsValid() && attacker != this && attacker.Team == Team ) return;

		if ( Team == Team.Props && Armour >= 10 )
		{
			amount = MathF.Round( amount / 2 );
			Armour = MathF.Max( 0, Armour - 20 );
		}

		Health -= amount;
		PhAchievements.OnDamaged( this, attacker );

		if ( Health <= 0 )
			Kill( attacker, weapon );
	}

	/// <summary>Host: kill this player</summary>
	public void Kill( PhPlayer attacker, string weapon, bool silent = false )
	{
		if ( !Networking.IsHost || !IsAlive ) return;

		Health = 0;
		Armour = 0;
		IsAlive = false;
		Deaths++;
		Killer = attacker.IsValid() && attacker != this ? attacker : null;
		AutoTauntIn = -1;

		if ( Killer.IsValid() )
		{
			Killer.Kills++;

			// ph_hunter_kill_bonus
			if ( Killer.Team == Team.Hunters && Team == Team.Props )
				Killer.Health = Math.Clamp( Killer.Health + PhConfig.HunterKillBonus, 1, 100 );

			Log.Info( $"{Killer.DisplayName} found and killed {DisplayName}" );
		}

		PhAchievements.OnKilled( this, attacker, weapon );

		if ( !silent )
			PropHuntGame.Current?.OnPlayerKilled( this, attacker, weapon );
	}

	/// <summary>Host: called at the start of each round, before spawning</summary>
	public void ResetForRound()
	{
		if ( IsAlive ) IsAlive = false;
		Killer = null;
	}

	/// <summary>Host: bring this player back to life at a spawn point</summary>
	public void Respawn( Transform spawn )
	{
		if ( !Networking.IsHost ) return;

		Health = 100;
		MaxHealth = 100;
		Armour = 0;
		Killer = null;
		ResetDisguise();
		LastTauntTime = Time.Now;
		AutoTauntIn = Team == Team.Props && PhConfig.AutoTauntEnabled ? PhConfig.AutoTauntDelay : -1;

		Weapons?.ResetLoadout();

		LifeId++;
		IsAlive = true;
		TeleportTo( spawn.Position, spawn.Rotation.Yaw() );

		// No spawn message: the HUD shows the role splash and key hints instead
	}

	/// <summary>Host → owner: move the player</summary>
	[Rpc.Owner( NetFlags.HostOnly )]
	public void TeleportTo( Vector3 position, float yaw )
	{
		WorldPosition = position;
		GameObject.Network.ClearInterpolation();

		var c = Controller;
		if ( c.IsValid() )
		{
			c.EyeAngles = new Angles( 0, yaw, 0 );
			if ( c.Body.IsValid() ) c.Body.Velocity = 0;
		}

		RotationLocked = false;
		DisguiseYaw = yaw;
	}

	/// <summary>Host: print a line in this player's chat only</summary>
	[Rpc.Owner( NetFlags.HostOnly )]
	public void Notify( string message )
	{
		Sandbox.Platform.Chat.AddText( $"[PH: Enhanced] {message}" );
		PhUi.AddToast( message );
	}

	/// <summary>Host: play a non-positional sound for this player only (Player:PlaySoundLocal)</summary>
	[Rpc.Owner( NetFlags.HostOnly )]
	public void PlaySoundLocal( string path )
	{
		PropHuntGame.PlayUiSound( path );
	}

	bool CallerIsOwner => Rpc.Caller is null || Rpc.Caller == Network.Owner;
}
