/// <summary>Global and team text chat on top of s&box's built-in chat</summary>
public sealed partial class PropHuntGame : IChatEvent
{
	static readonly string[] TeamPrefixes = { "/t ", "/team ", "!t ", "!team " };

	/// <summary>Is this chat text a team message ("/t ...")?</summary>
	public static bool IsTeamChatText( string text ) =>
		!string.IsNullOrEmpty( text ) && TeamPrefixes.Any( p => text.StartsWith( p, StringComparison.OrdinalIgnoreCase ) );

	void IChatEvent.OnChatMessage( ChatMessageEvent e )
	{
		if ( !Networking.IsHost || e.Sender is null ) return;

		var text = e.Message ?? "";
		var prefix = TeamPrefixes.FirstOrDefault( p => text.StartsWith( p, StringComparison.OrdinalIgnoreCase ) );
		if ( prefix is null ) return;

		var body = text[prefix.Length..].Trim();
		e.Suppress = true;
		if ( string.IsNullOrWhiteSpace( body ) ) return;

		var sender = PhPlayer.All.FirstOrDefault( x => x.Connection == e.Sender );
		var team = sender.IsValid() ? sender.Team : Team.Spectator;
		var name = e.Sender.DisplayName;

		// Everyone on the sender's team (spectators count as one team)
		var recipients = PhPlayer.All
			.Where( x => x.Connection is not null && SameChatTeam( x.Team, team ) )
			.Select( x => x.Connection )
			.ToList();

		if ( !recipients.Contains( e.Sender ) ) recipients.Add( e.Sender );

		using ( Rpc.FilterInclude( recipients ) )
		{
			TeamChatRpc( name, body, team );
		}
	}

	static bool SameChatTeam( Team a, Team b ) => a.IsPlaying() || b.IsPlaying() ? a == b : true;

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void TeamChatRpc( string name, string message, Team team )
	{
		PhChat.AddTeamMessage( name, message, team );
	}
}
