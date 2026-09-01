using System.Runtime.CompilerServices;

// CardCatalog.LoadFrom is internal on purpose: it installs a deck without going through
// Resources, which production code must never do. The PlayMode test assembly needs it to drive
// TryValidate's failure branches with synthetic decks. The name must match the "name" field of
// Assets/Tests/PlayMode/OneBack.Runtime.Tests.asmdef exactly.
[assembly: InternalsVisibleTo("OneBack.Runtime.Tests")]
// MascotPortraits.SetEntriesForTests is internal for test-only use. The EditMode test assembly
// (OneBack.Presentation.EditorTests) needs it to configure test fixtures.
[assembly: InternalsVisibleTo("OneBack.Presentation.EditorTests")]
