/// <summary>Client-side list of recent kills (cl_deathnotice.lua).</summary>
public static class KillFeed
{
	public sealed record Entry( string Killer, Team KillerTeam, string Victim, Team VictimTeam, string Weapon, RealTimeSince Age );

	static readonly List<Entry> _entries = new();
	public static IReadOnlyList<Entry> Entries => _entries;

	public static void Add( string killer, Team killerTeam, string victim, Team victimTeam, string weapon )
	{
		_entries.Add( new Entry( killer, killerTeam, victim, victimTeam, weapon, 0 ) );
		Prune();
	}

	public static void Prune()
	{
		_entries.RemoveAll( x => x.Age > 8 );
		while ( _entries.Count > 6 ) _entries.RemoveAt( 0 );
	}
}
