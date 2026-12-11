/// <summary>Client camera while dead, spectating or not yet spawned</summary>
public sealed class SpectatorCamera : Component, ICameraModifier
{
	public static PhPlayer Target { get; private set; }
	public static bool FreeRoam { get; private set; }
	public static bool InFreezeCam { get; private set; }

	int ICameraModifier.CameraOrder => 100;

	Angles _angles = new( 20, 0, 0 );
	Vector3 _freePosition;
	bool _freeInitialised;
	float _distance = 150;

	const float FreezeCamTime = 4f;

	static bool ShouldSpectate( PhPlayer me ) => !me.IsValid() || !me.IsAlive || !me.Team.IsPlaying();

	List<PhPlayer> Candidates( PhPlayer me )
	{
		var alive = PhPlayer.All.Where( x => x.IsAlive && x.Team.IsPlaying() && x != me ).ToList();

		if ( me.IsValid() && me.Team.IsPlaying() )
		{
			var own = alive.Where( x => x.Team == me.Team ).ToList();
			if ( own.Count > 0 ) return own;
		}

		return alive;
	}

	protected override void OnUpdate()
	{
		var me = PhPlayer.Local;
		if ( !ShouldSpectate( me ) )
		{
			Target = null;
			FreeRoam = false;
			InFreezeCam = false;
			_freeInitialised = false;
			return;
		}

		InFreezeCam = me.IsValid() && me.Killer.IsValid() && me.TimeSinceDeath < FreezeCamTime;
		if ( InFreezeCam ) return;

		if ( PhUi.BlocksGameplay ) return;

		_angles += Input.AnalogLook;
		_angles.pitch = Math.Clamp( _angles.pitch, -89, 89 );
		_angles.roll = 0;

		var candidates = Candidates( me );

		if ( Input.Pressed( "Jump" ) || candidates.Count == 0 )
		{
			if ( Input.Pressed( "Jump" ) ) FreeRoam = !FreeRoam;
			if ( candidates.Count == 0 ) FreeRoam = true;
		}

		if ( !Target.IsValid() || !Target.IsAlive || !candidates.Contains( Target ) )
			Target = candidates.FirstOrDefault();

		if ( candidates.Count > 0 && (Input.Pressed( "attack1" ) || Input.Pressed( "attack2" )) )
		{
			FreeRoam = false;
			var index = Math.Max( 0, candidates.IndexOf( Target ) );
			index += Input.Pressed( "attack1" ) ? 1 : -1;
			Target = candidates[(index + candidates.Count) % candidates.Count];
		}

		if ( FreeRoam )
		{
			var speed = Input.Down( "Run" ) ? 900 : 400;
			var move = Input.AnalogMove;
			var rot = _angles.ToRotation();
			_freePosition += (rot.Forward * move.x + rot.Left * move.y + Vector3.Up * (Input.Down( "Duck" ) ? -1 : 0)) * speed * Time.Delta;
		}
	}

	void ICameraModifier.ModifyCamera( CameraComponent camera, ref CameraView view )
	{
		if ( Scene.Camera != camera ) return;

		var me = PhPlayer.Local;
		if ( !ShouldSpectate( me ) ) return;

		SpectateView( ref view );

		camera.WorldPosition = view.Position;
		camera.WorldRotation = view.Rotation;
	}

	void SpectateView( ref CameraView view )
	{
		var me = PhPlayer.Local;

		if ( !_freeInitialised )
		{
			_freePosition = me.IsValid() ? me.DeathEyePosition : view.Position;
			if ( _freePosition == Vector3.Zero ) _freePosition = view.Position;
			_freeInitialised = true;
		}

		// Freeze cam: stay where we died, look at whoever did it
		if ( InFreezeCam && me.Killer.IsValid() )
		{
			var killerEye = me.Killer.WorldPosition + Vector3.Up * (me.Killer.HullSize.z * 0.8f);
			var from = me.DeathEyePosition;
			var dir = (killerEye - from).Normal;

			// ease toward the killer like the TF2-style freeze cam
			var t = Math.Clamp( me.TimeSinceDeath / 0.6f, 0f, 1f );
			var close = killerEye - dir * 80f;
			view.Position = from.LerpTo( close, t * 0.6f );
			view.Rotation = Rotation.LookAt( dir );
			_angles = view.Rotation.Angles();
			return;
		}

		if ( FreeRoam || !Target.IsValid() )
		{
			view.Position = _freePosition;
			view.Rotation = _angles.ToRotation();
			return;
		}

		// Orbit the target
		var center = Target.WorldPosition + Vector3.Up * (Target.HullSize.z * 0.7f);
		var rotation = _angles.ToRotation();
		var desired = center - rotation.Forward * _distance;

		var tr = Scene.Trace.Ray( center, desired )
			.IgnoreGameObjectHierarchy( Target.GameObject )
			.Radius( 8 )
			.WithoutTags( "player" )
			.Run();

		view.Position = tr.Hit ? tr.EndPosition : desired;
		view.Rotation = rotation;
		_freePosition = view.Position;
	}
}
