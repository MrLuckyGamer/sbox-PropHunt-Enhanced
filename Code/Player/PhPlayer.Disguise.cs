/// <summary>Becoming props</summary>
public sealed partial class PhPlayer
{
	/// <summary>Model path of the prop we look like</summary>
	[Sync( SyncFlags.FromHost )] public string DisguiseModel { get; set; }
	[Sync( SyncFlags.FromHost )] public Vector3 DisguiseScale { get; set; } = PhConfig.DefaultPropScale;
	[Sync( SyncFlags.FromHost )] public string DisguiseMaterialGroup { get; set; }
	[Sync( SyncFlags.FromHost )] public Color DisguiseTint { get; set; } = Color.White;

	/// <summary>Owner: yaw of the prop</summary>
	[Sync] public float DisguiseYaw { get; set; }
	[Sync] public bool RotationLocked { get; set; }

	/// <summary>Size of the current hull, for the camera and UI</summary>
	public Vector3 HullSize { get; private set; } = new( 32, 32, 72 );

	string _appliedDisguise;
	TimeSince _timeSinceDisguise;

	/// <summary>Host: back to the default box</summary>
	void ResetDisguise()
	{
		DisguiseModel = null;
		DisguiseScale = PhConfig.DefaultPropScale;
		DisguiseMaterialGroup = null;
		DisguiseTint = Color.White;
	}

	/// <summary>All clients: keep the disguise renderer and hull in line with the synced values</summary>
	void UpdateDisguiseVisual()
	{
		var disguise = DisguiseObject;
		var controller = Controller;
		if ( !disguise.IsValid() || !controller.IsValid() ) return;

		var key = $"{Team}|{DisguiseModel}|{DisguiseScale}|{DisguiseMaterialGroup}|{DisguiseTint}";
		if ( _appliedDisguise != key )
		{
			_appliedDisguise = key;
			ApplyDisguise( disguise, controller );
		}

		if ( Team == Team.Props && IsAlive && !IsDisguised && controller.Renderer.IsValid() )
			controller.Renderer.WorldRotation = Rotation.FromYaw( DisguiseYaw );

		if ( !IsDisguised || !IsAlive ) return;

		disguise.WorldRotation = Rotation.FromYaw( DisguiseYaw );
	}

	void ApplyDisguise( GameObject disguise, PlayerController controller )
	{
		if ( !IsDisguised )
		{
			// Normal human hull: hunters, and props that haven't picked a prop yet
			controller.BodyRadius = 16;
			controller.BodyHeight = 72;
			controller.DuckedHeight = 36;
			controller.EyeDistanceFromTop = 8;
			controller.CameraOffset = new Vector3( 150, 0, 10 );
			HullSize = new Vector3( 32, 32, 72 );
			return;
		}

		var model = Model.Load( DisguiseModel );
		if ( model is null || model.IsError )
			model = Model.Load( PhConfig.DefaultPropModel );

		var renderer = disguise.GetOrAddComponent<ModelRenderer>();
		renderer.Model = model;
		renderer.MaterialGroup = DisguiseMaterialGroup;
		renderer.Tint = DisguiseTint;
		disguise.LocalScale = DisguiseScale;

		var bounds = ScaledBounds( model, DisguiseScale );
		var size = bounds.Size;

		var radius = Math.Clamp( MathF.Max( size.x, size.y ) * 0.5f, 4f, 64f );
		var height = Math.Clamp( size.z, 8f, 160f );

		controller.BodyRadius = radius;
		controller.BodyHeight = height;
		controller.DuckedHeight = height; // props don't crouch-shrink
		controller.EyeDistanceFromTop = Math.Clamp( height * 0.15f, 1f, 8f );

		// Camera boom grows with the prop
		controller.CameraOffset = new Vector3( Math.Clamp( 60 + height * 1.5f, 90, 320 ), 0, 8 );

		// Put the bottom of the model on the floor
		disguise.LocalPosition = new Vector3( 0, 0, -bounds.Mins.z );

		HullSize = new Vector3( radius * 2, radius * 2, height );
	}

	static BBox ScaledBounds( Model model, Vector3 scale )
	{
		var b = model.Bounds;
		return new BBox( b.Mins * scale, b.Maxs * scale );
	}

	/// <summary>Prop health from its size: volume / 250 in GMod, clamped to 1..200.</summary>
	static float HealthForModel( Model model, Vector3 scale )
	{
		var size = ScaledBounds( model, scale ).Size;
		var volume = MathF.Abs( size.x * size.y * size.z );

		return Math.Clamp( volume * 0.5f / 250f, 1f, PhConfig.PropMaxHealth );
	}

	// ---- Picking a prop ----

