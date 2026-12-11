namespace PropHunt.UI;

public static class PhUi
{
	/// <summary>A menu wants the mouse or the action keys, so don't shoot / disguise / taunt</summary>
	public static bool BlocksGameplay => TauntMenu.IsOpen || PhTabMenu.IsVisible || AdminMenu.IsOpen || PhChat.IsOpen;

	/// <summary>A menu has the mouse cursor</summary>
	public static bool HasCursor => TauntMenu.IsOpen || PhTabMenu.IsInteractive || AdminMenu.IsOpen || PhChat.IsOpen;

	/// <summary>Close every menu (used when one menu opens another)</summary>
	public static void CloseAll()
	{
		TauntMenu.IsOpen = false;
		PhTabMenu.IsInteractive = false;
		AdminMenu.IsOpen = false;
	}

	// ---- Toasts ----

	public sealed record Toast( string Text, RealTimeSince Age );

	public const float ToastLifetime = 6f;

	static readonly List<Toast> _toasts = new();
	public static IReadOnlyList<Toast> Toasts => _toasts;

	public static void AddToast( string text )
	{
		if ( string.IsNullOrWhiteSpace( text ) ) return;

		// Same message again?
		_toasts.RemoveAll( x => x.Text == text );
		_toasts.Add( new Toast( text, 0 ) );

		while ( _toasts.Count > 5 ) _toasts.RemoveAt( 0 );
	}

	public static void PruneToasts() => _toasts.RemoveAll( x => x.Age > ToastLifetime );

	// ---- Formatting ----

	public static string Clock( float seconds )
	{
		var s = Math.Max( 0, (int)MathF.Ceiling( seconds ) );
		return $"{s / 60}:{s % 60:00}";
	}

	public static string Seconds( float seconds ) => $"{Math.Max( 0, (int)MathF.Ceiling( seconds ) )}s";

	/// <summary>"models/props/chair_wood.vmdl" → "chair wood".</summary>
	public static string PropName( string modelPath )
	{
		if ( string.IsNullOrEmpty( modelPath ) ) return "prop";
		var name = modelPath.Replace( '\\', '/' );
		var slash = name.LastIndexOf( '/' );
		if ( slash >= 0 ) name = name[(slash + 1)..];
		var dot = name.IndexOf( '.' );
		if ( dot > 0 ) name = name[..dot];
		return name.Replace( '_', ' ' ).Trim();
	}
}
