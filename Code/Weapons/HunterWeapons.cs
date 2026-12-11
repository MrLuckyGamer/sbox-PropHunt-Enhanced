/// <summary>Stats and assets for one hunter weapon</summary>
public sealed record WeaponDef(
	string Name,
	float Damage,
	int Pellets,
	float Spread,
	float FireDelay,
	int ClipSize,
	int StartReserve,
	float Range,
	bool Automatic,
	bool Melee,
	float ReloadTime,
	string ViewModel,
	string ViewGraph,
	string WorldModel,
	string HoldType,
	string[] ShootSounds,
	string ReloadSound,
	string HitSound = null,
	float ShellTime = 0f,
	string ReloadFinishSound = null,
	string BoltSound = null )
{
	/// <summary>Loads one shell at a time instead of a whole magazine</summary>
	public bool Incremental => ShellTime > 0f;

	/// <summary>Bolt-action: works the bolt after each shot, when the trigger is let go</summary>
	public bool BoltAction => BoltSound is not null;
}

/// <summary>Hunter loadout and shooting</summary>
public sealed class HunterWeapons : Component, ICameraModifier
{
	const string Arms = "weapons/shared/first_person/v_first_person_arms_human.vmdl";
	const string Revolver = "weapons/magnum/sounds/revolver_shoot.sound";

	// Same weapons as the Sandbox game: crowbar, USP pistol, MP5, Spaghelli shotgun, M700 sniper
	public static readonly WeaponDef[] Loadout =
	{
		new( "Crowbar", 25, 1, 0f, 0.45f, -1, 0, 80, false, true, 0,
			"weapons/crowbar/v_crowbar.vmdl", "weapons/crowbar/animations/crowbar.ag", "weapons/crowbar/w_crowbar.vmdl", "melee",
			new[] { "weapons/crowbar/sounds/crowbar.swing.sound" }, null, "weapons/crowbar/sounds/crowbar.hit.sound" ),

		new( "Pistol", 14, 1, 0.012f, 0.14f, 17, 68, 4096, false, false, 1.5f,
			"weapons/usp/v_usp.vmdl", "weapons/usp/animations/usp.ag", "weapons/usp/w_usp.vmdl", "pistol",
			new[] { "weapons/usp/sounds/glock_shoot.sound" }, "weapons/usp/sounds/reload/pistol_mag_in.sound" ),

		new( "SMG", 12, 1, 0.035f, 0.09f, 30, 180, 4096, true, false, 1.8f,
			"weapons/mp5/v_mp5.vmdl", "weapons/mp5/animations/mp5.ag", "weapons/mp5/w_mp5.vmdl", "smg",
			new[] { "weapons/mp5/sounds/mp5_shoot.sound" }, "weapons/m4a1/sounds/reload/m4a1_mag_in.sound" ),

		new( "Shotgun", 9, 8, 0.08f, 0.8f, 6, 30, 2048, false, false, 2.4f,
			"weapons/shotgun/v_spaghellim4.vmdl", "weapons/shotgun/animations/shotgun.ag", "weapons/shotgun/w_spaghellim4.vmdl", "shotgun",
			new[] { "weapons/shotgun/sounds/shotgun_shoot.sound", Revolver }, "weapons/shotgun/sounds/shotgun_load.sound",
			ShellTime: 0.5f, ReloadFinishSound: "weapons/shotgun/sounds/shotgun_cock.sound" ),

		new( "Sniper", 100, 1, 0.002f, 1.3f, 5, 15, 8192, false, false, 2.5f,
			"weapons/m700/v_m700.vmdl", "weapons/sniper/animations/sniper.ag", "weapons/m700/w_m700.vmdl", "rifle",
			new[] { "weapons/sniper/sounds/m700_shot.sound", Revolver }, "weapons/sniper/sounds/sniper_mag_in.sound",
			BoltSound: "weapons/sniper/sounds/sniper_bolt_pull.sound" ),
	};

	public const int SmgSlot = 2;

	[Sync( SyncFlags.FromHost )] public NetList<int> Clip { get; set; } = new();
	[Sync( SyncFlags.FromHost )] public NetList<int> Reserve { get; set; } = new();
	[Sync( SyncFlags.FromHost )] public bool IsReloading { get; set; }

