namespace TightLines.Web.Tests;

/// <summary>
/// One shared app + database setup for all web tests. A per-class fixture would boot several
/// hosts in parallel, and their startup seeders race to insert the same roles on a fresh database.
/// </summary>
[CollectionDefinition(Name)]
public sealed class WebCollection : ICollectionFixture<TightLinesWebFactory>
{
    public const string Name = "Web";
}