	/// <summary>Owner: the prop we're aiming at and could turn into, if any</summary>
	public DisguiseTarget? FindLookTarget( out Vector3 hitPosition )
	{
		hitPosition = default;
		if ( !IsAlive || Team != Team.Props || !Controller.IsValid() ) return null;

		var tr = Scene.Trace.Ray( AimRay(), 500 )
			.IgnoreGameObjectHierarchy( GameObject )
			.Run();

		if ( !tr.Hit || tr.EndPosition.Distance( WorldPosition ) > 250 ) return null;

		hitPosition = tr.EndPosition;
		return DisguiseTarget.Find( tr.GameObject );
	}

	/// <summary>Owner: look at a prop and click to become it</summary>
	void TryDisguise()
	{
		if ( _timeSinceDisguise < 1 ) return;

		var target = FindLookTarget( out var hitPosition );
		if ( target is null ) return;

		_timeSinceDisguise = 0;
		RequestDisguise( target.Value.ModelPath, target.Value.Scale, target.Value.MaterialGroup ?? "", target.Value.Tint, hitPosition );
	}

	/// <summary>Owner → host</summary>
	[Rpc.Host]
	void RequestDisguise( string modelPath, Vector3 scale, string materialGroup, Color tint, Vector3 hitPosition )
	{
		if ( !CallerIsOwner || !IsAlive || Team != Team.Props ) return;
		if ( !(PropHuntGame.Current?.State is RoundState.Waiting or RoundState.Hiding or RoundState.Seeking) ) return;
		if ( hitPosition.Distance( WorldPosition ) > 300 ) return;

		if ( PhConfig.BannedPropModels.Contains( modelPath ) )
		{
			Notify( "That prop has been banned from the server." );
			return;
		}

		// Is there actually a prop with this model where they say they clicked?
		var found = Scene.FindInPhysics( new Sphere( hitPosition, 48 ) )
			.Select( DisguiseTarget.Find )
			.FirstOrDefault( x => x is not null && string.Equals( x.Value.ModelPath, modelPath, StringComparison.OrdinalIgnoreCase ) );

		if ( found is null ) return;

		HostApplyDisguise( found.Value );
	}

	/// <summary>Host: turn into a prop (already validated)</summary>
	public void HostApplyDisguise( DisguiseTarget target )
	{
		var modelPath = target.ModelPath;
		var found = (DisguiseTarget?)target;

		// Same prop & skin as we already are?
		if ( string.Equals( DisguiseModel, modelPath, StringComparison.OrdinalIgnoreCase ) && DisguiseScale.AlmostEqual( found.Value.Scale, 0.01f ) && (DisguiseMaterialGroup ?? "") == (found.Value.MaterialGroup ?? "") )
			return;

		var model = Model.Load( modelPath );
		if ( model is null || model.IsError ) return;

		// Keep the same health percentage when switching (PlayerExchangeProp)
		var newMax = HealthForModel( model, found.Value.Scale );
		var fraction = MaxHealth > 0 ? Health / MaxHealth : 1f;
		MaxHealth = newMax;
		Health = Math.Clamp( fraction * newMax, 1f, PhConfig.PropMaxHealth );

		DisguiseModel = model.ResourcePath;
		PhAchievements.OnDisguised( this );
		DisguiseScale = found.Value.Scale;
		DisguiseMaterialGroup = found.Value.MaterialGroup;
		DisguiseTint = found.Value.Tint;
	}

	/// <summary>Owner: R toggles locking the prop's rotation</summary>
	void ToggleRotationLock()
	{
		RotationLocked = !RotationLocked;
	}
}

/// <summary>Works out whether a GameObject is something a prop can turn into</summary>
public readonly record struct DisguiseTarget( string ModelPath, Vector3 Scale, string MaterialGroup, Color Tint )
{
	/// <summary>PHE.USABLE_PROP_ENTITIES was prop_physics / prop_physics_multiplayer.</summary>
	public static DisguiseTarget? Find( GameObject go )
	{
		if ( !go.IsValid() ) return null;
		if ( go.GetComponentInParent<PhPlayer>().IsValid() ) return null;

		var prop = go.GetComponentInParent<Prop>();
		if ( prop.IsValid() && !prop.IsStatic && prop.Model is not null && !prop.Model.IsError )
			return new DisguiseTarget( prop.Model.ResourcePath, prop.GameObject.WorldScale, prop.MaterialGroup, prop.Tint );

		var renderer = go.GetComponentInParent<ModelRenderer>();
		if ( renderer.IsValid() && renderer.Model is not null && !renderer.Model.IsError )
		{
			var rb = renderer.GetComponentInParent<Rigidbody>();
			if ( rb.IsValid() && rb.MotionEnabled )
				return new DisguiseTarget( renderer.Model.ResourcePath, renderer.GameObject.WorldScale, renderer.MaterialGroup, renderer.Tint );
		}

		return null;
	}
}