	/// <summary>Owner picks the weapon</summary>
	[Sync] public int ActiveSlot { get; set; } = SmgSlot;

	public PhPlayer Player => _player ??= GetComponent<PhPlayer>();
	PhPlayer _player;

	public int SlotCount => Loadout.Length;
	public WeaponDef Get( int slot ) => slot >= 0 && slot < Loadout.Length ? Loadout[slot] : null;
	public WeaponDef Active => Get( ActiveSlot ) ?? Loadout[0];

	bool HoldingWeapon => Player.IsValid() && Player.IsAlive && Player.Team == Team.Hunters;
	bool CanUse => HoldingWeapon && !Player.IsBlind;

	// ---- Owner input ----

	TimeSince _timeSinceLocalFire;

	protected override void OnUpdate()
	{
		UpdateWorldModel();
		UpdateViewModel();

		if ( !IsProxy )
			UpdateAiming();

		if ( IsProxy || !CanUse || PhUi.BlocksGameplay ) return;

		for ( var i = 0; i < SlotCount; i++ )
		{
			if ( Input.Pressed( $"Slot{i + 1}" ) ) ActiveSlot = i;
		}

		if ( Input.MouseWheel.y != 0 || Input.Pressed( "SlotNext" ) || Input.Pressed( "SlotPrev" ) )
		{
			var dir = Input.Pressed( "SlotPrev" ) || Input.MouseWheel.y > 0 ? -1 : 1;
			ActiveSlot = (ActiveSlot + dir + SlotCount) % SlotCount;
		}

		var weapon = Active;

		// Sniper: work the bolt when the trigger is released (like Sandbox)
		if ( _boltPending && (_boltSlot != ActiveSlot || !weapon.BoltAction) )
			_boltPending = false;
		if ( _boltPending && !Input.Down( "attack1" ) )
		{
			_boltPending = false;
			ViewModelTrigger( "b_reload_bolt" );
			BoltEffects( ActiveSlot );
		}

		if ( Input.Pressed( "Reload" ) && !weapon.Melee )
			RequestReload( ActiveSlot );

		var wantsFire = weapon.Automatic ? Input.Down( "attack1" ) : Input.Pressed( "attack1" );

		if ( IsReloading && weapon.Incremental && Input.Pressed( "attack1" ) && ClipOf( ActiveSlot ) > 0 )
		{
			RequestStopReload();
			return;
		}

		if ( !wantsFire || _timeSinceLocalFire < weapon.FireDelay || IsReloading ) return;

		if ( !weapon.Melee && ClipOf( ActiveSlot ) <= 0 )
		{
			if ( Input.Pressed( "attack1" ) ) RequestReload( ActiveSlot );
			return;
		}

		_timeSinceLocalFire = 0;

		var controller = Player.Controller;
		var origin = controller.EyePosition;
		var forward = controller.EyeAngles.Forward;

		PlaySound( weapon.ShootSounds, origin );
		ViewModelTrigger( "b_attack" );
		if ( weapon.BoltAction )
		{
			_boltPending = true;
			_boltSlot = ActiveSlot;
		}
		if ( !weapon.Melee )
			controller.EyeAngles += new Angles( -Game.Random.Float( 0.2f, 0.6f ), Game.Random.Float( -0.2f, 0.2f ), 0 );

		ServerFire( ActiveSlot, origin, forward );
	}

	bool _boltPending;
	int _boltSlot = -1;

	/// <summary>Bolt pull sound for everyone (the owner's viewmodel animates locally)</summary>
	[Rpc.Broadcast]
	void BoltEffects( int slot )
	{
		var def = Get( slot );
		if ( def?.BoltSound is null ) return;
		PlaySound( new[] { def.BoltSound }, WorldPosition + Vector3.Up * 50 );
	}

	int ClipOf( int slot ) => slot >= 0 && slot < Clip.Count ? Clip[slot] : 0;
	public int ClipFor( int slot ) => ClipOf( slot );

	// ---- Host ----

	TimeSince _timeSinceServerFire;
	TimeUntil _reloadDone;
	int _reloadSlot = -1;

