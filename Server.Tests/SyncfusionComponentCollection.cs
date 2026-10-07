namespace Server.Tests;

// The vendor's chart font-measurement cache is static and is not safe across concurrent bUnit renderers.
[CollectionDefinition(nameof(SyncfusionComponentCollection))]
public sealed class SyncfusionComponentCollection;
