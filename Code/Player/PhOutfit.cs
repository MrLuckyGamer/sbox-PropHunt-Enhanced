using System.Threading.Tasks;

/// <summary>Fills in avatar items that s&box's Dresser couldn't load</summary>
public sealed class PhOutfit : Component
{
	[Property] public Dresser Dresser { get; set; }

	bool _started;

	protected override void OnUpdate()
	{
		if ( _started || IsProxy || !Dresser.IsValid() || Dresser.IsDressing ) return;
		if ( Dresser.Source != Dresser.ClothingSource.OwnerConnection ) return;

		_started = true;
		_ = FixMissingItems();
	}

	async Task FixMissingItems()
	{
		var owner = Network.Owner ?? Connection.Local;
		if ( owner is null ) return;

		var outfit = ClothingContainer.CreateFromConnection( owner, Dresser.RemoveUnownedItems );
		var missing = outfit.Clothing.Where( x => x.Clothing is null && x.ItemDefinitionId != 0 ).ToList();
		if ( missing.Count == 0 ) return;

		var fixedAny = false;
		foreach ( var entry in missing )
		{
			var clothing = await FindClothing( entry.ItemDefinitionId );
			if ( !this.IsValid() ) return;

			if ( clothing is null )
				continue;

			entry.Clothing = clothing;
			fixedAny = true;
		}

		if ( !fixedAny || !Dresser.IsValid() ) return;

		// Re-dress with the full outfit
		outfit.Clothing.RemoveAll( x => x.Clothing is null );
		await Dresser.ApplyAsync( outfit );
	}

	/// <summary>Cache across players, so one lookup serves everyone wearing the same item</summary>
	static readonly Dictionary<int, Task<Clothing>> Lookups = new();

	static Task<Clothing> FindClothing( int itemId )
	{
		if ( !Lookups.TryGetValue( itemId, out var task ) )
		{
			task = LookUp( itemId );
			Lookups[itemId] = task;
		}

		return task;
	}

	static async Task<Clothing> LookUp( int itemId )
	{
		var def = Sandbox.Services.Inventory.FindDefinition( itemId );
		var name = def?.Name;
		if ( string.IsNullOrWhiteSpace( name ) ) return null;

		try
		{
			var key = Simplify( name );
			var queries = new[]
			{
				$"type:clothing {name}",
				$"type:clothing {name.Replace( "-", " " )}",
				name,
			};

			foreach ( var query in queries.Distinct() )
			{
				var result = await Package.FindAsync( query, 50 );
				var packages = (result?.Packages ?? Array.Empty<Package>())
					.Where( p => p.TypeName == "clothing" )
					.ToArray();

				// Best: the package that says it's this inventory item
				var package = packages.FirstOrDefault( p => p.Metadata is Package.ClothingMetaData cm && cm.SteamItemDefinitionId == itemId )
					?? packages.FirstOrDefault( p => Simplify( p.Title ) == key );

				if ( package is null ) continue;

				var clothing = await Cloud.Load<Clothing>( package.FullIdent );
				if ( clothing is not null ) return clothing;
			}

			Log.Info( $"[PH: Enhanced] Couldn't find a clothing package for '{name}' ({itemId})" );
			return null;
		}
		catch ( Exception e )
		{
			Log.Warning( $"[PH: Enhanced] Loading clothing '{name}' failed: {e.Message}" );
			return null;
		}
	}

	/// <summary>"QA Team T-Shirt" and "qa team tshirt" both become "qateamtshirt"</summary>
	static string Simplify( string text ) =>
		new string( (text ?? "").Where( char.IsLetterOrDigit ).Select( char.ToLowerInvariant ).ToArray() );
}