	/// <summary>Host: fresh ammo at spawn</summary>
	public void ResetLoadout()
	{
		IsReloading = false;
		_reloadSlot = -1;

		Clip.Clear();
		Reserve.Clear();
		for ( var i = 0; i < Loadout.Length; i++ )
		{
			var def = Loadout[i];
			Clip.Add( def.ClipSize < 0 ? 0 : def.ClipSize );
			Reserve.Add( def.StartReserve );
		}
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || !IsReloading ) return;

		var def = Get( _reloadSlot );
		if ( def is null || _reloadSlot >= Clip.Count )
		{
			IsReloading = false;
			return;
		}

		if ( def.Incremental )
		{
			// Swapped away, died, etc.
			if ( ActiveSlot != _reloadSlot || !CanUse )
			{
				FinishReload( false );
				return;
			}

			if ( !_reloadDone ) return;

			if ( Clip[_reloadSlot] < def.ClipSize && Reserve[_reloadSlot] > 0 )
			{
				Clip[_reloadSlot] += 1;
				Reserve[_reloadSlot] -= 1;
				ReloadShellEffects( _reloadSlot );
			}

			if ( Clip[_reloadSlot] >= def.ClipSize || Reserve[_reloadSlot] <= 0 )
				FinishReload( true );
			else
				_reloadDone = def.ShellTime;

			return;
		}

		if ( !_reloadDone ) return;

