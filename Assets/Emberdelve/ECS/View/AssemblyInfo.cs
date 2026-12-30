using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Emberdelve.App")]
[assembly: InternalsVisibleTo("Emberdelve.Editor")]
#if UNITY_EDITOR
[assembly: InternalsVisibleTo("Emberdelve.Visual.Tests.EditMode")]
[assembly: InternalsVisibleTo("Emberdelve.Combat.Tests.EditMode")]
#endif
