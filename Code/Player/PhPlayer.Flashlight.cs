/// <summary>Flashlights (F): a real one for hunters, a glow only the prop can see for props</summary>
public sealed partial class PhPlayer
{
	/// <summary>Owner-authoritative so other clients can draw a hunter's flashlight</summary>
	[Sync] public bool FlashlightOn { get; set; }

	GameObject _lightObject;
	Light _light;
	Team _lightTeam;

	/// <summary>Owner: F pressed</summary>
	void ToggleFlashlight()
	{
		if ( !IsAlive || !Team.IsPlaying() ) return;

		FlashlightOn = !FlashlightOn;

		PropHuntGame.PlayUiSound( FlashlightOn ? "sounds/misc/light_on.wav" : "sounds/misc/light_off1.wav", 0.6f );
	}

	/// <summary>Every client: create, move or remove the light from the synced state</summary>
	void UpdateFlashlight()
	{
		// The owner switches it off when they die or stop playing
		if ( !IsProxy && FlashlightOn && (!IsAlive || !Team.IsPlaying()) )
			FlashlightOn = false;

		var want = FlashlightOn && IsAlive && Team.IsPlaying() && Controller.IsValid();

		// The prop light is only for the prop themselves
		if ( want && Team == Team.Props && IsProxy )
			want = false;

		if ( !want )
		{
			DestroyFlashlight();
			return;
		}

		if ( !_lightObject.IsValid() || _lightTeam != Team )
			CreateFlashlight();

		var c = Controller;

		if ( Team == Team.Hunters )
		{
			// A little below and to the right of the eyes, pointing where they look
			var rot = c.EyeAngles.ToRotation();
			_lightObject.WorldPosition = c.EyePosition + rot.Forward * 10f + rot.Right * 6f + rot.Down * 6f;
			_lightObject.WorldRotation = rot;
		}
		else
		{
			// Props: a glow around the prop (PH:E: white, size 180, brightness 0.25)
			_lightObject.WorldPosition = WorldPosition + Vector3.Up * 32f;
			_lightObject.WorldRotation = Rotation.Identity;
		}
	}

	void CreateFlashlight()
	{
		DestroyFlashlight();

		_lightObject = new GameObject( true, "flashlight" );
		_lightObject.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		_lightTeam = Team;

		if ( Team == Team.Hunters )
		{
			var spot = _lightObject.AddComponent<SpotLight>();
			spot.LightColor = new Color( 1f, 0.96f, 0.88f );
			spot.Radius = 1200f;
			spot.ConeOuter = 32f;
			spot.ConeInner = 18f;
			spot.Shadows = true;
			_light = spot;
		}
		else
		{
			var point = _lightObject.AddComponent<PointLight>();
			point.LightColor = Color.White * 0.35f;
			point.Radius = 220f;
			point.Shadows = false;
			_light = point;
		}
	}

	void DestroyFlashlight()
	{
		if ( _lightObject.IsValid() ) _lightObject.Destroy();
		_lightObject = null;
		_light = null;
	}

	protected override void OnDestroy()
	{
		DestroyFlashlight();
		base.OnDestroy();
	}
}
