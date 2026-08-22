using Xunit;

namespace Openthesia.Tests;

/// <summary>
/// The loaded file is held statically, so a class that sets up section or beat times is setting it
/// up for every class running beside it. Sharing a collection makes those classes run one at a time.
/// </summary>
[CollectionDefinition(Name)]
public sealed class MidiFileDataCollection
{
    public const string Name = "MidiFileData";
}
