using Sandbox.Network;

/// <summary>Boots the gamemode in whatever scene is loaded, so a map scene only needs a world, a camera and spawn points</summary>
public sealed class PropHuntSystem : GameObjectSystem<PropHuntSystem>, ISceneStartup
{
	public PropHuntSystem( Scene scene ) : base( scene )
	{
	}

	void ISceneStartup.OnHostInitialize()
	{
		if ( !Networking.IsActive )
		{
			Networking.CreateLobby( new LobbyConfig
			{
				Name = "Prop Hunt: Enhanced",
				MaxPlayers = 32,
				Privacy = LobbyPrivacy.Public,
				DestroyWhenHostLeaves = true,
			} );
		}

		if ( Scene.GetAllComponents<PropHuntGame>().Any() )
			return;

		var go = new GameObject( true, "Prop Hunt Game" );
		go.AddComponent<PropHuntGame>();
		go.NetworkSpawn();
	}

	void ISceneStartup.OnClientInitialize()
	{
		if ( Application.IsDedicatedServer )
			return;

		EnsureCamera();

		var hud = new GameObject( true, "Prop Hunt HUD" );
		hud.NetworkMode = NetworkMode.Never;
		hud.AddComponent<ScreenPanel>();
		hud.AddComponent<PropHuntHud>();
		hud.AddComponent<PhTabMenu>();
		hud.AddComponent<TauntMenu>();
		hud.AddComponent<AdminMenu>();
		hud.AddComponent<PhChat>();
		hud.AddComponent<SpectatorCamera>();
	}

	void EnsureCamera()
	{
		if ( Scene.GetAllComponents<CameraComponent>().Any( x => x.IsMainCamera ) )
			return;

		var go = new GameObject( true, "Prop Hunt Camera" );
		go.NetworkMode = NetworkMode.Never;
		var camera = go.AddComponent<CameraComponent>();
		camera.IsMainCamera = true;
		camera.FieldOfView = Preferences.FieldOfView;
		camera.ZFar = 20000f;
	}
}
