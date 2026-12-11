/// <summary>Voice chat</summary>
public sealed class PhVoice : Voice
{
	PhPlayer _player;
	PhPlayer Player => _player.IsValid() ? _player : (_player = GetComponent<PhPlayer>());

	protected override void OnAwake()
	{
		Mode = ActivateMode.PushToTalk;
		PushToTalkInput = "Voice";
		WorldspacePlayback = false; // server-wide, not positional
		LipSync = false;
		base.OnAwake();
	}

	/// <summary>Living players on a team</summary>
	static bool IsLiving( PhPlayer p ) => p.IsValid() && p.IsAlive && p.Team.IsPlaying();

	/// <summary>Speaker side: a dead speaker doesn't send their voice to living players at all</summary>
	protected override IEnumerable<Connection> ExcludeFilter()
	{
		if ( IsLiving( Player ) ) return [];

		return PhPlayer.All
			.Where( x => x.Connection is not null && IsLiving( x ) )
			.Select( x => x.Connection )
			.ToList();
	}

	/// <summary>Listener side (backup): a living local player never plays a dead speaker's voice</summary>
	protected override bool ShouldHearVoice( Connection connection )
	{
		var me = PhPlayer.Local;
		if ( !me.IsValid() || !IsLiving( me ) ) return true; // dead and spectators hear everyone

		return IsLiving( Player );
	}
}