		IsReloading = false;
		var need = def.ClipSize - Clip[_reloadSlot];
		var take = Math.Min( need, Reserve[_reloadSlot] );
		Clip[_reloadSlot] += take;
		Reserve[_reloadSlot] -= take;
	}

	/// <summary>Host: end a shell-by-shell reload, playing the pump if the gun is still out</summary>
	void FinishReload( bool playFinish )
	{
		var slot = _reloadSlot;
		IsReloading = false;
		_reloadSlot = -1;
		ReloadFinishEffects( slot, playFinish );
	}

	[Rpc.Host]
	void RequestStopReload()
	{
		if ( Rpc.Caller is not null && Rpc.Caller != Network.Owner ) return;
		if ( !IsReloading || Get( _reloadSlot ) is not { Incremental: true } ) return;
		FinishReload( true );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void ReloadShellEffects( int slot )
	{
		var def = Get( slot );
		if ( def?.ReloadSound is not null )
			PlaySound( new[] { def.ReloadSound }, WorldPosition + Vector3.Up * 50 );

		if ( slot != ActiveSlot ) return;
		_viewGun?.Animation.Parameters.TrySet( "reload_duration", def?.ShellTime ?? 0.5f );
		ViewModelTrigger( "b_reloading_shell" );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void ReloadFinishEffects( int slot, bool playFinish )
	{
		if ( !playFinish || slot != ActiveSlot )
		{
			ViewModelTrigger( "b_reload_cancel" );
			return;
		}

		ViewModelTrigger( "b_reload_finish" );
		var def = Get( slot );
		if ( def?.ReloadFinishSound is not null )
			PlaySound( new[] { def.ReloadFinishSound }, WorldPosition + Vector3.Up * 50 );
	}

	[Rpc.Host]
	void RequestReload( int slot )
	{
		if ( Rpc.Caller is not null && Rpc.Caller != Network.Owner ) return;
		HostReload( slot );
	}

	/// <summary>Host: start reloading (via RPC from the owner)</summary>
	public void HostReload( int slot )
	{
		if ( !CanUse || IsReloading ) return;

		var def = Get( slot );
		if ( def is null || def.Melee || slot >= Clip.Count ) return;
		if ( Clip[slot] >= def.ClipSize || Reserve[slot] <= 0 ) return;

		IsReloading = true;
		_reloadSlot = slot;
		_reloadDone = def.Incremental ? def.ShellTime : def.ReloadTime;
		ReloadEffects( slot );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void ReloadEffects( int slot )
	{
		var def = Get( slot );
		BodyGesture( Player.Controller?.Renderer, "b_reload" );
		if ( def?.ReloadSound is null || def.Incremental ) return; // shell guns play it per shell
		PlaySound( new[] { def.ReloadSound }, WorldPosition + Vector3.Up * 50 );
	}

	[Rpc.Host]
	void ServerFire( int slot, Vector3 origin, Vector3 forward )
	{
		if ( Rpc.Caller is not null && Rpc.Caller != Network.Owner ) return;
		HostFire( slot, origin, forward );
	}

	/// <summary>Host: fire a weapon (via RPC from the owner)</summary>
	public void HostFire( int slot, Vector3 origin, Vector3 forward )
	{
		if ( !Networking.IsHost || !CanUse || IsReloading ) return;
		if ( !(PropHuntGame.Current?.State is RoundState.Seeking or RoundState.Waiting) ) return;

		var def = Get( slot );
		if ( def is null ) return;

		// Fire rate with a little slack for network jitter
		if ( _timeSinceServerFire < def.FireDelay * 0.8f ) return;

		// The eye can't be far from the body
		if ( origin.Distance( WorldPosition ) > 200 ) return;
		forward = forward.Normal;

		if ( !def.Melee )
		{
			if ( slot >= Clip.Count || Clip[slot] <= 0 ) return;
			Clip[slot]--;
		}

		_timeSinceServerFire = 0;

		var hitPlayer = false;
		var hitWorldProp = false;
		var meleeHit = false;
		var meleeHitPos = origin;

		for ( var i = 0; i < def.Pellets; i++ )
		{
			var dir = (forward + Vector3.Random * def.Spread * SpreadScale( def )).Normal;
			var trace = Scene.Trace.Ray( origin, origin + dir * def.Range )
				.IgnoreGameObjectHierarchy( GameObject )
				.WithoutTags( "trigger" );

			if ( def.Melee ) trace = trace.Radius( 6 );
			var tr = trace.Run();

			if ( !def.Melee )
				FireEffects( slot, origin, tr.Hit ? tr.EndPosition : origin + dir * def.Range, i == 0, false );

			if ( !tr.Hit || !tr.GameObject.IsValid() ) continue;

			meleeHit = true;
			meleeHitPos = tr.EndPosition;

			var victim = tr.GameObject.GetComponentInParent<PhPlayer>();
			if ( victim.IsValid() )
			{
				if ( victim != Player && victim.Team == Team.Props )
				{
					victim.TakeDamage( def.Damage, Player, def.Name );
					hitPlayer = true;
				}
				continue;
			}

			if ( DisguiseTarget.Find( tr.GameObject ) is { } target )
			{
				hitWorldProp = true;

				// Give the prop a shove, it's more satisfying
				tr.GameObject.GetComponentInParent<Rigidbody>()?.ApplyImpulseAt( tr.EndPosition, dir * def.Damage * 50 );
			}
		}

		if ( def.Melee )
			FireEffects( slot, origin, meleeHitPos, true, meleeHit );

		if ( hitWorldProp && !hitPlayer )
			ApplyFirePenalty();
	}

	void ApplyFirePenalty()
	{
		var player = Player;
		var penalty = PhConfig.HunterFirePenalty;
		if ( penalty <= 0 || !(PropHuntGame.Current?.InRound ?? false) ) return;

		if ( player.Armour >= 5 && penalty >= 5 )
		{
			player.Health -= MathF.Round( penalty / 2f );
			player.Armour = MathF.Max( 0, player.Armour - 15 );
		}
		else
		{
			player.Health -= penalty;
		}

		if ( player.Health <= 0 )
		{
			PropHuntGame.Current?.ChatAll( $"{player.DisplayName} felt guilty for hurting so many innocent props and committed suicide" );
			player.Kill( null, "guilt" );
		}
	}

	// ---- Effects (everyone) ----

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	void FireEffects( int slot, Vector3 from, Vector3 to, bool withSound, bool meleeHit )
	{
		var def = Get( slot );
		if ( def is null ) return;

		var isLocalShooter = !IsProxy;

		// The shooter already heard their own shot
		if ( withSound && !isLocalShooter )
			PlaySound( def.ShootSounds, from );

		if ( meleeHit && def.HitSound is not null )
			PlaySound( new[] { def.HitSound }, to, followShooter: false );

		// third-person shoot gesture on the body
		if ( withSound )
			BodyGesture( Player.Controller?.Renderer, "b_attack" );

		if ( Application.IsDedicatedServer ) return;

		var dir = (to - from).Normal;

		if ( def.Melee )
		{
			if ( meleeHit ) SpawnImpact( to, dir, withSound: false );
			return;
		}

		SpawnImpact( to, dir, withSound: true );

		var muzzle = MuzzleTransform( isLocalShooter, "muzzle" ) ?? new Transform( from, Rotation.LookAt( dir ) );

		if ( withSound )
		{
			SpawnEffect( MuzzleFlashPrefab, muzzle, MuzzleParent( isLocalShooter ) );

			var eject = MuzzleTransform( isLocalShooter, "eject" );
			if ( eject.HasValue ) SpawnEffect( BrassPrefab, eject.Value, null );
		}

		if ( muzzle.Position.Distance( to ) > 40 )
		{
			var tracer = SpawnEffect( TracerPrefab, muzzle.WithScale( 1 ), null );
			if ( tracer.IsValid() && tracer.GetComponentInChildren<ITargetedEffect>() is { } targeted )
				targeted.SetTarget( to );
		}
	}

	// The engine's stock weapon effects - the same ones the Sandbox game's guns use
	static GameObject _tracerPrefab, _muzzleFlashPrefab, _brassPrefab;
	static GameObject TracerPrefab => _tracerPrefab ??= GameObject.GetPrefab( "prefabs/effects/default_tracer.prefab" );
	static GameObject MuzzleFlashPrefab => _muzzleFlashPrefab ??= GameObject.GetPrefab( "prefabs/effects/default_muzzleflash.prefab" );
	static GameObject BrassPrefab => _brassPrefab ??= GameObject.GetPrefab( "prefabs/effects/default_brasseject.prefab" );

	static GameObject SpawnEffect( GameObject prefab, Transform transform, GameObject parent )
	{
		if ( !prefab.IsValid() ) return null;

		var config = new CloneConfig { Transform = transform.WithScale( 1 ), StartEnabled = true };
		if ( parent.IsValid() )
		{
			config.Parent = parent;
			config.Transform = parent.WorldTransform.ToLocal( transform.WithScale( 1 ) );
		}

		var effect = prefab.Clone( config );
		effect.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		return effect;
	}

	/// <summary>Surface impact (sound, decal, particles) at a hit, using the engine helper the Sandbox guns use</summary>
	void SpawnImpact( Vector3 hitPosition, Vector3 dir, bool withSound )
	{
		var tr = Scene.Trace.Ray( hitPosition - dir * 8, hitPosition + dir * 8 )
			.IgnoreGameObjectHierarchy( GameObject )
			.WithoutTags( "trigger" )
			.Run();

		if ( !tr.Hit ) return;

		if ( withSound )
			BaseCombatWeapon.ImpactEffect( tr );
		else
			BaseCombatWeapon.ImpactPrefab( tr.GameObject, tr.Surface, tr.HitPosition, tr.Normal );
	}

	Transform? MuzzleTransform( bool isLocalShooter, string attachment )
	{
		var renderer = isLocalShooter && _viewGun.IsValid()
			? _viewGun
			: _worldModel?.GetComponent<SkinnedModelRenderer>();

		return renderer.IsValid() ? renderer.GetAttachment( attachment ) : null;
	}

	/// <summary>Muzzle flashes follow the gun they came out of</summary>
	GameObject MuzzleParent( bool isLocalShooter ) => isLocalShooter && _viewModel.IsValid() ? _viewModel : _worldModel;

	/// <summary>Plays the first sound event in the list that exists</summary>
	void PlaySound( string[] paths, Vector3 position, bool followShooter = true )
	{
		if ( paths is null ) return;

		foreach ( var path in paths )
		{
			if ( !ResourceLibrary.TryGet<SoundEvent>( path, out var ev ) ) continue;

			var handle = Sound.Play( ev, position );
			if ( !handle.IsValid() ) return;

			if ( followShooter && !IsProxy )
			{
				handle.ListenLocal = true;
				handle.Position = Vector3.Zero;
				handle.SpacialBlend = 0f;
			}
			else if ( followShooter )
			{
				handle.Parent = GameObject;
				handle.LocalTransform = GameObject.WorldTransform.ToLocal( new Transform( position ) );
				handle.FollowParent = true;
			}

			return;
		}
	}

	// ---- Aiming down sights (RMB) - pistol and shotgun; the sniper gets a scope ----

	/// <summary>How a weapon aims</summary>
	public sealed record AimInfo( float FovScale, Vector3 Offset, float SpreadScale, bool Scope = false, float ScopeFov = 10f, float ScopeSensitivity = 1f );

	public static AimInfo AimFor( WeaponDef def ) => def?.Name switch
	{
		"Pistol" => new AimInfo( 0.8f, new Vector3( 0, 0, -0.22f ), 0.2f ),
		"Shotgun" => new AimInfo( 0.8f, Vector3.Zero, 0.6f ),
		"Sniper" => new AimInfo( 1f, new Vector3( 0, 0, -1.26f ), 0.1f, Scope: true, ScopeFov: 10f, ScopeSensitivity: 0.15f ),
		_ => null,
	};

	const float AimBlendTime = 0.15f;

	/// <summary>Owner-authoritative, synced so the host's shot trace uses the tighter aimed spread</summary>
	[Sync] public bool IsAiming { get; set; }

	/// <summary>The local hunter is looking through the sniper scope (HUD draws the overlay)</summary>
	public static bool LocalScoped { get; private set; }

	float _aimBlend;
	bool _viewModelHidden;

	float SpreadScale( WeaponDef def ) => IsAiming && AimFor( def ) is { } aim ? aim.SpreadScale : 1f;

	/// <summary>Owner: hold right mouse to aim</summary>
	void UpdateAiming()
	{
		var def = Active;
		var aim = AimFor( def );
		var controller = Player.Controller;

		var want = aim is not null
			&& CanUse
			&& !IsReloading
			&& !PhUi.BlocksGameplay
			&& controller.IsValid() && !controller.ThirdPerson
			&& Input.Down( "attack2" );

		if ( want != IsAiming )
		{
			IsAiming = want;
			ApplyIronsights();
		}

		if ( !CanUse ) SetViewModelHidden( false );

		// Slower mouse while looking through the scope
		if ( controller.IsValid() )
			controller.LookSensitivity = LocalScoped && aim is not null ? aim.ScopeSensitivity : 1f;
	}

	void ApplyIronsights()
	{
		if ( !_viewGun.IsValid() ) return;

		_viewGun.Animation.Parameters.TrySet( "ironsights", IsAiming );
		_viewGun.Animation.Parameters.TrySet( "ironsights_fire_scale", IsAiming ? 0.2f : 1f );
	}

	/// <summary>While scoped the gun is hidden, like Sandbox (excluded from the camera by tag)</summary>
	void SetViewModelHidden( bool hidden )
	{
		if ( _viewModelHidden == hidden ) return;
		_viewModelHidden = hidden;

		var camera = Scene?.Camera;
		if ( hidden )
		{
			camera?.RenderExcludeTags.Add( "ph_scoped" );
			if ( _viewModel.IsValid() ) _viewModel.Tags.Add( "ph_scoped" );
		}
		else
		{
			camera?.RenderExcludeTags.Remove( "ph_scoped" );
			if ( _viewModel.IsValid() ) _viewModel.Tags.Remove( "ph_scoped" );
			if ( !IsProxy ) LocalScoped = false;
		}
	}

	// ---- World model - in the hunter's hand, seen by everyone else ----

	GameObject _worldModel;
	string _worldModelPath;

	void UpdateWorldModel()
	{
		var body = Player.IsValid() ? Player.Controller?.Renderer : null;
		var want = HoldingWeapon && body.IsValid() && body.GameObject.Active;

		if ( !want )
		{
			DestroyWorldModel();
			return;
		}

		var def = Active;
		if ( _worldModel.IsValid() && _worldModelPath == def.WorldModel )
		{
			SetHoldType( body, def.HoldType );
			UpdateWorldModelVisibility();
			return;
		}

		DestroyWorldModel();

		var parent = body.GetBoneObject( "hold_r" );
		if ( !parent.IsValid() )
		{
			body.CreateBoneObjects = true;
			return;
		}
		_worldModel = new GameObject( parent, true, "worldmodel" );
		_worldModel.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		_worldModel.Tags.Add( "firstperson-hidden" );
		var grip = WorldGrip( def.WorldModel );
		_worldModel.LocalPosition = grip.Position;
		_worldModel.LocalRotation = grip.Rotation;

		var renderer = _worldModel.AddComponent<SkinnedModelRenderer>();
		renderer.Model = Model.Load( def.WorldModel );
		_worldModelPath = def.WorldModel;

		SetHoldType( body, def.HoldType );
		UpdateWorldModelVisibility();
	}

	/// <summary>In first person you have the viewmodel, so your own world-model gun only casts a shadow</summary>
	void UpdateWorldModelVisibility()
	{
		var renderer = _worldModel?.GetComponent<SkinnedModelRenderer>();
		if ( !renderer.IsValid() ) return;

		var localFirstPerson = !IsProxy && !Player.Controller.ThirdPerson;
		var want = localFirstPerson ? ModelRenderer.ShadowRenderType.ShadowsOnly : ModelRenderer.ShadowRenderType.On;
		if ( renderer.RenderType != want ) renderer.RenderType = want;
	}

	void DestroyWorldModel()
	{
		if ( _worldModel.IsValid() ) _worldModel.Destroy();
		_worldModel = null;
		_worldModelPath = null;
	}

	static void SetHoldType( SkinnedModelRenderer body, string holdType )
	{
		var handedness = holdType is "pistol" or "melee" ? 1 : 0;

		holdType = holdType switch
		{
			"smg" => "rifle",
			"melee" => "melee_weapons",
			_ => holdType,
		};

		body.Animation.Parameters.TrySet( "holdtype", holdType );
		body.Animation.Parameters.TrySet( "holdtype_handedness", handedness );
#pragma warning disable CS0618, CS0612
		body.Set( "holdtype", holdType );
		body.Set( "holdtype_handedness", handedness );
#pragma warning restore CS0618, CS0612
	}

	/// <summary>Where each world model sits relative to the hand bone - copied from Sandbox's *_wm prefabs</summary>
	static Transform WorldGrip( string worldModel ) => worldModel switch
	{
		"weapons/usp/w_usp.vmdl" => new Transform( new Vector3( 2.944894f, -0.033179f, -3.052617f ), Rotation.Identity ),
		"weapons/mp5/w_mp5.vmdl" => new Transform( new Vector3( 0.475216f, -0.062652f, -5.540975f ), new Rotation( 0f, 0.038962f, 0f, 0.999241f ) ),
		"weapons/shotgun/w_spaghellim4.vmdl" => new Transform( new Vector3( 4.927979f, -0.054270f, -5.337368f ), new Rotation( 0f, 0f, -0.019985f, 0.999800f ) ),
		"weapons/m700/w_m700.vmdl" => new Transform( new Vector3( 5.444234f, -0.108582f, -4.860408f ), new Rotation( -0.000147f, 0.006891f, -0.021344f, 0.999748f ) ),
		"weapons/crowbar/w_crowbar.vmdl" => new Transform( new Vector3( 1.888155f, 1.018605f, -7.881020f ), new Rotation( -0.061580f, -0.012933f, 0.961581f, -0.267212f ) ),
		_ => new Transform( Vector3.Zero, Rotation.Identity ),
	};

	static void BodyGesture( SkinnedModelRenderer body, string name )
	{
		if ( !body.IsValid() ) return;
		body.Animation.Parameters.TryTrigger( name );
#pragma warning disable CS0618, CS0612
		body.Set( name, true );
#pragma warning restore CS0618, CS0612
	}

	// ---- View model - first person, owner only, never networked ----

	GameObject _viewModel;
	SkinnedModelRenderer _viewGun;
	RealTimeSince _timeWaitingForContent = 0;
	string _viewModelPath;
	bool _wasReloading;

	void UpdateViewModel()
	{
		var want = !IsProxy && Player.IsValid() && HoldingWeapon && !Player.Controller.ThirdPerson;
		if ( !want )
		{
			DestroyViewModel();
			return;
		}

		var def = Active;
		if ( !_viewModel.IsValid() || _viewModelPath != def.ViewModel )
		{
			DestroyViewModel();

			_viewModel = new GameObject( true, "viewmodel" );
			_viewModel.NetworkMode = NetworkMode.Never;
			_viewModel.Flags |= GameObjectFlags.NotSaved;

			_viewGun = _viewModel.AddComponent<SkinnedModelRenderer>();
			_viewGun.Model = Model.Load( def.ViewModel );
			_viewGun.CreateBoneObjects = true;
			_viewGun.UseAnimGraph = true;
			_viewGun.RenderType = ModelRenderer.ShadowRenderType.Off;
			_viewGun.RenderOptions.Game = false;
			_viewGun.RenderOptions.Overlay = true;

			if ( !string.IsNullOrEmpty( def.ViewGraph ) )
			{
				var graph = Sandbox.Animation.Graph.Load( def.ViewGraph );
				if ( graph is not null ) _viewGun.Animation.Graph = graph;
			}

			var arms = new GameObject( _viewModel, true, "arms" );
			var armsRenderer = arms.AddComponent<SkinnedModelRenderer>();
			armsRenderer.Model = Model.Load( Arms );
			armsRenderer.BoneMergeTarget = _viewGun;
			armsRenderer.RenderType = ModelRenderer.ShadowRenderType.Off;
			armsRenderer.RenderOptions.Game = false;
			armsRenderer.RenderOptions.Overlay = true;

			_viewModelPath = def.ViewModel;
			ViewModelTrigger( "b_deploy" );
			ApplyIronsights();
		}

		// Reload animation when the host says we started reloading
		if ( IsReloading && !_wasReloading )
		{
			_viewGun?.Animation.Parameters.TrySet( "reload_duration", def.Incremental ? def.ShellTime : def.ReloadTime );
			_viewGun?.Animation.Parameters.TrySet( "b_empty", ClipOf( ActiveSlot ) == 0 );
			ViewModelTrigger( "b_reload" );
		}
		_wasReloading = IsReloading;
	}

	void ViewModelTrigger( string name )
	{
		if ( _viewGun.IsValid() )
			_viewGun.Animation.Parameters.TryTrigger( name );
	}

	void DestroyViewModel()
	{
		SetViewModelHidden( false );
		if ( _viewModel.IsValid() ) _viewModel.Destroy();
		_viewModel = null;
		_viewGun = null;
		_viewModelPath = null;
	}

	// Runs after the PlayerController (order 0) has placed the camera
	int ICameraModifier.CameraOrder => 50;

	void ICameraModifier.ModifyCamera( CameraComponent camera, ref CameraView view )
	{
		if ( !_viewModel.IsValid() || Scene.Camera != camera ) return;

		view.ZNear = MathF.Min( view.ZNear, 1f );

		// Aim down sights / scope (same numbers as the Sandbox game's guns)
		var aim = AimFor( Active );
		_aimBlend = aim is null || Player.Controller.ThirdPerson
			? 0f
			: Math.Clamp( _aimBlend + (IsAiming ? 1f : -1f) * Time.Delta / AimBlendTime, 0f, 1f );

		var scoped = aim is { Scope: true } && IsAiming && _aimBlend >= 1f;
		SetViewModelHidden( scoped );
		LocalScoped = scoped;

		if ( aim is not null )
		{
			if ( aim.Scope )
			{
				if ( scoped ) view.FieldOfView = aim.ScopeFov;
			}
			else
			{
				view.FieldOfView *= MathX.Lerp( 1f, aim.FovScale, _aimBlend );
			}
		}

		_viewModel.WorldPosition = view.Position + view.Rotation * ((aim?.Offset ?? Vector3.Zero) * _aimBlend);
		_viewModel.WorldRotation = view.Rotation;

		_viewModel.WorldScale = new Vector3( ViewModelDepthScale( camera, view.FieldOfView ), 1f, 1f );
	}

	const float ViewModelFov = 90f;

	static float ViewModelDepthScale( CameraComponent camera, float renderFov )
	{
		if ( camera.Orthographic ) return 1f;

		var targetTan = MathF.Tan( ViewModelFov.DegreeToRadian() * 0.5f ) * (9f / 16f);
		if ( camera.FovAxis == CameraComponent.Axis.Horizontal )
		{
			var viewport = camera.ScreenRect;
			if ( viewport.Width <= 0f || viewport.Height <= 0f ) return 1f;
			targetTan *= viewport.Width / viewport.Height;
		}

		return targetTan / MathF.Tan( renderFov.Clamp( 1f, 179f ).DegreeToRadian() * 0.5f );
	}

	protected override void OnDestroy()
	{
		DestroyViewModel();
		DestroyWorldModel();
	}
}
